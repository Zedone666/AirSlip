using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public class QuickCaptureTargetItem
{
    public string NoteId { get; set; }
    public string DisplayName { get; set; }

    public override string ToString()
    {
        return DisplayName ?? string.Empty;
    }
}

public delegate void QuickCaptureSubmitHandler(
    string targetNoteId,
    string taskText,
    bool hasReminder,
    DateTime remindAt,
    string repeat);

public class QuickCaptureForm : Form
{
    private const int EM_SETCUEBANNER = 0x1501;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

    private readonly bool darkMode;
    private readonly bool testingMode;
    private readonly float dpiScale;
    private readonly Color cardBack;
    private readonly Color cardBorder;
    private readonly Color fieldBack;
    private readonly Color fieldBorder;
    private readonly Color primaryText;
    private readonly Color mutedText;
    private readonly Color accentColor;
    private readonly Color pillBack;
    private readonly Color pillBorder;
    private readonly Color pillText;

    private readonly Font uiFont;
    private readonly Font hintFont;
    private readonly Font btnFont;

    private readonly ComboBox targetBox;
    private readonly TextBox inputBox;
    private readonly RoundedButton submitBtn;
    private readonly Label hintLabel;
    private readonly Panel reminderPill;
    private readonly Label reminderTextLbl;
    private readonly Label reminderDismissLbl;
    private readonly Timer animTimer;

    private readonly QuickCaptureSubmitHandler onSubmit;
    private readonly Action onClosedNotify;

    private QuickCaptureParseResult currentParsed;
    private bool reminderSuppressed;
    private string suppressedRawToken;
    private bool dropdownOpen;
    private bool submitted;
    private Point targetLocation;
    private bool hasTargetLocation;
    private long lastAnimStamp;
    private double animOffsetY;
    private double animVelocityY;
    private double animOpacity;
    private double animVelocityOp;

    public QuickCaptureForm(
        List<QuickCaptureTargetItem> targets,
        string preferredNoteId,
        QuickCaptureSubmitHandler submitHandler,
        Action closedHandler,
        bool testing)
        : this(targets, preferredNoteId, submitHandler, closedHandler, testing, UiTheme.IsWindowsDarkMode())
    {
    }

    public QuickCaptureForm(
        List<QuickCaptureTargetItem> targets,
        string preferredNoteId,
        QuickCaptureSubmitHandler submitHandler,
        Action closedHandler,
        bool testing,
        bool isDarkTheme)
    {
        testingMode = testing;
        darkMode = isDarkTheme;
        onSubmit = submitHandler;
        onClosedNotify = closedHandler;
        dpiScale = DpiHelper.GetScaleForControl(this);
        if (dpiScale < 0.75f)
        {
            dpiScale = 1f;
        }

        cardBack = darkMode ? Color.FromArgb(36, 40, 50) : Color.White;
        cardBorder = darkMode ? Color.FromArgb(72, 78, 96) : Color.FromArgb(212, 218, 228);
        fieldBack = darkMode ? Color.FromArgb(48, 53, 66) : Color.FromArgb(245, 246, 249);
        fieldBorder = darkMode ? Color.FromArgb(80, 88, 108) : Color.FromArgb(222, 226, 234);
        primaryText = darkMode ? Color.FromArgb(242, 244, 248) : Color.FromArgb(32, 34, 38);
        mutedText = darkMode ? Color.FromArgb(156, 165, 184) : Color.FromArgb(124, 130, 142);
        accentColor = darkMode ? Color.FromArgb(74, 134, 232) : Color.FromArgb(62, 108, 176);
        pillBack = darkMode ? Color.FromArgb(44, 66, 102) : Color.FromArgb(234, 243, 255);
        pillBorder = darkMode ? Color.FromArgb(78, 120, 184) : Color.FromArgb(182, 212, 250);
        pillText = darkMode ? Color.FromArgb(154, 206, 255) : Color.FromArgb(36, 88, 168);

        string fontName = Lang.UiFontName;
        uiFont = new Font(fontName, 9.8f, FontStyle.Regular);
        hintFont = new Font(fontName, 8.3f, FontStyle.Regular);
        btnFont = new Font(fontName, 9.2f, FontStyle.Bold);

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        KeyPreview = true;
        BackColor = cardBack;
        DoubleBuffered = true;
        Text = Lang.T("极速速记 · 浮笺", "Quick Capture · AirSlip");

        int w = Lang.IsEnglish ? S(564) : S(544);
        int padX = S(14);
        int topY = S(12);
        int rowH = S(32);

        targetBox = new ComboBox();
        targetBox.DropDownStyle = ComboBoxStyle.DropDownList;
        targetBox.DrawMode = DrawMode.OwnerDrawFixed;
        targetBox.ItemHeight = S(20);
        targetBox.Font = hintFont;
        targetBox.BackColor = fieldBack;
        targetBox.ForeColor = primaryText;
        targetBox.FlatStyle = FlatStyle.Flat;
        targetBox.DrawItem += delegate(object s, DrawItemEventArgs de)
        {
            bool selected = (de.State & DrawItemState.Selected) != 0 && (de.State & DrawItemState.ComboBoxEdit) == 0;
            Color itemBg = selected ? accentColor : fieldBack;
            Color itemFg = selected ? Color.White : primaryText;
            using (SolidBrush bgBr = new SolidBrush(itemBg))
            {
                de.Graphics.FillRectangle(bgBr, de.Bounds);
            }
            if (de.Index >= 0 && de.Index < targetBox.Items.Count)
            {
                string txt = targetBox.Items[de.Index].ToString();
                TextRenderer.DrawText(
                    de.Graphics,
                    txt,
                    hintFont,
                    new Rectangle(de.Bounds.X + S(4), de.Bounds.Y, Math.Max(10, de.Bounds.Width - S(8)), de.Bounds.Height),
                    itemFg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        };
        if (targets != null)
        {
            for (int i = 0; i < targets.Count; i++)
            {
                targetBox.Items.Add(targets[i]);
            }
        }
        QuickCaptureTargetItem newItem = new QuickCaptureTargetItem();
        newItem.NoteId = null;
        newItem.DisplayName = Lang.T("+ 新建便签", "+ New Note");
        targetBox.Items.Add(newItem);

        int selectIdx = 0;
        if (!string.IsNullOrEmpty(preferredNoteId))
        {
            for (int i = 0; i < targetBox.Items.Count; i++)
            {
                QuickCaptureTargetItem item = targetBox.Items[i] as QuickCaptureTargetItem;
                if (item != null && item.NoteId == preferredNoteId)
                {
                    selectIdx = i;
                    break;
                }
            }
        }
        if (targetBox.Items.Count > 0)
        {
            targetBox.SelectedIndex = selectIdx;
        }
        int targetW = Lang.IsEnglish ? S(136) : S(128);
        targetBox.Bounds = new Rectangle(padX, topY + S(4), targetW, S(24));
        targetBox.DropDown += delegate { dropdownOpen = true; };
        targetBox.DropDownClosed += delegate { dropdownOpen = false; };
        Controls.Add(targetBox);

        int btnW = S(42);
        int inputX = targetBox.Right + S(8);
        int inputW = w - padX - btnW - S(8) - inputX;

        Panel inputWrap = new Panel();
        inputWrap.BackColor = fieldBack;
        inputWrap.Bounds = new Rectangle(inputX, topY, inputW, rowH);
        inputWrap.Paint += delegate(object s, PaintEventArgs pe)
        {
            pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, inputWrap.Width - 2f, inputWrap.Height - 2f);
            using (GraphicsPath gp = UiTheme.CreateRoundedRect(r.X, r.Y, r.Width, r.Height, DpiHelper.ScaleF(7f, dpiScale)))
            using (Pen pen = new Pen(fieldBorder, 1f))
            {
                pe.Graphics.DrawPath(pen, gp);
            }
        };
        Controls.Add(inputWrap);

        inputBox = new TextBox();
        inputBox.BorderStyle = BorderStyle.None;
        inputBox.Font = uiFont;
        inputBox.BackColor = fieldBack;
        inputBox.ForeColor = primaryText;
        inputBox.Bounds = new Rectangle(S(10), S(7), Math.Max(40, inputW - S(20)), S(20));
        inputBox.TextChanged += delegate { OnInputChanged(); };
        inputBox.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                SubmitCapture();
            }
        };
        inputWrap.Controls.Add(inputBox);

        submitBtn = new RoundedButton();
        submitBtn.Text = "↵";
        submitBtn.Font = btnFont;
        submitBtn.CornerRadius96 = 7f;
        submitBtn.DpiScale = dpiScale;
        submitBtn.FillColor = accentColor;
        submitBtn.HoverColor = UiTheme.BlendColor(accentColor, Color.Black, 0.14);
        submitBtn.PressedColor = UiTheme.BlendColor(accentColor, Color.Black, 0.24);
        submitBtn.TextColor = Color.White;
        submitBtn.DrawBorder = false;
        submitBtn.Bounds = new Rectangle(inputWrap.Right + S(8), topY, btnW, rowH);
        submitBtn.Click += delegate { SubmitCapture(); };
        Controls.Add(submitBtn);

        int bottomY = topY + rowH + S(8);
        int bottomH = S(22);

        hintLabel = new Label();
        hintLabel.Text = Lang.T(
            "输入待办即可回车写入（如“明天 9:00 交实验报告”）· Esc 取消 · 自动还回焦点",
            "Type task & press Enter (e.g. \"tomorrow 9am send report\") · Esc cancel");
        hintLabel.Font = hintFont;
        hintLabel.ForeColor = mutedText;
        hintLabel.BackColor = cardBack;
        hintLabel.TextAlign = ContentAlignment.MiddleLeft;
        hintLabel.Bounds = new Rectangle(padX, bottomY, w - padX * 2, bottomH);
        Controls.Add(hintLabel);

        reminderPill = new Panel();
        reminderPill.BackColor = cardBack;
        reminderPill.Visible = false;
        reminderPill.Bounds = new Rectangle(padX, bottomY, w - padX * 2, bottomH);
        reminderPill.Paint += delegate(object s, PaintEventArgs pe)
        {
            pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF pr = new RectangleF(0.5f, 0.5f, reminderPill.Width - 2f, reminderPill.Height - 2f);
            using (GraphicsPath gp = UiTheme.CreateRoundedRect(pr.X, pr.Y, pr.Width, pr.Height, DpiHelper.ScaleF(6f, dpiScale)))
            using (SolidBrush br = new SolidBrush(pillBack))
            using (Pen pen = new Pen(pillBorder, 1f))
            {
                pe.Graphics.FillPath(br, gp);
                pe.Graphics.DrawPath(pen, gp);
            }
        };
        Controls.Add(reminderPill);

        reminderTextLbl = new Label();
        reminderTextLbl.Font = hintFont;
        reminderTextLbl.ForeColor = pillText;
        reminderTextLbl.BackColor = pillBack;
        reminderTextLbl.TextAlign = ContentAlignment.MiddleLeft;
        reminderTextLbl.AutoSize = false;
        reminderPill.Controls.Add(reminderTextLbl);

        reminderDismissLbl = new Label();
        reminderDismissLbl.Text = "×";
        reminderDismissLbl.Font = new Font(fontName, 8.5f, FontStyle.Bold);
        reminderDismissLbl.ForeColor = pillText;
        reminderDismissLbl.BackColor = pillBack;
        reminderDismissLbl.TextAlign = ContentAlignment.MiddleCenter;
        reminderDismissLbl.Cursor = Cursors.Hand;
        reminderDismissLbl.Click += delegate
        {
            reminderSuppressed = true;
            suppressedRawToken = inputBox.Text;
            UpdateReminderPreview();
            inputBox.Focus();
        };
        reminderPill.Controls.Add(reminderDismissLbl);
        reminderPill.BringToFront();

        int h = bottomY + bottomH + S(10);
        Size = new Size(w, h);

        PositionOnActiveScreen();

        animTimer = new Timer();
        animTimer.Interval = 16;
        animTimer.Tick += delegate { OnAnimTick(); };

        Paint += delegate(object s, PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float radius = UiTheme.GetVisualCornerRadius(dpiScale);
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            using (GraphicsPath gp = UiTheme.CreateRoundedRect(rect.X, rect.Y, rect.Width, rect.Height, radius))
            using (Pen pen = new Pen(cardBorder, DpiHelper.ScaleF(1.05f, dpiScale)))
            {
                g.DrawPath(pen, gp);
            }
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ClassStyle |= UiTheme.CS_DROPSHADOW;
            return cp;
        }
    }

    private int S(int px96)
    {
        return DpiHelper.Scale(px96, dpiScale);
    }

    private void PositionOnActiveScreen()
    {
        Screen scr = Screen.FromPoint(Cursor.Position);
        Rectangle work = scr.WorkingArea;
        int x = work.X + (work.Width - Width) / 2;
        int y = work.Y + Math.Max(S(28), (int)(work.Height * 0.22));
        targetLocation = new Point(x, y);
        hasTargetLocation = true;
        Location = targetLocation;
    }

    private void ApplyWindowShape()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0)
        {
            return;
        }
        if (!UiTheme.ApplyDwmRoundedCorners(Handle))
        {
            UiTheme.ApplyFormRegionFallback(this, UiTheme.GetVisualCornerRadius(dpiScale));
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyWindowShape();
        UpdateCueBanner();
    }

    private void UpdateCueBanner()
    {
        if (inputBox != null && inputBox.IsHandleCreated)
        {
            SendMessage(
                inputBox.Handle,
                EM_SETCUEBANNER,
                new IntPtr(1),
                Lang.T("记一笔待办或想法…", "Capture a quick task or idea…"));
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!hasTargetLocation)
        {
            targetLocation = Location;
            hasTargetLocation = true;
        }
        if (!testingMode)
        {
            animOffsetY = S(8);
            animVelocityY = 0.0;
            animOpacity = 0.0;
            animVelocityOp = 0.0;
            Opacity = 0.0;
            Location = new Point(targetLocation.X, targetLocation.Y + S(8));
            lastAnimStamp = Stopwatch.GetTimestamp();
            animTimer.Start();
        }
        inputBox.Focus();
    }

    private void OnAnimTick()
    {
        if (IsDisposed)
        {
            animTimer.Stop();
            return;
        }
        long now = Stopwatch.GetTimestamp();
        double dtSec = (now - lastAnimStamp) / (double)Stopwatch.Frequency;
        lastAnimStamp = now;
        if (dtSec < 0.001) dtSec = 0.001;
        else if (dtSec > 0.040) dtSec = 0.040;

        NoteOverlay.StepCriticallyDampedSpring(ref animOffsetY, ref animVelocityY, 0.0, 22.0, dtSec);
        NoteOverlay.StepCriticallyDampedSpring(ref animOpacity, ref animVelocityOp, 1.0, 22.0, dtSec);

        double op = Math.Max(0.0, Math.Min(1.0, animOpacity));
        Opacity = op;
        Location = new Point(targetLocation.X, targetLocation.Y + (int)Math.Round(animOffsetY));

        if (Math.Abs(animOffsetY) < 0.25 && Math.Abs(animVelocityY) < 1.0 && op > 0.995)
        {
            Opacity = 1.0;
            Location = targetLocation;
            animTimer.Stop();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (!IsDisposed)
            {
                Close();
            }
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!testingMode && !dropdownOpen && !submitted && !IsDisposed && Visible)
        {
            BeginInvoke((Action)delegate
            {
                if (!IsDisposed && Visible && !ContainsFocus && !dropdownOpen)
                {
                    Close();
                }
            });
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (animTimer != null)
        {
            animTimer.Stop();
        }
        if (onClosedNotify != null)
        {
            onClosedNotify();
        }
    }

    private void OnInputChanged()
    {
        if (reminderSuppressed && !string.Equals(inputBox.Text, suppressedRawToken, StringComparison.Ordinal))
        {
            reminderSuppressed = false;
            suppressedRawToken = null;
        }
        UpdateReminderPreview();
    }

    private void UpdateReminderPreview()
    {
        currentParsed = QuickCaptureParser.Parse(inputBox.Text, DateTime.Now);
        if (!reminderSuppressed && currentParsed != null && currentParsed.HasReminder)
        {
            string labelText = "⏰ " + currentParsed.PreviewText;
            Size measured = TextRenderer.MeasureText(labelText, hintFont);
            int dismissW = S(20);
            int padPill = S(10);
            int totalW = Math.Min(Width - S(28), measured.Width + padPill + dismissW + S(6));
            int pillH = S(22);

            reminderPill.Bounds = new Rectangle(S(14), hintLabel.Top, totalW, pillH);
            reminderTextLbl.Text = labelText;
            reminderTextLbl.Bounds = new Rectangle(S(8), S(1), Math.Max(40, totalW - dismissW - S(8)), pillH - S(2));
            reminderDismissLbl.Bounds = new Rectangle(totalW - dismissW - S(2), S(1), dismissW, pillH - S(2));

            reminderPill.Visible = true;
            reminderPill.BringToFront();
            hintLabel.Visible = false;
        }
        else
        {
            reminderPill.Visible = false;
            hintLabel.Visible = true;
        }
    }

    public void SetInputTextForTest(string text)
    {
        inputBox.Text = text ?? string.Empty;
        inputBox.SelectionStart = inputBox.Text.Length;
        inputBox.SelectionLength = 0;
        UpdateReminderPreview();
    }

    public void FocusInputFromHotkey()
    {
        PositionOnActiveScreen();
        Opacity = 1.0;
        Location = targetLocation;
        Activate();
        inputBox.Focus();
    }

    private void SubmitCapture()
    {
        if (submitted)
        {
            return;
        }
        string raw = inputBox.Text == null ? string.Empty : inputBox.Text.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            inputBox.Focus();
            return;
        }

        submitted = true;
        QuickCaptureParseResult parsed = currentParsed ?? QuickCaptureParser.Parse(raw, DateTime.Now);
        bool attachReminder = !reminderSuppressed && parsed.HasReminder;
        string finalText = attachReminder ? parsed.CleanText : raw;

        QuickCaptureTargetItem targetItem = targetBox.SelectedItem as QuickCaptureTargetItem;
        string targetId = targetItem != null ? targetItem.NoteId : null;

        Close();
        if (onSubmit != null)
        {
            onSubmit(
                targetId,
                finalText,
                attachReminder,
                attachReminder ? parsed.RemindAt : DateTime.MinValue,
                attachReminder ? parsed.Repeat : ReminderSchedule.RepeatNone);
        }
    }

    public Bitmap RenderToBitmap()
    {
        Bitmap bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
        DrawToBitmap(bmp, new Rectangle(Point.Empty, Size));
        return bmp;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (animTimer != null) animTimer.Dispose();
            if (uiFont != null) uiFont.Dispose();
            if (hintFont != null) hintFont.Dispose();
            if (btnFont != null) btnFont.Dispose();
            if (reminderDismissLbl != null && reminderDismissLbl.Font != null) reminderDismissLbl.Font.Dispose();
        }
        base.Dispose(disposing);
    }
}
