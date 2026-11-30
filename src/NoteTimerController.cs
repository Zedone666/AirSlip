using System;
using System.Globalization;

public enum TimerTickEvent
{
    None = 0,
    CountdownFinished = 1,
    PomodoroFocusFinished = 2,
    PomodoroBreakFinished = 3
}

public class NoteTimerController
{
    public const string ModeCountdown = "countdown";
    public const string ModeStopwatch = "stopwatch";
    public const string ModePomodoro = "pomodoro";

    private string mode;
    private bool running;
    private int remainingSeconds;
    private int elapsedSeconds;
    private int countdownMinutes;
    private int pomodoroFocusMinutes;
    private int pomodoroBreakMinutes;
    private bool isPomodoroBreak;
    private int completedPomodoroCycles;

    public NoteTimerController()
    {
        mode = ModeCountdown;
        countdownMinutes = 25;
        pomodoroFocusMinutes = 25;
        pomodoroBreakMinutes = 5;
        remainingSeconds = countdownMinutes * 60;
    }

    public string Mode
    {
        get { return mode; }
    }

    public bool Running
    {
        get { return running; }
    }

    public int RemainingSeconds
    {
        get { return remainingSeconds; }
    }

    public int ElapsedSeconds
    {
        get { return elapsedSeconds; }
    }

    public int CountdownMinutes
    {
        get { return countdownMinutes; }
    }

    public int PomodoroFocusMinutes
    {
        get { return pomodoroFocusMinutes; }
    }

    public int PomodoroBreakMinutes
    {
        get { return pomodoroBreakMinutes; }
    }

    public bool IsPomodoroBreak
    {
        get { return isPomodoroBreak; }
    }

    public int CompletedPomodoroCycles
    {
        get { return completedPomodoroCycles; }
    }

    public void LoadFromNote(Note note)
    {
        running = false;
        isPomodoroBreak = false;
        elapsedSeconds = 0;

        if (note == null)
        {
            mode = ModeCountdown;
            countdownMinutes = 25;
            pomodoroFocusMinutes = 25;
            pomodoroBreakMinutes = 5;
            remainingSeconds = countdownMinutes * 60;
            return;
        }

        NotesStore.NormalizeOptionalFields(note);
        mode = note.timerMode;
        countdownMinutes = note.timerMinutes;
        pomodoroFocusMinutes = note.pomodoroFocusMinutes;
        pomodoroBreakMinutes = note.pomodoroBreakMinutes;

        if (mode == ModePomodoro)
        {
            remainingSeconds = pomodoroFocusMinutes * 60;
        }
        else if (mode == ModeStopwatch)
        {
            remainingSeconds = 0;
        }
        else
        {
            mode = ModeCountdown;
            remainingSeconds = countdownMinutes * 60;
        }
    }

    public void SaveToNote(Note note)
    {
        if (note == null)
        {
            return;
        }
        note.timerMode = mode;
        note.timerMinutes = countdownMinutes;
        note.pomodoroFocusMinutes = pomodoroFocusMinutes;
        note.pomodoroBreakMinutes = pomodoroBreakMinutes;
    }

    public void SetMode(string newMode)
    {
        if (newMode != ModeCountdown && newMode != ModeStopwatch && newMode != ModePomodoro)
        {
            newMode = ModeCountdown;
        }
        mode = newMode;
        Reset();
    }

    public void SetCountdownMinutes(int minutes)
    {
        int clamped = Math.Max(1, Math.Min(1440, minutes));
        countdownMinutes = clamped;
        if (mode == ModeCountdown && !running)
        {
            remainingSeconds = countdownMinutes * 60;
        }
    }

    public void SetPomodoroConfig(int focusMinutes, int breakMinutes)
    {
        pomodoroFocusMinutes = Math.Max(1, Math.Min(180, focusMinutes));
        pomodoroBreakMinutes = Math.Max(1, Math.Min(60, breakMinutes));
        if (mode == ModePomodoro && !running)
        {
            isPomodoroBreak = false;
            remainingSeconds = pomodoroFocusMinutes * 60;
        }
    }

    public void Start()
    {
        if (mode == ModeCountdown && remainingSeconds <= 0)
        {
            remainingSeconds = countdownMinutes * 60;
        }
        else if (mode == ModePomodoro && remainingSeconds <= 0)
        {
            remainingSeconds = (isPomodoroBreak ? pomodoroBreakMinutes : pomodoroFocusMinutes) * 60;
        }
        running = true;
    }

    public void Pause()
    {
        running = false;
    }

    public void ToggleRun()
    {
        if (running)
        {
            Pause();
        }
        else
        {
            Start();
        }
    }

    public void Reset()
    {
        running = false;
        isPomodoroBreak = false;
        elapsedSeconds = 0;
        if (mode == ModePomodoro)
        {
            remainingSeconds = pomodoroFocusMinutes * 60;
        }
        else if (mode == ModeStopwatch)
        {
            remainingSeconds = 0;
        }
        else
        {
            remainingSeconds = countdownMinutes * 60;
        }
    }

    public void StartExtraCountdown(int minutes)
    {
        int clamped = Math.Max(1, Math.Min(1440, minutes));
        mode = ModeCountdown;
        countdownMinutes = clamped;
        remainingSeconds = clamped * 60;
        isPomodoroBreak = false;
        running = true;
    }

    public void SkipPomodoroPhase()
    {
        if (mode != ModePomodoro)
        {
            return;
        }
        isPomodoroBreak = !isPomodoroBreak;
        remainingSeconds = (isPomodoroBreak ? pomodoroBreakMinutes : pomodoroFocusMinutes) * 60;
        running = true;
    }

    public TimerTickEvent StepSecond()
    {
        if (!running)
        {
            return TimerTickEvent.None;
        }

        if (mode == ModeStopwatch)
        {
            elapsedSeconds++;
            return TimerTickEvent.None;
        }

        if (mode == ModePomodoro)
        {
            remainingSeconds--;
            if (remainingSeconds <= 0)
            {
                if (!isPomodoroBreak)
                {
                    completedPomodoroCycles++;
                    isPomodoroBreak = true;
                    remainingSeconds = pomodoroBreakMinutes * 60;
                    running = true;
                    return TimerTickEvent.PomodoroFocusFinished;
                }
                else
                {
                    isPomodoroBreak = false;
                    remainingSeconds = pomodoroFocusMinutes * 60;
                    running = true;
                    return TimerTickEvent.PomodoroBreakFinished;
                }
            }
            return TimerTickEvent.None;
        }

        remainingSeconds--;
        if (remainingSeconds <= 0)
        {
            remainingSeconds = 0;
            running = false;
            return TimerTickEvent.CountdownFinished;
        }
        return TimerTickEvent.None;
    }

    public string FormatClock()
    {
        int seconds = mode == ModeStopwatch ? elapsedSeconds : remainingSeconds;
        if (seconds < 0)
        {
            seconds = 0;
        }
        int hours = seconds / 3600;
        int minutes = (seconds % 3600) / 60;
        int secs = seconds % 60;
        if (hours > 0)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", hours, minutes, secs);
        }
        return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", minutes, secs);
    }

    public string FormatModeLabel()
    {
        if (mode == ModePomodoro)
        {
            return Lang.T("番茄", "Pomo");
        }
        if (mode == ModeStopwatch)
        {
            return Lang.T("正计时", "Watch");
        }
        return Lang.T("倒计时", "Timer");
    }

    public string FormatBarText(bool compact)
    {
        string clock = FormatClock();
        if (mode == ModePomodoro && !compact)
        {
            return (isPomodoroBreak ? Lang.T("休息 ", "Break ") : Lang.T("专注 ", "Focus ")) + clock;
        }
        return clock;
    }

    public string FormatOverlayText()
    {
        string clock = FormatClock();
        if (mode == ModePomodoro)
        {
            return (isPomodoroBreak ? Lang.T("休息 ", "Break ") : Lang.T("专注 ", "Focus ")) + clock;
        }
        if (mode == ModeStopwatch)
        {
            return Lang.T("正计时 ", "Stopwatch ") + clock;
        }
        return Lang.T("倒计时 ", "Timer ") + clock;
    }
}
