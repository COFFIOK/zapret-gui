// Zapret (C#) — сапёр в тесте стратегий: три уровня, рекорд и таблица лидеров на сервере Zapret · by COFFIOK
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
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
        const int MineCell = 24;

        int mLvl, mW, mH, mN, mOpened, mFlags;
        bool[] mMine; int[] mState, mCnt;   // состояние: 0 закрыта, 1 открыта, 2 флажок
        Border[] mCells;
        bool mStarted, mOver;
        readonly Stopwatch mWatch = new Stopwatch();
        DispatcherTimer mTick;

        void WireMines()
        {
            Btn("MinesBtn").Click += (s, e) => Safe(OpenMines);
            Btn("MinesClose").Click += (s, e) => Safe(CloseMines);
            Btn("MinesNew").Click += (s, e) => Safe(() => NewMines(mLvl));
            for (int i = 0; i < 3; i++)
            {
                int lv = i;
                E<ToggleButton>("MinesLvl" + i).Click += (s, e) => Safe(() => { S.Set("minesLvl", lv); S.Save(); NewMines(lv); LoadMinesTop(); });
            }
            var nick = E<TextBox>("MinesNick");
            nick.LostFocus += (s, e) => Safe(() => { S.Set("minesNick", nick.Text.Trim()); S.Save(); });
            Win.KeyDown += (s, e) => { if (e.Key == Key.Escape && El("MinesOverlay").Visibility == Visibility.Visible && !(Keyboard.FocusedElement is TextBox)) CloseMines(); };
            mTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            mTick.Tick += (s, e) =>
            {
                if (mStarted && !mOver) Tb("MinesTime").Text = MinesSec(mWatch.ElapsedMilliseconds);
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
            if (mCells == null) NewMines(Math.Max(0, Math.Min(2, S.Int("minesLvl", 0))));
            else if (mStarted && !mOver) mWatch.Start();
            mTick.Start();
            LoadMinesTop();
        }

        void CloseMines()
        {
            mWatch.Stop();   // пауза, пока сапёр закрыт
            mTick.Stop();
            S.Set("minesNick", E<TextBox>("MinesNick").Text.Trim()); S.Save();
            CloseOverlay("Mines");
        }

        static string MinesSec(long ms) { return (ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }

        void NewMines(int lvl)
        {
            mLvl = lvl; mW = MinesLevels[lvl][0]; mH = MinesLevels[lvl][1]; mN = MinesLevels[lvl][2];
            for (int i = 0; i < 3; i++) E<ToggleButton>("MinesLvl" + i).IsChecked = i == lvl;
            Tb("MinesTopLvl").Text = Translate.T(MinesNames[lvl]);
            int n = mW * mH;
            mMine = new bool[n]; mState = new int[n]; mCnt = new int[n]; mCells = new Border[n];
            mOpened = 0; mFlags = 0; mStarted = false; mOver = false;
            mWatch.Reset();
            El("MinesEnd").Visibility = Visibility.Collapsed;
            Tb("MinesTime").Text = "0.0";
            UpdateMinesLeft();
            var board = E<UniformGrid>("MinesBoard");
            board.Children.Clear(); board.Columns = mW; board.Rows = mH;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                var c = new Border { Width = MineCell, Height = MineCell, BorderThickness = new Thickness(1), BorderBrush = Theme.B("#0F1115"), Background = Theme.B("#2A2E38"), Cursor = Cursors.Hand, SnapsToDevicePixels = true };
                c.MouseEnter += (s, e) => { if (!mOver && mState[idx] != 1) c.Background = Theme.B("#353A47"); };
                c.MouseLeave += (s, e) => { if (mState[idx] != 1) c.Background = Theme.B("#2A2E38"); };
                c.MouseLeftButtonUp += (s, e) => Safe(() => MinesClick(idx));
                c.MouseRightButtonUp += (s, e) => Safe(() => MinesFlag(idx));
                mCells[i] = c;
                board.Children.Add(c);
            }
            MinesMyBest();
        }

        IEnumerable<int> MinesAround(int i)
        {
            int x = i % mW, y = i / mW;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < mW && ny < mH) yield return ny * mW + nx;
                }
        }

        // мины расставляются после первого нажатия: первая клетка и её соседи всегда пустые
        void PlaceMines(int first)
        {
            var safe = new HashSet<int>(MinesAround(first)) { first };
            var free = Enumerable.Range(0, mW * mH).Where(i => !safe.Contains(i)).ToList();
            var rnd = new Random();
            for (int k = 0; k < mN; k++) { int j = rnd.Next(k, free.Count); int t = free[k]; free[k] = free[j]; free[j] = t; mMine[free[k]] = true; }
            for (int i = 0; i < mMine.Length; i++) mCnt[i] = MinesAround(i).Count(j => mMine[j]);
        }

        void MinesClick(int i)
        {
            if (mOver || mState[i] == 2) return;
            if (!mStarted) { PlaceMines(i); mStarted = true; mWatch.Restart(); }
            if (mState[i] == 1)
            {
                // нажатие на цифру: если флажков вокруг столько же — открываем остальных соседей
                if (mCnt[i] > 0 && MinesAround(i).Count(j => mState[j] == 2) == mCnt[i])
                    foreach (var j in MinesAround(i).ToList()) if (mState[j] == 0) { if (!MinesOpen(j)) return; }
            }
            else if (!MinesOpen(i)) return;
            if (mOpened == mW * mH - mN) MinesWin();
        }

        // false — попал на мину
        bool MinesOpen(int start)
        {
            if (mMine[start]) { MinesLose(start); return false; }
            var stack = new Stack<int>(); stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                if (mState[i] != 0) continue;
                mState[i] = 1; mOpened++;
                var c = mCells[i];
                c.Background = Theme.B("#1A1D24"); c.Cursor = Cursors.Arrow;
                if (mCnt[i] > 0)
                    c.Child = new TextBlock { Text = mCnt[i].ToString(), Style = (Style)Win.FindResource("PxText"), FontSize = 13, Foreground = Theme.B(MinesNumColors[mCnt[i]]), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                else foreach (var j in MinesAround(i)) if (mState[j] == 0) stack.Push(j);
            }
            return true;
        }

        void MinesFlag(int i)
        {
            if (mOver || mState[i] == 1) return;
            if (mState[i] == 0) { mState[i] = 2; mFlags++; mCells[i].Child = MinesIcon("M2,0h1v9h-1z M3,0h4v2h-1v1h-3z M0,9h5v1h-5z", "#FF5E62"); }
            else { mState[i] = 0; mFlags--; mCells[i].Child = null; }
            UpdateMinesLeft();
        }

        static Path MinesIcon(string data, string color)
        {
            return new Path { Data = Geometry.Parse(data), Fill = Theme.B(color), Width = 10, Height = 10, Stretch = Stretch.None, SnapsToDevicePixels = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        void UpdateMinesLeft() { Tb("MinesLeft").Text = Math.Max(0, mN - mFlags).ToString("000"); }

        void MinesLose(int hit)
        {
            mOver = true; mWatch.Stop();
            for (int i = 0; i < mMine.Length; i++)
            {
                if (mMine[i] && mState[i] != 2) { mCells[i].Child = MinesIcon("M3,0h2v2h-2z M1,2h6v5h-6z M0,3h1v3h-1z M7,3h1v3h-1z M3,7h2v2h-2z M2,3h1v1h-1z", "#E6E8EE"); mCells[i].Background = Theme.B("#22262F"); }
                if (!mMine[i] && mState[i] == 2) mCells[i].Child = MinesIcon("M0,0h2v2h-2z M2,2h2v2h-2z M4,4h2v2h-2z M6,6h2v2h-2z M6,0h2v2h-2z M4,2h2v2h-2z M2,4h2v2h-2z M0,6h2v2h-2z", "#FF5E62");
                mCells[i].Cursor = Cursors.Arrow;
            }
            mCells[hit].Background = Theme.B("#FF5E62");
            Tb("MinesEndTitle").Text = Translate.T("Мина!");
            Tb("MinesEndTitle").Foreground = Theme.B("#FF5E62");
            Tb("MinesEndSub").Text = Translate.T("Нажми «Заново», чтобы сыграть ещё");
            El("MinesEnd").Visibility = Visibility.Visible;
        }

        void MinesWin()
        {
            mOver = true; mWatch.Stop();
            long ms = mWatch.ElapsedMilliseconds;
            Tb("MinesTime").Text = MinesSec(ms);
            for (int i = 0; i < mMine.Length; i++) if (mMine[i] && mState[i] != 2) mCells[i].Child = MinesIcon("M2,0h1v9h-1z M3,0h4v2h-1v1h-3z M0,9h5v1h-5z", "#FF5E62");
            mFlags = mN; UpdateMinesLeft();
            string key = "minesBest_" + MinesIds[mLvl];
            long best = S.Int(key, 0);
            bool record = best == 0 || ms < best;
            if (record) { S.Set(key, (int)ms); S.Save(); }
            Tb("MinesEndTitle").Text = Translate.T(record ? "Новый рекорд!" : "Победа!");
            Tb("MinesEndTitle").Foreground = (Brush)Win.FindResource("Accent");
            Tb("MinesEndSub").Text = MinesSec(ms) + " " + Translate.T("сек");
            El("MinesEnd").Visibility = Visibility.Visible;
            MinesMyBest();
            SendMinesScore(mLvl, ms);
        }

        void MinesMyBest()
        {
            int best = S.Int("minesBest_" + MinesIds[mLvl], 0);
            Tb("MinesMine").Text = Translate.T("Твой рекорд") + ": " + (best > 0 ? MinesSec(best) + " " + Translate.T("сек") : "—");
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
                if (res.TryGetValue("rank", out rank) && lvl == mLvl) Tb("MinesEndSub").Text += " · " + Translate.T("место") + " " + rank;
                if (lvl == mLvl) LoadMinesTop();
            });
        }

        int mTopReq;
        void LoadMinesTop()
        {
            int lvl = mLvl, req = ++mTopReq;
            var list = E<StackPanel>("MinesTop");
            if (list.Children.Count == 0) list.Children.Add(new TextBlock { Text = Translate.T("Загружаю…"), Foreground = Theme.B("#5A6070"), FontSize = 11.5 });
            object[] top = null;
            Background(() =>
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8; wc.Headers[HttpRequestHeader.UserAgent] = "ZapretGUI/" + AppVersion;
                    var d = new JavaScriptSerializer().DeserializeObject(wc.DownloadString(ShareServer + "/mines/top?level=" + MinesIds[lvl])) as Dictionary<string, object>;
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
                    long ms = Convert.ToInt64(r["ms"]);
                    bool mine = me.Length >= 2 && string.Equals(nick, me, StringComparison.OrdinalIgnoreCase);
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                    var time = new TextBlock { Text = MinesSec(ms), FontSize = 12, Foreground = Theme.B("#B8BDC9") };
                    DockPanel.SetDock(time, Dock.Right); row.Children.Add(time);
                    var num = new TextBlock { Text = place.ToString(), Width = 24, FontSize = 12, Foreground = place <= 3 ? (Brush)Win.FindResource("Accent") : Theme.B("#5A6070"), FontWeight = place <= 3 ? FontWeights.SemiBold : FontWeights.Normal };
                    row.Children.Add(num);
                    row.Children.Add(new TextBlock { Text = nick, FontSize = 12, Foreground = mine ? (Brush)Win.FindResource("Accent") : Theme.B("#E6E8EE"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) });
                    list.Children.Add(row);
                }
            });
        }
    }
}
