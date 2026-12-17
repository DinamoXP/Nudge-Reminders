namespace Reminders
{
    /// <summary>The app's public name and where it is published. Change the name here only.</summary>
    public static class AppInfo
    {
        public const string Name = "Nudge Reminders";             // shown in the window, tray, toasts and About
        public const string Repo = "DinamoXP/Nudge-Reminders";       // GitHub repo (update check, About links)
        public const string AssetName = "Nudge.Reminders.exe";       // release file the updater downloads
        public const string Author = "KaraduzNET";
        public const string Website = "https://www.karaduz.com";
        public const string License = "GPL-3.0";
        public const string Upstream = "https://github.com/remindersdevs/Reminders";
        public const string RepoUrl = "https://github.com/" + Repo;

        // Earlier names of this app: data, startup entries and notification
        // registrations under these are moved over or removed once.
        public static readonly string[] LegacyNames = { "Reminders" };
        public static readonly string[] LegacyAppIds = { "RemindersForWindows" };
    }
}
