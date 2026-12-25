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
                if (times == 0) return null;   // the series ran out while catching up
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
            RepeatType.Month => AddMonthsOnDay(d, freq, MonthDay(r, d)),
            RepeatType.Year => AddMonthsOnDay(d, 12 * freq, MonthDay(r, d)),
            _ => d
        };

        /// <summary>The picked day of the month for monthly/yearly repeats.</summary>
        public static int MonthDay(Reminder r, DateTime d) => r.RepeatMonthDay is >= 1 and <= 31 ? r.RepeatMonthDay : d.Day;

        /// <summary>
        /// Moves d by whole months and puts it on the given day, or on the last day of a
        /// shorter month. Stepping from the picked day every time (not from the previous
        /// date) keeps 30 Jan -> 28 Feb -> 30 Mar instead of sliding to the 28th for good.
        /// </summary>
        private static DateTime AddMonthsOnDay(DateTime d, int months, int day)
        {
            var first = new DateTime(d.Year, d.Month, 1).AddMonths(months);
            int last = DateTime.DaysInMonth(first.Year, first.Month);
            return first.AddDays(Math.Min(day, last) - 1) + d.TimeOfDay;
        }

        private static string Ordinal(int n) =>
            n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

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
            if (r.RepeatType == RepeatType.Month && r.Date.HasValue)
                s += " on the " + Ordinal(MonthDay(r, r.Date.Value));
            if (r.RepeatUntil.HasValue) s += $" until {r.RepeatUntil.Value:MMM d, yyyy}";
            // RepeatTimes counts this occurrence too
            else if (r.RepeatTimes > 0) s += r.RepeatTimes == 1 ? ", last time" : $", {r.RepeatTimes} times left";
            return s;
        }

        /// <summary>
        /// A repeating reminder whose start date has already passed moves to its first
        /// occurrence that is not in the past (a monthly bill on the 9th, added on the
        /// 25th, is next due on the 9th of next month). False when nothing changed.
        /// </summary>
        public static bool MoveToUpcoming(Reminder r, DateTime now, bool weekStartsSunday)
        {
            if (r.RepeatType == RepeatType.Disabled || !r.Date.HasValue) return false;
            bool past = r.HasTime ? r.Date.Value < now : r.Date.Value.Date < now.Date;
            if (!past) return false;
            var next = Next(r, now, weekStartsSunday);
            if (next == null) return false;   // series already over: leave it as it is
            r.Date = next.Value.date;
            r.RepeatTimes = next.Value.timesLeft;
            return true;
        }
    }
}
