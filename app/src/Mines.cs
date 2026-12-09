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

        // ---- значки за рекорды: id, название, условие, цвет, пиксельная картинка 10×10 ----
        static readonly string[][] MinesBadgeList =
        {
            new[] { "first", "Первая победа", "Выиграй любую партию", "#FFC83D", "M4,0h2v3h4v2h-2v1h1v4h-2v-1h-4v1h-2v-4h1v-1h-2v-2h4z" },
            new[] { "easy10", "Молния", "Лёгкий быстрее 10 секунд", "#5AA9FF", "M5,0h4l-2,4h3l-6,6l1,-4h-3z" },
            new[] { "mid60", "Часовщик", "Средний быстрее минуты", "#3DDC97", "M3,0h4v1h2v2h1v4h-1v2h-2v1h-4v-1h-2v-2h-1v-4h1v-2h2z M4,2v4h3v-1h-2v-3z" },
            new[] { "hard180", "Корона", "Сложный быстрее 3 минут", "#FF5E62", "M0,2h2v3h1v-3h1v-2h2v2h1v3h1v-3h2v8h-10z" },
            new[] { "all3", "Трилогия", "Победа на всех трёх уровнях", "#B57BFF", "M2,0h6v1h2v3h-2v2h-1v1h-1v1h2v2h-6v-2h2v-1h-1v-1h-1v-2h-2v-3h2z" },
            new[] { "streak5", "В ударе", "5 побед подряд", "#FF8A3D", "M4,0h2v2h1v1h1v2h1v3h-1v1h-1v1h-4v-1h-1v-1h-1v-3h1v-2h1v-1h1z" },
            new[] { "wins50", "Ветеран", "50 побед", "#4FD1C5", "M2,0h6l2,3l-5,7l-5,-7z" },
            new[] { "noflag", "Без флажков", "Средний или сложный без единого флажка", "#E6E8EE", "M3,0h2v9h-2z M5,0h5v2h-1v2h-4z M0,9h8v1h-8z" },
            new[] { "boom50", "Подрывник", "Подорвись 50 раз", "#8A90A0", "M4,0h2v2h-2z M2,2h6v6h-6z M0,4h2v2h-2z M8,4h2v2h-2z M4,8h2v2h-2z" },
        };
        HashSet<string> MinesHave() { return new HashSet<string>(((S.MinesBadges ?? "") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); }

        // выдаёт значки, которых ещё нет: показывает уведомление и звук; возвращает true, если что-то новое
        bool MinesAward(params string[] ids)
        {
            var have = MinesHave(); var got = new List<string>();
            foreach (var id in ids) if (have.Add(id)) got.Add(id);
            if (got.Count == 0) return false;
            S.MinesBadges = string.Join(",", have); S.Save();
            After(650, () => MinesSound.Badge());
            foreach (var id in got)
            {
                var b = MinesBadgeList.First(x => x[0] == id);
                Toast(Translate.T("Новый значок") + ": " + Translate.T(b[1]));
            }
            MinesBadgesPaint();
            return true;
        }

        void MinesBadgesPaint()
        {
            var have = MinesHave(); var wrap = E<WrapPanel>("MinesBadges");
            wrap.Children.Clear();
            foreach (var b in MinesBadgeList)
            {
                bool on = have.Contains(b[0]);
                var tile = new Border { Width = 26, Height = 26, Margin = new Thickness(0, 0, 4, 4), Background = Theme.B(on ? "#22262F" : "#1E2128"), BorderBrush = on ? Theme.B(b[3]) : Theme.B("#2A2E38"), BorderThickness = new Thickness(1),
                    ToolTip = Translate.T(b[1]) + " — " + Translate.T(b[2]) + (on ? "" : " (" + Translate.T("ещё нет") + ")") };
                tile.Child = MinesBadgeIcon(b, 14, on ? b[3] : "#3A3F4C");
                wrap.Children.Add(tile);
            }
        }

        static Path MinesBadgeIcon(string[] b, double size, string color)
        {
            var g = Geometry.Parse("F0 " + b[4]);
            return new Path { Data = g, Fill = Theme.B(color), Width = size, Height = size, Stretch = Stretch.Uniform, SnapsToDevicePixels = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        MinesGame mg;
        bool mFlagUsed;
        int mLvl, mPress = -1;
        Border[] mCells;
        bool mBusy, mShowPts = true;   // mBusy — идёт анимация взрыва
        readonly System.Diagnostics.Stopwatch mWatch = new System.Diagnostics.Stopwatch();
        DispatcherTimer mTick;

        void WireMines()
        {
            Btn("MinesBtn").Click += (s, e) => Safe(OpenMines);
            MinesSound.On = S.Raw("minesSound") == null || S.MinesSound;   // звук включён, пока его не выключили
            mTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            mTick.Tick += (s, e) =>
            {
                if (mg != null && mg.Started && !mg.Over) Tb("MinesTime").Text = MinesSec(mWatch.ElapsedMilliseconds);
                // как идёт тест стратегий — строкой под заголовком
                string st = Tb("TestStatus").Text;
                Tb("MinesTestLine").Text = string.IsNullOrEmpty(st) ? Translate.T("Сыграй, пока проверяются стратегии") : Translate.T("Тест стратегий") + ": " + st;
            };
            // всё внутри окна сапёра — когда окно впервые понадобится
            OnPart("Mines", WireMinesPanel);
        }

        void WireMinesPanel()
        {
            Btn("MinesClose").Click += (s, e) => Safe(CloseMines);
            Btn("MinesNew").Click += (s, e) => Safe(() => { if (!mBusy) NewMines(mLvl); });
            for (int i = 0; i < 3; i++)
            {
                int lv = i;
                E<ToggleButton>("MinesLvl" + i).Click += (s, e) => Safe(() =>
                {
                    if (mBusy) { E<ToggleButton>("MinesLvl" + lv).IsChecked = lv == mLvl; return; }
                    S.MinesLvl = lv; S.Save(); NewMines(lv); if (!mShowPts) LoadMinesTop();
                });
            }
            // таблица лидеров сбоку: на сложном уровне по умолчанию скрыта — полю нужна вся ширина
            E<ToggleButton>("MinesSideBtn").Click += (s, e) => Safe(() => MinesSide(E<ToggleButton>("MinesSideBtn").IsChecked == true));
            E<CheckBox>("MinesSoundBtn").Click += (s, e) => Safe(() =>
            {
                MinesSound.On = E<CheckBox>("MinesSoundBtn").IsChecked == true;
                S.MinesSound = MinesSound.On; S.Save();
                MinesSound.Click();
            });
            E<ToggleButton>("MinesTabPts").Click += (s, e) => Safe(() => { mShowPts = true; LoadMinesTop(); });
            E<ToggleButton>("MinesTabTime").Click += (s, e) => Safe(() => { mShowPts = false; LoadMinesTop(); });
            var nick = E<TextBox>("MinesNick");
            nick.LostFocus += (s, e) => Safe(() => { S.MinesNick = nick.Text.Trim(); S.Save(); });
            Win.KeyDown += (s, e) => { if (e.Key == Key.Escape && Shown("MinesOverlay") && !mBusy && !(Keyboard.FocusedElement is TextBox)) CloseMines(); };
        }

        void OpenMines()
        {
            string nick = (S.MinesNick ?? "");
            if (nick.Length < 2) nick = (S.ChatNick ?? "");
            if (nick.Length < 2) nick = (S.LanNick ?? "");
            E<TextBox>("MinesNick").Text = nick;
            E<CheckBox>("MinesSoundBtn").IsChecked = MinesSound.On;
            MinesBadgesPaint();
            OpenOverlay("Mines");
            if (mg == null) NewMines(Math.Max(0, Math.Min(2, S.MinesLvl)));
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
            S.MinesNick = E<TextBox>("MinesNick").Text.Trim(); S.Save();
            CloseOverlay("Mines");
        }

        void MinesSide(bool show)
        {
            E<ToggleButton>("MinesSideBtn").IsChecked = show;
            El("MinesSide").Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            E<ColumnDefinition>("MinesSideCol").Width = show ? new GridLength(230) : new GridLength(0);
        }

        static string MinesSec(long ms) { return (ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }

        void NewMines(int lvl)
        {
            mLvl = lvl;
            int w = MinesLevels[lvl][0], h = MinesLevels[lvl][1];
            mg = new MinesGame(w, h, MinesLevels[lvl][2]);
            mPress = -1; mFlagUsed = false;
            for (int i = 0; i < 3; i++) E<ToggleButton>("MinesLvl" + i).IsChecked = i == lvl;
            MinesSide(lvl != 2);
            mWatch.Reset();
            El("MinesEnd").Visibility = Visibility.Collapsed;
            SetOp(Tb("MinesBoom"), 0);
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
            int opened = mg.Opened, flags = mg.Flags;
            a();
            if (!wasStarted && mg.Started) mWatch.Restart();
            if (mg.Flags > flags) mFlagUsed = true;
            // звук: флажок, одна клетка или сразу целая область
            if (!mg.Over)
            {
                if (mg.Flags != flags) MinesSound.Flag(mg.Flags > flags);
                else if (mg.Opened - opened > 1) MinesSound.Open();
                else if (mg.Opened > opened) MinesSound.Click();
            }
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
                // цифры жирным обычным шрифтом: пиксельный при уменьшении сливается (3 похожа на B)
                c.Child = n == 0 ? null : new TextBlock { Text = n.ToString(), FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.Black, FontSize = 19, Foreground = Theme.B(MinesNumColors[n]), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -2, 0, 0) };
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
            return new Path { Data = Geometry.Parse(data), Fill = Theme.B(color), Width = 15, Height = 15, Stretch = Stretch.Uniform, SnapsToDevicePixels = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        // ---- проигрыш: надпись, мина мигает, окно рассыпается на пиксели и собирается обратно ----
        void MinesLose()
        {
            mBusy = true;
            MinesSound.Bomb();   // писк, пока мина мигает, и взрыв, когда окно разлетается
            S.MinesStreak = 0; int losses = S.MinesLosses + 1; S.MinesLosses = losses; S.Save();
            if (losses >= 50 && MinesAward("boom50")) SendMinesBadges();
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
                Tb("MinesEndSub").Visibility = Visibility.Collapsed;
                El("MinesEnd").Visibility = Visibility.Visible;
            })));
        }

        // свойство, которое держит анимация, обычным присваиванием не поменять — сначала снимаем анимацию
        static void SetOp(UIElement e, double v) { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = v; }

        // снимок элемента ровно по его границам (RenderTargetBitmap.Render(элемент) сдвигает картинку на его отступы)
        static int[] Snap(FrameworkElement el, int sw, int sh, double dpi)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
                dc.DrawRectangle(new VisualBrush(el) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
            var rtb = new RenderTargetBitmap(sw, sh, 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var px = new int[sw * sh];
            rtb.CopyPixels(px, sw * 4, 0);
            return px;
        }

        // окно рассыпается на мелкие пиксели: снимок окна, каждый пиксель-квадратик летит сам (своя физика),
        // всё рисуется в одну картинку — так быстро даже для десятков тысяч частиц.
        // Картинка лежит точно поверх окна, поэтому в начале и в конце окно не дёргается.
        void Shatter(FrameworkElement from, Action done)
        {
            var panel = E<Grid>("MinesPanel");
            var ov = E<Grid>("MinesOverlay");
            double pw = panel.ActualWidth, ph = panel.ActualHeight, ow = ov.ActualWidth, oh = ov.ActualHeight;
            if (pw < 10 || ph < 10 || Anim.Eco) { SetOp(Tb("MinesBoom"), 0); done(); return; }
            var ps = PresentationSource.FromVisual(Win);
            double dpi = ps != null ? ps.CompositionTarget.TransformToDevice.M11 : 1;
            int sw = (int)Math.Round(pw * dpi), sh = (int)Math.Round(ph * dpi);
            // первый снимок — с надписью «МИНА!» (она разлетается вместе с окном), второй — без неё (из него окно собирается)
            int[] srcFall = Snap(panel, sw, sh, dpi);
            SetOp(Tb("MinesBoom"), 0);
            int[] srcBack = Snap(panel, sw, sh, dpi);
            int[] src = srcFall;
            Point at = panel.TranslatePoint(new Point(0, 0), ov);
            Point boom = from.TranslatePoint(new Point(from.ActualWidth / 2, from.ActualHeight / 2), panel);
            int W = (int)Math.Round(ow * dpi), H = (int)Math.Round(oh * dpi);
            int ox = (int)Math.Round(at.X * dpi), oy = (int)Math.Round(at.Y * dpi);
            double bx = boom.X * dpi, by = boom.Y * dpi;
            int P = Math.Max(3, (int)Math.Round(4 * dpi));   // размер пикселя-частицы

            // частицы: только непрозрачные квадратики окна
            var rnd = new Random();
            var list = new List<int>();
            for (int y = 0; y < sh; y += P)
                for (int x = 0; x < sw; x += P)
                    if (((uint)srcFall[Math.Min(sh - 1, y + P / 2) * sw + Math.Min(sw - 1, x + P / 2)] >> 24) > 8) list.Add(y * sw + x);
            int n = list.Count;
            var x0 = new float[n]; var y0 = new float[n]; var px = new float[n]; var py = new float[n];
            var vx = new float[n]; var vy = new float[n]; var dl = new float[n]; var x1 = new float[n]; var y1 = new float[n];
            var rd = new float[n];
            for (int k = 0; k < n; k++)
            {
                int sx = list[k] % sw, sy = list[k] / sw;
                x0[k] = px[k] = ox + sx; y0[k] = py[k] = oy + sy;
                double dx = sx - bx, dy = sy - by, dist = Math.Sqrt(dx * dx + dy * dy) + 1;
                double force = 900 * dpi / (1 + dist / (160 * dpi)) + rnd.NextDouble() * 120 * dpi;
                vx[k] = (float)(dx / dist * force + (rnd.NextDouble() - 0.5) * 160 * dpi);
                vy[k] = (float)(dy / dist * force - rnd.NextDouble() * 260 * dpi);
                dl[k] = (float)(dist / dpi * 0.0006 + rnd.NextDouble() * 0.05);   // взрыв расходится от мины
                rd[k] = (float)((H - y0[k]) / H * 0.35 + rnd.NextDouble() * 0.12);   // сборка — снизу вверх
            }

            var wb = new WriteableBitmap(W, H, 96 * dpi, 96 * dpi, PixelFormats.Pbgra32, null);
            var buf = new int[W * H];
            // картинка в точных размерах в пикселях экрана, без растяжения и сглаживания
            var img = new Image { Source = wb, Width = W / dpi, Height = H / dpi, Stretch = Stretch.None, IsHitTestVisible = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, SnapsToDevicePixels = true, UseLayoutRounding = true };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);

            Action draw = () =>
            {
                Array.Clear(buf, 0, buf.Length);
                for (int k = 0; k < n; k++)
                {
                    int dx0 = (int)Math.Round(px[k]), dy0 = (int)Math.Round(py[k]), s0 = list[k];
                    if (dy0 >= H || dy0 + P <= 0 || dx0 >= W || dx0 + P <= 0) continue;
                    int sy0 = s0 / sw, sx0 = s0 % sw;
                    for (int yy = 0; yy < P; yy++)
                    {
                        int ty = dy0 + yy, sy = sy0 + yy; if (ty < 0 || ty >= H) continue; if (sy >= sh) break;
                        int srow = sy * sw, drow = ty * W;
                        for (int xx = 0; xx < P; xx++)
                        {
                            int tx = dx0 + xx, sx = sx0 + xx;
                            if (tx < 0 || tx >= W || sx >= sw) continue;
                            int c = src[srow + sx];
                            if (c != 0) buf[drow + tx] = c;
                        }
                    }
                }
                wb.WritePixels(new Int32Rect(0, 0, W, H), buf, W * 4, 0);
            };
            // первый кадр рисуем до того, как спрятать окно: подмена незаметна
            draw();
            ov.Children.Add(img);
            Win.Dispatcher.BeginInvoke(new Action(() => SetOp(panel, 0)), DispatcherPriority.Render);

            const double fallT = 1.4, holdT = 1.0, backT = 0.85;
            TimeSpan? t0 = null; double last = 0; bool returning = false, finished = false;
            EventHandler frame = null;
            frame = (s, e) =>
            {
                // время кадра от WPF — движение ровное, без рывков от долгих кадров
                var rt0 = ((RenderingEventArgs)e).RenderingTime;
                if (t0 == null) t0 = rt0;
                double t = (rt0 - t0.Value).TotalSeconds, dt = Math.Min(1 / 30.0, t - last);
                if (dt <= 0 && t > 0) return;
                last = t;
                if (finished) return;
                if (t < fallT + holdT)
                {
                    float g = (float)(2600 * dpi * dt);
                    for (int k = 0; k < n; k++)
                    {
                        if (t < dl[k] || py[k] > H + P) continue;   // ещё не задело взрывом или уже за нижним краем
                        vy[k] += g; px[k] += vx[k] * (float)dt; py[k] += vy[k] * (float)dt;
                    }
                }
                else
                {
                    // обратно пиксели прилетают снизу, из-за края окна, уже без надписи
                    if (!returning)
                    {
                        returning = true; src = srcBack;
                        for (int k = 0; k < n; k++) { x1[k] = px[k]; y1[k] = Math.Max(py[k], H + P + (float)(rnd.NextDouble() * 120 * dpi)); }
                    }
                    double r = t - fallT - holdT;
                    for (int k = 0; k < n; k++)
                    {
                        double q = Math.Max(0, Math.Min(1, (r - rd[k]) / (backT - 0.47)));
                        q = 1 - Math.Pow(1 - q, 3);   // быстро взлетают и мягко встают на место
                        px[k] = (float)(x1[k] + (x0[k] - x1[k]) * q); py[k] = (float)(y1[k] + (y0[k] - y1[k]) * q);
                    }
                }
                draw();
                if (t >= fallT + holdT + backT)
                {
                    finished = true;
                    // все пиксели на месте: показываем окно и только следующим кадром убираем картинку
                    SetOp(panel, 1);
                    Win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        System.Windows.Media.CompositionTarget.Rendering -= frame;
                        ov.Children.Remove(img);
                        done();
                    }), DispatcherPriority.Background);
                }
            };
            System.Windows.Media.CompositionTarget.Rendering += frame;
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
            MinesSound.Win();
            // статистика и значки
            int wins = S.MinesWins + 1, streak = S.MinesStreak + 1;
            string lv = (S.MinesWonLvls ?? "") ?? "";
            if (!lv.Contains(mLvl.ToString())) lv += mLvl;
            S.MinesWins = wins; S.MinesStreak = streak; S.MinesWonLvls = lv; S.Save();
            var earn = new List<string> { "first" };
            if (mLvl == 0 && ms < 10000) earn.Add("easy10");
            if (mLvl == 1 && ms < 60000) earn.Add("mid60");
            if (mLvl == 2 && ms < 180000) earn.Add("hard180");
            if (lv.Length >= 3) earn.Add("all3");
            if (streak >= 5) earn.Add("streak5");
            if (wins >= 50) earn.Add("wins50");
            if (mLvl >= 1 && !mFlagUsed) earn.Add("noflag");
            MinesAward(earn.ToArray());
            Tb("MinesEndTitle").Text = Translate.T(record ? "Новый рекорд!" : "Победа!");
            Tb("MinesEndTitle").Foreground = (Brush)Win.FindResource("Accent");
            Tb("MinesEndSub").Text = MinesSec(ms) + " " + Translate.T("сек") + " · " + pts + " " + Translate.T("очков");
            Tb("MinesEndSub").Visibility = Visibility.Visible;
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
            S.MinesNick = nick; S.Save();
            if (nick.Length < 2) { Toast("Впиши ник справа — тогда время попадёт в таблицу лидеров"); return; }
            var body = new Dictionary<string, object> { { "id", InstallId() }, { "nick", nick }, { "level", MinesIds[lvl] }, { "ms", ms }, { "badges", MinesHave().ToArray() } };
            Dictionary<string, object> res = null;
            Background(() => res = ChatPost("/mines/score", body), err =>
            {
                if (err != null || res == null)
                {
                    Log.Write("mines score: " + (err != null ? err.Message : "пустой ответ"));
                    // нет связи — результат отправится сам, когда сервер ответит
                    Net.Retry("mines score " + MinesIds[lvl] + " " + ms, () => Gone(() => ChatPost("/mines/score", body)), tries: 30);
                    Toast("Нет связи с сервером — результат отправится позже", true);
                    return;
                }
                object rank;
                if (res.TryGetValue("rank", out rank) && lvl == mLvl && mg != null && mg.Won) Tb("MinesEndSub").Text += " · " + Translate.T("место") + " " + rank;
                LoadMinesTop();
            });
        }

        // значок без нового результата (например, «Подрывник») — отправляем отдельно
        void SendMinesBadges()
        {
            var body = new Dictionary<string, object> { { "id", InstallId() }, { "badges", MinesHave().ToArray() } };
            Net.Retry("mines badges", () => Gone(() => ChatPost("/mines/badges", body)), tries: 30);
        }

        // отправлено, или сервер окончательно отказал (4xx, кроме «слишком часто») — повторять незачем
        static bool Gone(Func<object> send)
        {
            try { return send() != null; }
            catch (HttpError h) when (h.Status < 500 && h.Status != 429) { Log.Write($"mines send: HTTP {h.Status}"); return true; }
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
                var d = Net.ServerGet("/mines/top?level=" + (pts ? "all" : MinesIds[lvl]));
                object t; if (d != null && d.TryGetValue("top", out t)) top = t as object[];
            }, err =>
            {
                if (req != mTopReq) return;
                list.Children.Clear();
                if (err != null) Log.Write("mines top: " + err.Message);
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
                    // 1 — золото, 2 — серебро, 3 — медь
                    string medal = place == 1 ? "#FFC83D" : place == 2 ? "#C7CFDB" : place == 3 ? "#D98B4F" : null;
                    var row = new DockPanel();
                    var v = new TextBlock { Text = val, FontSize = 12, Foreground = medal != null ? Theme.B(medal) : Theme.B("#B8BDC9"), FontWeight = medal != null ? FontWeights.SemiBold : FontWeights.Normal };
                    DockPanel.SetDock(v, Dock.Right); row.Children.Add(v);
                    // значки игрока — маленькими картинками перед результатом
                    object bo; string bs = r.TryGetValue("badges", out bo) && bo != null ? Convert.ToString(bo) : "";
                    var bp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                    foreach (var b in MinesBadgeList.Where(x => ("," + bs + ",").Contains("," + x[0] + ",")).Reverse().Take(4))
                    {
                        var ic = MinesBadgeIcon(b, 10, b[3]); ic.Margin = new Thickness(2, 0, 0, 0); ic.ToolTip = Translate.T(b[1]);
                        bp.Children.Insert(0, ic);
                    }
                    DockPanel.SetDock(bp, Dock.Right); row.Children.Add(bp);
                    row.Children.Add(new TextBlock { Text = place.ToString(), Width = 22, FontSize = 12, Foreground = medal != null ? Theme.B(medal) : Theme.B("#5A6070"), FontWeight = medal != null ? FontWeights.Bold : FontWeights.Normal });
                    row.Children.Add(new TextBlock { Text = nick, FontSize = 12, Foreground = mine ? (Brush)Win.FindResource("Accent") : Theme.B("#E6E8EE"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) });
                    var cell = new Border { Child = row, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 0, 3) };
                    if (medal != null)
                    {
                        var c = (Color)ColorConverter.ConvertFromString(medal);
                        cell.Background = new SolidColorBrush(Color.FromArgb(0x26, c.R, c.G, c.B));
                        cell.BorderBrush = new SolidColorBrush(c);
                        cell.BorderThickness = new Thickness(2, 0, 0, 0);
                    }
                    else cell.Padding = new Thickness(10, 3, 8, 3);
                    list.Children.Add(cell);
                }
            });
        }
    }
}
