// Zapret (C#) — общий доступ к сети: одни настройки TLS, соединения с сервером переиспользуются (keep-alive) · by COFFIOK
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace ZapretCS
{
    // ответ сервера с ошибкой (4xx/5xx): код и текст ответа
    class HttpError : Exception
    {
        public readonly int Status; public readonly string Body;
        public HttpError(int status, string body) : base("HTTP " + status) { Status = status; Body = body; }
    }

    static class Net
    {
        static Net()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, 8);
            ServicePointManager.Expect100Continue = false;   // без лишнего круга «можно отправлять?» перед каждым POST
        }

        static string Agent { get { return "ZapretGUI/" + MainUi.AppVersion; } }

        // запрос с телом в JSON (или без тела); status — код ответа, ошибки HTTP не бросают исключение
        public static string Send(string method, string url, string json, int timeoutMs, out int status)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method; req.UserAgent = Agent; req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs; req.KeepAlive = true;
            if (json != null)
            {
                var data = Encoding.UTF8.GetBytes(json);
                req.ContentType = "application/json; charset=utf-8"; req.ContentLength = data.Length;
                using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            }
            HttpWebResponse resp;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                resp = ex.Response as HttpWebResponse;
                if (resp == null) throw;
            }
            using (resp)
            using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                status = (int)resp.StatusCode;
                return r.ReadToEnd();
            }
        }

        // POST JSON → ответ как словарь; ошибка HTTP — исключение (как раньше у ChatPost)
        public static Dictionary<string, object> PostJson(string url, Dictionary<string, object> body, int timeoutMs = 15000)
        {
            int st; string res = Send("POST", url, new JavaScriptSerializer().Serialize(body), timeoutMs, out st);
            if (st >= 400) throw new HttpError(st, res);
            return new JavaScriptSerializer().DeserializeObject(res) as Dictionary<string, object>;
        }

        // скачивание файла с прогрессом (в фоновом потоке); только с GitHub
        public static void Download(string url, string file, Action<long, long> progress)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            if (!Sec.TrustedHost(req.RequestUri)) throw new Exception("скачивание разрешено только с GitHub");
            req.UserAgent = "ZapretGUI"; req.AllowAutoRedirect = true; req.MaximumAutomaticRedirections = 5;
            using (var resp = req.GetResponse())
            using (var input = resp.GetResponseStream())
            using (var fs = File.Create(file))
            {
                if (!Sec.TrustedHost(resp.ResponseUri)) throw new Exception("файл пришёл не с GitHub: " + resp.ResponseUri.Host);
                long total = resp.ContentLength, got = 0;
                var buf = new byte[65536]; int n;
                while ((n = input.Read(buf, 0, buf.Length)) > 0) { fs.Write(buf, 0, n); got += n; if (progress != null) progress(got, total); }
            }
        }

        // GET → ответ как словарь; ошибка HTTP — исключение
        public static Dictionary<string, object> GetJson(string url, int timeoutMs = 15000)
        {
            int st; string res = Send("GET", url, null, timeoutMs, out st);
            if (st >= 400) throw new HttpError(st, res);
            return new JavaScriptSerializer().DeserializeObject(res) as Dictionary<string, object>;
        }
    }
}
