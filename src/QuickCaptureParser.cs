using System;
using System.Globalization;
using System.Text.RegularExpressions;

public class QuickCaptureParseResult
{
    public string CleanText { get; set; }
    public bool HasReminder { get; set; }
    public DateTime RemindAt { get; set; }
    public string Repeat { get; set; }
    public string PreviewText { get; set; }
}

public static class QuickCaptureParser
{
    private const string TimeGroupPattern =
        @"(?:(?<h1>\d{1,2})\s*[:：]\s*(?<m1>\d{2})(?![0-9])(?:\s*(?<ap1>am|pm))?|(?<h2>\d{1,2})\s*(?<ap2>am|pm)\b|(?<h3>\d{1,2})\s*点\s*(?:(?<half>半)|(?<m3>\d{1,2})\s*分?)?)";

    private static readonly Regex CnHalfHourRegex = new Regex(
        @"(?:^\s*(?:半小时|半个小时)后(?=$|\s|[,，:：\-]|[^\x00-\x7F])|(?<=\s)(?:半小时|半个小时)后\s*$)",
        RegexOptions.IgnoreCase);

    private static readonly Regex CnRelRegex = new Regex(
        @"(?:^|(?<=\s))(?<num>\d{1,4})\s*(?<unit>分钟|分|小时|个小时|时)后(?=$|\s|[,，:：\-]|[^\x00-\x7F])",
        RegexOptions.IgnoreCase);

    private static readonly Regex EnRelRegex = new Regex(
        @"(?:^|(?<=\s))in\s+(?<num>\d{1,4})\s*(?<unit>minutes?|mins?|min|m|hours?|hrs?|hr|h)\b(?=$|\s|[,:;\-])",
        RegexOptions.IgnoreCase);

    private static readonly Regex CnRecurRegex = new Regex(
        @"(?:^|(?<=\s))(?<kind>每天|每日|工作日|每周[一二三四五六日天])\s*(?<tod>早上|上午|中午|下午|晚上)?\s*" + TimeGroupPattern + @"(?=$|\s|[,，:：\-]|[^\x00-\x7F])",
        RegexOptions.IgnoreCase);

    private static readonly Regex EnRecurRegex = new Regex(
        @"(?:^|(?<=\s))(?<kind>daily|every\s+day|weekdays?|mon-fri|weekly|every\s+week)\s*(?:at\s+)?(?<tod>morning|afternoon|evening|night)?\s*" + TimeGroupPattern + @"(?=$|\s|[,:;\-])",
        RegexOptions.IgnoreCase);

    private static readonly Regex CnDayTimeRegex = new Regex(
        @"(?:^|(?<=\s))(?<day>今天|今日|今晚|明天|明早|明晚|后天)\s*(?<tod>早上|上午|中午|下午|晚上)?\s*" + TimeGroupPattern + @"(?=$|\s|[,，:：\-]|[^\x00-\x7F])",
        RegexOptions.IgnoreCase);

    private static readonly Regex EnDayTimeRegex = new Regex(
        @"(?:^|(?<=\s))(?<day>today|tonight|tomorrow)\s*(?:at\s+)?(?<tod>morning|afternoon|evening|night)?\s*" + TimeGroupPattern + @"(?=$|\s|[,:;\-])",
        RegexOptions.IgnoreCase);

    private static readonly Regex BarePrefixTimeRegex = new Regex(
        @"^\s*" + TimeGroupPattern + @"(?=\s+|$|[^\x00-\x7F])",
        RegexOptions.IgnoreCase);

    public static QuickCaptureParseResult Parse(string rawInput, DateTime now)
    {
        QuickCaptureParseResult res = new QuickCaptureParseResult();
        string trimmed = rawInput == null ? string.Empty : rawInput.Trim();
        res.CleanText = trimmed;
        res.HasReminder = false;
        res.RemindAt = DateTime.MinValue;
        res.Repeat = ReminderSchedule.RepeatNone;
        res.PreviewText = string.Empty;

        if (string.IsNullOrEmpty(trimmed))
        {
            return res;
        }

        // 1. Relative CN: 半小时后
        Match m = CnHalfHourRegex.Match(trimmed);
        if (m.Success)
        {
            DateTime dt = TrimSeconds(now.AddMinutes(30));
            return BuildResult(trimmed, m, dt, ReminderSchedule.RepeatNone, now);
        }

        // 2. Relative CN: N分钟后 / N小时后
        m = FindEdgeMatch(CnRelRegex, trimmed);
        if (m != null)
        {
            int num;
            if (int.TryParse(m.Groups["num"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out num) && num > 0)
            {
                string unit = m.Groups["unit"].Value;
                DateTime dt = (unit.IndexOf("时", StringComparison.Ordinal) >= 0)
                    ? now.AddHours(Math.Min(num, 24 * 30))
                    : now.AddMinutes(Math.Min(num, 60 * 24 * 30));
                return BuildResult(trimmed, m, TrimSeconds(dt), ReminderSchedule.RepeatNone, now);
            }
        }

        // 3. Relative EN: in N m/min/hour
        m = FindEdgeMatch(EnRelRegex, trimmed);
        if (m != null)
        {
            int num;
            if (int.TryParse(m.Groups["num"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out num) && num > 0)
            {
                string unit = m.Groups["unit"].Value.ToLowerInvariant();
                DateTime dt = unit.StartsWith("h")
                    ? now.AddHours(Math.Min(num, 24 * 30))
                    : now.AddMinutes(Math.Min(num, 60 * 24 * 30));
                return BuildResult(trimmed, m, TrimSeconds(dt), ReminderSchedule.RepeatNone, now);
            }
        }

        // 4. Recurring CN
        m = FindEdgeMatch(CnRecurRegex, trimmed);
        if (m != null)
        {
            int hour, minute;
            if (TryExtractClock(m, m.Groups["tod"].Value, out hour, out minute))
            {
                string kind = m.Groups["kind"].Value;
                DateTime baseDay = now.Date.AddHours(hour).AddMinutes(minute);
                string repeat = ReminderSchedule.RepeatDaily;
                if (kind == "工作日")
                {
                    repeat = ReminderSchedule.RepeatWeekdays;
                }
                else if (kind.StartsWith("每周"))
                {
                    repeat = ReminderSchedule.RepeatWeekly;
                    DayOfWeek targetDow = ParseChineseWeekday(kind.Substring(2));
                    int delta = ((int)targetDow - (int)now.DayOfWeek + 7) % 7;
                    baseDay = now.Date.AddDays(delta).AddHours(hour).AddMinutes(minute);
                }
                DateTime next = ReminderSchedule.ComputeNextOccurrence(baseDay, repeat, now);
                return BuildResult(trimmed, m, next, repeat, now);
            }
        }

        // 5. Recurring EN
        m = FindEdgeMatch(EnRecurRegex, trimmed);
        if (m != null)
        {
            int hour, minute;
            if (TryExtractClock(m, m.Groups["tod"].Value, out hour, out minute))
            {
                string kind = m.Groups["kind"].Value.ToLowerInvariant();
                string repeat = ReminderSchedule.RepeatDaily;
                if (kind.StartsWith("weekday") || kind == "mon-fri")
                {
                    repeat = ReminderSchedule.RepeatWeekdays;
                }
                else if (kind.StartsWith("week"))
                {
                    repeat = ReminderSchedule.RepeatWeekly;
                }
                DateTime baseDay = now.Date.AddHours(hour).AddMinutes(minute);
                DateTime next = ReminderSchedule.ComputeNextOccurrence(baseDay, repeat, now);
                return BuildResult(trimmed, m, next, repeat, now);
            }
        }

        // 6. Day + Time CN
        m = FindEdgeMatch(CnDayTimeRegex, trimmed);
        if (m != null)
        {
            string dayToken = m.Groups["day"].Value;
            string tod = m.Groups["tod"].Value;
            if (dayToken == "今晚" || dayToken == "明晚")
            {
                tod = "晚上";
            }
            int hour, minute;
            if (TryExtractClock(m, tod, out hour, out minute))
            {
                int dayOffset = 0;
                if (dayToken.StartsWith("明")) dayOffset = 1;
                else if (dayToken == "后天") dayOffset = 2;
                DateTime dt = now.Date.AddDays(dayOffset).AddHours(hour).AddMinutes(minute);
                return BuildResult(trimmed, m, dt, ReminderSchedule.RepeatNone, now);
            }
        }

        // 7. Day + Time EN
        m = FindEdgeMatch(EnDayTimeRegex, trimmed);
        if (m != null)
        {
            string dayToken = m.Groups["day"].Value.ToLowerInvariant();
            string tod = m.Groups["tod"].Value;
            if (dayToken == "tonight")
            {
                tod = "evening";
            }
            int hour, minute;
            if (TryExtractClock(m, tod, out hour, out minute))
            {
                int dayOffset = dayToken == "tomorrow" ? 1 : 0;
                DateTime dt = now.Date.AddDays(dayOffset).AddHours(hour).AddMinutes(minute);
                return BuildResult(trimmed, m, dt, ReminderSchedule.RepeatNone, now);
            }
        }

        // 8. Bare prefix clock time (e.g., "09:30 开会" or "9am Standup")
        m = BarePrefixTimeRegex.Match(trimmed);
        if (m.Success)
        {
            int hour, minute;
            if (TryExtractClock(m, null, out hour, out minute))
            {
                DateTime dt = now.Date.AddHours(hour).AddMinutes(minute);
                if (dt <= now)
                {
                    dt = dt.AddDays(1);
                }
                return BuildResult(trimmed, m, dt, ReminderSchedule.RepeatNone, now);
            }
        }

        return res;
    }

    private static Match FindEdgeMatch(Regex regex, string input)
    {
        MatchCollection matches = regex.Matches(input);
        for (int i = 0; i < matches.Count; i++)
        {
            Match m = matches[i];
            bool atStart = m.Index == 0;
            bool atEnd = (m.Index + m.Length) == input.Length;
            if (atStart || atEnd)
            {
                return m;
            }
        }
        return null;
    }

    private static bool TryExtractClock(Match m, string todHint, out int hour, out int minute)
    {
        hour = 0;
        minute = 0;
        string ap = null;

        if (m.Groups["h1"].Success)
        {
            if (!int.TryParse(m.Groups["h1"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out hour) ||
                !int.TryParse(m.Groups["m1"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out minute))
            {
                return false;
            }
            if (m.Groups["ap1"].Success) ap = m.Groups["ap1"].Value.ToLowerInvariant();
        }
        else if (m.Groups["h2"].Success)
        {
            if (!int.TryParse(m.Groups["h2"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out hour))
            {
                return false;
            }
            minute = 0;
            ap = m.Groups["ap2"].Value.ToLowerInvariant();
        }
        else if (m.Groups["h3"].Success)
        {
            if (!int.TryParse(m.Groups["h3"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out hour))
            {
                return false;
            }
            if (m.Groups["half"].Success)
            {
                minute = 30;
            }
            else if (m.Groups["m3"].Success)
            {
                if (!int.TryParse(m.Groups["m3"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out minute))
                {
                    return false;
                }
            }
        }
        else
        {
            return false;
        }

        if (minute < 0 || minute > 59 || hour < 0 || hour > 23)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(ap))
        {
            if (hour < 1 || hour > 12) return false;
            if (ap == "pm" && hour < 12) hour += 12;
            else if (ap == "am" && hour == 12) hour = 0;
        }
        else if (!string.IsNullOrEmpty(todHint))
        {
            string lower = todHint.ToLowerInvariant();
            if ((lower == "下午" || lower == "晚上" || lower == "afternoon" || lower == "evening" || lower == "night") &&
                hour >= 1 && hour <= 11)
            {
                hour += 12;
            }
        }

        return hour >= 0 && hour <= 23;
    }

    private static DayOfWeek ParseChineseWeekday(string ch)
    {
        if (ch == "一") return DayOfWeek.Monday;
        if (ch == "二") return DayOfWeek.Tuesday;
        if (ch == "三") return DayOfWeek.Wednesday;
        if (ch == "四") return DayOfWeek.Thursday;
        if (ch == "五") return DayOfWeek.Friday;
        if (ch == "六") return DayOfWeek.Saturday;
        return DayOfWeek.Sunday;
    }

    private static DateTime TrimSeconds(DateTime dt)
    {
        return new DateTime(dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, 0, dt.Kind);
    }

    private static QuickCaptureParseResult BuildResult(
        string original,
        Match matched,
        DateTime remindAt,
        string repeat,
        DateTime now)
    {
        string before = original.Substring(0, matched.Index);
        string after = original.Substring(matched.Index + matched.Length);
        string clean = (before + " " + after).Trim();
        clean = clean.Trim(' ', ',', '，', ':', '：', '-', '—', ';', '；');
        if (string.IsNullOrWhiteSpace(clean))
        {
            clean = original;
        }

        QuickCaptureParseResult res = new QuickCaptureParseResult();
        res.CleanText = clean;
        res.HasReminder = true;
        res.RemindAt = remindAt;
        res.Repeat = ReminderSchedule.NormalizeRepeat(repeat);
        res.PreviewText = FormatPreview(remindAt, res.Repeat, now);
        return res;
    }

    public static string FormatPreview(DateTime dt, string repeat, DateTime now)
    {
        string timePart = dt.ToString("HH:mm", CultureInfo.InvariantCulture);
        string dayPart;
        if (dt.Date == now.Date)
        {
            dayPart = Lang.T("今天", "Today");
        }
        else if (dt.Date == now.Date.AddDays(1))
        {
            dayPart = Lang.T("明天", "Tomorrow");
        }
        else if (dt.Date == now.Date.AddDays(2))
        {
            dayPart = Lang.T("后天", "In 2 days");
        }
        else
        {
            dayPart = dt.ToString("MM/dd", CultureInfo.InvariantCulture);
        }

        string norm = ReminderSchedule.NormalizeRepeat(repeat);
        if (norm == ReminderSchedule.RepeatNone)
        {
            return string.Format("{0} {1} · {2}", dayPart, timePart, Lang.T("单次", "Once"));
        }
        return string.Format("{0} {1} · {2}", ReminderSchedule.GetRepeatDisplayName(norm), timePart, dayPart);
    }
}
