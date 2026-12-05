// Zapret (C#) — скачивание с GitHub с обязательной проверкой.
// Все загрузки (zapret, Telegram-прокси, EasyTier, обновления самого приложения) идут только через этот файл:
//   1) узнаём последний релиз через API GitHub — там же GitHub сообщает SHA-256 каждого файла;
//   2) скачиваем файл только из релизов этого репозитория;
//   3) сверяем SHA-256. Нет суммы или не совпала — файл удаляется, ничего не устанавливается.
// Для обновлений самого приложения дополнительно проверяется подпись автора (ReleaseKey.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace ZapretCS
{
    class GhAsset
    {
        public string Repo, Tag, Name, Url, Sha256;
    }

    class GhRelease
    {
        public string Repo, Tag;
        public List<GhAsset> Assets = new List<GhAsset>();

        public GhAsset Find(Func<string, bool> pick)
        {
            foreach (var a in Assets) if (pick(a.Name)) return a;
            return null;
        }
        public GhAsset Need(Func<string, bool> pick, string what)
        {
            var a = Find(pick);
            if (a == null) throw new Exception("в релизе " + Tag + " нет " + what);
            return a;
        }
    }

    static class GitHub
    {
        // последний релиз репозитория; без ответа API — ошибка (скачивать вслепую не будем)
        public static GhRelease Latest(string repo) { return Get(repo, "latest"); }

        // релиз с конкретным тегом (установка выбранной версии из Zapret Dev)
        public static GhRelease ByTag(string repo, string tag)
        {
            if (!Sec.SafeTag(tag)) throw new Exception("странное имя версии: " + tag);
            return Get(repo, "tags/" + Uri.EscapeDataString(tag));
        }

        // самый новый релиз, который подходит (например, zapret, с которым умеет работать эта версия Zapret)
        public static GhRelease LatestWhere(string repo, Func<string, bool> fits)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string json;
            try
            {
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "ZapretGUI";
                    wc.Encoding = Encoding.UTF8;
                    json = wc.DownloadString("https://api.github.com/repos/" + repo + "/releases?per_page=40");
                }
            }
            catch (WebException ex) { throw new Exception("GitHub сейчас не отвечает — попробуй чуть позже", ex); }
            var arr = new JavaScriptSerializer().DeserializeObject(json) as object[];
            if (arr != null)
                foreach (var o in arr)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null || !d.ContainsKey("tag_name")) continue;
                    if (true.Equals(d.ContainsKey("draft") ? d["draft"] : null) || true.Equals(d.ContainsKey("prerelease") ? d["prerelease"] : null)) continue;
                    string tag = Convert.ToString(d["tag_name"]);
                    if (Sec.SafeTag(tag) && fits(tag)) return Parse(repo, d);
                }
            throw new Exception("у " + repo + " нет подходящей версии");
        }

        static GhRelease Get(string repo, string which)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string json;
            try
            {
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "ZapretGUI";
                    wc.Encoding = Encoding.UTF8;
                    json = wc.DownloadString("https://api.github.com/repos/" + repo + "/releases/" + which);
                }
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null && (int)r.StatusCode == 404) throw new Exception(which == "latest" ? "у " + repo + " пока нет релизов" : "у " + repo + " нет версии " + which.Substring(5));
                throw new Exception("GitHub сейчас не отвечает — попробуй чуть позже", ex);
            }
            var rel = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (rel == null || !rel.ContainsKey("tag_name")) throw new Exception("не удалось прочитать релиз " + repo);
            return Parse(repo, rel);
        }

        static GhRelease Parse(string repo, Dictionary<string, object> rel)
        {
            var res = new GhRelease { Repo = repo, Tag = Convert.ToString(rel["tag_name"]) };
            if (!Sec.SafeTag(res.Tag)) throw new Exception("странное имя версии: " + res.Tag);
            string prefix = "https://github.com/" + repo + "/releases/download/";
            object list;
            if (rel.TryGetValue("assets", out list) && list is object[])
                foreach (var o in (object[])list)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    var a = new GhAsset { Repo = repo, Tag = res.Tag, Name = Convert.ToString(d["name"]), Url = Convert.ToString(d["browser_download_url"]) };
                    // файл должен лежать в релизах именно этого репозитория
                    if (!a.Url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    object dg;
                    if (d.TryGetValue("digest", out dg) && dg is string && ((string)dg).StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                        a.Sha256 = ((string)dg).Substring(7).ToLowerInvariant();
                    res.Assets.Add(a);
                }
            return res;
        }

        // скачать и сверить SHA-256; при любой ошибке файл удаляется
        public static void Fetch(GhAsset a, string file, Action<long, long> progress)
        {
            if (string.IsNullOrEmpty(a.Sha256)) throw new Exception("GitHub не сообщил контрольную сумму " + a.Name + " — без проверки не скачиваю");
            try
            {
                Net.Download(a.Url, file, progress);
                if (Sec.Sha256(file) != a.Sha256) throw new Exception("файл " + a.Name + " не совпадает с релизом на GitHub (контрольная сумма)");
            }
            catch
            {
                try { File.Delete(file); } catch { }
                throw;
            }
        }

        // небольшой файл из релиза целиком в память (подпись .sig)
        public static byte[] FetchSmall(string url, int max)
        {
            string tmp = Path.Combine(Sec.TempDir("sig"), "f.bin");
            try
            {
                Net.Download(url, tmp, null);
                var fi = new FileInfo(tmp);
                if (fi.Length == 0 || fi.Length > max) throw new Exception("неверный размер файла подписи");
                return File.ReadAllBytes(tmp);
            }
            finally { try { Directory.Delete(Path.GetDirectoryName(tmp), true); } catch { } }
        }
    }

    // проверка подписи автора: RSA-3072, PKCS#1 v1.5, SHA-256.
    // Подпись вшита в конец установщика строкой-комментарием "# ZSIG:<512 символов base64>";
    // подписывается весь файл, в котором на месте этих 512 символов стоят нули.
    // Старый вариант — отдельный файл ZapretSetup.exe.sig (подпись всего файла).
    static class Signature
    {
        public const string Mark = "# ZSIG:";
        public const int SlotLen = 512;

        public static bool Configured { get { return !string.IsNullOrEmpty(ReleaseKey.Modulus); } }

        // начало места под подпись (после метки) или -1
        public static int FindSlot(byte[] d)
        {
            byte[] m = Encoding.ASCII.GetBytes(Mark);
            for (int i = d.Length - m.Length - SlotLen; i >= 0; i--)
            {
                int j = 0;
                while (j < m.Length && d[i + j] == m[j]) j++;
                if (j == m.Length) return i + m.Length;
            }
            return -1;
        }

        public static bool VerifyEmbedded(string file)
        {
            if (!Configured) return false;
            byte[] d = File.ReadAllBytes(file);
            int s = FindSlot(d);
            if (s < 0) return false;
            byte[] sig;
            try { sig = Convert.FromBase64String(Encoding.ASCII.GetString(d, s, SlotLen)); }
            catch { return false; }
            for (int i = 0; i < SlotLen; i++) d[s + i] = (byte)'0';
            byte[] hash;
            using (var sha = SHA256.Create()) hash = sha.ComputeHash(d);
            return Check(hash, sig);
        }

        public static bool Verify(string file, byte[] sigFile)
        {
            if (!Configured) return false;
            byte[] sig;
            try { sig = Convert.FromBase64String(Encoding.ASCII.GetString(sigFile).Trim()); }
            catch { return false; }
            byte[] hash;
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(file)) hash = sha.ComputeHash(fs);
            return Check(hash, sig);
        }

        static bool Check(byte[] hash, byte[] sig)
        {
            using (var rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(ReleaseKey.Modulus), Exponent = Convert.FromBase64String(ReleaseKey.Exponent) });
                return rsa.VerifyHash(hash, CryptoConfig.MapNameToOID("SHA256"), sig);
            }
        }
    }
}
