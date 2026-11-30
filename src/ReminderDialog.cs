using System;
using System.Drawing;
using System.Windows.Forms;

public class ReminderDialog : Form
{
    private readonly Label taskPreviewLabel;
    private readonly DateTimePicker datePicker;
    private readonly DateTimePicker timePicker;
    private readonly ComboBox repeatBox;
    private readonly Button clearButton;
    private readonly Button cancelButton;
    private readonly Button saveButton;
    private float dpiScale;

    private bool clearedField;
    private DateTime selectedDateTimeField;
    private string selectedRepeatField;

    public ReminderDialog(TaskItem task, float scale)
    {
        dpiScale = scale >= 0.5f ? scale : 1f;
        selectedRepeatField = ReminderSchedule.RepeatNone;

        AutoScaleMode = AutoScaleMode.None;
        Text = Lang.T("设置定时提醒", "Set Reminder");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(250, 249, 246);
        string uiFont = Lang.UiFontName;
        Font = new Font(uiFont, 9.5f, FontStyle.Regular);

        int pad = S(16);
        int width = Lang.IsEnglish ? S(420) : S(404);
        int innerW = width - pad * 2;
        int y = pad;

        string preview = (task != null && !string.IsNullOrWhiteSpace(task.text))
            ? task.text.Replace("\r", " ").Replace("\n", " ").Trim()
            : Lang.T("（空白待办）", "(Empty task)");

        taskPreviewLabel = new Label();
        taskPreviewLabel.Text = Lang.T("待办：", "Task: ") + preview;
        taskPreviewLabel.AutoEllipsis = true;
        taskPreviewLabel.ForeColor = Color.FromArgb(56, 52, 46);
        taskPreviewLabel.Font = new Font(uiFont, 9.5f, FontStyle.Bold);
        taskPreviewLabel.Bounds = new Rectangle(pad, y, innerW, S(22));
        Controls.Add(taskPreviewLabel);
        y += S(28);

        Label quickTitle = new Label();
        quickTitle.Text = Lang.T("快捷设定", "Quick Presets");
        quickTitle.ForeColor = Color.FromArgb(110, 104, 96);
        quickTitle.Bounds = new Rectangle(pad, y, innerW, S(18));
        Controls.Add(quickTitle);
        y += S(22);

        string[] presetLabels = Lang.IsEnglish
            ? new string[] { "+10 min", "+30 min", "+1 hour", "Next hour", "9 AM tmrw" }
            : new string[] { "10分钟后", "30分钟后", "1小时后", "下一整点", "明早 09:00" };
        int presetW = Lang.IsEnglish ? S(73) : S(70);
        int presetGap = S(5);
        for (int i = 0; i < presetLabels.Length; i++)
        {
            int idx = i;
            RoundedButton b = new RoundedButton();
            b.Text = presetLabels[i];
            b.CornerRadius96 = 6f;
            b.DpiScale = dpiScale;
            b.FillColor = Color.White;
            b.HoverColor = Color.FromArgb(244, 242, 238);
            b.PressedColor = Color.FromArgb(232, 229, 222);
            b.BorderColor = Color.FromArgb(210, 204, 194);
            b.TextColor = Color.FromArgb(52, 48, 42);
            b.DrawBorder = true;
            b.Font = new Font(uiFont, 8.5f, FontStyle.Regular);
            b.Bounds = new Rectangle(pad + i * (presetW + presetGap), y, presetW, S(28));
            b.Click += delegate { ApplyPreset(idx); };
            Controls.Add(b);
        }
        y += S(40);

        Label timeTitle = new Label();
        timeTitle.UseMnemonic = false;
        timeTitle.Text = Lang.T("提醒日期与时间", "Date & Time");
        timeTitle.ForeColor = Color.FromArgb(110, 104, 96);
        timeTitle.Bounds = new Rectangle(pad, y, innerW, S(18));
        Controls.Add(timeTitle);
        y += S(22);

        datePicker = new DateTimePicker();
        datePicker.Format = DateTimePickerFormat.Custom;
        datePicker.CustomFormat = "yyyy-MM-dd";
        datePicker.Bounds = new Rectangle(pad, y, S(178), S(26));
        Controls.Add(datePicker);

        timePicker = new DateTimePicker();
        timePicker.Format = DateTimePickerFormat.Custom;
        timePicker.CustomFormat = "HH:mm";
        timePicker.ShowUpDown = true;
        timePicker.Bounds = new Rectangle(pad + S(188), y, innerW - S(188), S(26));
        Controls.Add(timePicker);
        y += S(36);

        Label repeatTitle = new Label();
        repeatTitle.Text = Lang.T("重复规则", "Repeat");
        repeatTitle.ForeColor = Color.FromArgb(110, 104, 96);
        repeatTitle.Bounds = new Rectangle(pad, y, innerW, S(18));
        Controls.Add(repeatTitle);
        y += S(22);

        repeatBox = new ComboBox();
        repeatBox.DropDownStyle = ComboBoxStyle.DropDownList;
        repeatBox.Items.AddRange(Lang.IsEnglish
            ? new object[]
            {
                "Once",
                "Daily",
                "Weekdays (Mon–Fri)",
                "Weekly"
            }
            : new object[]
            {
                "单次提醒",
                "每天重复",
                "工作日（周一至周五）",
                "每周重复"
            });
        repeatBox.Bounds = new Rectangle(pad, y, innerW, S(28));
        Controls.Add(repeatBox);
        y += S(42);

        DateTime initialDt = DateTime.MinValue;
        bool hasExisting = task != null && ReminderSchedule.TryParseIso(task.remindAt, out initialDt);
        if (!hasExisting)
        {
            DateTime now = DateTime.Now.AddMinutes(30);
            initialDt = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
        }
        SetPickerDateTime(initialDt);

        string existingRepeat = task != null ? ReminderSchedule.NormalizeRepeat(task.remindRepeat) : ReminderSchedule.RepeatNone;
        if (existingRepeat == ReminderSchedule.RepeatDaily)
        {
            repeatBox.SelectedIndex = 1;
        }
        else if (existingRepeat == ReminderSchedule.RepeatWeekdays)
        {
            repeatBox.SelectedIndex = 2;
        }
        else if (existingRepeat == ReminderSchedule.RepeatWeekly)
        {
            repeatBox.SelectedIndex = 3;
        }
        else
        {
            repeatBox.SelectedIndex = 0;
        }

        RoundedButton clearRb = new RoundedButton();
        clearRb.Text = Lang.T("清除提醒", "Clear Reminder");
        clearRb.Enabled = hasExisting;
        clearRb.CornerRadius96 = 6f;
        clearRb.DpiScale = dpiScale;
        clearRb.FillColor = Color.White;
        clearRb.HoverColor = Color.FromArgb(254, 242, 242);
        clearRb.PressedColor = Color.FromArgb(248, 228, 228);
        clearRb.BorderColor = Color.FromArgb(214, 180, 176);
        clearRb.TextColor = Color.FromArgb(170, 56, 52);
        clearRb.DisabledBackColor = Color.FromArgb(246, 245, 242);
        clearRb.DisabledTextColor = Color.Gray;
        clearRb.DrawBorder = true;
        clearRb.Bounds = new Rectangle(pad, y, Lang.IsEnglish ? S(112) : S(86), S(30));
        clearRb.Click += delegate
        {
            clearedField = true;
            DialogResult = DialogResult.OK;
            Close();
        };
        clearButton = clearRb;
        Controls.Add(clearButton);

        RoundedButton saveRb = new RoundedButton();
        saveRb.Text = Lang.T("保存", "Save");
        saveRb.CornerRadius96 = 6f;
        saveRb.DpiScale = dpiScale;
        saveRb.FillColor = Color.FromArgb(62, 108, 176);
        saveRb.HoverColor = Color.FromArgb(50, 92, 156);
        saveRb.PressedColor = Color.FromArgb(40, 76, 132);
        saveRb.TextColor = Color.White;
        saveRb.DrawBorder = false;
        saveRb.Bounds = new Rectangle(width - pad - S(76), y, S(76), S(30));
        saveRb.Click += delegate
        {
            DateTime d = datePicker.Value;
            DateTime t = timePicker.Value;
            selectedDateTimeField = new DateTime(d.Year, d.Month, d.Day, t.Hour, t.Minute, 0);
            selectedRepeatField = GetSelectedRepeatValue();
            clearedField = false;
            DialogResult = DialogResult.OK;
            Close();
        };
        saveButton = saveRb;
        Controls.Add(saveButton);

        RoundedButton cancelRb = new RoundedButton();
        cancelRb.Text = Lang.T("取消", "Cancel");
        cancelRb.CornerRadius96 = 6f;
        cancelRb.DpiScale = dpiScale;
        cancelRb.FillColor = Color.White;
        cancelRb.HoverColor = Color.FromArgb(244, 242, 238);
        cancelRb.PressedColor = Color.FromArgb(232, 229, 222);
        cancelRb.BorderColor = Color.FromArgb(204, 198, 188);
        cancelRb.TextColor = Color.FromArgb(56, 52, 46);
        cancelRb.DrawBorder = true;
        cancelRb.Bounds = new Rectangle(width - pad - S(76) - S(8) - S(74), y, S(74), S(30));
        cancelRb.Click += delegate
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };
        cancelButton = cancelRb;
        Controls.Add(cancelButton);

        AcceptButton = saveButton;
        CancelButton = cancelButton;
        ClientSize = new Size(width, y + S(30) + pad);
    }

    public bool Cleared
    {
        get { return clearedField; }
    }

    public DateTime SelectedDateTime
    {
        get { return selectedDateTimeField; }
    }

    public string SelectedRepeat
    {
        get { return selectedRepeatField; }
    }

    private int S(int px96)
    {
        return DpiHelper.Scale(px96, dpiScale);
    }

    private void SetPickerDateTime(DateTime dt)
    {
        datePicker.Value = dt.Date;
        timePicker.Value = new DateTime(dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, 0);
    }

    private void ApplyPreset(int index)
    {
        DateTime now = DateTime.Now;
        DateTime target;
        if (index == 0)
        {
            target = now.AddMinutes(10);
        }
        else if (index == 1)
        {
            target = now.AddMinutes(30);
        }
        else if (index == 2)
        {
            target = now.AddHours(1);
        }
        else if (index == 3)
        {
            DateTime hour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0).AddHours(1);
            target = hour;
        }
        else
        {
            DateTime tomorrow = now.Date.AddDays(1);
            target = new DateTime(tomorrow.Year, tomorrow.Month, tomorrow.Day, 9, 0, 0);
        }
        SetPickerDateTime(new DateTime(target.Year, target.Month, target.Day, target.Hour, target.Minute, 0));
    }

    private string GetSelectedRepeatValue()
    {
        if (repeatBox.SelectedIndex == 1)
        {
            return ReminderSchedule.RepeatDaily;
        }
        if (repeatBox.SelectedIndex == 2)
        {
            return ReminderSchedule.RepeatWeekdays;
        }
        if (repeatBox.SelectedIndex == 3)
        {
            return ReminderSchedule.RepeatWeekly;
        }
        return ReminderSchedule.RepeatNone;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == DpiHelper.WM_DPICHANGED)
        {
            base.WndProc(ref m);
            float nextScale = DpiHelper.ExtractNewDpiFromMessage(m) / 96f;
            if (nextScale >= 0.5f)
            {
                dpiScale = nextScale;
            }
            return;
        }
        base.WndProc(ref m);
    }
}

public class TimerConfigDialog : Form
{
    private readonly NumericUpDown firstInput;
    private readonly NumericUpDown secondInput;
    private readonly bool isPomodoro;
    private float dpiScale;

    private TimerConfigDialog(bool pomodoroMode, int val1, int val2, float scale)
    {
        isPomodoro = pomodoroMode;
        dpiScale = scale >= 0.5f ? scale : 1f;

        AutoScaleMode = AutoScaleMode.None;
        Text = pomodoroMode
            ? Lang.T("设置番茄钟周期", "Pomodoro Settings")
            : Lang.T("自定义倒计时", "Custom Countdown");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(250, 249, 246);
        Font = new Font(Lang.UiFontName, 9.5f, FontStyle.Regular);

        int pad = S(16);
        int width = Lang.IsEnglish ? S(300) : S(268);
        int labelW = Lang.IsEnglish ? S(156) : S(130);
        int inputX = pad + labelW + S(8);
        int inputW = width - pad - inputX;
        int y = pad;

        Label lbl1 = new Label();
        lbl1.Text = pomodoroMode
            ? Lang.T("专注时长（分钟）", "Focus duration (min)")
            : Lang.T("小时（0-23）", "Hours (0–23)");
        lbl1.ForeColor = Color.FromArgb(62, 56, 49);
        lbl1.Bounds = new Rectangle(pad, y, labelW, S(24));
        lbl1.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(lbl1);

        firstInput = new NumericUpDown();
        firstInput.Minimum = pomodoroMode ? 1 : 0;
        firstInput.Maximum = pomodoroMode ? 180 : 23;
        firstInput.Value = Math.Max((int)firstInput.Minimum, Math.Min((int)firstInput.Maximum, val1));
        firstInput.Bounds = new Rectangle(inputX, y, inputW, S(26));
        Controls.Add(firstInput);
        y += S(36);

        Label lbl2 = new Label();
        lbl2.Text = pomodoroMode
            ? Lang.T("休息时长（分钟）", "Break duration (min)")
            : Lang.T("分钟（0-59）", "Minutes (0–59)");
        lbl2.ForeColor = Color.FromArgb(62, 56, 49);
        lbl2.Bounds = new Rectangle(pad, y, labelW, S(24));
        lbl2.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(lbl2);

        secondInput = new NumericUpDown();
        secondInput.Minimum = pomodoroMode ? 1 : 0;
        secondInput.Maximum = pomodoroMode ? 60 : 59;
        secondInput.Value = Math.Max((int)secondInput.Minimum, Math.Min((int)secondInput.Maximum, val2));
        secondInput.Bounds = new Rectangle(inputX, y, inputW, S(26));
        Controls.Add(secondInput);
        y += S(42);

        RoundedButton okBtn = new RoundedButton();
        okBtn.Text = Lang.T("确定", "OK");
        okBtn.CornerRadius96 = 6f;
        okBtn.DpiScale = dpiScale;
        okBtn.FillColor = Color.FromArgb(62, 108, 176);
        okBtn.HoverColor = Color.FromArgb(50, 92, 156);
        okBtn.PressedColor = Color.FromArgb(40, 76, 132);
        okBtn.TextColor = Color.White;
        okBtn.DrawBorder = false;
        okBtn.Bounds = new Rectangle(width - pad - S(72), y, S(72), S(28));
        okBtn.Click += delegate
        {
            if (!isPomodoro && ((int)firstInput.Value * 60 + (int)secondInput.Value) <= 0)
            {
                MessageBox.Show(
                    this,
                    Lang.T("倒计时总时长至少为 1 分钟。", "Total countdown must be at least 1 minute."),
                    Lang.T("提示", "Notice"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(okBtn);

        RoundedButton cancelBtn = new RoundedButton();
        cancelBtn.Text = Lang.T("取消", "Cancel");
        cancelBtn.CornerRadius96 = 6f;
        cancelBtn.DpiScale = dpiScale;
        cancelBtn.FillColor = Color.White;
        cancelBtn.HoverColor = Color.FromArgb(244, 242, 238);
        cancelBtn.PressedColor = Color.FromArgb(232, 229, 222);
        cancelBtn.BorderColor = Color.FromArgb(204, 198, 188);
        cancelBtn.TextColor = Color.FromArgb(56, 52, 46);
        cancelBtn.DrawBorder = true;
        cancelBtn.Bounds = new Rectangle(width - pad - S(72) - S(8) - S(72), y, S(72), S(28));
        cancelBtn.Click += delegate
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };
        Controls.Add(cancelBtn);

        AcceptButton = okBtn;
        CancelButton = cancelBtn;
        ClientSize = new Size(width, y + S(28) + pad);
    }

    private int S(int px96)
    {
        return DpiHelper.Scale(px96, dpiScale);
    }

    public static bool ShowCountdownDialog(IWin32Window owner, int currentMinutes, float scale, out int newMinutes)
    {
        newMinutes = currentMinutes;
        int clamped = Math.Max(1, Math.Min(1440, currentMinutes));
        int hrs = Math.Min(23, clamped / 60);
        int mins = clamped % 60;
        using (TimerConfigDialog dlg = new TimerConfigDialog(false, hrs, mins, scale))
        {
            if (dlg.ShowDialog(owner) == DialogResult.OK)
            {
                newMinutes = Math.Max(1, Math.Min(1440, (int)dlg.firstInput.Value * 60 + (int)dlg.secondInput.Value));
                return true;
            }
        }
        return false;
    }

    public static bool ShowPomodoroDialog(IWin32Window owner, int focusMinutes, int breakMinutes, float scale, out int newFocus, out int newBreak)
    {
        newFocus = focusMinutes;
        newBreak = breakMinutes;
        using (TimerConfigDialog dlg = new TimerConfigDialog(true, focusMinutes, breakMinutes, scale))
        {
            if (dlg.ShowDialog(owner) == DialogResult.OK)
            {
                newFocus = (int)dlg.firstInput.Value;
                newBreak = (int)dlg.secondInput.Value;
                return true;
            }
        }
        return false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == DpiHelper.WM_DPICHANGED)
        {
            base.WndProc(ref m);
            float nextScale = DpiHelper.ExtractNewDpiFromMessage(m) / 96f;
            if (nextScale >= 0.5f)
            {
                dpiScale = nextScale;
            }
            return;
        }
        base.WndProc(ref m);
    }
}
