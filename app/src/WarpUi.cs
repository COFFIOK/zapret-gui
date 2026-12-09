// Zapret (C#) — Cloudflare WARP (бета).
// Настройки → «Бета»: тумблер добавляет WARP в Zapret (и скачивает его с сайта Cloudflare).
// Главный экран: кнопка «WARP» под «Работает» — зелёная: WARP работает, красная: служба WARP остановлена. Нажатие включает и выключает.
// WARP работает только вместе с обходом: выключился обход — служба WARP останавливается
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ZapretCS
{
    partial class MainUi
    {
        bool warpBusy;
        string warpSt;   // on — работает, off — служба остановлена, busy — включается/выключается
        readonly object warpLock = new object();
        bool WarpFeature { get { return S.Warp && Warp.Installed; } }

        void WireWarp()
        {
            var tg = E<CheckBox>("WarpToggle");
            tg.IsChecked = WarpFeature;
            tg.Click += (s, e) => Safe(() => SetWarpFeature(tg.IsChecked == true));
            RefreshWarpStatus();

            var sub = Tb("SubText");
            sub.MouseLeftButtonUp += (s, e) => Safe(() =>
            {
                if (State != "on" || !WarpFeature || warpBusy) return;
                e.Handled = true;
                bool on = warpSt != "on";
                S.WarpOff = !on; S.Save();
                WarpApply(on, true);
            });
            sub.MouseEnter += (s, e) => { if (State == "on" && WarpFeature) sub.Background = Theme.B("#2A2F3A"); };
            sub.MouseLeave += (s, e) => { if (State == "on" && WarpFeature) sub.Background = Theme.B("#1F232C"); };
            // окно WARP могло запуститься с Windows — убираем, WARP управляется отсюда
            if (WarpFeature) Background(Warp.HideApp, err => { if (err != null) Log.Err("warp hide", err); });
        }

        // тумблер в настройках: добавить WARP в Zapret (скачать, если нужно) или убрать
        void SetWarpFeature(bool on)
        {
            var tg = E<CheckBox>("WarpToggle");
            if (warpBusy) { tg.IsChecked = !on; return; }
            if (on && !Warp.Installed) { InstallWarp(tg); return; }
            S.Warp = on; S.Save();
            if (on) Toast("WARP добавлен — кнопка под «Работает»");
            else { Toast("WARP убран"); WarpApply(false, false); }
            UpdateWarpBadge();
            RefreshWarpStatus();
        }

        void InstallWarp(CheckBox tg)
        {
            if (!Ask("Cloudflare WARP", "Для WARP нужна программа Cloudflare WARP с сайта Cloudflare (около 130 МБ). Скачать и установить?\n\nУстанавливая её, ты принимаешь [условия использования](https://www.cloudflare.com/application/terms/) и [политику конфиденциальности](https://www.cloudflare.com/application/privacypolicy/) Cloudflare WARP.", "Скачать", "Отмена"))
            { tg.IsChecked = false; return; }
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
                S.Warp = true; S.Save();
                warpSt = "off";
                Toast("WARP добавлен — кнопка под «Работает»");
                UpdateWarpBadge();
                RefreshWarpStatus();
            });
        }

        // включить или выключить WARP (служба целиком)
        void WarpApply(bool on, bool userClick)
        {
            if (!Warp.Installed) return;
            if (on && (State != "on" || testing || !S.Warp)) on = false;
            // уже работает другой VPN: два VPN сразу мешают друг другу
            string vpn = on ? Warp.OtherVpn() : null;
            if (vpn != null)
            {
                string msg = Translate.T("Сейчас работает VPN") + " «" + vpn + "». " + Translate.T("Вместе с WARP он может мешать — лучше сначала выключи его.");
                if (!userClick)
                {
                    Toast(Translate.T("WARP не включён: работает VPN") + " «" + vpn + "»", true);
                    warpSt = "off"; UpdateWarpBadge();
                    return;
                }
                if (!Ask("Работает другой VPN", msg, "Всё равно включить", "Отмена", true)) { S.WarpOff = true; S.Save(); return; }
            }
            warpBusy = true; warpSt = "busy"; UpdateWarpBadge();
            bool ok = false;
            Background(() =>
            {
                lock (warpLock)
                {
                    if (on) ok = Warp.TurnOn(null);
                    else Warp.TurnOff();
                }
            }, err =>
            {
                warpBusy = false;
                if (err != null) { Log.Err("warp", err); ok = false; }
                if (on && !ok)
                {
                    // не подключился — служба не должна висеть зря
                    Background(() => { lock (warpLock) Warp.TurnOff(); }, e2 => { warpSt = "off"; UpdateWarpBadge(); });
                    Toast(Warp.LastError != null ? Translate.T("WARP не подключился") + ": " + Translate.T(Warp.LastError) : Translate.T("WARP не подключился — попробуй другую стратегию"), true);
                    warpSt = "off";
                }
                else warpSt = on ? "on" : "off";
                bool live = on && ok;
                if (S.WarpLive != live) { S.WarpLive = live; S.Save(); }
                if (userClick && ok) Toast("WARP работает");
                UpdateWarpBadge();
                RefreshWarpStatus();
            });
        }

        // при запуске Zapret: WARP мог остаться «подключённым» с прошлого раза (ПК выключили с работающим WARP),
        // и тогда без запущенного WARP интернет не работает — возвращаем сеть в обычное состояние
        void WarpRepairOnStart()
        {
            if (!Warp.Installed || !S.Warp || !S.WarpLive) return;
            Log.Write("warp repair");
            warpBusy = true;
            bool fixedNet = false;
            Background(() => { lock (warpLock) fixedNet = Warp.Repair(); }, err =>
            {
                warpBusy = false;
                if (err != null) Log.Err("warp repair", err);
                if (err != null || !fixedNet) { RefreshWarpStatus(); if (State == "on") WarpOnZapret("on"); return; }   // WARP уже работает — его ведёт обход
                S.WarpLive = false; S.Save();
                warpSt = "off";
                if (State == "on") WarpOnZapret("on");   // обход уже включился (автозапуск) — теперь подключаем WARP
                UpdateWarpBadge();
            });
        }
        // выключение Windows или выход из Zapret — WARP отключается и не оставляет свои настройки сети
        void WarpRelease()
        {
            if (!Warp.Installed || !S.Warp) return;
            // Windows долго ждать не будет: если WARP сейчас включается в фоне, не ждём его дольше пары секунд
            bool got = System.Threading.Monitor.TryEnter(warpLock, 2000);
            try { if (Warp.Release() && S.WarpLive) { S.WarpLive = false; S.Save(); } }
            catch (Exception ex) { Log.Err("warp release", ex); }
            finally { if (got) System.Threading.Monitor.Exit(warpLock); }
        }

        // обход включился — WARP включается, если пользователь его не выключал; обход выключился — служба WARP останавливается
        void WarpOnZapret(string mode)
        {
            // WARP, поставленный человеком отдельно (без тумблера в Zapret), не трогаем
            if (!Warp.Installed || !S.Warp) return;
            if (mode == "on") { if (S.Warp && !S.WarpOff && warpSt != "on" && !warpBusy) WarpApply(true, false); else UpdateWarpBadge(); }
            else if (mode == "off" && !warpBusy && (warpSt == "on" || Warp.Running)) WarpApply(false, false);
        }

        // кнопка под «Работает»: видно, что на неё можно нажать
        void UpdateWarpBadge()
        {
            if (State != "on") return;
            var sub = Tb("SubText");
            if (!WarpFeature) { ResetSubText(); return; }
            bool on = warpSt == "on", busy = warpSt == "busy" || warpBusy;
            sub.Inlines.Clear();
            sub.Inlines.Add(new System.Windows.Documents.Run("  ") { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11 });
            sub.Inlines.Add(new System.Windows.Documents.Run(busy ? "WARP…" : "WARP") { FontWeight = FontWeights.SemiBold });
            sub.Foreground = on ? (Brush)Win.FindResource("Accent") : busy ? (Brush)Win.FindResource("Muted") : Theme.B("#FF6B7A");
            sub.Background = Theme.B(sub.IsMouseOver ? "#2A2F3A" : "#1F232C");
            sub.Padding = new Thickness(12, 4, 12, 5);
            sub.Cursor = Cursors.Hand;
            sub.ToolTip = Translate.T(busy ? "WARP включается…" : on ? "WARP работает — нажми, чтобы выключить" : "WARP выключен — нажми, чтобы включить");
        }
        void ResetSubText()
        {
            var sub = Tb("SubText");
            sub.Foreground = (Brush)Win.FindResource("Muted");
            sub.Background = null; sub.Padding = new Thickness(0); sub.Cursor = null; sub.ToolTip = null;
        }

        // строка состояния в настройках
        void RefreshWarpStatus()
        {
            if (warpBusy) return;
            if (!Warp.Installed) { WarpText(null); return; }
            bool run = false;
            Background(() => { run = Warp.Running; }, err =>
            {
                if (warpBusy) return;
                if (!run && warpSt == "on") { warpSt = "off"; UpdateWarpBadge(); }
                if (run && warpSt == null) { warpSt = "on"; UpdateWarpBadge(); }
                WarpText(!S.Warp ? "установлен" : run ? "● работает" : "выключен");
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
