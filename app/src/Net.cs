// Zapret (C#) — общий доступ к сети: одни настройки TLS, соединения с сервером переиспользуются (keep-alive) · by COFFIOK
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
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

        // ---- сервер Zapret: основной адрес (Cloudflare) и запасной вход (Yandex Cloud) ----
        // У части провайдеров Cloudflare режут: соединение обрывается или висит. Тогда тот же запрос
        // идёт через запасной вход, и следующие 15 минут — сразу через него, без ожидания.
        public const string Server = "https://zapret-share.chodaniel07.workers.dev";
        public const string Relay = "";   // https://functions.yandexcloud.net/<id> — пусто, пока запасного входа нет
        static DateTime relayUntil = DateTime.MinValue;

        // один запрос: тело и тип ответа; ошибки HTTP не бросают исключение, нет связи — WebException
        static byte[] Once(string method, string url, byte[] body, string type, int timeoutMs, out int status, out string respType)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method; req.UserAgent = Agent; req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs; req.KeepAlive = true;
            if (body != null)
            {
                req.ContentType = type; req.ContentLength = body.Length;
                using (var s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            }
            HttpWebResponse resp;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                resp = ex.Response as HttpWebResponse;
                if (resp == null) throw;
            }
            using (resp)
            using (var ms = new MemoryStream())
            {
                resp.GetResponseStream().CopyTo(ms);
                status = (int)resp.StatusCode; respType = resp.ContentType ?? "";
                return ms.ToArray();
            }
        }

        static string ViaRelay(string path) { return Relay + "?p=" + Uri.EscapeDataString(path); }

        // запрос к серверу Zapret по пути (например "/chat/send"); сам переходит на запасной вход, если основной не отвечает
        public static byte[] Call(string method, string path, byte[] body, string type, int timeoutMs, out int status, out string respType)
        {
            bool relayFirst = Relay.Length > 0 && DateTime.UtcNow < relayUntil;
            try { return Once(method, relayFirst ? ViaRelay(path) : Server + path, body, type, timeoutMs, out status, out respType); }
            catch (WebException ex)
            {
                if (Relay.Length == 0) throw;
                // не ответил тот адрес, что пробовали первым, — пробуем другой
                relayUntil = relayFirst ? DateTime.MinValue : DateTime.UtcNow.AddMinutes(15);
                Log.Write("server: " + (relayFirst ? "запасной вход" : "Cloudflare") + " не отвечает (" + ex.Status + "), пробую " + (relayFirst ? "основной адрес" : "запасной вход"));
                return Once(method, relayFirst ? Server + path : ViaRelay(path), body, type, timeoutMs, out status, out respType);
            }
        }

        // запрос к серверу с JSON (или без тела) → текст ответа и код
        public static string ServerSend(string method, string path, string json, int timeoutMs, out int status)
        {
            string rt;
            var res = Call(method, path, json == null ? null : Encoding.UTF8.GetBytes(json), "application/json; charset=utf-8", timeoutMs, out status, out rt);
            return Encoding.UTF8.GetString(res);
        }

        // POST JSON на сервер → ответ как словарь; ошибка HTTP — исключение
        public static Dictionary<string, object> ServerPost(string path, Dictionary<string, object> body, int timeoutMs = 15000)
        {
            int st; string res = ServerSend("POST", path, new JavaScriptSerializer().Serialize(body), timeoutMs, out st);
            if (st >= 400) throw new HttpError(st, res);
            return new JavaScriptSerializer().DeserializeObject(res) as Dictionary<string, object>;
        }

        // GET с сервера → ответ как словарь; ошибка HTTP — исключение
        public static Dictionary<string, object> ServerGet(string path, int timeoutMs = 15000)
        {
            int st; string res = ServerSend("GET", path, null, timeoutMs, out st);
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


        // ---- фоновые отправки с повтором (счётчик, статистика, таблица лидеров) ----
        // Одно правило: при ошибке — снова через delaySec секунд, и сразу, как заработал обход (Kick).
        // Задание с тем же именем заменяет прежнее; после tries неудач задание снимается
        sealed class RetryJob { public string Name; public Func<bool> Try; public int Left, Delay, Busy; public DateTime Next; }
        static readonly List<RetryJob> retryJobs = new List<RetryJob>();
        static Timer retryTimer;

        public static void Retry(string name, Func<bool> attempt, int tries = 20, int delaySec = 60)
        {
            var job = new RetryJob { Name = name, Try = attempt, Left = tries, Delay = delaySec, Next = DateTime.UtcNow };
            lock (retryJobs)
            {
                retryJobs.RemoveAll(j => j.Name == name);
                retryJobs.Add(job);
                if (retryTimer == null) retryTimer = new Timer(_ => RunDue(false), null, 15000, 15000);
            }
            ThreadPool.QueueUserWorkItem(_ => RunJob(job));
        }

        // обход заработал — пробуем всё отложенное сразу
        public static void Kick() => RunDue(true);

        static void RunDue(bool all)
        {
            List<RetryJob> due;
            lock (retryJobs) due = retryJobs.Where(j => all || j.Next <= DateTime.UtcNow).ToList();
            foreach (var j in due) ThreadPool.QueueUserWorkItem(_ => RunJob(j));
        }

        static void RunJob(RetryJob j)
        {
            if (Interlocked.Exchange(ref j.Busy, 1) == 1) return;
            bool ok = false;
            try { ok = j.Try(); }
            catch (Exception ex) { Log.Write($"retry {j.Name}: {ex.Message}"); }
            finally { Interlocked.Exchange(ref j.Busy, 0); }
            lock (retryJobs)
            {
                if (!retryJobs.Contains(j)) return;
                if (ok) { retryJobs.Remove(j); return; }
                if (--j.Left <= 0) { retryJobs.Remove(j); Log.Write($"retry {j.Name}: не получилось, отложено до следующего запуска"); return; }
                j.Next = DateTime.UtcNow.AddSeconds(j.Delay);
            }
        }
    }
}
