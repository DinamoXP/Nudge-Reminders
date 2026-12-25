using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Reminders
{
    /// <summary>Loads and saves everything to %APPDATA%\Nudge Reminders\data.json.</summary>
    public class Store
    {
        // NUDGE_DATA_DIR lets tests use a separate data folder
        public static readonly string DataDir = Environment.GetEnvironmentVariable("NUDGE_DATA_DIR") is { Length: > 0 } custom
            ? custom
            : DefaultDataDir();

        /// <summary>%APPDATA%\Nudge Reminders. Data from an earlier name of the app is copied over once.</summary>
        private static string DefaultDataDir()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, AppInfo.Name);
            try
            {
                if (!File.Exists(Path.Combine(dir, "data.json")))
                    foreach (var name in AppInfo.LegacyNames)
                    {
                        string old = Path.Combine(appData, name);
                        if (!File.Exists(Path.Combine(old, "data.json"))) continue;
                        Directory.CreateDirectory(dir);
                        foreach (var f in Directory.GetFiles(old))
                            File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), overwrite: false);
                        break;
                    }
            }
            catch { /* start fresh rather than fail */ }
            return dir;
        }
        public static readonly string DataFile = Path.Combine(DataDir, "data.json");

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public StoreData Data { get; private set; } = new();
        public List<Reminder> Reminders => Data.Reminders;
        public List<ReminderList> Lists => Data.Lists;
        public AppSettings Settings => Data.Settings;

        /// <summary>Raised after any change is saved, so windows can refresh.</summary>
        public event Action? Changed;

        public void Load()
        {
            try
            {
                if (File.Exists(DataFile))
                    Data = JsonSerializer.Deserialize<StoreData>(File.ReadAllText(DataFile), JsonOptions) ?? new StoreData();
            }
            catch (Exception ex)
            {
                // Keep the broken file for inspection instead of overwriting it
                var bad = DataFile + $".broken-{DateTime.Now:yyyyMMdd-HHmmss}";
                try { File.Copy(DataFile, bad); } catch { }
                Logger.Write($"Could not read {DataFile}: {ex.Message}. Copy kept at {bad}");
                Data = new StoreData();
            }
            if (!Lists.Any(l => l.Id == ReminderList.DefaultId))
                Lists.Insert(0, new ReminderList { Id = ReminderList.DefaultId, Name = "Reminders" });
            foreach (var r in Reminders.Where(r => !Lists.Any(l => l.Id == r.ListId)))
                r.ListId = ReminderList.DefaultId;
            // Saved before 1.0.1: remember the day of the month monthly/yearly repeats were set on
            foreach (var r in Reminders.Where(r => r.RepeatType is RepeatType.Month or RepeatType.Year && r.RepeatMonthDay == 0 && r.Date.HasValue))
                r.RepeatMonthDay = r.Date!.Value.Day;
            for (int i = 0; i < Lists.Count; i++)
                if (string.IsNullOrEmpty(Lists[i].Color)) Lists[i].Color = ReminderList.Palette[i % ReminderList.Palette.Length];
        }

        public void Save()
        {
            Directory.CreateDirectory(DataDir);
            var tmp = DataFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Data, JsonOptions));
            File.Move(tmp, DataFile, overwrite: true);
            Changed?.Invoke();
        }

        public Reminder? Find(string id) => Reminders.FirstOrDefault(r => r.Id == id);
        public string ListName(string id) => Lists.FirstOrDefault(l => l.Id == id)?.Name ?? "Reminders";
        public string ListColor(string id) => Lists.FirstOrDefault(l => l.Id == id)?.Color ?? ReminderList.Palette[0];

        /// <summary>Adds a list with the next unused palette colour.</summary>
        public ReminderList AddList(string name)
        {
            var used = Lists.Select(l => l.Color).ToHashSet();
            var color = ReminderList.Palette.FirstOrDefault(c => !used.Contains(c))
                        ?? ReminderList.Palette[Lists.Count % ReminderList.Palette.Length];
            var list = new ReminderList { Name = name, Color = color };
            Lists.Add(list);
            return list;
        }

        public void AddOrUpdate(Reminder r)
        {
            // An edit made while this reminder notified (or was completed or snoozed from
            // its toast) must not undo that: keep the stored state unless the time changed.
            var stored = Find(r.Id);
            if (stored != null && !ReferenceEquals(stored, r) && stored.Date == r.Date && stored.HasTime == r.HasTime)
            {
                r.Shown = stored.Shown;
                r.SnoozedUntil = stored.SnoozedUntil;
                r.Completed = stored.Completed;
                r.CompletedAt = stored.CompletedAt;
            }
            r.Updated = DateTime.Now;
            var i = Reminders.FindIndex(x => x.Id == r.Id);
            if (i >= 0) Reminders[i] = r; else Reminders.Add(r);
            Save();
        }

        public void Delete(string id)
        {
            Reminders.RemoveAll(r => r.Id == id);
            Notifier.Remove(id);
            Save();
        }

        /// <summary>
        /// Marks a reminder complete or not. Completing a repeating reminder creates a new
        /// reminder for the next occurrence, as the original app does.
        /// </summary>
        public void SetCompleted(string id, bool completed)
        {
            var r = Find(id);
            if (r == null || r.Completed == completed) return;
            r.Completed = completed;
            r.CompletedAt = completed ? DateTime.Now : null;
            r.Updated = DateTime.Now;

            if (completed)
            {
                Notifier.Remove(id);
                if (r.IsRepeating && r.RepeatTimes != 0)
                {
                    var next = Recurrence.Next(r, DateTime.Now, Settings.WeekStartsSunday);
                    if (next != null)
                    {
                        var copy = r.Clone();
                        copy.Id = Guid.NewGuid().ToString();
                        copy.Uid = Guid.NewGuid().ToString();
                        copy.Date = next.Value.date;
                        copy.RepeatTimes = next.Value.timesLeft;
                        copy.Completed = false;
                        copy.CompletedAt = null;
                        copy.Shown = false;
                        copy.SnoozedUntil = null;
                        copy.Created = DateTime.Now;
                        Reminders.Add(copy);
                    }
                }
            }
            Save();
        }

        public void SetImportant(string id, bool important)
        {
            var r = Find(id);
            if (r == null) return;
            r.Important = important;
            r.Updated = DateTime.Now;
            Save();
        }

        public void DeleteList(string listId)
        {
            if (listId == ReminderList.DefaultId) return;
            foreach (var r in Reminders.Where(r => r.ListId == listId).ToList())
            {
                Notifier.Remove(r.Id);
                Reminders.Remove(r);
            }
            Lists.RemoveAll(l => l.Id == listId);
            Save();
        }
    }

    public static class Logger
    {
        private static readonly object Lock = new();   // channels log from background threads

        public static void Write(string message)
        {
            try
            {
                lock (Lock)
                {
                    Directory.CreateDirectory(Store.DataDir);
                    File.AppendAllText(Path.Combine(Store.DataDir, "log.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
                }
            }
            catch { }
        }
    }
}
