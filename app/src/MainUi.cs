// Zapret (C#) — главное окно: разметка из XAML, кнопка zapret, стратегии, анимации, закрытие
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using System.Windows.Threading;

namespace ZapretCS
{
    partial class MainUi
    {
        public static MainUi Current;
        // версия берётся из src\AssemblyInfo.cs — менять её только там (это делает Zapret Dev при сборке релиза)
        public static readonly string AppVersion = ReadAppVersion();
        static string ReadAppVersion()
        {
            var v = typeof(MainUi).Assembly.GetName().Version;
            return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
        }

        public readonly string GuiDir, HomeDir;
        public readonly bool InHome;
        public Settings S;
        public Window Win;
        public Monitor Mon = new Monitor();
        public string State = "unknown";   // off | on | starting | stopping
        long visAt;
        DateTime deadline;
        bool hiddenStart, loading = true;
        DispatcherTimer timer, toastTimer;
        BitmapDecoder icoDec;
        int folderCount;

        public MainUi(string dir)
        {
            Current = this;
            GuiDir = dir.TrimEnd('\\');
            InHome = string.Equals(System.IO.Path.GetFileName(GuiDir), "app", StringComparison.OrdinalIgnoreCase);
            HomeDir = InHome ? System.IO.Path.GetDirectoryName(GuiDir) : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Zapret");
            S = new Settings(System.IO.Path.Combine(GuiDir, "gui-settings.json"));
            Theme.Init(S.Str("theme", "dark"), S.Str("accent", "#3DDC97"));
            Anim.Eco = S.Bool("eco");
        }

        // ---- доступ к элементам разметки по имени ----
        // элемент из ещё не загруженного окна-панели — сначала загружаем эту панель (см. EnsurePart)
        object Find(string name)
        {
            var o = Win.FindName(name);
            string part;
            if (o == null && lazyIndex.TryGetValue(name, out part) && EnsurePart(part)) o = Win.FindName(name);
            return o;
        }
        public T E<T>(string name) where T : class { return Find(name) as T; }
        public FrameworkElement El(string name) { return Find(name) as FrameworkElement; }
        public IAnimatable A(string name) { return Find(name) as IAnimatable; }
        public TextBlock Tb(string name) { return Find(name) as TextBlock; }
        public Button Btn(string name) { return Find(name) as Button; }
        // открыто ли окно-панель — без загрузки, если её ещё не открывали
        bool Shown(string overlay) { var el = Win.FindName(overlay) as UIElement; return el != null && el.Visibility == Visibility.Visible; }

        // ---- разметка: Main.xaml + окна-панели из ui\parts ----
        // Редкие окна-панели не строятся при запуске: на их месте пустая заглушка, сама панель
        // разбирается при первом обращении к любому её элементу. Запуск быстрее, памяти меньше.
        static readonly HashSet<string> LazyParts = new HashSet<string> { "Mines", "Lan", "Fb", "Mig", "Uninst" };
        internal static int LazyCount { get { return LazyParts.Count; } }
        readonly Dictionary<string, string> partXaml = new Dictionary<string, string>();
        readonly Dictionary<string, List<string>> partNames = new Dictionary<string, List<string>>();
        readonly Dictionary<string, string> lazyIndex = new Dictionary<string, string>();
        readonly HashSet<string> partLoaded = new HashSet<string>();
        readonly Dictionary<string, List<Action>> partWire = new Dictionary<string, List<Action>>();
        string fontUri;

        // Main.xaml с подставленными панелями; lazyHost(имя, разметка) — заглушка вместо панели или null (вставить панель целиком)
        internal static string ComposeXaml(Func<string, string, string> lazyHost)
        {
            return Regex.Replace(Res("Main.xaml"), @"^([ \t]*)<!--#part (\w+)-->", m =>
            {
                string n = m.Groups[2].Value, f = Res("part." + n + ".xaml");
                string h = lazyHost == null ? null : lazyHost(n, f);
                if (h != null) return m.Groups[1].Value + h;
                return string.Join("\n", f.TrimEnd().Replace("\r\n", "\n").Split('\n').Select(l => l.Length > 0 ? m.Groups[1].Value + l : l));
            }, RegexOptions.Multiline);
        }

        static List<string> PartNames(string f) { return Regex.Matches(f, "x:Name=\"(\\w+)\"").Cast<Match>().Select(x => x.Groups[1].Value).ToList(); }

        // пустая заглушка на месте панели — с тем же слоем (Panel.ZIndex), что у самой панели
        internal static string HostFor(string n, string f)
        {
            var z = Regex.Match(f, "x:Name=\"" + n + "Overlay\"[^>]*?Panel\\.ZIndex=\"(\\d+)\"");
            return "<Grid x:Name=\"" + n + "PartHost\" Grid.RowSpan=\"2\"" + (z.Success ? " Panel.ZIndex=\"" + z.Groups[1].Value + "\"" : "") + "/>";
        }

        // разобрать панель, вставить в заглушку и зарегистрировать её имена в окне (так же делает самопроверка)
        internal static FrameworkElement ParsePart(Window win, string n, string f, string font)
        {
            // ресурсы окна (стили, цвета) находятся, когда панель уже в окне — поэтому DynamicResource
            string x = Theme.Apply(f).Replace("PXFONT", font).Replace("{StaticResource ", "{DynamicResource ");
            int at = x.IndexOf("<Grid ", StringComparison.Ordinal);
            x = x.Substring(0, at) + "<Grid xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " + x.Substring(at + 6);
            var root = (FrameworkElement)XamlReader.Parse(x);
            ((Grid)win.FindName(n + "PartHost")).Children.Add(root);
            foreach (var nm in PartNames(f)) { var o = root.FindName(nm); if (o != null && win.FindName(nm) == null) win.RegisterName(nm, o); }
            return root;
        }

        string LazyHost(string n, string f)
        {
            if (!LazyParts.Contains(n)) return null;
            partXaml[n] = f;
            var names = PartNames(f);
            partNames[n] = names;
            foreach (var nm in names) lazyIndex[nm] = n;
            return HostFor(n, f);
        }

        // загрузить панель: разобрать разметку, вставить на место заглушки, зарегистрировать имена в окне,
        // перевести, подключить рамки полей ввода и выполнить отложенную настройку (OnPart)
        bool EnsurePart(string n)
        {
            if (partLoaded.Contains(n)) return true;
            string f; if (!partXaml.TryGetValue(n, out f)) return false;
            partLoaded.Add(n);
            try
            {
                var root = ParsePart(Win, n, f, fontUri);
                Walk(root);
                Translate.Tree(root);
                List<Action> wire;
                if (partWire.TryGetValue(n, out wire)) foreach (var a in wire) Safe(a);
                Log.Write("part " + n);
                return true;
            }
            catch (Exception ex) { Log.Err("part " + n, ex); return false; }
        }

        // настройка элементов панели: сразу, если панель уже есть, иначе — при её загрузке
        void OnPart(string n, Action wire)
        {
            if (!partXaml.ContainsKey(n) || partLoaded.Contains(n)) { wire(); return; }
            List<Action> l; if (!partWire.TryGetValue(n, out l)) partWire[n] = l = new List<Action>();
            l.Add(wire);
        }

        static string Res(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var r = new StreamReader(s)) return r.ReadToEnd();
        }

        // окно «Скачиваю zapret…» до запуска основного окна; true — zapret поставлен
        bool InstallFittingZapret()
        {
            if (MessageBox.Show("Не нашёл zapret, который подходит для этой версии Zapret.\nСкачать и установить подходящую версию zapret от Flowseal?", "Zapret", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;
            string parent = InHome ? HomeDir : System.IO.Path.GetDirectoryName(GuiDir.TrimEnd('\\'));
            var txt = new TextBlock { Text = "Ищу подходящую версию zapret…", Margin = new Thickness(24), FontSize = 14, TextWrapping = TextWrapping.Wrap };
            var w = new Window { Title = "Zapret", Width = 380, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = txt };
            string error = null; bool ok = false;
            w.Loaded += (s, e) => new System.Threading.Thread(() =>
            {
                try
                {
                    var rel = ZapretCore.LatestFitting();
                    w.Dispatcher.Invoke(new Action(() => txt.Text = "Скачиваю zapret " + rel.Tag + "…"));
                    ZapretCore.Install(rel, parent,
                        (g, t) => { if (t > 0) w.Dispatcher.BeginInvoke(new Action(() => txt.Text = "Скачиваю zapret " + rel.Tag + "… " + (g * 100 / t) + "%")); },
                        () => w.Dispatcher.BeginInvoke(new Action(() => txt.Text = "Распаковываю…")));
                    ok = true;
                }
                catch (Exception ex) { error = ex.Message; Log.Err("install zapret", ex); }
                w.Dispatcher.BeginInvoke(new Action(() => w.Close()));
            }) { IsBackground = true }.Start();
            w.ShowDialog();
            if (!ok) MessageBox.Show("Не удалось установить zapret: " + error + "\nПроверь интернет и запусти Zapret снова.", "Zapret", MessageBoxButton.OK, MessageBoxImage.Warning);
            return ok;
        }

        public void Run(Application app)
        {
            // папка zapret
            var all = ZapretCore.FindFolders(GuiDir);
            if (all.Count == 0)
            {
                // нет zapret, который умеет запускать эта версия Zapret — предлагаем поставить подходящий
                if (!InstallFittingZapret()) return;
                all = ZapretCore.FindFolders(GuiDir);
                if (all.Count == 0) return;
            }
            var own = InHome ? all.Where(f => string.Equals(System.IO.Path.GetDirectoryName(f.Path), HomeDir, StringComparison.OrdinalIgnoreCase)).ToList() : new List<ZapretFolder>();
            ZapretCore.UseFolder((own.Count > 0 ? own : all).Last().Path);
            folderCount = all.Count;

            Log.Write("start " + AppVersion);
            fontUri = Px.PrepareFont(GuiDir);
            Win = (Window)XamlReader.Parse(Theme.Apply(ComposeXaml(LazyHost)).Replace("PXFONT", fontUri));
            LoadIcon();
            Step("pixel", InitPixelArt);
            Step("fill", Fill);
            Step("wire", Wire);
            Step("sites", WireSites);
            Step("telegram", WireTelegram);
            Step("settings", WireSettings);
            Step("test", WireTest);
            Step("mines", WireMines);
            Step("fallback", WireFallback);
            Step("migrate", WireMigrate);
            Step("updates", WireUpdates);
            Step("uninstall", WireUninstall);
            Step("tray", BuildTray);
            Step("translate", () => Translate.Init(this));
            Step("telemetry", StartTelemetry);
            Step("polish", WirePolish);
            Step("perf", WirePerf);
            Step("sitesCollapse", WireSitesCollapse);
            Step("lan", WireLan);
            // безопасность: права на папку Zapret и уборка старых временных файлов — в фоне, один раз при запуске
            Step("security", () => new System.Threading.Thread(() => { Sec.CleanTemp(); if (InHome) Sec.HardenFolder(HomeDir); }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal }.Start());

            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            timer.Tick += (s, e) => { try { RefreshState(); } catch (Exception ex) { Log.Write("refresh: " + ex); } };
            // повторный запуск (ярлык, меню «Пуск») — сразу показываем это окно
            System.Threading.ThreadPool.RegisterWaitForSingleObject(Program.ShowEvent,
                (st, to) => Win.Dispatcher.BeginInvoke(new Action(() => Safe(() => { ShowFromTray(); CheckInstallRequest(); }))), null, -1, false);

            Win.Loaded += (s, e) =>
            {
                Log.Write("loaded");
                Anim.D(A("Shell"), Anim.OP, 1, 380, 0);
                Anim.D(A("ShellShift"), Anim.TY, 0, 450, 18);
                // первый замер — сразу, дальше всё делает фоновый монитор
                try { Mon.SampleNow(); } catch { }
                RefreshState();
                Mon.Start();
                timer.Start();
                if (Program.AutoStart && State == "off") StartZapret();
                if (S.Bool("autoStartOnce")) { S.Set("autoStartOnce", false); S.Save(); if (State == "off") StartZapret(); }
                if (!Program.Tray) After(450, () => Safe(ShowUpdatedIfNeeded));
                if (Program.InstallZapret != null) { string want = Program.InstallZapret; Program.InstallZapret = null; After(900, () => Safe(() => StartZapretUpdate(want, true))); }
                if (folderCount > 1 && !File.Exists(UpdFlag)) Toast("Использую " + System.IO.Path.GetFileName(ZapretCore.Root) + ". Найдено папок zapret: " + folderCount + ".");
                if (Program.Tray)
                {
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                    t.Tick += (s2, e2) => { t.Stop(); PauseGlow(); Win.Hide(); Win.ShowInTaskbar = true; Win.WindowState = WindowState.Normal; };
                    t.Start();
                }
            };
            Win.Activated += (s, e) => SetIdle(false);
            Win.Deactivated += (s, e) => SetIdle(true);
            Win.StateChanged += (s, e) => SetIdle(Win.WindowState == WindowState.Minimized || !Win.IsActive);
            Win.Closed += (s, e) => app.Shutdown();

            if (Program.Tray) { Win.ShowInTaskbar = false; Win.WindowState = WindowState.Minimized; }
            Win.Show();
            app.Run();
            Mon.Stop();
            try { trayIcon.Visible = false; trayIcon.Dispose(); } catch { }
        }

        // один шаг запуска: ошибка в одной части не должна ломать всё окно
        void Step(string name, Action a)
        {
            try { a(); } catch (Exception ex) { Log.Write("init " + name + ": " + ex); }
        }
        void LoadIcon()
        {
            var ico = System.IO.Path.Combine(GuiDir, "zapret.ico");
            try
            {
                // значок читаем в память, чтобы файл не оставался занятым
                var ms = File.Exists(ico) ? new MemoryStream(File.ReadAllBytes(ico)) : null;
                if (ms != null)
                {
                    icoDec = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    Win.Icon = icoDec.Frames.OrderByDescending(f => f.PixelWidth).First();
                }
            }
            catch (Exception ex) { Log.Write("icon: " + ex.Message); }
        }

        // ---- заполнение начальных значений ----
        void Fill()
        {
            Tb("TitleVer").Text = "v" + AppVersion + (WinTasks.IsTestBuild ? "  ·  тест" : "");
            RefreshStrategyBox();
            string ca = S.Str("closeAction", "ask");
            SelectByTag(E<ComboBox>("CloseBox"), ca);
            loading = false;
        }
        public static void SelectByTag(ComboBox c, string tag)
        {
            if (c == null) return;
            foreach (ComboBoxItem it in c.Items) if (string.Equals(it.Tag as string, tag, StringComparison.OrdinalIgnoreCase)) { c.SelectedItem = it; return; }
        }

        // ---- события ----
        void Wire()
        {
            El("TitleBar").MouseLeftButtonDown += (s, e) => { try { Win.DragMove(); } catch { } };
            Btn("MinBtn").Click += (s, e) => Win.WindowState = WindowState.Minimized;
            Btn("CloseBtn").Click += (s, e) => Safe(() =>
            {
                switch (S.Str("closeAction", "ask")) { case "tray": HideToTray(); break; case "exit": ExitApp(); break; default: OpenOverlay("Close"); break; }
            });
            Btn("CloseAskX").Click += (s, e) => CloseOverlay("Close");
            El("CloseDim").MouseLeftButtonUp += (s, e) => CloseOverlay("Close");
            Btn("CloseToTray").Click += (s, e) => Safe(() => { SetCloseAction("tray"); El("CloseOverlay").Visibility = Visibility.Collapsed; OverlayClosed(50); HideToTray(); });
            Btn("CloseToExit").Click += (s, e) => Safe(() => { SetCloseAction("exit"); ExitApp(); });

            var pb = Btn("PowerBtn");
            pb.Click += (s, e) => Safe(() =>
            {
                // Shift + клик при включении — анимация с подписью COFFIOK
                if (State == "off" && (Keyboard.Modifiers & ModifierKeys.Shift) != 0) forceFx = "coffiok";
                if (State == "on") { StopZapret(); HideApply(); } else if (State == "off") StartZapret();
            });
            // пиксельная кнопка: при наведении подпрыгивает на 4 px, при нажатии «вдавливается»
            pb.MouseEnter += (s, e) => Px.Steps(A("PowerLift"), Anim.TY, 0, 0, -2, 50, -4);
            pb.MouseLeave += (s, e) => Px.Steps(A("PowerLift"), Anim.TY, 0, 0, -2, 50, 0);
            pb.PreviewMouseLeftButtonDown += (s, e) => Px.Steps(A("PowerLift"), Anim.TY, 0, 0, 3);
            pb.PreviewMouseLeftButtonUp += (s, e) => Px.Steps(A("PowerLift"), Anim.TY, 0, 0, 0, 60, -4);

            E<ComboBox>("StrategyBox").SelectionChanged += (s, e) => Safe(() =>
            {
                if (loading) return;
                var it = E<ComboBox>("StrategyBox").SelectedItem as ComboBoxItem;
                if (it == null) return;
                S.Set("strategy", StratName(it));
                if (!fbSwitching) { S.Set("fallbackMain", (string)it.Tag); fbGaveUp = false; }    // выбрал сам — это основная
                S.Save();
                if (State == "on" && ZapretCore.ServiceState() != "Running") { HideApply(); RestartZapret(); }
            });
            var cb = E<ComboBox>("CloseBox");
            if (cb != null) cb.SelectionChanged += (s, e) => { if (loading || cb.SelectedItem == null) return; S.Set("closeAction", (string)((ComboBoxItem)cb.SelectedItem).Tag); S.Save(); };

        }

        void Scale(string name, double v, int ms) { Anim.D(A(name), Anim.SX, v, ms); Anim.D(A(name), Anim.SY, v, ms); }

        public void Safe(Action a)
        {
            try { a(); } catch (Exception ex) { Log.Write(ex.ToString()); Toast("Ошибка: " + ex.Message, true); }
        }

        // ---- всплывающее сообщение внизу ----
        public void Toast(string text, bool err = false)
        {
            Tb("ToastText").Text = Translate.T(text);
            Tb("ToastText").Foreground = Theme.B(err ? "#FF5E62" : "#E6E8EE");
            Anim.D(A("Toast"), Anim.OP, 1, 250);
            Anim.D(A("ToastShift"), Anim.TY, 0, 300);
            if (toastTimer == null)
            {
                toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
                toastTimer.Tick += (s, e) => { toastTimer.Stop(); Anim.D(A("Toast"), Anim.OP, 0, 300); Anim.D(A("ToastShift"), Anim.TY, 30, 300); };
            }
            toastTimer.Stop(); toastTimer.Start();
        }

        // ---- оверлеи (окно поверх главного: тусклый фон + панель) ----
        public void OpenOverlay(string p)
        {
            OverlayOpened(p);
            El(p + "Overlay").Visibility = Visibility.Visible;
            Anim.D(A(p + "Dim"), Anim.OP, 1, 220, 0);
            Anim.D(A(p + "Panel"), Anim.OP, 1, 250, 0);
            Anim.D(A(p + "Scale"), Anim.SX, 1, 380, 0.94, ease: Anim.Back());
            Anim.D(A(p + "Scale"), Anim.SY, 1, 380, 0.94, ease: Anim.Back());
        }
        public void CloseOverlay(string p)
        {
            Anim.D(A(p + "Dim"), Anim.OP, 0, 180);
            Anim.D(A(p + "Panel"), Anim.OP, 0, 180);
            // панель чуть «отъезжает» при закрытии — так же, как появлялась
            Anim.D(A(p + "Scale"), Anim.SX, 0.96, 180);
            Anim.D(A(p + "Scale"), Anim.SY, 0.96, 180);
            After(190, () => El(p + "Overlay").Visibility = Visibility.Collapsed);
            OverlayClosed(220);
        }
        public static void After(int ms, Action a)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (s, e) => { t.Stop(); a(); };
            t.Start();
        }

        void SetCloseAction(string a)
        {
            S.Set("closeAction", a); S.Save();
            loading = true; SelectByTag(E<ComboBox>("CloseBox"), a); loading = false;
        }
        void ExitApp()
        {
            Anim.D(A("Shell"), Anim.OP, 0, 180);
            After(190, () => Win.Close());
        }

        // окно свёрнуто или в фоне — почти ничего не делаем
        void SetIdle(bool idle)
        {
            Mon.Idle = idle;
            if (Win.WindowState == WindowState.Minimized) { timer.Stop(); if (tgTimer != null && !tgDownloading) tgTimer.Stop(); PauseGlow(); }
            else
            {
                if (!timer.IsEnabled && Mon.At > 0) timer.Start();
                if (tgTimer != null && !tgTimer.IsEnabled) tgTimer.Start();
                if (!idle) { Mon.Wake(); if (Win.IsVisible) ResumeGlow(); }
            }
        }

        // ---- состояние zapret ----
        void RefreshState()
        {
            if (testing) return;
            if (State == "starting" || State == "stopping")
            {
                Mon.Fast = true;
                string name; bool r = ZapretCore.RunningInfo(out name);
                if (State == "starting" && r)
                {
                    string n = name ?? S.Str("strategy", "general");
                    SetVisual("on", "Стратегия: " + n);
                    Toast("zapret включён · " + n);
                }
                else if (State == "stopping" && !r) SetVisual("off", null);
                else if (DateTime.Now > deadline)
                {
                    if (State == "starting")
                    {
                        SetVisual("off", "Не удалось запустить");
                        Toast("zapret не запустился. Попробуй другую стратегию" + (hiddenStart ? " или включи «Показывать окно zapret», чтобы увидеть ошибку." : "."), true);
                    }
                    else { State = "x"; RefreshState(); }
                }
                return;
            }
            Mon.Fast = false;
            if (System.Threading.Interlocked.Read(ref Mon.At) <= visAt) return;   // ждём свежие данные от монитора
            if (Mon.Svc == "Running") SetVisual("on", "Работает как служба" + (Mon.SvcName != null ? " · " + Mon.SvcName : ""));
            else if (Mon.Winws) SetVisual("on", "Стратегия: " + (Mon.WinwsName ?? S.Str("strategy", "general")));
            else SetVisual("off", null);
        }

        public void StartZapret()
        {
            var it = E<ComboBox>("StrategyBox").SelectedItem as ComboBoxItem;
            if (it == null) { Toast("Выбери стратегию", true); return; }
            SetVisual("starting", StratName(it));
            fbWant = true;
            deadline = DateTime.Now.AddSeconds(12);
            ZapretCore.Start((string)it.Tag, S.Bool("showWindow"), out hiddenStart);
        }
        public void StopZapret(bool quiet = false)
        {
            fbWant = false;
            SetVisual("stopping", "");
            deadline = DateTime.Now.AddSeconds(8);
            bool svc; ZapretCore.Stop(out svc);
            if (svc && !quiet) Toast("Служба остановлена. Она снова запустится после перезагрузки ПК.");
        }
        void RestartZapret()
        {
            StopZapret(true);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            t.Tick += (s, e) => { string n; if (!ZapretCore.RunningInfo(out n)) { t.Stop(); State = "off"; StartZapret(); } };
            t.Start();
        }
        void HideApply()
        {
            pendingApply = false;
            var b = El("ApplyBar"); if (b == null) return;
            Anim.D(b, Anim.OP, 0, 200); b.Visibility = Visibility.Collapsed;
        }

        public void SetVisual(string mode, string detail)
        {
            if (State == mode && mode != "on") return;
            string prev = State;
            State = mode;
            if (prev != mode)
            {
                visAt = DateTime.UtcNow.Ticks; Mon.Wake();
                if (mode == "on" || mode == "off") WarpOnZapret(mode);
                if (mode == "on") CountVersion();   // без обхода сервер мог не ответить — повторяем, когда обход заработал
                UpdateTrayIcon();
                if (trayMenu != null && trayMenu.IsOpen) UpdateTrayMenu(false);
            }
            var status = Tb("StatusText"); var sub = Tb("SubText");
            if (mode != "on") ResetSubText();
            switch (mode)
            {
                case "on":
                    status.Text = Translate.T("Работает");
                    sub.Text = Translate.T(detail);
                    UpdateWarpBadge();   // вместо названия стратегии — надпись WARP
                    if (prev != "on")
                    {
                        status.Foreground = (Brush)Win.FindResource("Accent");
                        SetZColor("#0F1115");
                        SetPowerColors(true);
                        Anim.Color((Brush)Win.FindName("IconBrush"), "#0F1115"); Anim.Color((Brush)Win.FindName("IconBrush2"), "#0F1115");
                        E<Shape>("TitleDot").Fill = (Brush)Win.FindResource("Accent");
                        StopSpinner();
                        ShowZ(false);
                        glowPaused = true; ResumeGlow();
                    }
                    break;
                case "off":
                    status.Text = Translate.T("Выключен");
                    status.Foreground = Theme.B("#E6E8EE");
                    HideZ();
                    sub.Text = Translate.T(string.IsNullOrEmpty(detail) ? "Нажми, чтобы включить" : detail);
                    SetPowerColors(false);
                    Anim.Color((Brush)Win.FindName("IconBrush"), "#8A90A0"); Anim.Color((Brush)Win.FindName("IconBrush2"), "#8A90A0");
                    E<Shape>("TitleDot").Fill = Theme.B("#5A6070");
                    StopGlow();
                    StopSpinner();
                    break;
                default:   // starting / stopping
                    status.Text = Translate.T(mode == "starting" ? "Запуск…" : "Остановка…");
                    status.Foreground = Theme.B("#E6E8EE");
                    if (mode == "starting") SetZColor("#3DDC97");
                    StopGlow();
                    ShowZ(true);
                    sub.Text = Translate.T(detail ?? "");
                    StartSpinner();
                    break;
            }
        }

        // ---- пиксельные волны вокруг кнопки ----
        bool glowPaused;
        void StopGlow()
        {
            foreach (var g in new[] { "Glow1", "Glow2" })
            {
                var p = E<Path>(g); p.BeginAnimation(Path.DataProperty, null); p.Data = null;
                Anim.Stop(p, Anim.OP); p.Opacity = 0;
            }
        }
        public void PauseGlow()
        {
            StopGlow();
            StopZShine();
            glowPaused = true;
        }
        public void ResumeGlow()
        {
            if (!glowPaused) return;
            glowPaused = false;
            if (State != "on") return;
            StartZShine();
            if (Anim.Eco) return;
            // волна: 6 кадров расходится от кнопки и гаснет, потом пауза; вторая — со сдвигом
            for (int w = 0; w < 2; w++)
            {
                var p = E<Path>(w == 0 ? "Glow1" : "Glow2");
                var a = new ObjectAnimationUsingKeyFrames { Duration = new Duration(TimeSpan.FromMilliseconds(2600)), RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(w * 360) };
                var o = new DoubleAnimationUsingKeyFrames { Duration = new Duration(TimeSpan.FromMilliseconds(2600)), RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(w * 360) };
                for (int k = 0; k < glowFrames.Count; k++)
                {
                    a.KeyFrames.Add(new DiscreteObjectKeyFrame(glowFrames[k], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(k * 90))));
                    o.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.75 - k * 0.12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(k * 90))));
                }
                a.KeyFrames.Add(new DiscreteObjectKeyFrame(null, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(glowFrames.Count * 90))));
                o.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(glowFrames.Count * 90))));
                p.Opacity = 0;
                p.BeginAnimation(Path.DataProperty, a);
                p.BeginAnimation(UIElement.OpacityProperty, o);
            }
        }
    }
}
