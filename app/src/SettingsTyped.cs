// Zapret (C#) — настройки с типами: опечатка в имени настройки — ошибка сборки, а не молча сломанная функция.
// Значение по умолчанию у строк — null (не задано); у флагов — false; у чисел — 0.
// Ключи в файле gui-settings.json прежние; старые ключи переносятся в Migrate()
namespace ZapretCS
{
    partial class Settings
    {
        public string Accent { get => Str("accent"); set => Set("accent", value); }
        public bool AutoStartOnce { get => Bool("autoStartOnce"); set => Set("autoStartOnce", value); }
        public bool BetaLan { get => Bool("betaLan"); set => Set("betaLan", value); }
        public string ChatNick { get => Str("chatNick"); set => Set("chatNick", value); }
        public bool ChatStarted { get => Bool("chatStarted"); set => Set("chatStarted", value); }
        public string CloseAction { get => Str("closeAction"); set => Set("closeAction", value); }
        public string CountedVer { get => Str("countedVer"); set => Set("countedVer", value); }
        public bool Eco { get => Bool("eco"); set => Set("eco", value); }
        public string Fallback1 { get => Str("fallback1"); set => Set("fallback1", value); }
        public string Fallback2 { get => Str("fallback2"); set => Set("fallback2", value); }
        public string FallbackMain { get => Str("fallbackMain"); set => Set("fallbackMain", value); }
        public string LanEtVer { get => Str("lanEtVer"); set => Set("lanEtVer", value); }
        public string Lang { get => Str("lang"); set => Set("lang", value); }
        public string LanNick { get => Str("lanNick"); set => Set("lanNick", value); }
        public string LanNodes { get => Str("lanNodes"); set => Set("lanNodes", value); }
        public string LanRooms { get => Str("lanRooms"); set => Set("lanRooms", value); }
        public string MinesBadges { get => Str("minesBadges"); set => Set("minesBadges", value); }
        public int MinesLosses { get => Int("minesLosses"); set => Set("minesLosses", value); }
        public int MinesLvl { get => Int("minesLvl"); set => Set("minesLvl", value); }
        public string MinesNick { get => Str("minesNick"); set => Set("minesNick", value); }
        public bool MinesSound { get => Bool("minesSound"); set => Set("minesSound", value); }
        public int MinesStreak { get => Int("minesStreak"); set => Set("minesStreak", value); }
        public int MinesWins { get => Int("minesWins"); set => Set("minesWins", value); }
        public string MinesWonLvls { get => Str("minesWonLvls"); set => Set("minesWonLvls", value); }
        public bool ShowWindow { get => Bool("showWindow"); set => Set("showWindow", value); }
        public string StatsConsent { get => Str("statsConsent"); set => Set("statsConsent", value); }
        public bool StatsSent { get => Bool("statsSent"); set => Set("statsSent", value); }
        public string Strategy { get => Str("strategy"); set => Set("strategy", value); }
        public bool TgConnected { get => Bool("tgConnected"); set => Set("tgConnected", value); }
        public bool TgEnabled { get => Bool("tgEnabled"); set => Set("tgEnabled", value); }
        public bool TgLanReady { get => Bool("tgLanReady"); set => Set("tgLanReady", value); }
        public string Theme { get => Str("theme"); set => Set("theme", value); }
        public string Tid { get => Str("tid"); set => Set("tid", value); }
        public bool TrayHintShown { get => Bool("trayHintShown"); set => Set("trayHintShown", value); }
        public bool Warp { get => Bool("warp"); set => Set("warp", value); }
        public bool WarpOff { get => Bool("warpOff"); set => Set("warpOff", value); }
        // WARP был подключён и не отключён штатно (ПК выключили с работающим WARP)
        public bool WarpLive { get => Bool("warpLive"); set => Set("warpLive", value); }

        public bool Has(string key) => Raw(key) != null;
        public void Remove(string key) { d.Remove(key); }

        // версия схемы настроек; каждый шаг переносит старые ключи один раз
        const int SchemaVersion = 2;
        void Migrate()
        {
            int ver = Int("cfgVer");
            if (ver >= SchemaVersion) return;
            if (ver < 1)
            {
                // ник чата раньше хранился как fbNick
                if (ChatNick == null && Str("fbNick") != null) ChatNick = Str("fbNick");
                Remove("fbNick");
                // «свёрнутые сайты» стали режимом вида
                if (!Has("viewMode") && Bool("sitesCollapsed")) Set("viewMode", 1);
                Remove("sitesCollapsed");
            }
            if (ver < 2)
            {
                // последняя комната игровой сети стала первой в списке сохранённых
                string room = LanRoom.Normalize(Str("lanLastRoom"));
                if (room != null && !Has("lanRooms")) LanRooms = room + "|" + (Lang == "en" ? "Room 1" : "Комната 1");
                Remove("lanLastRoom");
            }
            Set("cfgVer", SchemaVersion);
            try { Save(); } catch (System.Exception ex) { Log.Write("settings migrate: " + ex.Message); }
        }
    }
}
