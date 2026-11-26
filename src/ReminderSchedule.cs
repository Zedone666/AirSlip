using System;
using System.Globalization;

public enum ReminderEvalResult
{
    None = 0,
    FireDue = 1,
    SilentRollForward = 2,
    SilentExpire = 3
}

public static class ReminderSchedule
{
    public const string RepeatNone = "none";
    public const string RepeatDaily = "daily";
    public const string RepeatWeekdays = "weekdays";
    public const string RepeatWeekly = "weekly";

    public static string NormalizeRepeat(string repeat)
    {
        if (repeat == RepeatDaily || repeat == RepeatWeekdays || repeat == RepeatWeekly)
        {
            return repeat;
        }
        return RepeatNone;
    }

    public static string GetRepeatDisplayName(string repeat)
    {
        string norm = NormalizeRepeat(repeat);
        if (norm == RepeatDaily)
        {
            return "每天";
        }
        if (norm == RepeatWeekdays)
        {
            return "工作日";
        }
        if (norm == RepeatWeekly)
        {
            return "每周";
        }
        return "单次";
    }

    public static string FormatIso(DateTime localDt)
    {
        return localDt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
    }

    public static bool TryParseIso(string iso, out DateTime localDt)
    {
        localDt = DateTime.MinValue;
        if (string.IsNullOrWhiteSpace(iso))
        {
            return false;
        }
        return DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out localDt);
    }

    public static DateTime ComputeNextOccurrence(DateTime scheduled, string repeat, DateTime after)
    {
        string norm = NormalizeRepeat(repeat);
        if (norm == RepeatNone)
        {
            return DateTime.MinValue;
        }

        DateTime next = scheduled;
        if (norm == RepeatDaily)
        {
            while (next <= after)
            {
                next = next.AddDays(1);
            }
            return next;
        }

        if (norm == RepeatWeekdays)
        {
            while (next <= after || next.DayOfWeek == DayOfWeek.Saturday || next.DayOfWeek == DayOfWeek.Sunday)
            {
                next = next.AddDays(1);
            }
            return next;
        }

        if (norm == RepeatWeekly)
        {
            while (next <= after)
            {
                next = next.AddDays(7);
            }
            return next;
        }

        return DateTime.MinValue;
    }

    public static ReminderEvalResult EvaluateAndAdvance(
        TaskItem task,
        DateTime now,
        bool startupCatchup,
        out DateTime firedScheduledTime)
    {
        firedScheduledTime = DateTime.MinValue;
        if (task == null || task.done || string.IsNullOrWhiteSpace(task.remindAt))
        {
            return ReminderEvalResult.None;
        }

        DateTime scheduled;
        if (!TryParseIso(task.remindAt, out scheduled))
        {
            return ReminderEvalResult.None;
        }

        if (scheduled > now)
        {
            return ReminderEvalResult.None;
        }

        string repeat = NormalizeRepeat(task.remindRepeat);
        if (string.Equals(task.lastRemindedAt, task.remindAt, StringComparison.Ordinal))
        {
            if (repeat != RepeatNone)
            {
                DateTime next = ComputeNextOccurrence(scheduled, repeat, now);
                task.remindAt = FormatIso(next);
                task.lastRemindedAt = null;
                return ReminderEvalResult.SilentRollForward;
            }
            return ReminderEvalResult.None;
        }

        TimeSpan age = now - scheduled;
        if (startupCatchup && age > TimeSpan.FromHours(24))
        {
            if (repeat != RepeatNone)
            {
                DateTime next = ComputeNextOccurrence(scheduled, repeat, now);
                task.remindAt = FormatIso(next);
                task.lastRemindedAt = null;
                return ReminderEvalResult.SilentRollForward;
            }
            task.lastRemindedAt = task.remindAt;
            return ReminderEvalResult.SilentExpire;
        }

        firedScheduledTime = scheduled;
        if (repeat != RepeatNone)
        {
            task.lastRemindedAt = task.remindAt;
            DateTime next = ComputeNextOccurrence(scheduled, repeat, now);
            task.remindAt = FormatIso(next);
            task.lastRemindedAt = null;
        }
        else
        {
            task.lastRemindedAt = task.remindAt;
        }
        return ReminderEvalResult.FireDue;
    }

    public static bool IsOverdue(TaskItem task, DateTime now)
    {
        if (task == null || task.done || string.IsNullOrWhiteSpace(task.remindAt))
        {
            return false;
        }
        DateTime scheduled;
        if (!TryParseIso(task.remindAt, out scheduled))
        {
            return false;
        }
        return scheduled <= now && NormalizeRepeat(task.remindRepeat) == RepeatNone;
    }

    public static string FormatBadge(TaskItem task, DateTime now)
    {
        if (task == null || string.IsNullOrWhiteSpace(task.remindAt))
        {
            return string.Empty;
        }
        DateTime scheduled;
        if (!TryParseIso(task.remindAt, out scheduled))
        {
            return string.Empty;
        }

        string repeat = NormalizeRepeat(task.remindRepeat);
        string timeStr = scheduled.ToString("HH:mm", CultureInfo.InvariantCulture);

        if (repeat == RepeatDaily)
        {
            return "● 每天 " + timeStr;
        }
        if (repeat == RepeatWeekdays)
        {
            return "● 工作日 " + timeStr;
        }
        if (repeat == RepeatWeekly)
        {
            return "● 每周" + ChineseWeekday(scheduled.DayOfWeek) + " " + timeStr;
        }

        if (!task.done && scheduled <= now)
        {
            if (scheduled.Date == now.Date)
            {
                return "● 已过期 " + timeStr;
            }
            return "● 已过期 " + scheduled.ToString("MM/dd HH:mm", CultureInfo.InvariantCulture);
        }

        if (scheduled.Date == now.Date)
        {
            return "● 今天 " + timeStr;
        }
        if (scheduled.Date == now.Date.AddDays(1))
        {
            return "● 明天 " + timeStr;
        }
        return "● " + scheduled.ToString("MM/dd HH:mm", CultureInfo.InvariantCulture);
    }

    private static string ChineseWeekday(DayOfWeek day)
    {
        switch (day)
        {
            case DayOfWeek.Monday: return "一";
            case DayOfWeek.Tuesday: return "二";
            case DayOfWeek.Wednesday: return "三";
            case DayOfWeek.Thursday: return "四";
            case DayOfWeek.Friday: return "五";
            case DayOfWeek.Saturday: return "六";
            case DayOfWeek.Sunday: return "日";
            default: return "";
        }
    }
}
