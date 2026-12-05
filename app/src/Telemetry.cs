// Zapret (C#) — анонимная статистика: спрашиваем один раз; если человек согласился — данные уходят ОДИН раз, больше ничего не отправляется.
// Отправляется: случайный номер установки, версии приложения/zapret/Windows, язык, тема, выбранная стратегия,
// включены ли Telegram-прокси/игровой фильтр/экономия/автообновление, сколько своих сайтов (только число).
// НЕ отправляется: имя, IP (сервер его не хранит), списки сайтов, файлы.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;

namespace ZapretCS
{
    partial class MainUi
    {
        void StartTelemetry()
        {
            Btn("CsYes").Click += (s, e) => Safe(() => { S.Set("statsConsent", "yes"); S.Save(); CloseOverlay("Cs"); SendStatsOnce(true); });
            Btn("CsNo").Click += (s, e) => Safe(() => { S.Set("statsConsent", "no"); S.Save(); CloseOverlay("Cs"); });
            string c = S.Str("statsConsent", "");
            if (c == "yes") { SendStatsOnce(); return; }          // согласился, но в прошлый раз не получилось отправить
            if (c == "no") return;
            AskConsentWhenFree(3500);
        }

        // показываем вопрос, когда не открыто другое окно (что нового, перенос, настройки и т.п.)
        void AskConsentWhenFree(int delay)
        {
            After(delay, () =>
            {
                if (S.Str("statsConsent", "") != "") return;
                bool busy = !Win.IsVisible || Win.WindowState == WindowState.Minimized;
                foreach (var n in new[] { "AuOverlay", "MigOverlay", "SettingsOverlay", "TestOverlay", "ShareOverlay", "FbOverlay", "UninstOverlay", "CloseOverlay", "QrOverlay", "LanOverlay" })
                {
                    var el = Win.FindName(n) as UIElement;
                    if (el != null && el.Visibility == Visibility.Visible) { busy = true; break; }
                }
                if (busy) { AskConsentWhenFree(4000); return; }
                OpenOverlay("Cs");
            });
        }

        void SendStatsOnce(bool thank = false)
        {
            if (S.Str("statsConsent", "") != "yes" || S.Bool("statsSent")) return;
            int sites = 0, groups = 0;
            try { var g = ReadUserGroups(); sites = g.Total; groups = g.Count; } catch (Exception logEx) { Log.Err("stats sites", logEx); }
            string gm = "", gt, gu; try { ZapretCore.ReadGame(out gm, out gt, out gu); } catch (Exception logEx) { Log.Err("stats game", logEx); }
            var os = Environment.OSVersion.Version;
            var body = new Dictionary<string, object> {
                { "id", InstallId() }, { "v", AppVersion },
                { "z", ZapretCore.LocalVersion ?? "" },
                { "os", os.Major + "." + os.Minor + "." + os.Build },
                { "lang", Translate.En ? "en" : "ru" },
                { "theme", Theme.Light ? "light" : "dark" },
                { "eco", Anim.Eco },
                { "strat", S.Str("strategy", "") },
                { "on", State == "on" },
                { "tg", S.Bool("tgEnabled") || tgState == "on" },
                { "autoupd", SafeExists(UpdFile) },
                { "game", gm ?? "" },
                { "sites", sites }, { "groups", groups },
                { "home", InHome }
            };
            string json = new JavaScriptSerializer().Serialize(body);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = false;
                try
                {
                    int st; Net.Send("POST", ShareServer + "/t/ping", json, 15000, out st);
                    ok = st < 400;
                }
                catch { }   // нет сети — попробуем при следующем запуске
                if (ok) Win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    S.Set("statsSent", true); S.Save(); Log.Write("statistics sent once");
                    if (thank) Toast("Спасибо!");
                }));
            });
        }

        static bool SafeExists(string f) { try { return File.Exists(f); } catch { return false; } }
    }
}
