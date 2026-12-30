// Zapret (C#) — самопроверка логики (без окна): поиск папок zapret, разбор стратегий Flowseal 1.x и 2.x,
// совместимые версии, сапёр. Ошибки попадают в отчёт самопроверки, и сборка на GitHub не проходит
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ZapretCS
{
    partial class SelfTestRun
    {
        int logicChecks;
        void Check(bool ok, string what) { logicChecks++; if (!ok) Problem("логика", what); }

        public void Logic()
        {
            string was = lang; lang = "logic";
            try { LogicVersions(); } catch (Exception ex) { Problem("логика", "версии: " + ex.Message); }
            string tmp = Path.Combine(Path.GetTempPath(), "zapret-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try { LogicFolders(tmp); } catch (Exception ex) { Problem("логика", "папки и стратегии: " + ex); }
            finally { try { Directory.Delete(tmp, true); } catch { } }
            try { LogicMines(); } catch (Exception ex) { Problem("логика", "сапёр: " + ex.Message); }
            try { LogicLanRooms(); } catch (Exception ex) { Problem("логика", "комнаты игровой сети: " + ex.Message); }
            try { LogicInfra(); } catch (Exception ex) { Problem("логика", "запуск программ и настройки: " + ex.Message); }
            try
            {
                Check(MainUi.VideoNodeName("82.109.157.34 => lga25s86 (82.109.157.0/24)") == "sn-ab5l6nrd", "видеосервер YouTube из нового ответа report_mapping");
                Check(MainUi.VideoNodeName("82.109.157.34 => lclgaa-ah (82.109.157.0/24)") == "sn-ajab55-5i", "видеосервер YouTube у провайдера (с дефисом)");
                Check(MainUi.VideoNodeName("1.2.3.4 => sn-4g5e6nzz (1.2.3.0/24)") == "sn-4g5e6nzz", "видеосервер YouTube из старого ответа report_mapping");
                Check(MainUi.VideoNodeName("") == null && MainUi.VideoNodeName("error") == null, "пустой ответ report_mapping");
            }
            catch (Exception ex) { Problem("логика", "видеосервер: " + ex.Message); }
            lang = was;
        }

        void LogicVersions()
        {
            Check(ZapretCore.Fits("1.10.4"), "zapret 1.10.4 должен подходить");
            Check(ZapretCore.Fits("2.0.0") && ZapretCore.Fits("v2.0.0"), "zapret 2.0.0 должен подходить");
            Check(!ZapretCore.Fits("3.0.0"), "zapret 3.0.0 не должен подходить (его эта версия не запустит)");
            Check(!ZapretCore.Fits("0.9") && !ZapretCore.Fits("abc") && !ZapretCore.Fits(null), "непонятные версии не должны подходить");
        }

        static void Touch(string path, string text = "")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text, Encoding.ASCII);
        }

        void LogicFolders(string t)
        {
            string gui = Path.Combine(t, "app"); Directory.CreateDirectory(gui);
            string z1 = Path.Combine(t, "zapret-discord-youtube-1.10.4"), z2 = Path.Combine(t, "zapret-discord-youtube-2.0.0");
            Touch(Path.Combine(z1, "bin\\winws.exe"));
            Touch(Path.Combine(z2, "bin\\winws2.exe"));
            Touch(Path.Combine(t, "zapret-discord-youtube-3.0.0\\bin\\winws2.exe"));   // слишком новый
            Directory.CreateDirectory(Path.Combine(t, "zapret-empty"));                     // без программы

            // поиск: обе подходящие папки, по возрастанию версии; 3.0.0 и пустая — не найдены
            var found = ZapretCore.FindFolders(gui).Where(f => f.Path.StartsWith(t, StringComparison.OrdinalIgnoreCase)).Select(f => Path.GetFileName(f.Path)).ToList();
            Check(string.Join(",", found) == "zapret-discord-youtube-1.10.4,zapret-discord-youtube-2.0.0", "поиск папок zapret нашёл: " + string.Join(", ", found));

            // zapret 2.x: стратегии и командная строка winws2
            Touch(Path.Combine(z2, "service.bat"), "set \"LOCAL_VERSION=2.0.0\"\r\n");
            byte[] v2 = Convert.FromBase64String(V2);
            foreach (var n in new[] { "general.bat", "general (ALT).bat", "general (ALT2).bat", "general (ALT10).bat", "general (ALT9 FIX).bat" }) File.WriteAllBytes(Path.Combine(z2, n), v2);
            ZapretCore.UseFolder(z2);
            Check(ZapretCore.LocalVersion == "2.0.0", "версия zapret из service.bat: " + ZapretCore.LocalVersion);
            Check(ZapretCore.IsV2 && ZapretCore.ExePath(z2).EndsWith("winws2.exe"), "zapret 2.x должен запускаться через winws2.exe");
            var st = ZapretCore.Strategies();
            Check(string.Join("|", st) == "general (ALT).bat|general (ALT2).bat|general (ALT10).bat|general.bat", "список стратегий: " + string.Join(", ", st));
            Check(!File.Exists(Path.Combine(z2, "general (ALT9 FIX).bat")), "стратегия, сделанная Zapret (FIX), должна удаляться");
            string a2 = ZapretCore.WinwsArgs(Path.Combine(z2, "general (ALT).bat"));
            Check(a2 != null, "командная строка zapret 2.x не разобралась");
            if (a2 != null)
            {
                Check(!a2.Contains("%"), "в командной строке остались переменные: " + a2.Substring(0, Math.Min(200, a2.Length)));
                // в 2.x файлы-подделки подключаются через Lua, поэтому пути есть к lists и lua (а bin — только у самой программы)
                Check(a2.Contains(z2 + "\\lists\\") && a2.Contains(z2 + "\\lua\\"), "в командной строке zapret 2.x нет путей к lists и lua");
                Check(a2.Contains("--lua-init") && a2.Contains("--lua-desync"), "командная строка zapret 2.x без Lua");
                Check(a2.Contains("GooglevideoWS"), "YouTube WS по умолчанию (ws-disorder) не попал в командную строку");
            }
            Touch(Path.Combine(z2, "utils\\youtube_ws.enabled"), "mode=disabled\r\n");
            string a2off = ZapretCore.WinwsArgs(Path.Combine(z2, "general (ALT).bat"));
            Check(a2off != null && !a2off.Contains("GooglevideoWS") && !a2off.Contains("%"), "выключенный YouTube WS всё равно в командной строке");
            // подбор YouTube WS в тесте: режим подменяется без записи в настройки
            string bAlt = Path.Combine(z2, "general (ALT).bat");
            Check(ZapretCore.UsesYoutubeWs(bAlt), "стратегия zapret 2.x должна поддерживать YouTube WS");
            string aFake = ZapretCore.WinwsArgs(bAlt, "ws-fake"), aDis2 = ZapretCore.WinwsArgs(bAlt, "ws-disorder2");
            Check(aFake != null && aFake.Contains("GooglevideoWS") && aFake.Contains("blob=gz"), "режим ws-fake для теста не попал в командную строку");
            Check(aDis2 != null && aDis2.Contains("endhost-3") && !aDis2.Contains("blob=gz"), "режим ws-disorder2 для теста не попал в командную строку");
            Check(ZapretCore.YoutubeWsMode() == "disabled", "подбор режима в тесте не должен менять сохранённую настройку");
            Touch(Path.Combine(z2, "utils\\game_filter.enabled"), "mode=all\r\ntcp=1024-65535\r\nudp=1024-65535\r\n");
            string a2g = ZapretCore.WinwsArgs(Path.Combine(z2, "general (ALT).bat"));
            Check(a2g != null && a2g.Contains("1024-65535") && !a2g.Contains("%"), "игровой фильтр не попал в командную строку");

            // zapret 1.x: winws.exe и старые параметры
            File.WriteAllBytes(Path.Combine(z1, "general (ALT).bat"), Convert.FromBase64String(V1));
            ZapretCore.UseFolder(z1);
            Check(!ZapretCore.IsV2 && ZapretCore.ExePath(z1).EndsWith("winws.exe"), "zapret 1.x должен запускаться через winws.exe");
            string a1 = ZapretCore.WinwsArgs(Path.Combine(z1, "general (ALT).bat"));
            Check(a1 != null && a1.Contains("--dpi-desync") && !a1.Contains("%") && a1.Contains(z1 + "\\bin\\"), "командная строка zapret 1.x разобралась неверно");
        }

        // запускатель программ и настройки с типами
        void LogicLanRooms()
        {
            const string a = "K7M4-QX2D-P9WA", b = "ABCD-EFGH-JKLM";
            var l = new List<LanSaved>();
            Check(LanSavedRooms.Add(l, a) && LanSavedRooms.Add(l, b, " Мой|сервер\n") && !LanSavedRooms.Add(l, a), "комнаты: добавление без повторов");
            Check(l[0].Name == Translate.T("Комната") + " 1" && l[1].Name == "Мойсервер", "комнаты: названия");
            var r = LanSavedRooms.Parse(LanSavedRooms.Format(l) + "\nмусор|x\n");
            Check(r.Count == 2 && r[0].Code == a && r[1].Code == b && r[1].Name == "Мойсервер", "комнаты: сохранение и чтение списка");
            Check(LanSavedRooms.Parse(null).Count == 0 && LanSavedRooms.Parse("").Count == 0, "комнаты: пустой список");

            string f = Path.Combine(Path.GetTempPath(), "zapret-lan-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
            try
            {
                File.WriteAllText(f, "{\"cfgVer\": 1, \"lanLastRoom\": \"" + a + "\"}", Encoding.UTF8);
                var c = new Settings(f);
                Check(c.LanRooms == a + "|Комната 1" && !c.Has("lanLastRoom"), "комнаты: перенос последней комнаты в список");
                c.LanRooms = ""; c.Save();
                Check(LanSavedRooms.Parse(new Settings(f).LanRooms).Count == 0, "комнаты: удалённая комната не возвращается");
            }
            finally { try { File.Delete(f); } catch { } }
        }

        void LogicInfra()
        {
            var r = Proc.Run("cmd.exe", "/c echo hello& exit 3", 10000);
            Check(r.Code == 3 && r.Out.Contains("hello"), $"запуск программы: код {r.Code}, вывод «{r.Out}»");
            var t = Proc.Run("cmd.exe", "/c ping -n 6 127.0.0.1 >nul", 800, log: false);
            Check(t.TimedOut, "зависшая программа должна останавливаться по тайм-ауту");
            var n = Proc.Run(@"C:\нет\такой\программы.exe", "", 2000, log: false);
            Check(n.Code == Proc.NotStarted, "несуществующая программа должна давать «не запустилась»");

            // удаление Zapret: стирать целиком можно только настоящую папку Zapret
            Check(!MainUi.SafeToWipe(Path.GetPathRoot(Environment.SystemDirectory)), "удаление не должно стирать корень диска");
            Check(!MainUi.SafeToWipe(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "удаление не должно стирать папку пользователя");
            Check(!MainUi.SafeToWipe(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)), "удаление не должно стирать «Документы»");
            string zh = Path.Combine(Path.GetTempPath(), "zapret-home-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(Path.Combine(zh, "app"));
                Check(!MainUi.SafeToWipe(zh), "папку без Zapret.exe удаление не должно стирать целиком");
                File.WriteAllText(Path.Combine(zh, "app", "Zapret.exe"), "");
                Check(MainUi.SafeToWipe(zh), "настоящую папку Zapret удаление должно стирать целиком");
            }
            finally { try { Directory.Delete(zh, true); } catch { } }

            string f = Path.Combine(Path.GetTempPath(), "zapret-cfg-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
            try
            {
                File.WriteAllText(f, "{\"fbNick\": \"Старый\", \"sitesCollapsed\": true, \"warp\": true, \"minesWins\": \"7\"}", System.Text.Encoding.UTF8);
                var c = new Settings(f);
                Check(c.ChatNick == "Старый" && !c.Has("fbNick"), "перенос ника чата из старого ключа");
                Check(c.Raw("viewMode") != null && Convert.ToInt32(c.Raw("viewMode")) == 1 && !c.Has("sitesCollapsed"), "перенос свёрнутых сайтов в режим вида");
                Check(c.Warp && c.MinesWins == 7 && c.Strategy == null && !c.Eco, "чтение настроек с типами");
                c.Strategy = "general (ALT)"; c.Save();
                Check(new Settings(f).Strategy == "general (ALT)", "сохранение настроек с типами");
            }
            finally { try { File.Delete(f); } catch { } }
        }

        void LogicMines()
        {
            int[][] lv = { new[] { 9, 9, 10 }, new[] { 16, 16, 40 }, new[] { 30, 16, 99 } };
            var r = new Random(1);
            for (int g = 0; g < 300; g++)
            {
                var L = lv[g % 3]; var m = new MinesGame(L[0], L[1], L[2], g + 1);
                int first = r.Next(L[0] * L[1]);
                m.Click(first);
                if (m.MinesTotal != L[2] || m.Mine[first] || m.Around(first).Any(j => m.Mine[j])) { Problem("логика", "сапёр: мины расставлены неверно"); return; }
                for (int i = 0; i < m.Mine.Length; i++)
                    if (m.Cnt[i] != m.Around(i).Count(j => m.Mine[j])) { Problem("логика", "сапёр: цифра не совпадает с числом мин вокруг"); return; }
                // решаем «подсматривая»: флажки на мины и открытие соседей по цифрам — должна быть победа без взрыва
                for (int i = 0; i < m.Mine.Length; i++) if (m.Mine[i]) m.Flag(i);
                int guard = 0;
                while (!m.Over && guard++ < 5000)
                {
                    int c = Enumerable.Range(0, m.Mine.Length).Where(i => m.State[i] == 1 && m.Cnt[i] > 0 && m.Around(i).Any(j => m.State[j] == 0)).DefaultIfEmpty(-1).First();
                    m.Click(c >= 0 ? c : Enumerable.Range(0, m.Mine.Length).First(i => m.State[i] == 0));
                }
                if (!m.Won || m.Hit >= 0) { Problem("логика", "сапёр: партия не выигрывается"); return; }
            }
            Check(MinesGame.Points(0, 15000) == 200 && MinesGame.Points(2, 180000) == 2000 && MinesGame.Points(0, 300000) == 25, "сапёр: очки считаются неверно");
        }

        // general (ALT).bat из zapret-discord-youtube (Flowseal, MIT): 1.10.4 и 2.0.0
        const string V1 =
            "QGVjaG8gb2ZmCmNoY3AgNjUwMDEgPiBudWwKOjogNjUwMDEgLSBVVEYtOAoKY2QgL2QgIiV+ZHAwIgpjYWxsIHNlcnZpY2UuYmF0" +
            "IHN0YXR1c196YXByZXQKY2FsbCBzZXJ2aWNlLmJhdCBjaGVja191cGRhdGVzCmNhbGwgc2VydmljZS5iYXQgbG9hZF9nYW1lX2Zp" +
            "bHRlcgpjYWxsIHNlcnZpY2UuYmF0IGxvYWRfdXNlcl9saXN0cwplY2hvOgoKc2V0ICJCSU49JX5kcDBiaW5cIgpzZXQgIkxJU1RT" +
            "PSV+ZHAwbGlzdHNcIgpjZCAvZCAlQklOJQoKc3RhcnQgInphcHJldDogJX5uMCIgL21pbiAiJUJJTiV3aW53cy5leGUiIC0td2Yt" +
            "dGNwPTgwLDQ0MywyMDUzLDIwODMsMjA4NywyMDk2LDg0NDMsJUdhbWVGaWx0ZXJUQ1AlIC0td2YtdWRwPTQ0MywxOTI5NC0xOTM0" +
            "NCw1MDAwMC01MDEwMCwlR2FtZUZpbHRlclVEUCUgXgotLWZpbHRlci11ZHA9NDQzIC0taG9zdGxpc3Q9IiVMSVNUUyVsaXN0LWdl" +
            "bmVyYWwudHh0IiAtLWhvc3RsaXN0PSIlTElTVFMlbGlzdC1nZW5lcmFsLXVzZXIudHh0IiAtLWhvc3RsaXN0LWV4Y2x1ZGU9IiVM" +
            "SVNUUyVsaXN0LWV4Y2x1ZGUudHh0IiAtLWhvc3RsaXN0LWV4Y2x1ZGU9IiVMSVNUUyVsaXN0LWV4Y2x1ZGUtdXNlci50eHQiIC0t" +
            "aXBzZXQtZXhjbHVkZT0iJUxJU1RTJWlwc2V0LWV4Y2x1ZGUudHh0IiAtLWlwc2V0LWV4Y2x1ZGU9IiVMSVNUUyVpcHNldC1leGNs" +
            "dWRlLXVzZXIudHh0IiAtLWRwaS1kZXN5bmM9ZmFrZSAtLWRwaS1kZXN5bmMtcmVwZWF0cz02IC0tZHBpLWRlc3luYy1mYWtlLXF1" +
            "aWM9IiVCSU4lcXVpY19pbml0aWFsX3d3d19nb29nbGVfY29tLmJpbiIgLS1uZXcgXgotLWZpbHRlci11ZHA9MTkyOTQtMTkzNDQs" +
            "NTAwMDAtNTAxMDAgLS1maWx0ZXItbDc9ZGlzY29yZCxzdHVuIC0tZHBpLWRlc3luYz1mYWtlIC0tZHBpLWRlc3luYy1mYWtlLWRp" +
            "c2NvcmQ9IiVCSU4lQUNUSVZFX0RJU0NPUkRfVURQLmJpbiIgLS1kcGktZGVzeW5jLWZha2Utc3R1bj0iJUJJTiVBQ1RJVkVfRElT" +
            "Q09SRF9VRFAuYmluIiAtLWRwaS1kZXN5bmMtcmVwZWF0cz02IC0tbmV3IF4KLS1maWx0ZXItdGNwPTIwNTMsMjA4MywyMDg3LDIw" +
            "OTYsODQ0MyAtLWhvc3RsaXN0LWRvbWFpbnM9ZGlzY29yZC5tZWRpYSAtLWRwaS1kZXN5bmM9ZmFrZSxmYWtlZHNwbGl0IC0tZHBp" +
            "LWRlc3luYy1yZXBlYXRzPTYgLS1kcGktZGVzeW5jLWZvb2xpbmc9dHMgLS1kcGktZGVzeW5jLWZha2Vkc3BsaXQtcGF0dGVybj0w" +
            "eDAwIC0tZHBpLWRlc3luYy1mYWtlLXRscz0iJUJJTiV0bHNfY2xpZW50aGVsbG9fd3d3X2dvb2dsZV9jb20uYmluIiAtLW5ldyBe" +
            "Ci0tZmlsdGVyLXRjcD00NDMgLS1ob3N0bGlzdD0iJUxJU1RTJWxpc3QtZ29vZ2xlLnR4dCIgLS1pcC1pZD16ZXJvIC0tZHBpLWRl" +
            "c3luYz1mYWtlLGZha2Vkc3BsaXQgLS1kcGktZGVzeW5jLXJlcGVhdHM9NiAtLWRwaS1kZXN5bmMtZm9vbGluZz10cyAtLWRwaS1k" +
            "ZXN5bmMtZmFrZWRzcGxpdC1wYXR0ZXJuPTB4MDAgLS1kcGktZGVzeW5jLWZha2UtdGxzPSIlQklOJXRsc19jbGllbnRoZWxsb193" +
            "d3dfZ29vZ2xlX2NvbS5iaW4iIC0tbmV3IF4KLS1maWx0ZXItdGNwPTgwLDQ0MyAtLWhvc3RsaXN0PSIlTElTVFMlbGlzdC1nZW5l" +
            "cmFsLnR4dCIgLS1ob3N0bGlzdD0iJUxJU1RTJWxpc3QtZ2VuZXJhbC11c2VyLnR4dCIgLS1ob3N0bGlzdC1leGNsdWRlPSIlTElT" +
            "VFMlbGlzdC1leGNsdWRlLnR4dCIgLS1ob3N0bGlzdC1leGNsdWRlPSIlTElTVFMlbGlzdC1leGNsdWRlLXVzZXIudHh0IiAtLWlw" +
            "c2V0LWV4Y2x1ZGU9IiVMSVNUUyVpcHNldC1leGNsdWRlLnR4dCIgLS1pcHNldC1leGNsdWRlPSIlTElTVFMlaXBzZXQtZXhjbHVk" +
            "ZS11c2VyLnR4dCIgLS1kcGktZGVzeW5jPWZha2UsZmFrZWRzcGxpdCAtLWRwaS1kZXN5bmMtcmVwZWF0cz02IC0tZHBpLWRlc3lu" +
            "Yy1mb29saW5nPXRzIC0tZHBpLWRlc3luYy1mYWtlZHNwbGl0LXBhdHRlcm49MHgwMCAtLWRwaS1kZXN5bmMtZmFrZS10bHM9IiVC" +
            "SU4lc3R1bi5iaW4iIC0tZHBpLWRlc3luYy1mYWtlLXRscz0iJUJJTiV0bHNfY2xpZW50aGVsbG9fd3d3X2dvb2dsZV9jb20uYmlu" +
            "IiAtLWRwaS1kZXN5bmMtZmFrZS1odHRwPSIlQklOJXRsc19jbGllbnRoZWxsb193d3dfc2ZlcnVtX3J1LmJpbiIgLS1uZXcgXgot" +
            "LWZpbHRlci11ZHA9NDQzIC0taXBzZXQ9IiVMSVNUUyVpcHNldC1hbGwudHh0IiAtLWhvc3RsaXN0LWV4Y2x1ZGU9IiVMSVNUUyVs" +
            "aXN0LWV4Y2x1ZGUudHh0IiAtLWhvc3RsaXN0LWV4Y2x1ZGU9IiVMSVNUUyVsaXN0LWV4Y2x1ZGUtdXNlci50eHQiIC0taXBzZXQt" +
            "ZXhjbHVkZT0iJUxJU1RTJWlwc2V0LWV4Y2x1ZGUudHh0IiAtLWlwc2V0LWV4Y2x1ZGU9IiVMSVNUUyVpcHNldC1leGNsdWRlLXVz" +
            "ZXIudHh0IiAtLWRwaS1kZXN5bmM9ZmFrZSAtLWRwaS1kZXN5bmMtcmVwZWF0cz02IC0tZHBpLWRlc3luYy1mYWtlLXF1aWM9IiVC" +
            "SU4lcXVpY19pbml0aWFsX3d3d19nb29nbGVfY29tLmJpbiIgLS1uZXcgXgotLWZpbHRlci10Y3A9ODAsNDQzLDg0NDMgLS1pcHNl" +
            "dD0iJUxJU1RTJWlwc2V0LWFsbC50eHQiIC0taG9zdGxpc3QtZXhjbHVkZT0iJUxJU1RTJWxpc3QtZXhjbHVkZS50eHQiIC0taG9z" +
            "dGxpc3QtZXhjbHVkZT0iJUxJU1RTJWxpc3QtZXhjbHVkZS11c2VyLnR4dCIgLS1pcHNldC1leGNsdWRlPSIlTElTVFMlaXBzZXQt" +
            "ZXhjbHVkZS50eHQiIC0taXBzZXQtZXhjbHVkZT0iJUxJU1RTJWlwc2V0LWV4Y2x1ZGUtdXNlci50eHQiIC0tZHBpLWRlc3luYz1m" +
            "YWtlLGZha2Vkc3BsaXQgLS1kcGktZGVzeW5jLXJlcGVhdHM9NiAtLWRwaS1kZXN5bmMtZm9vbGluZz10cyAtLWRwaS1kZXN5bmMt" +
            "ZmFrZWRzcGxpdC1wYXR0ZXJuPTB4MDAgLS1kcGktZGVzeW5jLWZha2UtdGxzPSIlQklOJXN0dW4uYmluIiAtLWRwaS1kZXN5bmMt" +
            "ZmFrZS10bHM9IiVCSU4ldGxzX2NsaWVudGhlbGxvX3d3d19nb29nbGVfY29tLmJpbiIgLS1kcGktZGVzeW5jLWZha2UtaHR0cD0i" +
            "JUJJTiV0bHNfY2xpZW50aGVsbG9fd3d3X3NmZXJ1bV9ydS5iaW4iIC0tbmV3IF4KLS1maWx0ZXItdGNwPSVHYW1lRmlsdGVyVENQ" +
            "JSAtLWlwc2V0PSIlTElTVFMlaXBzZXQtYWxsLnR4dCIgLS1pcHNldC1leGNsdWRlPSIlTElTVFMlaXBzZXQtZXhjbHVkZS50eHQi" +
            "IC0taXBzZXQtZXhjbHVkZT0iJUxJU1RTJWlwc2V0LWV4Y2x1ZGUtdXNlci50eHQiIC0tZHBpLWRlc3luYz1mYWtlLGZha2Vkc3Bs" +
            "aXQgLS1kcGktZGVzeW5jLXJlcGVhdHM9NiAtLWRwaS1kZXN5bmMtYW55LXByb3RvY29sPTEgLS1kcGktZGVzeW5jLWN1dG9mZj1u" +
            "NCAtLWRwaS1kZXN5bmMtZm9vbGluZz10cyAtLWRwaS1kZXN5bmMtZmFrZWRzcGxpdC1wYXR0ZXJuPTB4MDAgLS1kcGktZGVzeW5j" +
            "LWZha2UtdGxzPSIlQklOJXN0dW4uYmluIiAtLWRwaS1kZXN5bmMtZmFrZS10bHM9IiVCSU4ldGxzX2NsaWVudGhlbGxvX3d3d19n" +
            "b29nbGVfY29tLmJpbiIgLS1kcGktZGVzeW5jLWZha2UtaHR0cD0iJUJJTiV0bHNfY2xpZW50aGVsbG9fd3d3X3NmZXJ1bV9ydS5i" +
            "aW4iIC0tZHBpLWRlc3luYy1mYWtlLXVua25vd249IiVCSU4lc3R1bi5iaW4iIC0tZHBpLWRlc3luYy1mYWtlLXVua25vd249IiVC" +
            "SU4ldGxzX2NsaWVudGhlbGxvX3d3d19nb29nbGVfY29tLmJpbiIgLS1uZXcgXgotLWZpbHRlci11ZHA9JUdhbWVGaWx0ZXJVRFAl" +
            "IC0taXBzZXQ9IiVMSVNUUyVpcHNldC1hbGwudHh0IiAtLWlwc2V0LWV4Y2x1ZGU9IiVMSVNUUyVpcHNldC1leGNsdWRlLnR4dCIg" +
            "LS1pcHNldC1leGNsdWRlPSIlTElTVFMlaXBzZXQtZXhjbHVkZS11c2VyLnR4dCIgLS1kcGktZGVzeW5jPWZha2UgLS1kcGktZGVz" +
            "eW5jLXJlcGVhdHM9MTIgLS1kcGktZGVzeW5jLWFueS1wcm90b2NvbD0xIC0tZHBpLWRlc3luYy1mYWtlLXVua25vd24tdWRwPSIl" +
            "QklOJUFDVElWRV9HQU1FX1VEUC5iaW4iIC0tZHBpLWRlc3luYy1jdXRvZmY9bjMK";
        const string V2 =
            "QGVjaG8gb2ZmCmNoY3AgNjUwMDEgPiBudWwKOjogNjUwMDEgLSBVVEYtOAoKY2QgL2QgIiV+ZHAwIgpjYWxsIHNlcnZpY2UuYmF0" +
            "IHN0YXR1c196YXByZXQKY2FsbCBzZXJ2aWNlLmJhdCBjaGVja191cGRhdGVzCmNhbGwgc2VydmljZS5iYXQgbG9hZF9nYW1lX2Zp" +
            "bHRlcgpjYWxsIHNlcnZpY2UuYmF0IGxvYWRfeW91dHViZV93cwpjYWxsIHNlcnZpY2UuYmF0IGxvYWRfdXNlcl9saXN0cwplY2hv" +
            "OgoKc2V0ICJCSU49JX5kcDBiaW5cIgpzZXQgIkxJU1RTPSV+ZHAwbGlzdHNcIgpzZXQgIkxVQT0lfmRwMGx1YVwiCmNkIC9kICVC" +
            "SU4lCgpzdGFydCAiemFwcmV0OiAlfm4wIiAvbWluICIlQklOJXdpbndzMi5leGUiIC0td2YtdGNwLW91dD04MCw0NDMsMjA1Mywy" +
            "MDgzLDIwODcsMjA5Niw4NDQzLCVHYW1lRmlsdGVyVENQJSAtLXdmLXVkcC1vdXQ9NDQzLDE5Mjk0LTE5MzQ0LDUwMDAwLTUwMTAw" +
            "LCVHYW1lRmlsdGVyVURQJSAlWW91dHViZVdTT3B0aW9ucyUgXgoKLS1sdWEtaW5pdD1AIiVMVUElYmxvYnMubHVhIiBeCi0tbHVh" +
            "LWluaXQ9QCIlTFVBJXphcHJldC1saWIubHVhIiBeCi0tbHVhLWluaXQ9QCIlTFVBJXphcHJldC1hbnRpZHBpLmx1YSIgXgoKLS10" +
            "ZW1wbGF0ZT1pIF4KLS1pcHNldC1leGNsdWRlPSIlTElTVFMlaXBzZXQtZXhjbHVkZS50eHQiIC0taXBzZXQtZXhjbHVkZT0iJUxJ" +
            "U1RTJWlwc2V0LWV4Y2x1ZGUtdXNlci50eHQiIF4KLS1uZXcgXgoKLS10ZW1wbGF0ZT1oIF4KLS1ob3N0bGlzdC1leGNsdWRlPSIl" +
            "TElTVFMlbGlzdC1leGNsdWRlLnR4dCIgLS1ob3N0bGlzdC1leGNsdWRlPSIlTElTVFMlbGlzdC1leGNsdWRlLXVzZXIudHh0IiBe" +
            "Ci0taW1wb3J0PWkgXgotLW5ldyBeCgolWW91dHViZVdTUHJvZmlsZSUgXgotLW5hbWU9IkRvbWFpbiBRdWljIiBeCi0tZmlsdGVy" +
            "LXVkcD00NDMgXgotLWhvc3RsaXN0PSIlTElTVFMlbGlzdC1nZW5lcmFsLnR4dCIgICAgICAgICAtLWhvc3RsaXN0PSIlTElTVFMl" +
            "bGlzdC1nZW5lcmFsLXVzZXIudHh0IiBeCi0taW1wb3J0PWggXgotLXBheWxvYWQ9cXVpY19pbml0aWFsIF4KLS1sdWEtZGVzeW5j" +
            "PWZha2U6YmxvYj1xdWljX2dvb2dsZTI6cmVwZWF0cz00IF4KLS1sdWEtZGVzeW5jPWZha2U6YmxvYj1xdWljX2dvb2dsZTM6cmVw" +
            "ZWF0cz0xIF4KLS1sdWEtZGVzeW5jPXNlbmQ6cmVwZWF0cz0xOmRpcj1vdXQgXgotLW5ldyBeCgotLW5hbWU9IkRpc2NvcmQgVm9p" +
            "Y2UiIF4KLS1maWx0ZXItdWRwPTE5Mjk0LTE5MzQ0LDUwMDAwLTUwMTAwIF4KLS1maWx0ZXItbDc9ZGlzY29yZCxzdHVuIF4KLS1w" +
            "YXlsb2FkPWRpc2NvcmRfaXBfZGlzY292ZXJ5LHN0dW4gXgotLWx1YS1kZXN5bmM9ZmFrZTpibG9iPUFDVElWRV9ESVNDT1JEOnJl" +
            "cGVhdHM9NiBeCi0tbHVhLWRlc3luYz1mYWtlOmJsb2I9cXVpY19nb29nbGUyOnJlcGVhdHM9MyBeCi0tbmV3IF4KCi0tbmFtZT0i" +
            "RGlzY29yZCBNZWRpYSIgXgotLWZpbHRlci10Y3A9MjA1MywyMDgzLDIwODcsMjA5Niw4NDQzIF4KLS1ob3N0bGlzdC1kb21haW5z" +
            "PWRpc2NvcmQubWVkaWEgXgotLXBheWxvYWQ9dGxzX2NsaWVudF9oZWxsbyBeCi0tbHVhLWRlc3luYz1mYWtlOmJsb2I9ZmFrZV9k" +
            "ZWZhdWx0X3Rsczp0bHNfbW9kPXJuZCxkdXBzaWQsc25pPXd3dy5nb29nbGUuY29tOnRjcF90cz0tNjAwMDAwOmlwX2lkPXplcm86" +
            "cmVwZWF0cz01IF4KLS1sdWEtZGVzeW5jPWZha2Vkc3BsaXQ6cG9zPTEsc2xkKzEsbWlkc2xkKzE6dGNwX3RzPS02MDAwMDA6bm9m" +
            "YWtlNDppcF9pZD16ZXJvOnJlcGVhdHM9NSBeCi0tbmV3IF4KCi0tbmFtZT0iWW91dHViZSIgXgotLWZpbHRlci10Y3A9NDQzIF4K" +
            "LS1ob3N0bGlzdD0iJUxJU1RTJWxpc3QtZ29vZ2xlLnR4dCIgXgotLXBheWxvYWQ9dGxzX2NsaWVudF9oZWxsbyBeCi0tbHVhLWRl" +
            "c3luYz1mYWtlOmJsb2I9ZmFrZV9kZWZhdWx0X3Rsczp0bHNfbW9kPXJuZCxkdXBzaWQsc25pPXd3dy5nb29nbGUuY29tOnRjcF90" +
            "cz0tNjAwMDAwOmlwX2lkPXplcm86cmVwZWF0cz02IF4KLS1sdWEtZGVzeW5jPWZha2Vkc3BsaXQ6cG9zPTEsc2xkKzEsbWlkc2xk" +
            "KzE6dGNwX3RzPS02MDAwMDA6c2Vxb3ZsPTYyMDpub2Zha2U0OmlwX2lkPXplcm86cmVwZWF0cz01IF4KLS1uZXcgXgoKLS1uYW1l" +
            "PSJEb21haW4gVExTIiBeCi0tZmlsdGVyLXRjcD04MCw0NDMgXgotLWhvc3RsaXN0PSIlTElTVFMlbGlzdC1nZW5lcmFsLnR4dCIg" +
            "ICAgICAgICAtLWhvc3RsaXN0PSIlTElTVFMlbGlzdC1nZW5lcmFsLXVzZXIudHh0IiBeCi0taW1wb3J0PWggXgotLXBheWxvYWQ9" +
            "dGxzX2NsaWVudF9oZWxsbyBeCi0tbHVhLWRlc3luYz1mYWtlOmJsb2I9c3R1bjI6dGNwX3RzPS02MDAwMDA6cmVwZWF0cz02IF4K" +
            "LS1sdWEtZGVzeW5jPWZha2U6YmxvYj10bHNfZ29vZ2xlMjp0Y3BfdHM9LTYwMDAwMDpyZXBlYXRzPTYgXgotLWx1YS1kZXN5bmM9" +
            "ZmFrZWRzcGxpdDp0Y3BfdHM9LTYwMDAwMDpyZXBlYXRzPTYgXgotLXBheWxvYWQ9aHR0cF9yZXEgXgotLWx1YS1kZXN5bmM9ZmFr" +
            "ZTpibG9iPXRsc19zZmVydW06dGNwX3RzPS02MDAwMDA6cmVwZWF0cz02IF4KLS1sdWEtZGVzeW5jPWZha2Vkc3BsaXQ6dGNwX3Rz" +
            "PS02MDAwMDA6cmVwZWF0cz02IF4KLS1uZXcgXgoKLS1uYW1lPSJJUCBRdWljIiBeCi0tZmlsdGVyLXVkcD00NDMgXgotLWlwc2V0" +
            "PSIlTElTVFMlaXBzZXQtYWxsLnR4dCIgXgotLWltcG9ydD1oIF4KLS1wYXlsb2FkPXF1aWNfaW5pdGlhbCBeCi0tbHVhLWRlc3lu" +
            "Yz1mYWtlOmJsb2I9cXVpY19nb29nbGU6cmVwZWF0cz02IF4KLS1uZXcgXgoKLS1uYW1lPSJJUCBUTFMiIF4KLS1maWx0ZXItdGNw" +
            "PTgwLDQ0Myw4NDQzIF4KLS1pcHNldD0iJUxJU1RTJWlwc2V0LWFsbC50eHQiIF4KLS1pbXBvcnQ9aCBeCi0tcGF5bG9hZD10bHNf" +
            "Y2xpZW50X2hlbGxvIF4KLS1sdWEtZGVzeW5jPWZha2U6YmxvYj1zdHVuMjp0Y3BfdHM9LTYwMDAwMDpyZXBlYXRzPTYgXgotLWx1" +
            "YS1kZXN5bmM9ZmFrZTpibG9iPXRsc19nb29nbGUyOnRjcF90cz0tNjAwMDAwOnJlcGVhdHM9NiBeCi0tbHVhLWRlc3luYz1mYWtl" +
            "ZHNwbGl0OnRjcF90cz0tNjAwMDAwOnJlcGVhdHM9NiBeCi0tcGF5bG9hZD1odHRwX3JlcSBeCi0tbHVhLWRlc3luYz1mYWtlOmJs" +
            "b2I9dGxzX3NmZXJ1bTp0Y3BfdHM9LTYwMDAwMDpyZXBlYXRzPTYgXgotLWx1YS1kZXN5bmM9ZmFrZWRzcGxpdDp0Y3BfdHM9LTYw" +
            "MDAwMDpyZXBlYXRzPTYgXgotLW5ldyBeCgotLW5hbWU9IkdhbWVGaWx0ZXIgVENQIiBeCi0tZmlsdGVyLXRjcD0lR2FtZUZpbHRl" +
            "clRDUCUgXgotLWlwc2V0PSIlTElTVFMlaXBzZXQtYWxsLnR4dCIgXgotLWltcG9ydD1pIF4KLS1vdXQtcmFuZ2U9LW40IF4KLS1w" +
            "YXlsb2FkPXRsc19jbGllbnRfaGVsbG8gXgotLWx1YS1kZXN5bmM9ZmFrZTpibG9iPXN0dW4yOnRjcF90cz0tNjAwMDAwOnJlcGVh" +
            "dHM9NiBeCi0tbHVhLWRlc3luYz1mYWtlOmJsb2I9dGxzX2dvb2dsZTI6dGNwX3RzPS02MDAwMDA6cmVwZWF0cz02IF4KLS1sdWEt" +
            "ZGVzeW5jPWZha2Vkc3BsaXQ6dGNwX3RzPS02MDAwMDA6cmVwZWF0cz02IF4KLS1wYXlsb2FkPWh0dHBfcmVxIF4KLS1sdWEtZGVz" +
            "eW5jPWZha2U6YmxvYj10bHNfc2ZlcnVtOnRjcF90cz0tNjAwMDAwOnJlcGVhdHM9NiBeCi0tbHVhLWRlc3luYz1mYWtlZHNwbGl0" +
            "OnRjcF90cz0tNjAwMDAwOnJlcGVhdHM9NiBeCi0tcGF5bG9hZD11bmtub3duIF4KLS1sdWEtZGVzeW5jPWZha2U6YmxvYj1zdHVu" +
            "Mjp0Y3BfdHM9LTYwMDAwMDpyZXBlYXRzPTY6cGF5bG9hZD1hbGwgXgotLWx1YS1kZXN5bmM9ZmFrZTpibG9iPXRsc19nb29nbGUy" +
            "OnRjcF90cz0tNjAwMDAwOnJlcGVhdHM9NjpwYXlsb2FkPWFsbCBeCi0tbHVhLWRlc3luYz1mYWtlZHNwbGl0OnRjcF90cz0tNjAw" +
            "MDAwOnJlcGVhdHM9NjpwYXlsb2FkPWFsbCBeCi0tbmV3IF4KCi0tbmFtZT0iR2FtZUZpbHRlciBVRFAiIF4KLS1maWx0ZXItdWRw" +
            "PSVHYW1lRmlsdGVyVURQJSBeCi0taXBzZXQ9IiVMSVNUUyVpcHNldC1hbGwudHh0IiBeCi0taW1wb3J0PWkgXgotLW91dC1yYW5n" +
            "ZT0tbjMgXgotLXBheWxvYWQ9YWxsIF4KLS1sdWEtZGVzeW5jPWZha2U6YmxvYj1BQ1RJVkVfR0FNRTpyZXBlYXRzPTEyOnBheWxv" +
            "YWQ9YWxsCg==";
    }
}
