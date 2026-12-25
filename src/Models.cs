using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Reminders
{
    // Same values as the original app (info.RepeatType)
    public enum RepeatType { Disabled = 0, Minute = 1, Hour = 2, Day = 3, Week = 4, Month = 5, Year = 6 }

    // Same bit layout as the original app (info.RepeatDays)
    [Flags]
    public enum RepeatDays { None = 0, Mon = 1, Tue = 2, Wed = 4, Thu = 8, Fri = 16, Sat = 32, Sun = 64 }

    public class Reminder : INotifyPropertyChanged
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Uid { get; set; } = Guid.NewGuid().ToString();
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public string ListId { get; set; } = ReminderList.DefaultId;

        /// <summary>Local date (and time when HasTime) of the reminder. Null = no date.</summary>
        public DateTime? Date { get; set; }
        /// <summary>True: Date includes a time and a notification is sent. False: Date is only a due date.</summary>
        public bool HasTime { get; set; }

        public bool Shown { get; set; }
        /// <summary>Snooze: notify again at this time. Date stays as it is, so a repeating reminder keeps its time.</summary>
        public DateTime? SnoozedUntil { get; set; }

        /// <summary>When the next notification is due: the snooze time if snoozed, else the reminder's time.</summary>
        [JsonIgnore]
        public DateTime? NotifyAt => SnoozedUntil ?? (HasTime ? Date : null);
        public bool Completed { get; set; }
        public bool Important { get; set; }

        public RepeatType RepeatType { get; set; } = RepeatType.Disabled;
        public int RepeatFrequency { get; set; } = 1;
        public RepeatDays RepeatDays { get; set; } = RepeatDays.None;
        /// <summary>
        /// Monthly and yearly repeats: the day of the month that was picked (1..31). A month
        /// without that day uses its last day, and the next month goes back to it
        /// (30 Jan, 28 Feb, 30 Mar). 0 = take the day from Date (data from before 1.0.1).
        /// </summary>
        public int RepeatMonthDay { get; set; }
        /// <summary>Last date the reminder may repeat on. Null = forever.</summary>
        public DateTime? RepeatUntil { get; set; }
        /// <summary>Occurrences left, -1 = unlimited (same as the original).</summary>
        public int RepeatTimes { get; set; } = -1;

        public DateTime Created { get; set; } = DateTime.Now;
        public DateTime Updated { get; set; } = DateTime.Now;
        public DateTime? CompletedAt { get; set; }

        // Display helpers (not saved) ----------
        [JsonIgnore] public bool IsRepeating => RepeatType != RepeatType.Disabled;
        [JsonIgnore] public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
        [JsonIgnore] public bool HasDate => Date.HasValue;

        [JsonIgnore]
        public bool IsPastDue => !Completed && Date.HasValue &&
            (HasTime ? Date.Value <= DateTime.Now : Date.Value.Date < DateTime.Today);

        [JsonIgnore]
        public string DateText
        {
            get
            {
                if (!Date.HasValue) return "";
                var d = Date.Value;
                string day = d.Date == DateTime.Today ? "Today"
                    : d.Date == DateTime.Today.AddDays(1) ? "Tomorrow"
                    : d.Date == DateTime.Today.AddDays(-1) ? "Yesterday"
                    : d.Year == DateTime.Today.Year ? d.ToString("ddd, MMM d")
                    : d.ToString("ddd, MMM d, yyyy");
                return HasTime ? $"{day}, {d.ToShortTimeString()}" : day;
            }
        }

        [JsonIgnore] public string RepeatText => Recurrence.Describe(this);

        // ---- grouping (sort by time) ----
        [JsonIgnore]
        public int SectionOrder =>
            Completed ? 5
            : !Date.HasValue ? 4
            : IsPastDue ? 0
            : Date.Value.Date == DateTime.Today ? 1
            : Date.Value.Date == DateTime.Today.AddDays(1) ? 2
            : 3;

        [JsonIgnore]
        public string Section => SectionOrder switch
        {
            0 => "Overdue",
            1 => "Today",
            2 => "Tomorrow",
            3 => "Upcoming",
            4 => "No date",
            _ => "Completed"
        };

        /// <summary>Text for the date chip; overdue says so in words, not only in colour.</summary>
        [JsonIgnore] public string DateChipText => IsPastDue ? "Overdue · " + DateText : DateText;

        // ---- list chip (filled in by the main window) ----
        [JsonIgnore] public string ListName { get; set; } = "";
        [JsonIgnore] public string ListColor { get; set; } = "#14B8A6";
        [JsonIgnore] public bool ShowList { get; set; } = true;

        public event PropertyChangedEventHandler? PropertyChanged;
        public void NotifyAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        protected void OnChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        public Reminder Clone()
        {
            var r = (Reminder)MemberwiseClone();
            r.PropertyChanged = null;
            return r;
        }
    }

    public class ReminderList
    {
        public const string DefaultId = "local";
        /// <summary>Colours lists get, in order.</summary>
        public static readonly string[] Palette =
            { "#14B8A6", "#3B82F6", "#8B5CF6", "#EC4899", "#F97316", "#EAB308", "#22C55E", "#64748B" };

        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = "";
        public string Color { get; set; } = "";
    }

    public class AppSettings
    {
        public bool PlaySound { get; set; } = true;
        public string Sound { get; set; } = "chime";     // windows | built-in key | file:<path>
        public bool StartWithWindows { get; set; } = false;
        public bool CloseToTray { get; set; } = true;
        public bool WeekStartsSunday { get; set; } = false;
        public string SortBy { get; set; } = "Time";      // Time | Title | Created
        public bool SortDescending { get; set; } = false;
        public bool ShowCompleted { get; set; } = false;
        public string Theme { get; set; } = "System";   // System | Light | Dark
        public bool CheckForUpdates { get; set; } = true;
        /// <summary>Where reminders are delivered besides (or instead of) Windows notifications.</summary>
        public ChannelSettings Channels { get; set; } = new();
    }

    /// <summary>
    /// Notification channels. Passwords, tokens and the webhook address are stored
    /// encrypted for the current Windows user (see Secret); everything else is plain.
    /// </summary>
    public class ChannelSettings
    {
        public bool Windows { get; set; } = true;

        public bool Email { get; set; }
        /// <summary>"email", a carrier key from Channels.Targets, or "custom".</summary>
        public string EmailTarget { get; set; } = "email";
        /// <summary>Email address, phone number (carriers) or full gateway address (custom).</summary>
        public string EmailTo { get; set; } = "";
        public string SmtpPreset { get; set; } = "gmail";
        public string SmtpHost { get; set; } = "smtp.gmail.com";
        public int SmtpPort { get; set; } = 587;
        public bool SmtpSsl { get; set; } = true;
        public string SmtpUser { get; set; } = "";
        public string SmtpPassword { get; set; } = "";   // encrypted

        public bool Webhook { get; set; }
        public string WebhookUrl { get; set; } = "";     // encrypted

        public bool Telegram { get; set; }
        public string TelegramToken { get; set; } = "";  // encrypted
        public string TelegramChatId { get; set; } = "";

        [JsonIgnore] public bool AnyExtra => Email || Webhook || Telegram;

        public ChannelSettings Clone() => (ChannelSettings)MemberwiseClone();
    }

    public class StoreData
    {
        public int Version { get; set; } = 1;
        public List<ReminderList> Lists { get; set; } = new();
        public List<Reminder> Reminders { get; set; } = new();
        public AppSettings Settings { get; set; } = new();
    }
}
