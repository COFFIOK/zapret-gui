// Zapret (C#) — тумблер Cloudflare WARP в настройках: WARP подключается, пока работает обход
using System;
using System.Windows;
using System.Windows.Controls;

namespace ZapretCS
{
    partial class MainUi
    {
        bool warpBusy;
        readonly object warpLock = new object();

        void WireWarp()
        {
            var tg = E<CheckBox>("WarpToggle");
            tg.IsChecked = S.Bool("warp");
            RefreshWarpStatus();
            // окно WARP могло запуститься с Windows до Zapret — убираем, WARP управляется отсюда
            if (S.Bool("warp") && Warp.Installed) Background(Warp.HideApp, err => { if (err != null) Log.Err("warp hide", err); });
            tg.Click += (s, e) => Safe(() =>
            {
                bool on = tg.IsChecked == true;
                if (warpBusy) { tg.IsChecked = !on; return; }
                if (on && !Warp.Installed) { InstallWarp(tg); return; }
                S.Set("warp", on); S.Save();
                Toast(on ? (State == "on" ? "WARP подключается…" : "WARP подключится вместе с обходом") : "WARP выключен");
                WarpSync(!on);
            });
        }

        void InstallWarp(CheckBox tg)
        {
            if (MessageBox.Show(Translate.T("Для WARP нужна программа Cloudflare WARP с сайта Cloudflare (около 130 МБ). Скачать и установить?\nУстанавливая её, ты принимаешь условия использования Cloudflare WARP."),
                "Zapret", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { tg.IsChecked = false; return; }
            warpBusy = true; tg.IsEnabled = false;
            WarpText("скачиваю WARP…");
            int lastPct = -1;
            Background(() => Warp.Install((got, total) =>
            {
                int pct = total > 0 ? (int)(got * 100 / total) : -1;
                if (pct == lastPct) return; lastPct = pct;
                Win.Dispatcher.BeginInvoke(new Action(() => WarpText(pct >= 100 ? "устанавливаю WARP…" : pct >= 0 ? Translate.T("скачиваю WARP") + " · " + pct + "%" : "скачиваю WARP…")));
            }), err =>
            {
                warpBusy = false; tg.IsEnabled = true;
                if (err != null)
                {
                    Log.Err("warp install", err);
                    tg.IsChecked = false;
                    Toast(Translate.T("Не удалось установить WARP") + ": " + err.Message, true);
                    RefreshWarpStatus();
                    return;
                }
                S.Set("warp", true); S.Save();
                Toast("WARP установлен");
                WarpSync(false);
            });
        }

        // WARP нужен, пока работает обход (через обход WARP и пропускают); во время теста стратегий — нет
        void WarpSync(bool turnedOff)
        {
            bool enabled = S.Bool("warp");
            if (!Warp.Installed || (!enabled && !turnedOff)) return;
            bool want = enabled && State == "on" && !testing;
            bool connected = false;
            Background(() =>
            {
                lock (warpLock)
                {
                    if (want) { Warp.Connect(); connected = Warp.WaitConnected(20000, null); }
                    else Warp.Disconnect();
                }
            }, err =>
            {
                if (err != null) Log.Err("warp", err);
                else if (want && !connected && State == "on") Toast("WARP не подключился — попробуй другую стратегию", true);
                RefreshWarpStatus();
            });
        }

        void RefreshWarpStatus()
        {
            if (!Warp.Installed) { WarpText(null); return; }
            string st = null;
            Background(() => { st = Warp.Status(); }, err =>
            {
                if (warpBusy) return;
                WarpText(st == null ? "WARP не отвечает" :
                    st.Equals("Connected", StringComparison.OrdinalIgnoreCase) ? "● подключён" :
                    st.Equals("Connecting", StringComparison.OrdinalIgnoreCase) ? "подключается…" : "не подключён");
            });
        }

        void WarpText(string t)
        {
            var tb = Win.FindName("WarpStatus") as TextBlock; if (tb == null) return;
            if (string.IsNullOrEmpty(t)) { tb.Visibility = Visibility.Collapsed; return; }
            tb.Text = Translate.T(t);
            tb.Foreground = Theme.B(t.StartsWith("●") ? "#3DDC97" : "#9AA3B5");
            tb.Visibility = Visibility.Visible;
        }
    }
}
