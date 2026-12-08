using System;
using System.Collections.Generic;
using System.Drawing;

public class TaskItem
{
    private string textField;
    private bool doneField;
    private string remindAtField;
    private string remindRepeatField;
    private string lastRemindedAtField;

    public string text
    {
        get { return textField; }
        set { textField = value; }
    }

    public bool done
    {
        get { return doneField; }
        set { doneField = value; }
    }

    public string remindAt
    {
        get { return remindAtField; }
        set { remindAtField = value; }
    }

    public string remindRepeat
    {
        get { return remindRepeatField; }
        set { remindRepeatField = value; }
    }

    public string lastRemindedAt
    {
        get { return lastRemindedAtField; }
        set { lastRemindedAtField = value; }
    }
}

public class Note
{
    private string idField;
    private string createdAtField;
    private string titleField;
    private string colorField;
    private string fontFamilyField;
    private double xField;
    private double yField;
    private int widthField;
    private bool pinnedField;
    private bool closedField;
    private string closedAtField;
    private bool collapsedField;
    private double overlayOpacityField;
    private string overlayContrastField;
    private bool timerVisibleField;
    private string timerModeField;
    private int timerMinutesField;
    private int pomodoroFocusMinutesField;
    private int pomodoroBreakMinutesField;
    private List<TaskItem> tasksField;
    private string imagePathField;
    private int imageWidthField;
    private int imageHeightField;
    private double imageScaleField;

    public string id
    {
        get { return idField; }
        set { idField = value; }
    }

    public string createdAt
    {
        get { return createdAtField; }
        set { createdAtField = value; }
    }

    public string title
    {
        get { return titleField; }
        set { titleField = value; }
    }

    public string color
    {
        get { return colorField; }
        set { colorField = value; }
    }

    public string fontFamily
    {
        get { return fontFamilyField; }
        set { fontFamilyField = value; }
    }

    public double x
    {
        get { return xField; }
        set { xField = value; }
    }

    public double y
    {
        get { return yField; }
        set { yField = value; }
    }

    public int width
    {
        get { return widthField; }
        set { widthField = value; }
    }

    public bool pinned
    {
        get { return pinnedField; }
        set { pinnedField = value; }
    }

    public bool closed
    {
        get { return closedField; }
        set { closedField = value; }
    }

    public string closedAt
    {
        get { return closedAtField; }
        set { closedAtField = value; }
    }

    public bool collapsed
    {
        get { return collapsedField; }
        set { collapsedField = value; }
    }

    public double overlayOpacity
    {
        get { return overlayOpacityField; }
        set { overlayOpacityField = value; }
    }

    public string overlayContrast
    {
        get { return overlayContrastField; }
        set { overlayContrastField = value; }
    }

    public bool timerVisible
    {
        get { return timerVisibleField; }
        set { timerVisibleField = value; }
    }

    public string timerMode
    {
        get { return timerModeField; }
        set { timerModeField = value; }
    }

    public int timerMinutes
    {
        get { return timerMinutesField; }
        set { timerMinutesField = value; }
    }

    public int pomodoroFocusMinutes
    {
        get { return pomodoroFocusMinutesField; }
        set { pomodoroFocusMinutesField = value; }
    }

    public int pomodoroBreakMinutes
    {
        get { return pomodoroBreakMinutesField; }
        set { pomodoroBreakMinutesField = value; }
    }

    public List<TaskItem> tasks
    {
        get { return tasksField; }
        set { tasksField = value; }
    }

    public string imagePath
    {
        get { return imagePathField; }
        set { imagePathField = value; }
    }

    public int imageWidth
    {
        get { return imageWidthField; }
        set { imageWidthField = value; }
    }

    public int imageHeight
    {
        get { return imageHeightField; }
        set { imageHeightField = value; }
    }

    public double imageScale
    {
        get { return imageScaleField; }
        set { imageScaleField = value; }
    }

    public bool IsImageNote()
    {
        return !string.IsNullOrWhiteSpace(imagePathField);
    }
}

public class OverlayTaskLayout
{
    public string Text { get; set; }
    public bool Done { get; set; }
    public Rectangle CheckBounds { get; set; }
    public Rectangle TextBounds { get; set; }
    public string ReminderBadge { get; set; }
    public bool ReminderOverdue { get; set; }
    public Rectangle ReminderBounds { get; set; }
}

public class AppSettings
{
    private bool muteRemindersField;
    private string defaultColorField;
    private string defaultFontFamilyField;
    private bool hotkeyDisabledField;
    private int hotkeyModifiersField;
    private int hotkeyKeyField;
    private string customDataDirField;
    private bool hoverFadeDisabledField;
    private string languageField;
    private bool quickCaptureDisabledField;
    private int quickCaptureModifiersField;
    private int quickCaptureKeyField;
    private string lastQuickCaptureNoteIdField;
    private bool pinImageDisabledField;
    private int pinImageModifiersField;
    private int pinImageKeyField;
    private bool keepTransparentOnReopenField;

    public bool muteReminders
    {
        get { return muteRemindersField; }
        set { muteRemindersField = value; }
    }

    public string defaultColor
    {
        get { return defaultColorField; }
        set { defaultColorField = value; }
    }

    public string defaultFontFamily
    {
        get { return defaultFontFamilyField; }
        set { defaultFontFamilyField = value; }
    }

    public bool hotkeyDisabled
    {
        get { return hotkeyDisabledField; }
        set { hotkeyDisabledField = value; }
    }

    public int hotkeyModifiers
    {
        get { return hotkeyModifiersField; }
        set { hotkeyModifiersField = value; }
    }

    public int hotkeyKey
    {
        get { return hotkeyKeyField; }
        set { hotkeyKeyField = value; }
    }

    public string customDataDir
    {
        get { return customDataDirField; }
        set { customDataDirField = value; }
    }

    public bool hoverFadeDisabled
    {
        get { return hoverFadeDisabledField; }
        set { hoverFadeDisabledField = value; }
    }

    public string language
    {
        get { return languageField; }
        set { languageField = value; }
    }

    public bool quickCaptureDisabled
    {
        get { return quickCaptureDisabledField; }
        set { quickCaptureDisabledField = value; }
    }

    public int quickCaptureModifiers
    {
        get { return quickCaptureModifiersField; }
        set { quickCaptureModifiersField = value; }
    }

    public int quickCaptureKey
    {
        get { return quickCaptureKeyField; }
        set { quickCaptureKeyField = value; }
    }

    public string lastQuickCaptureNoteId
    {
        get { return lastQuickCaptureNoteIdField; }
        set { lastQuickCaptureNoteIdField = value; }
    }

    public bool pinImageDisabled
    {
        get { return pinImageDisabledField; }
        set { pinImageDisabledField = value; }
    }

    public int pinImageModifiers
    {
        get { return pinImageModifiersField; }
        set { pinImageModifiersField = value; }
    }

    public int pinImageKey
    {
        get { return pinImageKeyField; }
        set { pinImageKeyField = value; }
    }

    public bool keepTransparentOnReopen
    {
        get { return keepTransparentOnReopenField; }
        set { keepTransparentOnReopenField = value; }
    }
}

public class ImportResult
{
    public int AddedCount { get; set; }
    public int SkippedCount { get; set; }
}

public class ArchiveSnapshotInfo
{
    public string FilePath { get; set; }
    public DateTime Timestamp { get; set; }
    public string DisplayLabel { get; set; }
    public List<Note> Notes { get; set; }
    public string ParseError { get; set; }
}
