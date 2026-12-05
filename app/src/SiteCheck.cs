// Zapret (C#) — «Проверить» в «Моих сайтах»: открывается ли сайт прямо сейчас, и если нет — тест стратегий только для него · by COFFIOK
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace ZapretCS
{
    partial class MainUi
    {
        string testOnly;   // тест стратегий только для одного сайта (из «Проверить»)
        bool siteChecking;

        void WireSiteCheck()
        {
            Btn("SiteChkBtn").Click += (s, e) => Safe(() => CheckSite(E<TextBox>("DomainBox").Text));
            Btn("SiteChkFind").Click += (s, e) => Safe(() =>
            {
                string host = Btn("SiteChkFind").Tag as string;
                if (string.IsNullOrEmpty(host) || testing) return;
                testOnly = host;
                OpenTest();
            });
        }

        // адрес из того, что вставили: ссылка, домен с путём или просто домен
        static string HostOf(string text)
        {
            string t = (text ?? "").Trim().ToLowerInvariant();
            t = Regex.Replace(t, "^[a-z]+://", "");
            t = Regex.Replace(t, "[/?#:].*$", "");
            t = t.Trim('.');
            return Regex.IsMatch(t, @"^([a-z0-9-]+\.)+[a-z0-9-]{2,}$") ? t : null;
        }

        void CheckSite(string text)
        {
            string host = HostOf(text);
            if (host == null) { Toast("Впиши адрес сайта, например youtube.com"); return; }
            if (siteChecking) return;
            if (testing) { Toast("Сейчас идёт тест стратегий — подожди, пока он закончится"); return; }
            siteChecking = true;
            bool on = Mon.Winws;
            var res = El("SiteChkRes"); var txt = Tb("SiteChkText"); var find = Btn("SiteChkFind");
            res.Visibility = Visibility.Visible; find.Visibility = Visibility.Collapsed;
            txt.Foreground = (System.Windows.Media.Brush)Win.FindResource("Muted");
            txt.Text = Translate.T("Проверяю") + " " + host + "…";
            Btn("SiteChkBtn").IsEnabled = false;
            List<SiteResult> r = null;
            var t0 = DateTime.Now;
            Background(() => r = RunChecks(new List<TestTarget> { new TestTarget { Name = host, Url = "https://" + host, Ping = host, Group = "check" } }, 4), err =>
            {
                siteChecking = false;
                Btn("SiteChkBtn").IsEnabled = true;
                if (err != null || r == null || r.Count == 0) { txt.Text = Translate.T("Не удалось проверить"); return; }
                var tokens = r[0].Tokens ?? new string[0];
                bool ok = tokens.Any(k => k != null && k.EndsWith(":OK"));
                string how = string.Join(", ", tokens.Where(k => k != null && k.EndsWith(":OK")).Select(k => k.Split(':')[0]));
                string mode = on ? "" : " · " + Translate.T("обход выключен");
                if (ok)
                {
                    txt.Foreground = Theme.B("#3DDC97");
                    txt.Text = "✓ " + host + " " + Translate.T("открывается") + " (" + how + ")" + mode;
                }
                else
                {
                    txt.Foreground = Theme.B("#FF5E62");
                    txt.Text = "✕ " + host + " " + Translate.T("не открывается") + mode;
                    find.Tag = host; find.Visibility = Visibility.Visible;
                }
                Log.Write("site check " + host + " on=" + on + " " + string.Join(" ", tokens) + (r[0].Diag.Length > 0 ? " | " + r[0].Diag : ""));
            });
        }
    }
}
