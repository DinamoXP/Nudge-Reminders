using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Reminders
{
    /// <summary>Minimal iCalendar (RFC 5545) VTODO reader/writer for import and export.</summary>
    public static class Ics
    {
        // Export
        public static string Export(string calendarName, IEnumerable<Reminder> reminders)
        {
            var sb = new StringBuilder();
            void Line(string s) => sb.Append(Fold(s)).Append("\r\n");

            Line("BEGIN:VCALENDAR");
            Line("VERSION:2.0");
            Line($"PRODID:-//{AppInfo.Author}//{AppInfo.Name}//EN");
            Line("X-WR-CALNAME:" + Escape(calendarName));
            foreach (var r in reminders)
            {
                Line("BEGIN:VTODO");
                Line("UID:" + r.Uid);
                Line("DTSTAMP:" + Utc(DateTime.Now));
                Line("CREATED:" + Utc(r.Created));
                Line("LAST-MODIFIED:" + Utc(r.Updated));
                Line("SUMMARY:" + Escape(r.Title));
                if (r.HasDescription) Line("DESCRIPTION:" + Escape(r.Description));
                if (r.Date.HasValue)
                {
                    if (r.HasTime)
                    {
                        Line("DTSTART:" + Utc(r.Date.Value));
                        Line("DUE:" + Utc(r.Date.Value));
                    }
                    else Line("DUE;VALUE=DATE:" + r.Date.Value.ToString("yyyyMMdd"));
                }
                if (r.Important) Line("PRIORITY:1");
                if (r.Completed)
                {
                    Line("STATUS:COMPLETED");
                    if (r.CompletedAt.HasValue) Line("COMPLETED:" + Utc(r.CompletedAt.Value));
                }
                else Line("STATUS:NEEDS-ACTION");
                var rrule = ToRRule(r);
                if (rrule != null) Line("RRULE:" + rrule);
                if (r.HasTime && r.Date.HasValue)
                {
                    Line("BEGIN:VALARM");
                    Line("ACTION:DISPLAY");
                    Line("DESCRIPTION:" + Escape(r.Title));
                    Line("TRIGGER;RELATED=START:PT0S");
                    Line("END:VALARM");
                }
                Line("END:VTODO");
            }
            Line("END:VCALENDAR");
            return sb.ToString();
        }

        private static string? ToRRule(Reminder r)
        {
            string? freq = r.RepeatType switch
            {
                RepeatType.Minute => "MINUTELY",
                RepeatType.Hour => "HOURLY",
                RepeatType.Day => "DAILY",
                RepeatType.Week => "WEEKLY",
                RepeatType.Month => "MONTHLY",
                RepeatType.Year => "YEARLY",
                _ => null
            };
            if (freq == null) return null;
            var parts = new List<string> { "FREQ=" + freq };
            if (r.RepeatFrequency > 1) parts.Add("INTERVAL=" + r.RepeatFrequency);
            if (r.RepeatType == RepeatType.Week && r.RepeatDays != RepeatDays.None)
                parts.Add("BYDAY=" + string.Join(",", Recurrence.MondayFirst.Where(d => r.RepeatDays.HasFlag(d))
                    .Select(d => d.ToString()[..2].ToUpperInvariant())));
            if (r.RepeatUntil.HasValue) parts.Add("UNTIL=" + r.RepeatUntil.Value.ToString("yyyyMMdd"));
            else if (r.RepeatTimes > 0) parts.Add("COUNT=" + r.RepeatTimes);
            return string.Join(";", parts);
        }

        // Import
        /// <summary>Reads VTODOs (and VEVENTs, as reminders) from an .ics file.</summary>
        public static (string? calendarName, List<Reminder> reminders) Import(string text)
        {
            var lines = Unfold(text);
            var result = new List<Reminder>();
            string? calName = null;
            Dictionary<string, (string param, string value)>? cur = null;
            int alarmDepth = 0;

            foreach (var raw in lines)
            {
                if (raw.Length == 0) continue;
                int colon = FindColon(raw);
                if (colon < 0) continue;
                string head = raw[..colon];
                string value = raw[(colon + 1)..];
                string name = head.Split(';')[0].ToUpperInvariant();
                string param = head.Contains(';') ? head[(head.IndexOf(';') + 1)..] : "";

                if (name == "BEGIN")
                {
                    var v = value.Trim().ToUpperInvariant();
                    if (v == "VTODO" || v == "VEVENT") cur = new Dictionary<string, (string, string)>();
                    else if (v == "VALARM") alarmDepth++;
                    continue;
                }
                if (name == "END")
                {
                    var v = value.Trim().ToUpperInvariant();
                    if (v == "VALARM") { alarmDepth = Math.Max(0, alarmDepth - 1); continue; }
                    if ((v == "VTODO" || v == "VEVENT") && cur != null)
                    {
                        var r = Build(cur);
                        if (r != null) result.Add(r);
                        cur = null;
                    }
                    continue;
                }
                if (cur == null)
                {
                    if (name == "X-WR-CALNAME") calName = Unescape(value);
                    continue;
                }
                if (alarmDepth > 0) continue;               // ignore VALARM properties
                if (!cur.ContainsKey(name)) cur[name] = (param, value);
            }
            return (calName, result);
        }

        private static Reminder? Build(Dictionary<string, (string param, string value)> p)
        {
            var r = new Reminder();
            if (p.TryGetValue("UID", out var uid)) r.Uid = uid.value.Trim();
            r.Title = p.TryGetValue("SUMMARY", out var s) ? Unescape(s.value) : "";
            if (p.TryGetValue("DESCRIPTION", out var d)) r.Description = Unescape(d.value);
            if (string.IsNullOrWhiteSpace(r.Title) && string.IsNullOrWhiteSpace(r.Description)) return null;

            var dateProp = p.TryGetValue("DUE", out var due) ? due
                : p.TryGetValue("DTSTART", out var start) ? start : default;
            if (dateProp.value != null && TryParseDate(dateProp.param, dateProp.value, out var dt, out var hasTime))
            {
                r.Date = dt;
                r.HasTime = hasTime;
                r.Shown = hasTime && dt <= DateTime.Now;   // don't fire notifications for old imports
            }
            if (p.TryGetValue("PRIORITY", out var pr) && int.TryParse(pr.value, out var prio) && prio >= 1 && prio <= 4)
                r.Important = true;
            if (p.TryGetValue("STATUS", out var st) && st.value.Trim().Equals("COMPLETED", StringComparison.OrdinalIgnoreCase))
            {
                r.Completed = true;
                if (p.TryGetValue("COMPLETED", out var c) && TryParseDate(c.param, c.value, out var cdt, out _)) r.CompletedAt = cdt;
                else r.CompletedAt = DateTime.Now;
            }
            if (p.TryGetValue("RRULE", out var rr)) ApplyRRule(r, rr.value);
            if (r.RepeatType is RepeatType.Month or RepeatType.Year && r.Date.HasValue) r.RepeatMonthDay = r.Date.Value.Day;
            if (p.TryGetValue("CREATED", out var cr) && TryParseDate(cr.param, cr.value, out var cd, out _)) r.Created = cd;
            return r;
        }

        private static void ApplyRRule(Reminder r, string rule)
        {
            foreach (var part in rule.Split(';'))
            {
                var kv = part.Split('=', 2);
                if (kv.Length != 2) continue;
                var key = kv[0].Trim().ToUpperInvariant();
                var val = kv[1].Trim().ToUpperInvariant();
                switch (key)
                {
                    case "FREQ":
                        r.RepeatType = val switch
                        {
                            "MINUTELY" => RepeatType.Minute,
                            "HOURLY" => RepeatType.Hour,
                            "DAILY" => RepeatType.Day,
                            "WEEKLY" => RepeatType.Week,
                            "MONTHLY" => RepeatType.Month,
                            "YEARLY" => RepeatType.Year,
                            _ => RepeatType.Disabled
                        };
                        break;
                    case "INTERVAL":
                        if (int.TryParse(val, out var i) && i > 0) r.RepeatFrequency = i;
                        break;
                    case "COUNT":
                        if (int.TryParse(val, out var c) && c > 0) r.RepeatTimes = c;
                        break;
                    case "UNTIL":
                        if (TryParseDate("", val, out var u, out _)) r.RepeatUntil = u.Date;
                        break;
                    case "BYDAY":
                        foreach (var day in val.Split(','))
                        {
                            var code = day.Length >= 2 ? day[^2..] : day;
                            r.RepeatDays |= code switch
                            {
                                "MO" => RepeatDays.Mon,
                                "TU" => RepeatDays.Tue,
                                "WE" => RepeatDays.Wed,
                                "TH" => RepeatDays.Thu,
                                "FR" => RepeatDays.Fri,
                                "SA" => RepeatDays.Sat,
                                "SU" => RepeatDays.Sun,
                                _ => RepeatDays.None
                            };
                        }
                        break;
                }
            }
        }

        // Helpers
        private static bool TryParseDate(string param, string value, out DateTime result, out bool hasTime)
        {
            value = value.Trim();
            hasTime = false;
            result = default;
            if (param.ToUpperInvariant().Contains("VALUE=DATE") && !param.ToUpperInvariant().Contains("DATE-TIME") || value.Length == 8)
            {
                if (DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out result))
                    return true;
                return false;
            }
            bool utc = value.EndsWith("Z", StringComparison.OrdinalIgnoreCase);
            var v = value.TrimEnd('Z', 'z');
            foreach (var fmt in new[] { "yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm" })
            {
                if (DateTime.TryParseExact(v, fmt, CultureInfo.InvariantCulture, DateTimeStyles.None, out result))
                {
                    if (utc) result = DateTime.SpecifyKind(result, DateTimeKind.Utc).ToLocalTime();
                    else result = DateTime.SpecifyKind(result, DateTimeKind.Local);   // floating or TZID: treat as local
                    hasTime = true;
                    return true;
                }
            }
            return false;
        }

        private static string Utc(DateTime local) =>
            (local.Kind == DateTimeKind.Utc ? local : local.ToUniversalTime()).ToString("yyyyMMdd'T'HHmmss'Z'");

        private static int FindColon(string line)
        {
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '"') quoted = !quoted;
                else if (line[i] == ':' && !quoted) return i;
            }
            return -1;
        }

        private static List<string> Unfold(string text)
        {
            var result = new List<string>();
            foreach (var line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                if ((line.StartsWith(" ") || line.StartsWith("\t")) && result.Count > 0)
                    result[^1] += line[1..];
                else result.Add(line);
            }
            return result;
        }

        private static string Fold(string line)
        {
            // Fold at 74 UTF-8 bytes, between whole code points: splitting the two halves
            // of an emoji (a surrogate pair) would turn it into garbage in the file.
            if (Encoding.UTF8.GetByteCount(line) <= 75) return line;
            var sb = new StringBuilder();
            int count = 0;
            foreach (var rune in line.EnumerateRunes())
            {
                int bytes = rune.Utf8SequenceLength;
                if (count + bytes > 74) { sb.Append("\r\n "); count = 1; }
                sb.Append(rune.ToString());
                count += bytes;
            }
            return sb.ToString();
        }

        private static string Escape(string s) => s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,")
            .Replace("\r\n", "\\n").Replace("\n", "\\n");

        private static string Unescape(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 'n' || n == 'N' ? '\n' : n);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }
    }
}
