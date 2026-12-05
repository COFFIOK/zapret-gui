// Zapret (C#) — сапёр в тесте стратегий: три уровня, очки, таблица лидеров на сервере Zapret · by COFFIOK
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace ZapretCS
{
    partial class MainUi
    {
        // ширина, высота, мины
        static readonly int[][] MinesLevels = { new[] { 9, 9, 10 }, new[] { 16, 16, 40 }, new[] { 30, 16, 99 } };
        static readonly string[] MinesIds = { "easy", "mid", "hard" };
        static readonly string[] MinesNames = { "Лёгкий", "Средний", "Сложный" };
        static readonly string[] MinesNumColors = { "", "#5AA9FF", "#3DDC97", "#FF5E62", "#B57BFF", "#FFB547", "#4FD1C5", "#E6E8EE", "#8A90A0" };
        const int MineCell = 30, MineCellMax = 46;
        const string FlagGeo = "M3,0h2v9h-2z M5,0h5v2h-1v2h-4z M0,9h8v2h-8z";
        const string MineGeo = "M4,0h2v2h-2z M2,2h6v6h-6z M0,4h2v2h-2z M8,4h2v2h-2z M4,8h2v2h-2z M1,1h1v1h-1z M8,1h1v1h-1z M1,8h1v1h-1z M8,8h1v1h-1z M3,3h1v1h-1z";
        const string CrossGeo = "M0,0h2v2h-2z M2,2h2v2h-2z M4,4h2v2h-2z M6,6h2v2h-2z M8,8h2v2h-2z M8,0h2v2h-2z M6,2h2v2h-2z M2,6h2v2h-2z M0,8h2v2h-2z";

        MinesGame mg;
        int mLvl, mPress = -1;
        Border[] mCells;
        bool mBusy, mShowPts = true;   // mBusy — идёт анимация взрыва
        readonly System.Diagnostics.Stopwatch mWatch = new System.Diagnostics.Stopwatch();
        DispatcherTimer mTick;

        void WireMines()
        {
            Btn("MinesBtn").Click += (s, e) => Safe(OpenMines);
            Btn("MinesClose").Click += (s, e) => Safe(CloseMines);
            Btn("MinesNew").Click += (s, e) => Safe(() => { if (!mBusy) NewMines(mLvl); });
            for (int i = 0; i < 3; i++)
            {
                int lv = i;
                E<ToggleButton>("MinesLvl" + i).Click += (s, e) => Safe(() =>
                {
                    if (mBusy) { E<ToggleButton>("MinesLvl" + lv).IsChecked = lv == mLvl; return; }
                    S.Set("minesLvl", lv); S.Save(); NewMines(lv); if (!mShowPts) LoadMinesTop();
                });
            }
            E<ToggleButton>("MinesTabPts").Click += (s, e) => Safe(() => { mShowPts = true; LoadMinesTop(); });
            E<ToggleButton>("MinesTabTime").Click += (s, e) => Safe(() => { mShowPts = false; LoadMinesTop(); });
            var nick = E<TextBox>("MinesNick");
            nick.LostFocus += (s, e) => Safe(() => { S.Set("minesNick", nick.Text.Trim()); S.Save(); });
            Win.KeyDown += (s, e) => { if (e.Key == Key.Escape && El("MinesOverlay").Visibility == Visibility.Visible && !mBusy && !(Keyboard.FocusedElement is TextBox)) CloseMines(); };
            mTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            mTick.Tick += (s, e) =>
            {
                if (mg != null && mg.Started && !mg.Over) Tb("MinesTime").Text = MinesSec(mWatch.ElapsedMilliseconds);
                // как идёт тест стратегий — строкой под заголовком
                string st = Tb("TestStatus").Text;
                Tb("MinesTestLine").Text = string.IsNullOrEmpty(st) ? Translate.T("Сыграй, пока проверяются стратегии") : Translate.T("Тест стратегий") + ": " + st;
            };
        }

        void OpenMines()
        {
            string nick = S.Str("minesNick", "");
            if (nick.Length < 2) nick = S.Str("chatNick", "");
            if (nick.Length < 2) nick = S.Str("lanNick", "");
            E<TextBox>("MinesNick").Text = nick;
            OpenOverlay("Mines");
            if (mg == null) NewMines(Math.Max(0, Math.Min(2, S.Int("minesLvl", 0))));
            else if (mg.Started && !mg.Over) mWatch.Start();
            mTick.Start();
            MinesMyBest();
            LoadMinesTop();
        }

        void CloseMines()
        {
            if (mBusy) return;
            mWatch.Stop();   // пауза, пока сапёр закрыт
            mTick.Stop();
            S.Set("minesNick", E<TextBox>("MinesNick").Text.Trim()); S.Save();
            CloseOverlay("Mines");
        }

        static string MinesSec(long ms) { return (ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }

        void NewMines(int lvl)
        {
            mLvl = lvl;
            int w = MinesLevels[lvl][0], h = MinesLevels[lvl][1];
            mg = new MinesGame(w, h, MinesLevels[lvl][2]);
            mPress = -1;
            for (int i = 0; i < 3; i++) E<ToggleButton>("MinesLvl" + i).IsChecked = i == lvl;
            mWatch.Reset();
            El("MinesEnd").Visibility = Visibility.Collapsed;
            Tb("MinesTime").Text = "0.0";
            var view = E<Viewbox>("MinesView");
            view.MaxWidth = w * MineCellMax; view.MaxHeight = h * MineCellMax;   // поле крупнее, но не огромное на лёгком
            var board = E<UniformGrid>("MinesBoard");
            board.Children.Clear(); board.Columns = w; board.Rows = h;
            mCells = new Border[w * h];
            for (int i = 0; i < mCells.Length; i++)
            {
                int idx = i;
                var c = new Border { Width = MineCell, Height = MineCell, BorderThickness = new Thickness(1), BorderBrush = Theme.B("#0F1115"), SnapsToDevicePixels = true };
                c.MouseEnter += (s, e) => { if (!mBusy && !mg.Over && mg.State[idx] != 1) c.Background = Theme.B("#353A47"); };
                c.MouseLeave += (s, e) => { if (!mBusy && !mg.Over) PaintCell(idx); };
                c.MouseLeftButtonDown += (s, e) => { mPress = idx; };
                // нажатие засчитывается, только если кнопку отпустили на той же клетке
                c.MouseLeftButtonUp += (s, e) => Safe(() => { bool same = mPress == idx; mPress = -1; if (same) MinesAct(() => mg.Click(idx)); });
                c.MouseRightButtonUp += (s, e) => Safe(() => MinesAct(() => mg.Flag(idx)));
                mCells[i] = c;
                board.Children.Add(c);
            }
            PaintAll();
            MinesMyBest();
        }

        void MinesAct(Action a)
        {
            if (mBusy || mg.Over) return;
            bool wasStarted = mg.Started;
            a();
            if (!wasStarted && mg.Started) mWatch.Restart();
            PaintAll();
            if (mg.Over) { mWatch.Stop(); if (mg.Won) MinesWin(); else MinesLose(); }
        }

        void PaintAll() { for (int i = 0; i < mCells.Length; i++) PaintCell(i); Tb("MinesLeft").Text = Math.Max(0, mg.N - mg.Flags).ToString("000"); }

        void PaintCell(int i)
        {
            var c = mCells[i];
            int st = mg.State[i];
            bool showMine = mg.Over && !mg.Won && mg.Mine[i] && st != 2;
            if (st == 1)
            {
                c.Background = Theme.B("#1A1D24"); c.Cursor = mg.Over ? Cursors.Arrow : Cursors.Hand;
                int n = mg.Cnt[i];
                c.Child = n == 0 ? null : new TextBlock { Text = n.ToString(), Style = (Style)Win.FindResource("PxText"), FontSize = 16, Foreground = Theme.B(MinesNumColors[n]), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                return;
            }
            c.Cursor = mg.Over ? Cursors.Arrow : Cursors.Hand;
            if (i == mg.Hit) { c.Background = Theme.B("#FF5E62"); c.Child = MinesIcon(MineGeo, "#171A21"); return; }
            c.Background = showMine ? Theme.B("#22262F") : Theme.B("#2A2E38");
            if (st == 2) c.Child = mg.Over && !mg.Won && !mg.Mine[i] ? MinesIcon(CrossGeo, "#FF5E62") : MinesIcon(FlagGeo, "#FF5E62");
            else if (showMine) c.Child = MinesIcon(MineGeo, "#E6E8EE");
            else if (mg.Over && mg.Won && mg.Mine[i]) c.Child = MinesIcon(FlagGeo, "#FF5E62");
            else c.Child = null;
        }

        static Path MinesIcon(string data, string color)
        {
            return new Path { Data = Geometry.Parse(data), Fill = Theme.B(color), Width = 12, Height = 12, Stretch = Stretch.Uniform, SnapsToDevicePixels = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        // ---- проигрыш: надпись, мина мигает, окно рассыпается на пиксели и собирается обратно ----
        void MinesLose()
        {
            mBusy = true;
            var boom = Tb("MinesBoom");
            boom.Text = Translate.T("МИНА!");
            Anim.D(boom, Anim.OP, 1, 120, 0);
            Anim.D(A("MinesBoomScale"), Anim.SX, 1.15, 260, 0.4, ease: Anim.Back());
            Anim.D(A("MinesBoomScale"), Anim.SY, 1.15, 260, 0.4, ease: Anim.Back());
            var hit = mCells[mg.Hit];
            var blink = new SolidColorBrush(Color.FromRgb(0xFF, 0x5E, 0x62));
            hit.Background = blink;
            blink.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromRgb(0x5A, 0x10, 0x14), TimeSpan.FromMilliseconds(110)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3) });
            After(720, () => Safe(() => Shatter(hit, () =>
            {
                mBusy = false;
                Tb("MinesEndTitle").Text = Translate.T("Мина!");
                Tb("MinesEndTitle").Foreground = Theme.B("#FF5E62");
                Tb("MinesEndSub").Text = Translate.T("Нажми «Заново», чтобы сыграть ещё");
                El("MinesEnd").Visibility = Visibility.Visible;
            })));
        }

        void Shatter(FrameworkElement from, Action done)
        {
            var panel = E<Grid>("MinesPanel");
            var ov = E<Grid>("MinesOverlay");
            double pw = panel.ActualWidth, ph = panel.ActualHeight;
            if (pw < 10 || ph < 10 || Anim.Eco) { Tb("MinesBoom").Opacity = 0; done(); return; }
            var ps = PresentationSource.FromVisual(Win);
            double dpi = ps != null ? ps.CompositionTarget.TransformToDevice.M11 : 1;
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(pw * dpi), (int)Math.Ceiling(ph * dpi), 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
            bmp.Render(panel); bmp.Freeze();
            Point at = panel.TranslatePoint(new Point(0, 0), ov);
            Point boomAt = from.TranslatePoint(new Point(from.ActualWidth / 2, from.ActualHeight / 2), panel);
            var canvas = new Canvas { IsHitTestVisible = true, Background = Brushes.Transparent };
            ov.Children.Add(canvas);
            panel.Opacity = 0;
            Tb("MinesBoom").Opacity = 0;

            // размер «пикселя»: не больше ~900 кусочков, чтобы анимация не тормозила
            double size = Math.Max(14, Math.Ceiling(Math.Sqrt(pw * ph / 900)));
            double floor = ov.ActualHeight - at.Y;
            var rnd = new Random();
            var pieces = new List<Tuple<TranslateTransform, RotateTransform, double>>();
            for (double y = 0; y < ph; y += size)
                for (double x = 0; x < pw; x += size)
                {
                    double w = Math.Min(size, pw - x), h = Math.Min(size, ph - y);
                    var brush = new ImageBrush(bmp) { Viewbox = new Rect(x, y, w, h), ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
                    var tt = new TranslateTransform(); var rt = new RotateTransform(0, w / 2, h / 2);
                    var tg = new TransformGroup(); tg.Children.Add(rt); tg.Children.Add(tt);
                    var r = new Rectangle { Width = w, Height = h, Fill = brush, RenderTransform = tg };
                    Canvas.SetLeft(r, at.X + x); Canvas.SetTop(r, at.Y + y);
                    canvas.Children.Add(r);
                    // взрыв расходится от мины: ближние кусочки летят раньше и сильнее
                    double dx = x + w / 2 - boomAt.X, dy = y + h / 2 - boomAt.Y, dist = Math.Sqrt(dx * dx + dy * dy) + 1;
                    double delay = dist * 0.35, push = Math.Max(20, 260 - dist * 0.4);
                    double tx = dx / dist * push + (rnd.NextDouble() - 0.5) * 60;
                    double land = floor - y - h - rnd.NextDouble() * 50;
                    var ax = new DoubleAnimation(tx, TimeSpan.FromMilliseconds(900)) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                    var ay = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(delay) };
                    ay.KeyFrames.Add(new EasingDoubleKeyFrame(dy / dist * push * 0.5 - 30 * rnd.NextDouble(), KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                    ay.KeyFrames.Add(new EasingDoubleKeyFrame(land, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                    double ang = (rnd.NextDouble() - 0.5) * 540;
                    tt.BeginAnimation(TranslateTransform.XProperty, ax);
                    tt.BeginAnimation(TranslateTransform.YProperty, ay);
                    rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(ang, TimeSpan.FromMilliseconds(900)) { BeginTime = TimeSpan.FromMilliseconds(delay) });
                    pieces.Add(Tuple.Create(tt, rt, y));
                }
            int fallMs = 900 + (int)(Math.Sqrt(pw * pw + ph * ph) * 0.35);
            // секунду лежат внизу, потом поднимаются и собираются в окно — снизу вверх
            After(fallMs + 1000, () => Safe(() =>
            {
                foreach (var p in pieces)
                {
                    var begin = TimeSpan.FromMilliseconds((ph - p.Item3) * 0.6 + rnd.Next(0, 120));
                    var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
                    p.Item1.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(650)) { BeginTime = begin, EasingFunction = ease });
                    p.Item1.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(650)) { BeginTime = begin, EasingFunction = ease });
                    p.Item2.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(650)) { BeginTime = begin, EasingFunction = ease });
                }
                After((int)(ph * 0.6) + 120 + 700, () => Safe(() =>
                {
                    panel.Opacity = 1;
                    ov.Children.Remove(canvas);
                    done();
                }));
            }));
        }

        void MinesWin()
        {
            long ms = mWatch.ElapsedMilliseconds;
            Tb("MinesTime").Text = MinesSec(ms);
            string key = "minesBest_" + MinesIds[mLvl];
            int best = S.Int(key, 0);
            bool record = best == 0 || ms < best;
            if (record) { S.Set(key, (int)ms); S.Save(); }
            int pts = MinesGame.Points(mLvl, ms);
            Tb("MinesEndTitle").Text = Translate.T(record ? "Новый рекорд!" : "Победа!");
            Tb("MinesEndTitle").Foreground = (Brush)Win.FindResource("Accent");
            Tb("MinesEndSub").Text = MinesSec(ms) + " " + Translate.T("сек") + " · " + pts + " " + Translate.T("очков");
            El("MinesEnd").Visibility = Visibility.Visible;
            MinesMyBest();
            SendMinesScore(mLvl, ms);
        }

        // свои рекорды по уровням и очки: лучшая игра на каждом уровне, всё вместе
        void MinesMyBest()
        {
            int best = S.Int("minesBest_" + MinesIds[mLvl], 0);
            Tb("MinesMine").Text = Translate.T("Твой рекорд") + " (" + Translate.T(MinesNames[mLvl]).ToLowerInvariant() + "): " + (best > 0 ? MinesSec(best) + " " + Translate.T("сек") : "—");
            int pts = 0;
            for (int l = 0; l < 3; l++) { int b = S.Int("minesBest_" + MinesIds[l], 0); if (b > 0) pts += MinesGame.Points(l, b); }
            Tb("MinesPts").Text = Translate.T("Твои очки") + ": " + pts;
        }

        // ---- таблица лидеров ----
        void SendMinesScore(int lvl, long ms)
        {
            string nick = E<TextBox>("MinesNick").Text.Trim();
            S.Set("minesNick", nick); S.Save();
            if (nick.Length < 2) { Toast("Впиши ник справа — тогда время попадёт в таблицу лидеров"); return; }
            var body = new Dictionary<string, object> { { "id", InstallId() }, { "nick", nick }, { "level", MinesIds[lvl] }, { "ms", ms } };
            Dictionary<string, object> res = null;
            Background(() => res = ChatPost("/mines/score", body), err =>
            {
                if (err != null || res == null) { Toast("Не удалось отправить результат в таблицу лидеров", true); return; }
                object rank;
                if (res.TryGetValue("rank", out rank) && lvl == mLvl && mg != null && mg.Won) Tb("MinesEndSub").Text += " · " + Translate.T("место") + " " + rank;
                LoadMinesTop();
            });
        }

        int mTopReq;
        void LoadMinesTop()
        {
            int lvl = mLvl, req = ++mTopReq;
            bool pts = mShowPts;
            E<ToggleButton>("MinesTabPts").IsChecked = pts; E<ToggleButton>("MinesTabTime").IsChecked = !pts;
            Tb("MinesTopLvl").Text = pts ? Translate.T("все уровни, лучшая игра на каждом") : Translate.T(MinesNames[lvl]);
            var list = E<StackPanel>("MinesTop");
            list.Children.Clear();
            list.Children.Add(new TextBlock { Text = Translate.T("Загружаю…"), Foreground = Theme.B("#5A6070"), FontSize = 11.5 });
            object[] top = null;
            Background(() =>
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8; wc.Headers[HttpRequestHeader.UserAgent] = "ZapretGUI/" + AppVersion;
                    var d = new JavaScriptSerializer().DeserializeObject(wc.DownloadString(ShareServer + "/mines/top?level=" + (pts ? "all" : MinesIds[lvl]))) as Dictionary<string, object>;
                    object t; if (d != null && d.TryGetValue("top", out t)) top = t as object[];
                }
            }, err =>
            {
                if (req != mTopReq) return;
                list.Children.Clear();
                if (err != null || top == null) { list.Children.Add(new TextBlock { Text = Translate.T("Нет связи с сервером"), Foreground = Theme.B("#5A6070"), FontSize = 11.5 }); return; }
                if (top.Length == 0) { list.Children.Add(new TextBlock { Text = Translate.T("Пока пусто — стань первым"), Foreground = Theme.B("#5A6070"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap }); return; }
                string me = E<TextBox>("MinesNick").Text.Trim();
                int place = 0;
                foreach (var o in top)
                {
                    var r = o as Dictionary<string, object>; if (r == null) continue;
                    place++;
                    string nick = Convert.ToString(r["nick"]);
                    string val = pts ? Convert.ToInt64(r["pts"]).ToString() : MinesSec(Convert.ToInt64(r["ms"]));
                    bool mine = me.Length >= 2 && string.Equals(nick, me, StringComparison.OrdinalIgnoreCase);
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                    var v = new TextBlock { Text = val, FontSize = 12, Foreground = Theme.B("#B8BDC9") };
                    DockPanel.SetDock(v, Dock.Right); row.Children.Add(v);
                    row.Children.Add(new TextBlock { Text = place.ToString(), Width = 24, FontSize = 12, Foreground = place <= 3 ? (Brush)Win.FindResource("Accent") : Theme.B("#5A6070"), FontWeight = place <= 3 ? FontWeights.SemiBold : FontWeights.Normal });
                    row.Children.Add(new TextBlock { Text = nick, FontSize = 12, Foreground = mine ? (Brush)Win.FindResource("Accent") : Theme.B("#E6E8EE"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) });
                    list.Children.Add(row);
                }
            });
        }
    }
}
