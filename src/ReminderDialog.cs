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
        Text = "设置定时提醒";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(250, 249, 246);
        Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);

        int pad = S(16);
        int width = S(356);
        int innerW = width - pad * 2;
        int y = pad;

        string preview = (task != null && !string.IsNullOrWhiteSpace(task.text))
            ? task.text.Replace("\r", " ").Replace("\n", " ").Trim()
            : "（空白待办）";

        taskPreviewLabel = new Label();
        taskPreviewLabel.Text = "待办：" + preview;
        taskPreviewLabel.AutoEllipsis = true;
        taskPreviewLabel.ForeColor = Color.FromArgb(56, 52, 46);
        taskPreviewLabel.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
        taskPreviewLabel.Bounds = new Rectangle(pad, y, innerW, S(22));
        Controls.Add(taskPreviewLabel);
        y += S(28);

        Label quickTitle = new Label();
        quickTitle.Text = "快捷设定";
        quickTitle.ForeColor = Color.FromArgb(110, 104, 96);
        quickTitle.Bounds = new Rectangle(pad, y, innerW, S(18));
        Controls.Add(quickTitle);
        y += S(22);

        FlowLayoutPanel presets = new FlowLayoutPanel();
        presets.Bounds = new Rectangle(pad, y, innerW, S(30));
        presets.WrapContents = false;
        presets.Margin = Padding.Empty;
        presets.Padding = Padding.Empty;

        string[] presetLabels = new string[] { "10分钟后", "30分钟后", "1小时后", "下一整点", "明早09:00" };
        for (int i = 0; i < presetLabels.Length; i++)
        {
            int idx = i;
            Button b = new Button();
            b.Text = presetLabels[i];
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(214, 208, 198);
            b.FlatAppearance.BorderSize = 1;
            b.BackColor = Color.White;
            b.ForeColor = Color.FromArgb(52, 48, 42);
            b.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            b.Size = new Size(S(62), S(26));
            b.Margin = new Padding(0, 0, S(3), 0);
            b.Cursor = Cursors.Hand;
            b.Click += delegate { ApplyPreset(idx); };
            presets.Controls.Add(b);
        }
        Controls.Add(presets);
        y += S(38);

        Label timeTitle = new Label();
        timeTitle.Text = "提醒日期与时间";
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
        repeatTitle.Text = "重复规则";
        repeatTitle.ForeColor = Color.FromArgb(110, 104, 96);
        repeatTitle.Bounds = new Rectangle(pad, y, innerW, S(18));
        Controls.Add(repeatTitle);
        y += S(22);

        repeatBox = new ComboBox();
        repeatBox.DropDownStyle = ComboBoxStyle.DropDownList;
        repeatBox.Items.AddRange(new object[]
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

        clearButton = new Button();
        clearButton.Text = "清除提醒";
        clearButton.Enabled = hasExisting;
        clearButton.FlatStyle = FlatStyle.Flat;
        clearButton.FlatAppearance.BorderColor = Color.FromArgb(214, 180, 176);
        clearButton.ForeColor = hasExisting ? Color.FromArgb(170, 56, 52) : Color.Gray;
        clearButton.BackColor = Color.White;
        clearButton.Bounds = new Rectangle(pad, y, S(86), S(30));
        clearButton.Cursor = Cursors.Hand;
        clearButton.Click += delegate
        {
            clearedField = true;
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(clearButton);

        saveButton = new Button();
        saveButton.Text = "保存";
        saveButton.FlatStyle = FlatStyle.Flat;
        saveButton.FlatAppearance.BorderSize = 0;
        saveButton.BackColor = Color.FromArgb(62, 108, 176);
        saveButton.ForeColor = Color.White;
        saveButton.Bounds = new Rectangle(width - pad - S(76), y, S(76), S(30));
        saveButton.Cursor = Cursors.Hand;
        saveButton.Click += delegate
        {
            DateTime d = datePicker.Value;
            DateTime t = timePicker.Value;
            selectedDateTimeField = new DateTime(d.Year, d.Month, d.Day, t.Hour, t.Minute, 0);
            selectedRepeatField = GetSelectedRepeatValue();
            clearedField = false;
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(saveButton);

        cancelButton = new Button();
        cancelButton.Text = "取消";
        cancelButton.FlatStyle = FlatStyle.Flat;
        cancelButton.FlatAppearance.BorderColor = Color.FromArgb(204, 198, 188);
        cancelButton.BackColor = Color.White;
        cancelButton.ForeColor = Color.FromArgb(56, 52, 46);
        cancelButton.Bounds = new Rectangle(width - pad - S(76) - S(8) - S(72), y, S(72), S(30));
        cancelButton.Cursor = Cursors.Hand;
        cancelButton.Click += delegate
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };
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
        Text = pomodoroMode ? "设置番茄钟周期" : "自定义倒计时";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(250, 249, 246);
        Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);

        int pad = S(16);
        int width = S(268);
        int y = pad;

        Label lbl1 = new Label();
        lbl1.Text = pomodoroMode ? "专注时长（分钟）" : "小时（0-23）";
        lbl1.ForeColor = Color.FromArgb(62, 56, 49);
        lbl1.Bounds = new Rectangle(pad, y, S(130), S(24));
        lbl1.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(lbl1);

        firstInput = new NumericUpDown();
        firstInput.Minimum = pomodoroMode ? 1 : 0;
        firstInput.Maximum = pomodoroMode ? 180 : 23;
        firstInput.Value = Math.Max((int)firstInput.Minimum, Math.Min((int)firstInput.Maximum, val1));
        firstInput.Bounds = new Rectangle(pad + S(138), y, S(98), S(26));
        Controls.Add(firstInput);
        y += S(36);

        Label lbl2 = new Label();
        lbl2.Text = pomodoroMode ? "休息时长（分钟）" : "分钟（0-59）";
        lbl2.ForeColor = Color.FromArgb(62, 56, 49);
        lbl2.Bounds = new Rectangle(pad, y, S(130), S(24));
        lbl2.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(lbl2);

        secondInput = new NumericUpDown();
        secondInput.Minimum = pomodoroMode ? 1 : 0;
        secondInput.Maximum = pomodoroMode ? 60 : 59;
        secondInput.Value = Math.Max((int)secondInput.Minimum, Math.Min((int)secondInput.Maximum, val2));
        secondInput.Bounds = new Rectangle(pad + S(138), y, S(98), S(26));
        Controls.Add(secondInput);
        y += S(42);

        Button okBtn = new Button();
        okBtn.Text = "确定";
        okBtn.FlatStyle = FlatStyle.Flat;
        okBtn.FlatAppearance.BorderSize = 0;
        okBtn.BackColor = Color.FromArgb(62, 108, 176);
        okBtn.ForeColor = Color.White;
        okBtn.Bounds = new Rectangle(width - pad - S(72), y, S(72), S(28));
        okBtn.Cursor = Cursors.Hand;
        okBtn.Click += delegate
        {
            if (!isPomodoro && ((int)firstInput.Value * 60 + (int)secondInput.Value) <= 0)
            {
                MessageBox.Show(this, "倒计时总时长至少为 1 分钟。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(okBtn);

        Button cancelBtn = new Button();
        cancelBtn.Text = "取消";
        cancelBtn.FlatStyle = FlatStyle.Flat;
        cancelBtn.FlatAppearance.BorderColor = Color.FromArgb(204, 198, 188);
        cancelBtn.BackColor = Color.White;
        cancelBtn.ForeColor = Color.FromArgb(56, 52, 46);
        cancelBtn.Bounds = new Rectangle(width - pad - S(72) - S(8) - S(72), y, S(72), S(28));
        cancelBtn.Cursor = Cursors.Hand;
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
