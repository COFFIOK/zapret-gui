// Zapret (C#) — Cloudflare WARP: установка с сайта Cloudflare, подключение вместе с обходом, проверка в тесте стратегий
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace ZapretCS
{
    static class Warp
    {
        // официальная ссылка Cloudflare на свежий WARP для Windows (developers.cloudflare.com/warp-client/get-started/windows)
        public const string DownloadUrl = "https://downloads.cloudflareclient.com/v1/download/windows/ga";

        static string Dir
        {
            get
            {
                string pf = Environment.GetEnvironmentVariable("ProgramW6432");
                if (string.IsNullOrEmpty(pf)) pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                return Path.Combine(pf, "Cloudflare", "Cloudflare WARP");
            }
        }
        public static string Cli { get { return Path.Combine(Dir, "warp-cli.exe"); } }
        public static bool Installed { get { return File.Exists(Cli); } }

        // warp-cli без окна; условия Cloudflare принимаются флагом --accept-tos (пользователь согласился при включении)
        public static string Run(string args, int timeoutMs, out int code)
        {
            code = -1;
            if (!Installed) return "";
            var r = Proc.Run(Cli, "--accept-tos " + args, timeoutMs, encoding: Encoding.UTF8);
            code = r.Code;
            return r.TimedOut ? "timeout" : r.All;
        }
        public static string Run(string args) { int c; return Run(args, 15000, out c); }

        // Connected / Connecting / Disconnected / null — если warp-cli не ответил (служба WARP ещё не запустилась)
        public static string Status()
        {
            int c; string o = Run("status", 6000, out c);
            var m = Regex.Match(o, @"Status update:\s*(\w+)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        // регистрация устройства (один раз) и режим «трафик и DNS»
        // регистрация устройства (как «Приватный просмотр» в окне WARP — без входа в аккаунт) и режим «трафик и DNS».
        // Регистрации нужна связь с API Cloudflare, поэтому повторяем, пока не получится (обычно — когда работает обход)
        static bool ready;
        public static string LastError;
        public static bool Prepare()
        {
            if (ready) return true;
            if (!Installed) return false;
            int c;
            Run("registration show", 8000, out c);
            if (c != 0)
            {
                string r = Run("registration new", 30000, out c);
                if (c != 0)
                {
                    LastError = r.IndexOf("WARP API", StringComparison.OrdinalIgnoreCase) >= 0 ? "нет связи с Cloudflare" : r;
                    Log.Write("warp registration: " + r);
                    HideApp();
                    return false;
                }
            }
            Run("mode warp+doh", 8000, out c);
            HideApp();
            LastError = null;
            ready = true;
            return true;
        }
        public static void Connect() { if (!Prepare()) return; Run("connect"); HideApp(); }

        // WARP управляется только из Zapret: своё окно и значок в трее WARP не показывает и с Windows не запускается.
        // Подключение держит служба WARP — ей окно не нужно
        public static void HideApp()
        {
            // окно WARP (в новых версиях — «Cloudflare One Client»): любой процесс из папки WARP, кроме служебных warp-*
            foreach (var p in Process.GetProcesses())
                try
                {
                    string name = p.ProcessName;
                    if (name.StartsWith("warp-", StringComparison.OrdinalIgnoreCase)) continue;
                    // только окно самого WARP: по известному имени и только из папки WARP
                    // (не трогаем cloudflared и другие программы Cloudflare)
                    if (name.IndexOf("Cloudflare", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string path = null; try { path = p.MainModule.FileName; } catch { }
                    if (path != null && path.StartsWith(Dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) p.Kill();
                }
                catch (Exception ex) { Log.Write("warp ui: " + ex.Message); }
                finally { p.Dispose(); }
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    try
                    {
                        using (var b = RegistryKey.OpenBaseKey(root == Registry.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, view))
                        using (var k = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                        {
                            if (k == null) continue;
                            foreach (var v in k.GetValueNames())
                            {
                                var d = Convert.ToString(k.GetValue(v));
                                if (d != null && (d.IndexOf("Cloudflare WARP.exe", StringComparison.OrdinalIgnoreCase) >= 0 || d.IndexOf(Dir, StringComparison.OrdinalIgnoreCase) >= 0) && d.IndexOf("warp-svc", StringComparison.OrdinalIgnoreCase) < 0) k.DeleteValue(v, false);
                            }
                        }
                    }
                    catch (Exception ex) { Log.Write("warp autorun: " + ex.Message); }
        }
        public static void Disconnect() { if (Installed) Run("disconnect"); }

        // другой VPN, который сейчас подключён (название для сообщения) или null.
        // По сетевым адаптерам: подключённый адаптер VPN-программы. Сети для игр (EasyTier из «Игровой сети», Hamachi,
        // ZeroTier, Radmin, Tailscale) не считаем — они не уводят весь интернет и WARP не мешают
        static readonly Regex VpnRx = new Regex(@"TAP-Windows|TAP-ProtonVPN|\btap0|outline|wireguard|wintun|openvpn|amnezia|nordlynx|nordvpn|proton|mullvad|expressvpn|surfshark|windscribe|hotspot shield|anyconnect|fortinet|forticlient|pangp|globalprotect|softether|kaspersky|adguard vpn|hiddify|v2ray|sing-tun|happ|clash|mihomo|tun2socks|\btun\d", RegexOptions.IgnoreCase);
        static readonly Regex LanRx = new Regex(@"cloudflare|warp|zapretlan|easytier|hamachi|zerotier|radmin|tailscale|hyper-v|virtualbox|vmware|loopback|teredo|isatap|6to4|bluetooth", RegexOptions.IgnoreCase);
        public static string OtherVpn()
        {
            try
            {
                foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    string id = n.Name + " " + n.Description;
                    if (LanRx.IsMatch(id)) continue;
                    if (n.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Ppp || VpnRx.IsMatch(id))
                        return VpnName(n.Name, n.Description);
                }
            }
            catch (Exception ex) { Log.Write("vpn check: " + ex.Message); }
            return null;
        }
        // понятное имя: «Outline», «WireGuard»… — по известным словам, иначе имя адаптера
        static string VpnName(string name, string desc)
        {
            string id = name + " " + desc;
            foreach (var k in new[] { "Outline", "Amnezia", "WireGuard", "OpenVPN", "NordVPN", "NordLynx", "Proton", "Mullvad", "ExpressVPN", "Surfshark", "Windscribe", "Hiddify", "v2rayN", "Happ", "Clash", "Kaspersky", "AdGuard VPN", "AnyConnect", "FortiClient", "GlobalProtect", "SoftEther" })
                if (id.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return k == "NordLynx" ? "NordVPN" : k;
            return name;
        }

        // выключение Windows или выход из Zapret: быстро отключаем WARP, чтобы он не оставил
        // свои настройки сети (DNS, маршруты) — иначе после включения ПК интернет не работает, пока не запустится WARP
        // true — WARP отключился (или и не работал)
        public static bool Release()
        {
            if (!Installed || !Running) return true;
            int c; Run("disconnect", 5000, out c);
            if (svcName != null) Proc.Start("sc.exe", "stop \"" + svcName + "\"");
            return c == 0;
        }
        // WARP остался «подключённым» с прошлого раза, а его служба не запущена: настройки сети WARP ещё действуют
        // и интернет не работает. Запускаем службу, даём WARP отключиться и убрать свои настройки, останавливаем
        // false — чинить нечего: WARP и так работает
        public static bool Repair()
        {
            if (!Installed || Running) return false;
            using (var s = Svc())
            {
                if (s == null) return false;
                if (s.Status != ServiceControllerStatus.StartPending) s.Start();
                s.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
            }
            for (int i = 0; i < 20 && Status() == null; i++) Thread.Sleep(500);
            TurnOff();
            return true;
        }

        // ---- служба WARP: работает, только пока WARP включён в Zapret ----
        static string svcName;
        static ServiceController Svc()
        {
            if (svcName == null)
                foreach (var s in ServiceController.GetServices())
                    using (s)
                        if (s.ServiceName.Equals("CloudflareWARP", StringComparison.OrdinalIgnoreCase) || s.DisplayName.IndexOf("Cloudflare WARP", StringComparison.OrdinalIgnoreCase) >= 0)
                        { svcName = s.ServiceName; break; }
            return svcName == null ? null : new ServiceController(svcName);
        }
        public static bool Running
        {
            get
            {
                try { using (var s = Svc()) return s != null && s.Status == ServiceControllerStatus.Running; }
                catch { return false; }
            }
        }
        // служба не стартует вместе с Windows — её запускает Zapret
        static void ManualStart()
        {
            if (svcName == null) using (Svc()) { }
            if (svcName == null) return;
            Proc.Run("sc.exe", $"config \"{svcName}\" start= demand", 10000);
        }
        // включить: служба → регистрация и режим → подключение; true — подключился
        public static bool TurnOn(Func<bool> cancel)
        {
            if (!Installed) return false;
            ManualStart();
            using (var s = Svc())
            {
                if (s == null) throw new Exception("служба WARP не найдена");
                if (s.Status != ServiceControllerStatus.Running)
                {
                    if (s.Status != ServiceControllerStatus.StartPending) s.Start();
                    s.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                }
            }
            for (int i = 0; i < 20 && Status() == null; i++) Thread.Sleep(500);   // warp-cli отвечает не сразу после старта службы
            if (!Prepare()) return false;
            Connect();
            return WaitConnected(20000, cancel);
        }
        // выключить: отключиться и остановить службу целиком
        public static void TurnOff()
        {
            if (!Installed) return;
            using (var s = Svc())
            {
                if (s == null || s.Status == ServiceControllerStatus.Stopped) { HideApp(); return; }
                int c;
                if (s.Status == ServiceControllerStatus.Running) Run("disconnect", 8000, out c);
                s.Refresh();
                if (s.Status != ServiceControllerStatus.StopPending && s.CanStop) s.Stop();
                s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
            }
            ManualStart();
            HideApp();
        }

        public static bool WaitConnected(int ms, Func<bool> cancel)
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < until)
            {
                if (cancel != null && cancel()) return false;
                if (string.Equals(Status(), "Connected", StringComparison.OrdinalIgnoreCase)) return true;
                Thread.Sleep(700);
            }
            return false;
        }

        // ---- установка ----
        static bool CloudflareHost(Uri u)
        {
            if (u == null || u.Scheme != Uri.UriSchemeHttps) return false;
            string h = u.Host.ToLowerInvariant();
            return h == "cloudflareclient.com" || h.EndsWith(".cloudflareclient.com") || h == "cloudflare.com" || h.EndsWith(".cloudflare.com");
        }
        public static void Install(Action<long, long> progress)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string dir = Path.Combine(Path.GetTempPath(), "zapret-warp"); Directory.CreateDirectory(dir);
            string msi = Path.Combine(dir, "Cloudflare_WARP.msi");
            var req = (HttpWebRequest)WebRequest.Create(DownloadUrl);
            req.UserAgent = "ZapretGUI"; req.AllowAutoRedirect = true; req.MaximumAutomaticRedirections = 5; req.Timeout = 30000;
            using (var resp = req.GetResponse())
            {
                if (!CloudflareHost(resp.ResponseUri)) throw new Exception("файл пришёл не с сайта Cloudflare: " + resp.ResponseUri.Host);
                using (var input = resp.GetResponseStream())
                using (var fs = File.Create(msi))
                {
                    long total = resp.ContentLength, got = 0;
                    var buf = new byte[65536]; int n;
                    while ((n = input.Read(buf, 0, buf.Length)) > 0) { fs.Write(buf, 0, n); got += n; if (progress != null) progress(got, total); }
                }
            }
            if (!SignedByCloudflare(msi)) { try { File.Delete(msi); } catch { } throw new Exception("у установщика нет подписи Cloudflare"); }
            var inst = Proc.Run("msiexec.exe", $"/i \"{msi}\" /qn /norestart", 10 * 60 * 1000);
            if (inst.TimedOut) throw new Exception("установка WARP не закончилась за 10 минут");
            if (inst.Code != 0 && inst.Code != 3010) throw new Exception($"установщик WARP завершился с кодом {inst.Code}");
            try { File.Delete(msi); } catch { }
            // служба WARP поднимается не сразу
            for (int i = 0; i < 30 && Status() == null; i++) Thread.Sleep(1000);
            if (!Installed) throw new Exception("WARP не установился");
            // сразу настраиваем: регистрация, режим «трафик и DNS», без окна WARP
            Thread.Sleep(1500); HideApp();
            Prepare();
            TurnOff();   // служба запускается только из Zapret
        }

        // подпись Authenticode: Windows доверяет ей, и выдана она Cloudflare
        public static bool SignedByCloudflare(string file)
        {
            try
            {
                var cert = X509Certificate.CreateFromSignedFile(file);
                if (cert == null || cert.Subject.IndexOf("Cloudflare", StringComparison.OrdinalIgnoreCase) < 0) return false;
                return VerifyTrust(file);
            }
            catch (Exception ex) { Log.Write("warp signature: " + ex.Message); return false; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        class WtFile { public uint cbStruct = (uint)Marshal.SizeOf(typeof(WtFile)); public string path; public IntPtr hFile = IntPtr.Zero; public IntPtr known = IntPtr.Zero; }
        [StructLayout(LayoutKind.Sequential)]
        class TrustData
        {
            public uint cbStruct = (uint)Marshal.SizeOf(typeof(TrustData));
            public IntPtr policy = IntPtr.Zero, sip = IntPtr.Zero;
            public uint ui = 2;            // WTD_UI_NONE
            public uint revoke = 0;        // WTD_REVOKE_NONE
            public uint choice = 1;        // WTD_CHOICE_FILE
            public IntPtr file;
            public uint action = 0;        // WTD_STATEACTION_IGNORE
            public IntPtr state = IntPtr.Zero;
            public string url = null;
            public uint flags = 0x1000;    // WTD_CACHE_ONLY_URL_RETRIEVAL
            public uint ctx = 0;
            public IntPtr sig = IntPtr.Zero;
        }
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, TrustData data);
        static bool VerifyTrust(string file)
        {
            var fi = new WtFile { path = file };
            IntPtr pfi = Marshal.AllocHGlobal(Marshal.SizeOf(fi));
            try
            {
                Marshal.StructureToPtr(fi, pfi, false);
                var td = new TrustData { file = pfi };
                var generic = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");   // WINTRUST_ACTION_GENERIC_VERIFY_V2
                return WinVerifyTrust(IntPtr.Zero, generic, td) == 0;
            }
            finally { Marshal.FreeHGlobal(pfi); }
        }
    }
}
