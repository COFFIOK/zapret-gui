// Zapret (C#) — работа с самим zapret: поиск папки, стратегии, запуск winws, фоновый монитор
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace ZapretCS
{
    class ZapretFolder
    {
        public string Path, Name;
        public Version Ver;
        public DateTime Time;
    }

    static class ZapretCore
    {
        public static string Root, Lists, Utils, UserListFile, GameFile, LocalVersion;
        public const string Placeholder = "domain.example.abc";
        // сервер Zapret (чат, коды, таблица лидеров) на Cloudflare: у части провайдеров его режут, поэтому он всегда в списке обхода
        public const string ServerHost = "zapret-share.chodaniel07.workers.dev";
        // служебные адреса в списке обхода (на экране «Моих сайтов» не видны): сервер Zapret и API Cloudflare WARP (регистрация WARP)
        public static readonly string[] HiddenHosts = { ServerHost, "cloudflareclient.com" };

        // ---- какие версии zapret от Flowseal умеет запускать эта версия Zapret ----
        public const string Repo = "Flowseal/zapret-discord-youtube";
        public const int MaxMajor = 2;
        public static bool Fits(string tag)
        {
            var m = Regex.Match(tag ?? "", @"^v?(\d+)\.");
            int major;
            return m.Success && int.TryParse(m.Groups[1].Value, out major) && major >= 1 && major <= MaxMajor;
        }
        public static GhRelease LatestFitting() { return GitHub.LatestWhere(Repo, Fits); }

        // скачать zapret из релиза, сверить SHA-256 и распаковать в parent\zapret-discord-youtube-<версия>
        public static string Install(GhRelease rel, string parent, Action<long, long> progress, Action unpacking)
        {
            var asset = rel.Need(n => n.StartsWith("zapret-discord-youtube-", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase), "архива zapret");
            string tmp = Sec.TempDir("zapret");
            string zip = Path.Combine(tmp, "zapret-" + rel.Tag + ".zip");
            GitHub.Fetch(asset, zip, progress);
            if (unpacking != null) unpacking();
            Directory.CreateDirectory(parent);
            // распаковываем рядом с zapret (в защищённую папку), а не во временную папку пользователя
            string ex = Path.Combine(parent, ".unpack-" + Guid.NewGuid().ToString("N").Substring(0, 10));
            try
            {
                Sec.Extract(zip, ex);
                var top = Directory.GetDirectories(ex);
                string src = top.Length == 1 && !HasExe(ex) ? top[0] : ex;
                if (!HasExe(src)) throw new Exception("в архиве zapret " + rel.Tag + " нет программы, которую умеет запускать эта версия Zapret");
                string dst = Path.Combine(parent, "zapret-discord-youtube-" + rel.Tag);
                if (Directory.Exists(dst)) dst += "-" + DateTime.Now.ToString("HHmmss");
                Directory.Move(src, dst);
                return dst;
            }
            finally
            {
                try { if (Directory.Exists(ex)) Directory.Delete(ex, true); } catch { }
                try { Directory.Delete(tmp, true); } catch { }
            }
        }

        // ---- поиск папок zapret (как Find-ZapretFolders) ----
        public static List<ZapretFolder> FindFolders(string guiDir)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            var dirs = new List<string> {
                guiDir, Path.GetDirectoryName(guiDir.TrimEnd('\\')), Path.Combine(desk, "Zapret"), desk,
                Path.Combine(home, "Desktop"), Path.Combine(home, "OneDrive\\Desktop"), Path.Combine(home, "Downloads"), "C:\\"
            };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var found = new List<ZapretFolder>();
            foreach (var d0 in dirs)
            {
                if (string.IsNullOrEmpty(d0) || !Directory.Exists(d0)) continue;
                string d = Path.GetFullPath(d0);
                if (!seen.Add(d)) continue;
                string[] subs;
                try { subs = Directory.GetDirectories(d, "zapret*"); } catch { continue; }
                foreach (var s in subs)
                {
                    var cands = new List<string> { s };
                    try { cands.AddRange(Directory.GetDirectories(s, "zapret*")); } catch { }
                    foreach (var c in cands)
                    {
                        if (!HasExe(c)) continue;
                        if (found.Any(f => string.Equals(f.Path, c, StringComparison.OrdinalIgnoreCase))) continue;
                        var zf = new ZapretFolder { Path = c, Name = Path.GetFileName(c), Ver = new Version(0, 0) };
                        var m = Regex.Match(zf.Name, @"(\d+(\.\d+)+)");
                        if (m.Success) { Version v; if (Version.TryParse(m.Groups[1].Value, out v)) zf.Ver = v; }
                        if (zf.Ver.Major > MaxMajor) continue;   // слишком новый zapret — эта версия Zapret его не запустит
                        try { zf.Time = Directory.GetCreationTime(c); } catch { }
                        found.Add(zf);
                    }
                }
            }
            return found.OrderBy(f => f.Ver).ThenBy(f => f.Time).ToList();
        }

        public static void UseFolder(string root)
        {
            Root = root;
            Lists = Path.Combine(root, "lists");
            Utils = Path.Combine(root, "utils");
            UserListFile = Path.Combine(Lists, "list-general-user.txt");
            GameFile = Path.Combine(Utils, "game_filter.enabled");
            LocalVersion = null;
            try
            {
                foreach (var l in File.ReadAllLines(Path.Combine(root, "service.bat")))
                {
                    var m = Regex.Match(l, "set \"LOCAL_VERSION=([^\"]+)\"");
                    if (m.Success) { LocalVersion = m.Groups[1].Value; break; }
                }
            }
            catch (Exception logEx) { Log.Err("zapret version", logEx); }
        }

        // стратегии, которые делал сам Zapret (починка «… FIX», своя «Z») — убраны, остаются только от Flowseal
        static bool Own(string n) { return Regex.IsMatch(n, @"^general \((Z\d*|.* FIX\d*)\)\.bat$", RegexOptions.IgnoreCase); }

        // ---- стратегии: все .bat, кроме service*, в «человеческом» порядке ----
        public static List<string> Strategies()
        {
            var r = new List<string>();
            try
            {
                foreach (var f in Directory.GetFiles(Root, "*.bat"))
                {
                    var n = Path.GetFileName(f);
                    if (n.StartsWith("service", StringComparison.OrdinalIgnoreCase)) continue;
                    if (Own(n)) { try { File.Delete(f); } catch (Exception logEx) { Log.Err("own strategy", logEx); } continue; }
                    r.Add(n);
                }
            }
            catch (Exception logEx) { Log.Err("strategies", logEx); }
            return r.OrderBy(n => Regex.Replace(n, @"\d+", m => m.Value.PadLeft(8, '0')), StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ---- игровой фильтр ----
        public static void ReadGame(out string mode, out string tcp, out string udp)
        {
            mode = "disabled"; tcp = "1024-65535"; udp = "1024-65535";
            if (!File.Exists(GameFile)) return;
            foreach (var l in File.ReadAllLines(GameFile))
            {
                var m = Regex.Match(l, @"^\s*(\w+)\s*=\s*(.*?)\s*$");
                if (m.Success)
                {
                    string k = m.Groups[1].Value.ToLowerInvariant(), v = m.Groups[2].Value;
                    if (k == "mode") mode = v; else if (k == "tcp" && v.Length > 0) tcp = v; else if (k == "udp" && v.Length > 0) udp = v;
                }
                else
                {
                    var m2 = Regex.Match(l.Trim(), "^(all|tcp|udp)$");
                    if (m2.Success) mode = m2.Groups[1].Value;
                }
            }
            mode = mode.ToLowerInvariant();
        }

        // ---- winws (zapret 1.x) или winws2 (zapret 2.x, на Lua) ----
        public static readonly string[] ProcNames = { "winws", "winws2" };
        public static bool HasExe(string dir)
        {
            return File.Exists(Path.Combine(dir, "bin\\winws2.exe")) || File.Exists(Path.Combine(dir, "bin\\winws.exe"));
        }
        public static string ExePath(string dir)
        {
            string p2 = Path.Combine(dir, "bin\\winws2.exe");
            return File.Exists(p2) ? p2 : Path.Combine(dir, "bin\\winws.exe");
        }
        public static Process[] Procs()
        {
            var all = new List<Process>();
            foreach (var n in ProcNames) all.AddRange(Process.GetProcessesByName(n));
            return all.ToArray();
        }
        public static void KillAll()
        {
            foreach (var p in Procs()) { try { p.Kill(); } catch { } p.Dispose(); }
        }

        // режим «YouTube WS» из zapret 2.x (utils\youtube_ws.enabled, по умолчанию ws-disorder) — как в service.bat
        public static bool IsV2 { get { return !string.IsNullOrEmpty(Root) && File.Exists(Path.Combine(Root, "bin\\winws2.exe")); } }
        public static bool UsesYoutubeWs(string batPath)
        {
            try { return IsV2 && File.ReadAllText(batPath).IndexOf("%YoutubeWS", StringComparison.OrdinalIgnoreCase) >= 0; } catch { return false; }
        }
        public static void SetYoutubeWsMode(string mode) { File.WriteAllText(Path.Combine(Utils, "youtube_ws.enabled"), "mode=" + mode + "\r\n", Encoding.ASCII); }
        public static string YoutubeWsMode()
        {
            string mode = null;
            try
            {
                string f = Path.Combine(Utils, "youtube_ws.enabled");
                if (!File.Exists(f)) return "ws-disorder";
                foreach (var l in File.ReadAllLines(f)) { var m = Regex.Match(l.Trim(), @"^mode=([a-z][a-z0-9-]*)$", RegexOptions.IgnoreCase); if (m.Success) mode = m.Groups[1].Value.ToLowerInvariant(); }
            }
            catch { return "ws-disorder"; }
            return mode ?? "disabled";
        }
        public static readonly string[] YoutubeWsModes = { "ws-disorder", "ws-disorder2", "ws-fake", "disabled" };
        static void YoutubeWs(string mode, out string options, out string profile)
        {
            options = ""; profile = "";
            string actions, extra = null;
            if (mode == "ws-fake") { actions = "--lua-desync=fake:blob=gz:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero"; extra = "--blob=gz:0x00000000"; }
            else if (mode == "ws-disorder") actions = "--lua-desync=multidisorder:pos=1,midsld-1:ip_id=zero";
            else if (mode == "ws-disorder2") actions = "--lua-desync=multidisorder:pos=1,sld+2,midsld+2,endhost-3:ip_id=zero";
            else return;   // disabled или неизвестный режим
            options = "--wf-tcp-empty=1 --ipcache-hostname=1 --lua-init=@\"..\\lua\\wssize-compensate.lua\" --lua-init=@\"..\\lua\\wssize-retry.lua\"" + (extra != null ? " " + extra : "");
            profile = "--name=GooglevideoWS --filter-tcp=443 --hostlist-domains=googlevideo.com --payload=all --in-range=-s1 --lua-desync=wssize_first_retry --lua-desync=wssize_compensate --in-range=x --lua-desync=wssize:wsize=1:scale=1 --payload=tls_client_hello " + actions + " --new";
        }

        // ---- командная строка winws из батника (как это сделал бы cmd) ----
        public static string WinwsArgs(string batPath) { return WinwsArgs(batPath, null); }
        // wsMode — режим YouTube WS вместо сохранённого (для подбора в тесте стратегий)
        public static string WinwsArgs(string batPath, string wsMode)
        {
            string buf = null;
            foreach (var l in File.ReadAllLines(batPath))
            {
                if (buf == null)
                {
                    var m = Regex.Match(l, "start\\s+\"zapret[^\"]*\"\\s+/min\\s+\"%BIN%winws2?\\.exe\"(.*)$");
                    if (m.Success) buf = m.Groups[1].Value; else continue;
                }
                else if (l.Trim().Length == 0) continue;   // пустые строки между частями команды (как в zapret 2.x)
                else buf += l;
                if (buf.TrimEnd().EndsWith("^")) { buf = buf.TrimEnd(); buf = buf.Substring(0, buf.Length - 1) + " "; }
                else break;
            }
            if (buf == null) return null;

            string mode, tcp, udp; ReadGame(out mode, out tcp, out udp);
            string t = "12", u = "12";
            if (mode == "all") { t = tcp; u = udp; } else if (mode == "tcp") t = tcp; else if (mode == "udp") u = udp;
            string ytOpt, ytProf; YoutubeWs(wsMode ?? YoutubeWsMode(), out ytOpt, out ytProf);
            var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "BIN", Root + "\\bin\\" }, { "LISTS", Lists + "\\" }, { "LUA", Root + "\\lua\\" }, { "YoutubeWSOptions", ytOpt }, { "YoutubeWSProfile", ytProf }, { "GameFilterTCP", t }, { "GameFilterUDP", u }, { "GameFilter", mode == "udp" ? u : t }
            };
            string s = Regex.Replace(buf, @"%(\w+)%", m => vars.ContainsKey(m.Groups[1].Value) ? vars[m.Groups[1].Value] : m.Value);
            if (Regex.IsMatch(s, @"%\w+%")) return null;

            // каретки вне кавычек cmd убирает (^! -> !)
            var sb = new StringBuilder(); bool inQ = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') { inQ = !inQ; sb.Append(c); continue; }
                if (c == '^' && !inQ && i + 1 < s.Length) { i++; sb.Append(s[i]); continue; }
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        public static void PrepareUserLists()
        {
            try
            {
                var f = Path.Combine(Lists, "ipset-exclude-user.txt");
                if (!File.Exists(f)) File.WriteAllText(f, "203.0.113.113/32\r\n", Encoding.ASCII);
                if (!File.Exists(UserListFile)) File.WriteAllText(UserListFile, "# Never leave this file empty\r\n" + Placeholder + "\r\n" + string.Join("\r\n", HiddenHosts) + "\r\n", new UTF8Encoding(false));
                else
                {
                    var lines = File.ReadAllLines(UserListFile, Encoding.UTF8).ToList();
                    var miss = HiddenHosts.Where(h => !lines.Any(l => l.Trim() == h)).ToList();
                    if (miss.Count > 0)
                    {
                        // сразу после служебных строк, до групп «Моих сайтов» — в списке на экране их не видно
                        int at = lines.FindIndex(l => l.Trim() == Placeholder);
                        lines.InsertRange(at >= 0 ? at + 1 : 0, miss);
                        File.WriteAllText(UserListFile, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
                    }
                }
                f = Path.Combine(Lists, "list-exclude-user.txt");
                if (!File.Exists(f)) File.WriteAllText(f, Placeholder + "\r\n", Encoding.ASCII);
            }
            catch (Exception ex) { Log.Write("lists: " + ex.Message); }
        }

        // Запуск стратегии. hidden = true — winws напрямую без окна, иначе через батник
        public static bool Start(string batName, bool showWindow, out bool hidden)
        {
            hidden = false;
            string bat = Path.Combine(Root, batName);
            string args = showWindow ? null : WinwsArgs(bat);
            if (args != null)
            {
                PrepareUserLists();
                try { Process.Start(new ProcessStartInfo("netsh.exe", "interface tcp set global timestamps=enabled") { CreateNoWindow = true, UseShellExecute = false }); } catch (Exception logEx) { Log.Err("tcp timestamps", logEx); }
                var psi = new ProcessStartInfo(ExePath(Root), args)
                { WorkingDirectory = Path.Combine(Root, "bin"), UseShellExecute = false, CreateNoWindow = true };
                Process.Start(psi);
                hidden = true;
            }
            else
            {
                var psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + bat + "\"\"") { WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true };
                psi.EnvironmentVariables["NO_UPDATE_CHECK"] = "1";
                Process.Start(psi);
            }
            return true;
        }

        public static string ServiceState()
        {
            try { using (var s = new ServiceController("zapret")) return s.Status.ToString(); }
            catch { return null; }
        }

        public static void Stop(out bool wasService)
        {
            wasService = false;
            try
            {
                using (var s = new ServiceController("zapret"))
                {
                    if (s.Status == ServiceControllerStatus.Running) { s.Stop(); wasService = true; }
                }
            }
            catch { }
            KillAll();
        }

        // Есть ли запущенный winws и с какой стратегией (по заголовку окна батника)
        public static bool RunningInfo(out string name)
        {
            name = null;
            var ps = Procs();
            foreach (var p in ps)
            {
                try { var m = Regex.Match(p.MainWindowTitle ?? "", @"^zapret:\s*(.+)$"); if (m.Success) name = m.Groups[1].Value.Trim(); } catch { }
                p.Dispose();
            }
            return ps.Length > 0;
        }
    }

    // Фоновый монитор: все проверки в отдельном потоке, окно только читает готовые значения
    class Monitor
    {
        public volatile bool Winws, Tg, TgConn, Fast, Idle;
        public volatile string WinwsName, Svc, SvcName, TgCfgPath;
        int tgPort = 1443, tick;
        public long At;   // момент начала последнего замера (UtcNow.Ticks)
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool stop;
        Thread th;

        public void Start()
        {
            th = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "monitor" };
            th.Start();
        }
        public void Wake() { wake.Set(); }
        public void Stop() { stop = true; wake.Set(); }

        // запущенные zapret и прокси: Windows сама сообщает, когда процесс закрылся (Exited), — опрашивать часто не нужно
        readonly Dictionary<int, Process> watched = new Dictionary<int, Process>();
        void Watch(Process[] ps)
        {
            foreach (var p in ps)
            {
                bool keep = false;
                try
                {
                    lock (watched)
                        if (!watched.ContainsKey(p.Id))
                        {
                            int id = p.Id;
                            p.EnableRaisingEvents = true;
                            p.Exited += (s, e) => { lock (watched) { Process q; if (watched.TryGetValue(id, out q)) { watched.Remove(id); q.Dispose(); } } wake.Set(); };
                            watched[id] = p; keep = true;
                        }
                }
                catch { }   // нет доступа к процессу — его заметит обычный опрос
                if (!keep) p.Dispose();
            }
        }

        public void SampleNow()
        {
            long t0 = DateTime.UtcNow.Ticks;
            string name = null; var wps = ZapretCore.Procs(); bool w = wps.Length > 0;
            foreach (var p in wps) { try { var m = Regex.Match(p.MainWindowTitle ?? "", @"^zapret:\s*(.+)$"); if (m.Success) name = m.Groups[1].Value.Trim(); } catch { } }
            Watch(wps);
            string svc = ZapretCore.ServiceState(), svcName = null;
            if (svc == "Running")
            {
                try { using (var k = Registry.LocalMachine.OpenSubKey("System\\CurrentControlSet\\Services\\zapret")) if (k != null) svcName = k.GetValue("zapret-discord-youtube") as string; } catch (Exception logEx) { Log.Err("service name", logEx); }
            }
            var tgp = Process.GetProcessesByName("TgWsProxy_windows"); bool tg = tgp.Length > 0; Watch(tgp);
            bool conn = false;
            if (tg)
            {
                if (tick++ % 5 == 0 && TgCfgPath != null)
                {
                    try { var m = Regex.Match(File.ReadAllText(TgCfgPath), "\"port\"\\s*:\\s*(\\d+)"); if (m.Success) tgPort = int.Parse(m.Groups[1].Value); } catch (Exception logEx) { Log.Err("tg port", logEx); }
                }
                // клиент Telegram держит соединение с прокси на этом компьютере
                bool hasClient = false;
                foreach (var nm in new[] { "Telegram", "AyuGram", "Kotatogram", "64Gram", "Unigram" })
                {
                    var q = Process.GetProcessesByName(nm); if (q.Length > 0) hasClient = true; foreach (var x in q) x.Dispose();
                    if (hasClient) break;
                }
                if (hasClient)
                    foreach (var cn in System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections())
                        if (cn.RemoteEndPoint.Port == tgPort && cn.State == System.Net.NetworkInformation.TcpState.Established && System.Net.IPAddress.IsLoopback(cn.RemoteEndPoint.Address)) { conn = true; break; }
            }
            Winws = w; WinwsName = name; Svc = svc; SvcName = svcName; Tg = tg; TgConn = conn;
            Interlocked.Exchange(ref At, t0);
        }

        void Loop()
        {
            while (!stop)
            {
                try { SampleNow(); } catch (Exception ex) { Log.Write("monitor: " + ex.Message); }
                // переключение — часто; окно открыто — раз в 3 с; свёрнуто или в фоне — раз в 30 с
                // (закрытие zapret и прокси приходит сразу через Exited, опрос нужен только чтобы заметить запуск со стороны)
                int wait = Fast ? 300 : (Idle ? 30000 : 3000);
                wake.WaitOne(wait);
            }
        }
    }
}
