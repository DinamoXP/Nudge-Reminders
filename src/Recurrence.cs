using System;
using System.Collections.Generic;
using System.Linq;

namespace Reminders
{
    /// <summary>Port of the original app's Backend._repeat logic.</summary>
    public static class Recurrence
    {
        public static readonly RepeatDays[] MondayFirst =
            { RepeatDays.Mon, RepeatDays.Tue, RepeatDays.Wed, RepeatDays.Thu, RepeatDays.Fri, RepeatDays.Sat, RepeatDays.Sun };
        public static readonly RepeatDays[] SundayFirst =
            { RepeatDays.Sun, RepeatDays.Mon, RepeatDays.Tue, RepeatDays.Wed, RepeatDays.Thu, RepeatDays.Fri, RepeatDays.Sat };

        public static RepeatDays Flag(DayOfWeek d) => d switch
        {
            DayOfWeek.Monday => RepeatDays.Mon,
            DayOfWeek.Tuesday => RepeatDays.Tue,
            DayOfWeek.Wednesday => RepeatDays.Wed,
            DayOfWeek.Thursday => RepeatDays.Thu,
            DayOfWeek.Friday => RepeatDays.Fri,
            DayOfWeek.Saturday => RepeatDays.Sat,
            _ => RepeatDays.Sun
        };

        /// <summary>
        /// The next occurrence after the reminder's current date that is not in the past,
        /// and how many occurrences remain (-1 = unlimited). Null when the series has ended.
        /// </summary>
        public static (DateTime date, int timesLeft)? Next(Reminder r, DateTime now, bool weekStartsSunday)
        {
            if (r.RepeatType == RepeatType.Disabled) return null;
            int times = r.RepeatTimes;
            if (times != -1) times--;
            if (times == 0) return null;

            DateTime d = r.Date ?? DateTime.Today;
            if (r.RepeatUntil.HasValue && d.Date > r.RepeatUntil.Value.Date) return null;
            int freq = Math.Max(1, r.RepeatFrequency);

            bool InPast(DateTime x) => r.HasTime ? x < now : x.Date < now.Date;

            d = Step(r, d, freq, weekStartsSunday);
            while (InPast(d))
            {
                if (times != -1) times--;
                if (times == 0) break;
                d = Step(r, d, freq, weekStartsSunday);
            }

            if (r.RepeatUntil.HasValue && d.Date > r.RepeatUntil.Value.Date) return null;
            return (d, times);
        }

        private static DateTime Step(Reminder r, DateTime d, int freq, bool sundayFirst) => r.RepeatType switch
        {
            RepeatType.Minute => d.AddMinutes(freq),
            RepeatType.Hour => d.AddHours(freq),
            RepeatType.Day => d.AddDays(freq),
            RepeatType.Week => NextWeekly(d, r.RepeatDays == RepeatDays.None ? Flag(d.DayOfWeek) : r.RepeatDays, freq, sundayFirst),
            RepeatType.Month => d.AddMonths(freq),
            RepeatType.Year => d.AddYears(freq),
            _ => d
        };

        private static DateTime NextWeekly(DateTime d, RepeatDays days, int freq, bool sundayFirst)
        {
            int Pos(DateTime x) => sundayFirst ? (int)x.DayOfWeek : ((int)x.DayOfWeek + 6) % 7;
            for (int i = 1; i <= 7; i++)
            {
                var cand = d.AddDays(i);
                if (!days.HasFlag(Flag(cand.DayOfWeek))) continue;
                bool wrapped = Pos(cand) <= Pos(d);   // crossed into the next week
                return wrapped ? cand.AddDays(7 * (freq - 1)) : cand;
            }
            return d.AddDays(7 * freq);
        }

        public static string Describe(Reminder r)
        {
            if (r.RepeatType == RepeatType.Disabled) return "";
            int f = Math.Max(1, r.RepeatFrequency);
            string unit = r.RepeatType switch
            {
                RepeatType.Minute => "minute",
                RepeatType.Hour => "hour",
                RepeatType.Day => "day",
                RepeatType.Week => "week",
                RepeatType.Month => "month",
                _ => "year"
            };
            string s = f == 1 ? $"Every {unit}" : $"Every {f} {unit}s";
            if (r.RepeatType == RepeatType.Week && r.RepeatDays != RepeatDays.None)
            {
                var names = MondayFirst.Where(x => r.RepeatDays.HasFlag(x)).Select(x => x.ToString());
                s += " on " + string.Join(", ", names);
            }
            if (r.RepeatUntil.HasValue) s += $" until {r.RepeatUntil.Value:MMM d, yyyy}";
            else if (r.RepeatTimes > 0) s += r.RepeatTimes == 1 ? ", 1 more time" : $", {r.RepeatTimes} times";
            return s;
        }
    }
}
