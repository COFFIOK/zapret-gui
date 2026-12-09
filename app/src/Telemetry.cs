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
        // счётчик пользователей: после установки или обновления — одна анонимная отметка «работает версия X»
        // (только номер версии; ни номера установки, ни других данных). Тестовые сборки из ZapretDev не считаются
        void CountVersion()
        {
            string v = AppVersion;
            if ((S.CountedVer ?? "") == v) return;
            string exe = System.Reflection.Assembly.GetExecutingAssembly().Location ?? "";
            if (exe.IndexOf("\\ZapretDev\\", StringComparison.OrdinalIgnoreCase) >= 0) return;
            Net.Retry("count version", () =>
            {
                Net.ServerSend("POST", "/t/up", "{\"v\":\"" + v + "\"}", 15000, out int st);
                if (st != 200) { Log.Write($"count version: HTTP {st}"); return false; }
                Win.Dispatcher.BeginInvoke(new Action(() => { S.CountedVer = v; S.Save(); }));
                return true;
            });
        }

        void StartTelemetry()
        {
            CountVersion();
            Btn("CsYes").Click += (s, e) => Safe(() => { S.StatsConsent = "yes"; S.Save(); CloseOverlay("Cs"); SendStatsOnce(true); });
            Btn("CsNo").Click += (s, e) => Safe(() => { S.StatsConsent = "no"; S.Save(); CloseOverlay("Cs"); });
            string c = (S.StatsConsent ?? "");
            if (c == "yes") { SendStatsOnce(); return; }          // согласился, но в прошлый раз не получилось отправить
            if (c == "no") return;
            AskConsentWhenFree(3500);
        }

        // показываем вопрос, когда не открыто другое окно (что нового, перенос, настройки и т.п.)
        void AskConsentWhenFree(int delay)
        {
            After(delay, () =>
            {
                if ((S.StatsConsent ?? "") != "") return;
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
            if ((S.StatsConsent ?? "") != "yes" || S.StatsSent) return;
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
                { "strat", (S.Strategy ?? "") },
                { "on", State == "on" },
                { "tg", S.TgEnabled || tgState == "on" },
                { "autoupd", SafeExists(UpdFile) },
                { "game", gm ?? "" },
                { "sites", sites }, { "groups", groups },
                { "home", InHome }
            };
            string json = new JavaScriptSerializer().Serialize(body);
            Net.Retry("statistics", () =>
            {
                Net.ServerSend("POST", "/t/ping", json, 15000, out int st);
                if (st >= 400) return false;
                Win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    S.StatsSent = true; S.Save(); Log.Write("statistics sent once");
                    if (thank) Toast("Спасибо!");
                }));
                return true;
            }, tries: 10);
        }

        static bool SafeExists(string f) { try { return File.Exists(f); } catch { return false; } }
    }
}
