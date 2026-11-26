using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

public class Paper : Form
{
    public const int DefaultWidth96 = 255;
    public const int MinWidth96 = 200;
    public const int MaxWidth96 = 640;
    public const int MinimumPaperHeight96 = 124;
    public const int TopBarHeight96 = 34;
    public const int TimerBarHeight96 = 34;
    public const int MinRowHeight96 = 44;
    public const int RowGap96 = 2;

    private const int UndoBarHeight96 = 28;

    private readonly DesktopNotes app;
    private readonly Panel topBar;
    private readonly PaperButton timerToggleButton;
    private readonly FlowLayoutPanel topButtons;
    private readonly Panel timerBar;
    private readonly Button timerModeButton;
    private readonly Label timerClockLabel;
    private readonly PaperButton timerPlayButton;
    private readonly PaperButton timerResetButton;
    private readonly ContextMenuStrip timerMenu;
    private readonly System.Windows.Forms.Timer timerTicker;
    private readonly NoteTimerController timerController;
    private readonly Panel undoBar;
    private readonly Label undoLabel;
    private readonly Button undoActionBtn;
    private readonly Button undoDismissBtn;
    private readonly System.Windows.Forms.Timer undoHideTimer;
    private readonly Panel tasks;
    private readonly Label blank;
    private Font noteFont;
    private Font strike;
    private Font badgeFont;
    private Font timerModeFont;
    private Font timerClockFont;
    private Font undoFont;
    private readonly ContextMenuStrip menu;
    private readonly ToolTip tips;
    private readonly PaperButton passthroughButton;
    private readonly PaperButton pinButton;
    private readonly PaperButton minimizeButton;
    private readonly PaperButton closeButton;
    private NoteOverlay overlay;

    private float dpiScale = 1f;
    private Point originalPointer;
    private Point originalLocation;
    private bool dragging;
    private bool moved;

    private bool resizing;
    private int resizeStartPointerX;
    private int resizeStartWidth96;
    private Panel activeReminderRow;
    private TaskItem lastDeletedTask;
    private int lastDeletedIndex;
    private bool undoBarActive;

    private Note dataField;
    private bool clickThroughField;

    public Paper(DesktopNotes app, Note note)
    {
        this.app = app;
        Data = note;
        NotesStore.EnsureMetadata(Data);

        AutoScaleMode = AutoScaleMode.None;
        Text = "桌面便签";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = note.pinned;

        tasks = new Panel();
        tasks.AutoScroll = true;
        tasks.Dock = DockStyle.Fill;

        blank = new Label();
        blank.Text = "双击添加待办";
        blank.Dock = DockStyle.Fill;
        blank.TextAlign = ContentAlignment.MiddleCenter;
        blank.ForeColor = Color.FromArgb(105, 101, 96);

        tips = new ToolTip();

        passthroughButton = new PaperButton("passthrough");
        pinButton = new PaperButton("pin");
        minimizeButton = new PaperButton("minimize");
        closeButton = new PaperButton("close");

        string family = string.IsNullOrEmpty(note.fontFamily) ? "Microsoft YaHei UI" : note.fontFamily;
        noteFont = CreateSafeFont(family, 10f, FontStyle.Regular);
        Font = noteFont;
        strike = new Font(noteFont, FontStyle.Strikeout);
        badgeFont = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular);
        timerModeFont = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular);
        timerClockFont = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
        undoFont = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular);

        undoHideTimer = new System.Windows.Forms.Timer();
        undoHideTimer.Interval = 6000;
        undoHideTimer.Tick += delegate { HideUndoBar(); };

        undoBar = new Panel();
        undoBar.Dock = DockStyle.Bottom;
        undoBar.Visible = false;
        undoBar.Paint += delegate(object sender, PaintEventArgs e)
        {
            using (Pen topSep = new Pen(Color.FromArgb(35, 60, 52, 40), 1f))
            {
                e.Graphics.DrawLine(topSep, 0, 0, undoBar.Width, 0);
            }
        };

        undoLabel = new Label();
        undoLabel.Font = undoFont;
        undoLabel.ForeColor = Color.FromArgb(62, 56, 49);
        undoLabel.AutoEllipsis = true;
        undoLabel.TextAlign = ContentAlignment.MiddleLeft;

        undoActionBtn = new Button();
        undoActionBtn.Text = "撤销 (Ctrl+Z)";
        undoActionBtn.Font = undoFont;
        undoActionBtn.FlatStyle = FlatStyle.Flat;
        undoActionBtn.FlatAppearance.BorderSize = 0;
        undoActionBtn.ForeColor = Color.FromArgb(46, 98, 176);
        undoActionBtn.Cursor = Cursors.Hand;
        undoActionBtn.TabStop = false;
        undoActionBtn.Click += delegate { UndoLastTaskDelete(); };

        undoDismissBtn = new Button();
        undoDismissBtn.Text = "×";
        undoDismissBtn.Font = undoFont;
        undoDismissBtn.FlatStyle = FlatStyle.Flat;
        undoDismissBtn.FlatAppearance.BorderSize = 0;
        undoDismissBtn.ForeColor = Color.FromArgb(120, 112, 102);
        undoDismissBtn.Cursor = Cursors.Hand;
        undoDismissBtn.TabStop = false;
        undoDismissBtn.Click += delegate { HideUndoBar(); };

        undoBar.Controls.Add(undoLabel);
        undoBar.Controls.Add(undoActionBtn);
        undoBar.Controls.Add(undoDismissBtn);

        timerController = new NoteTimerController();
        timerController.LoadFromNote(Data);

        timerTicker = new System.Windows.Forms.Timer();
        timerTicker.Interval = 1000;
        timerTicker.Tick += delegate { OnTimerTick(); };

        topBar = new Panel();
        topBar.Dock = DockStyle.Top;

        timerToggleButton = new PaperButton("timer");
        timerToggleButton.AccessibleName = "展开或收起计时器";
        tips.SetToolTip(timerToggleButton, "计时器（倒计时 / 番茄钟 / 正计时）");
        timerToggleButton.Click += delegate { ToggleTimerBar(); };
        topBar.Controls.Add(timerToggleButton);

        topButtons = new FlowLayoutPanel();
        topButtons.Dock = DockStyle.Right;
        topButtons.WrapContents = false;
        topButtons.Controls.AddRange(new Control[]
        {
            passthroughButton,
            pinButton,
            minimizeButton,
            closeButton
        });
        topBar.Controls.Add(topButtons);

        timerMenu = BuildTimerMenu();

        timerBar = new Panel();
        timerBar.Dock = DockStyle.Top;
        timerBar.Visible = Data.timerVisible;
        timerBar.Paint += delegate(object sender, PaintEventArgs e)
        {
            using (Pen sep = new Pen(Color.FromArgb(30, 60, 52, 40), 1f))
            {
                e.Graphics.DrawLine(sep, 0, timerBar.Height - 1, timerBar.Width, timerBar.Height - 1);
            }
        };

        timerModeButton = new Button();
        timerModeButton.FlatStyle = FlatStyle.Flat;
        timerModeButton.FlatAppearance.BorderSize = 1;
        timerModeButton.FlatAppearance.BorderColor = Color.FromArgb(55, 60, 52, 40);
        timerModeButton.Font = timerModeFont;
        timerModeButton.ForeColor = Color.FromArgb(52, 48, 42);
        timerModeButton.TabStop = false;
        timerModeButton.Cursor = Cursors.Hand;
        timerModeButton.Click += delegate
        {
            timerMenu.Show(timerModeButton, new Point(0, timerModeButton.Height + 2));
        };
        tips.SetToolTip(timerModeButton, "切换计时模式与预设时长");

        timerClockLabel = new Label();
        timerClockLabel.Font = timerClockFont;
        timerClockLabel.ForeColor = Color.FromArgb(40, 36, 32);
        timerClockLabel.TextAlign = ContentAlignment.MiddleCenter;
        timerClockLabel.Cursor = Cursors.Hand;
        timerClockLabel.AutoEllipsis = true;
        timerClockLabel.Click += delegate { ToggleTimerRunning(); };
        tips.SetToolTip(timerClockLabel, "点击开始或暂停计时");

        timerPlayButton = new PaperButton("timer-play");
        timerPlayButton.AccessibleName = "开始或暂停计时";
        tips.SetToolTip(timerPlayButton, "开始 / 暂停");
        timerPlayButton.Click += delegate { ToggleTimerRunning(); };

        timerResetButton = new PaperButton("timer-reset");
        timerResetButton.AccessibleName = "复位计时器";
        tips.SetToolTip(timerResetButton, "复位");
        timerResetButton.Click += delegate { ResetTimer(); };

        timerBar.Controls.Add(timerModeButton);
        timerBar.Controls.Add(timerClockLabel);
        timerBar.Controls.Add(timerPlayButton);
        timerBar.Controls.Add(timerResetButton);

        passthroughButton.AccessibleName = "开启这张便签的透明穿透";
        minimizeButton.AccessibleName = "最小化到系统托盘";
        closeButton.AccessibleName = "关闭便签";
        tips.SetToolTip(minimizeButton, minimizeButton.AccessibleName);
        tips.SetToolTip(closeButton, closeButton.AccessibleName);
        tips.SetToolTip(passthroughButton, "开启透明穿透");

        passthroughButton.Click += delegate { SetClickThrough(true); };
        pinButton.Click += delegate { TogglePin(); };
        minimizeButton.Click += delegate { HideNote(); };
        closeButton.Click += delegate { ClosePaper(); };

        RefreshPin();

        Controls.Add(tasks);
        Controls.Add(undoBar);
        Controls.Add(timerBar);
        Controls.Add(topBar);
        tasks.Controls.Add(blank);

        AttachTopBarHoverTracking(topBar);
        AttachTopBarHoverTracking(topButtons);
        AttachTopBarHoverTracking(timerToggleButton);
        AttachTopBarHoverTracking(passthroughButton);
        AttachTopBarHoverTracking(pinButton);
        AttachTopBarHoverTracking(minimizeButton);
        AttachTopBarHoverTracking(closeButton);

        menu = app.PaperMenu(this);
        ContextMenuStrip = menu;

        AttachDrag(topBar);
        AttachDrag(blank);
        AttachDrag(tasks);
        AttachDrag(this);
        AttachResize();

        dpiScale = DpiHelper.GetScaleForControl(this);
        ApplyMetricsOnly();
        RefreshTimerUi();

        int index = 0;
        foreach (TaskItem item in Data.tasks)
        {
            AddRow(item, index++);
        }
        blank.Visible = index == 0;

        RelayoutRows(false);
        FitPaper(new Point(Coordinate(note.x), Coordinate(note.y)));
        ApplyColor();

        FormClosing += delegate(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                ClosePaper();
            }
        };
    }

    public Note Data
    {
        get { return dataField; }
        private set { dataField = value; }
    }

    public bool NoteVisible
    {
        get
        {
            if (Visible)
            {
                return true;
            }
            return overlay != null && overlay.Visible;
        }
    }

    public NoteOverlay Overlay
    {
        get { return overlay; }
    }

    public bool ClickThrough
    {
        get { return clickThroughField; }
        private set { clickThroughField = value; }
    }

    public int LogicalWidth
    {
        get
        {
            if (Data != null && Data.width >= MinWidth96 && Data.width <= MaxWidth96)
            {
                return Data.width;
            }
            return DefaultWidth96;
        }
    }

    public float CurrentDpiScale
    {
        get { return dpiScale; }
    }

    public NoteTimerController TimerController
    {
        get { return timerController; }
    }

    public bool UndoBarActive
    {
        get { return undoBarActive; }
    }

    private int S(int px96)
    {
        return DpiHelper.Scale(px96, dpiScale);
    }

    private static Font CreateSafeFont(string family, float ptSize, FontStyle style)
    {
        try
        {
            return new Font(family, ptSize, style);
        }
        catch
        {
            return new Font("Microsoft YaHei UI", ptSize, style);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        float createdScale = DpiHelper.GetScaleForControl(this);
        if (Math.Abs(createdScale - dpiScale) > 0.01f)
        {
            dpiScale = createdScale;
            ApplyDpiLayout(false);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == DpiHelper.WM_DPICHANGED)
        {
            base.WndProc(ref m);
            float newScale = DpiHelper.ExtractNewDpiFromMessage(m) / 96f;
            if (newScale >= 0.5f && Math.Abs(newScale - dpiScale) > 0.01f)
            {
                dpiScale = newScale;
                ApplyDpiLayout(true);
            }
            return;
        }
        base.WndProc(ref m);
    }

    private void ApplyMetricsOnly()
    {
        Padding = new Padding(S(12), 0, S(12), S(11));
        topBar.Height = S(TopBarHeight96);

        timerToggleButton.ApplyScale(dpiScale);
        timerToggleButton.Location = new Point(0, S(4));

        passthroughButton.ApplyScale(dpiScale);
        pinButton.ApplyScale(dpiScale);
        minimizeButton.ApplyScale(dpiScale);
        closeButton.ApplyScale(dpiScale);

        topButtons.Padding = new Padding(0, S(4), 0, 0);
        topButtons.Width = passthroughButton.Width + pinButton.Width + minimizeButton.Width + closeButton.Width;

        Width = S(LogicalWidth);

        timerBar.Height = S(TimerBarHeight96);
        timerPlayButton.ApplyScale(dpiScale);
        timerResetButton.ApplyScale(dpiScale);
        LayoutTimerBarControls();

        undoBar.Height = S(UndoBarHeight96);
        LayoutUndoBarControls();
    }

    private void LayoutUndoBarControls()
    {
        int barW = Math.Max(S(140), Width - Padding.Left - Padding.Right);
        int barH = undoBar.Height > 0 ? undoBar.Height : S(UndoBarHeight96);
        int dismissW = S(20);
        int actionW = S(82);
        undoDismissBtn.Bounds = new Rectangle(barW - dismissW, S(2), dismissW, barH - S(4));
        undoActionBtn.Bounds = new Rectangle(undoDismissBtn.Left - actionW - S(2), S(2), actionW, barH - S(4));
        undoLabel.Bounds = new Rectangle(S(2), S(2), Math.Max(S(40), undoActionBtn.Left - S(6)), barH - S(4));
    }

    private void LayoutTimerBarControls()
    {
        int barW = Math.Max(S(140), Width - Padding.Left - Padding.Right);
        int barH = timerBar.Height > 0 ? timerBar.Height : S(TimerBarHeight96);
        int modeW = barW < S(215) ? S(52) : S(60);
        int modeH = S(24);
        int ctrlTop = (barH - modeH) / 2;

        timerModeButton.Bounds = new Rectangle(0, ctrlTop, modeW, modeH);

        int btnY = (barH - timerPlayButton.Height) / 2;
        timerResetButton.Location = new Point(barW - timerResetButton.Width, btnY);
        timerPlayButton.Location = new Point(timerResetButton.Left - timerPlayButton.Width - S(2), btnY);

        int labelLeft = timerModeButton.Right + S(4);
        int labelW = Math.Max(S(40), timerPlayButton.Left - labelLeft - S(4));
        timerClockLabel.Bounds = new Rectangle(labelLeft, ctrlTop, labelW, modeH);
    }

    public void ApplyDpiLayout(bool fitScreen)
    {
        SuspendLayout();
        try
        {
            ApplyMetricsOnly();
            RelayoutRows(false);
            if (fitScreen)
            {
                FitPaper(Location);
            }
        }
        finally
        {
            ResumeLayout(true);
        }
    }

    public void SetClickThrough(bool enabled)
    {
        if (ClickThrough == enabled)
        {
            return;
        }
        if (NoteVisible)
        {
            ShowNote(enabled);
        }
        else
        {
            ClickThrough = enabled;
        }
    }

    public void ShowNote(bool clickThrough)
    {
        ClickThrough = clickThrough;
        if (!clickThrough)
        {
            if (overlay != null)
            {
                overlay.HideOverlay();
            }
            TopMost = Data.pinned;
            Show();
            BringToFront();
            return;
        }

        app.FlushPendingSave();

        Rectangle viewport = tasks.Bounds;
        List<OverlayTaskLayout> layouts = new List<OverlayTaskLayout>();
        bool hasMoreBelow = false;

        foreach (Control c in tasks.Controls)
        {
            Panel row = c as Panel;
            if (row == null)
            {
                continue;
            }
            CheckBox check = row.Controls.Count > 0 ? row.Controls[0] as CheckBox : null;
            TextBox edit = row.Controls.Count > 1 ? row.Controls[1] as TextBox : null;
            if (edit == null)
            {
                continue;
            }
            string txt = edit.Text ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(txt) && row.Bottom > tasks.ClientSize.Height)
            {
                hasMoreBelow = true;
            }

            Rectangle checkBounds = check != null
                ? new Rectangle(viewport.Left + row.Left + check.Left, viewport.Top + row.Top + check.Top, check.Width, check.Height)
                : new Rectangle(viewport.Left + row.Left + S(2), viewport.Top + row.Top + S(3), S(18), S(21));

            Rectangle textBounds = new Rectangle(
                viewport.Left + row.Left + edit.Left,
                viewport.Top + row.Top + edit.Top,
                edit.Width,
                edit.Height);

            Label badge = row.Controls.Count > 4 ? row.Controls[4] as Label : null;
            TaskItem rowTask = row.Tag as TaskItem;

            OverlayTaskLayout layout = new OverlayTaskLayout();
            layout.Text = txt;
            layout.Done = check != null && check.Checked;
            layout.CheckBounds = checkBounds;
            layout.TextBounds = textBounds;
            if (badge != null && !string.IsNullOrWhiteSpace(badge.Text))
            {
                layout.ReminderBadge = badge.Text;
                layout.ReminderOverdue = rowTask != null && ReminderSchedule.IsOverdue(rowTask, DateTime.Now);
                layout.ReminderBounds = new Rectangle(
                    viewport.Left + row.Left + badge.Left,
                    viewport.Top + row.Top + badge.Top,
                    badge.Width,
                    badge.Height);
            }
            layouts.Add(layout);
        }

        Rectangle toggleBounds = new Rectangle(
            passthroughButton.PointToScreen(Point.Empty),
            passthroughButton.Size);

        string overlayTimerText = (Data.timerVisible || timerController.Running)
            ? timerController.FormatOverlayText()
            : null;
        Color overlayTimerAccent = GetTimerAccentColor();
        int timerRight = Width - Padding.Right - topButtons.Width + passthroughButton.Left - S(6);
        Rectangle timerArea = new Rectangle(
            Padding.Left,
            S(4),
            Math.Max(S(40), timerRight - Padding.Left),
            S(26));

        Hide();
        if (overlay == null)
        {
            overlay = new NoteOverlay(delegate { SetClickThrough(false); });
        }

        double opacity = Data.overlayOpacity > 0 ? Data.overlayOpacity : 0.34;
        string contrast = Data.overlayContrast;
        if (contrast != "light" && contrast != "force-dark")
        {
            contrast = "auto";
        }
        bool darkBg = contrast == "light" || (contrast == "auto" && DpiHelper.IsDarkBackgroundAround(Bounds));

        overlay.Display(
            Bounds,
            toggleBounds,
            BackColor,
            noteFont.Name,
            contrast,
            darkBg,
            opacity,
            dpiScale,
            layouts,
            viewport,
            hasMoreBelow,
            overlayTimerText,
            overlayTimerAccent,
            timerArea);
    }

    public void HideNote()
    {
        if (overlay != null)
        {
            overlay.HideOverlay();
        }
        Hide();
    }

    public void ClosePaper()
    {
        timerController.Pause();
        timerTicker.Stop();
        Data.closed = true;
        ClickThrough = false;
        if (overlay != null)
        {
            overlay.HideOverlay();
        }
        Hide();
        app.Save();
    }

    public void TogglePin()
    {
        Data.pinned = !Data.pinned;
        TopMost = Data.pinned;
        RefreshPin();
        app.Save();
    }

    public void ChangeFont(string family)
    {
        Font prevNote = noteFont;
        Font prevStrike = strike;

        noteFont = CreateSafeFont(family, 10f, FontStyle.Regular);
        strike = new Font(noteFont, FontStyle.Strikeout);
        Data.fontFamily = noteFont.FontFamily.GetName(1033);
        Font = null;
        Font = noteFont;

        foreach (Control c in tasks.Controls)
        {
            Panel row = c as Panel;
            if (row == null || row.Controls.Count < 2)
            {
                continue;
            }
            CheckBox check = row.Controls[0] as CheckBox;
            Control edit = row.Controls[1];
            edit.Font = (check != null && check.Checked) ? strike : noteFont;
        }

        prevStrike.Dispose();
        prevNote.Dispose();

        RelayoutRows(true);
        app.Save();
    }

    public void ReloadFromData()
    {
        SuspendLayout();
        try
        {
            List<Control> toRemove = new List<Control>();
            foreach (Control c in tasks.Controls)
            {
                if (c is Panel)
                {
                    toRemove.Add(c);
                }
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                tasks.Controls.Remove(toRemove[i]);
                toRemove[i].Dispose();
            }

            Font prevNote = noteFont;
            Font prevStrike = strike;
            string family = string.IsNullOrEmpty(Data.fontFamily) ? "Microsoft YaHei UI" : Data.fontFamily;
            noteFont = CreateSafeFont(family, 10f, FontStyle.Regular);
            strike = new Font(noteFont, FontStyle.Strikeout);
            Font = null;
            Font = noteFont;
            prevStrike.Dispose();
            prevNote.Dispose();

            TopMost = Data.pinned;
            RefreshPin();

            timerController.LoadFromNote(Data);
            timerBar.Visible = Data.timerVisible;
            SyncTimerTicker();

            int index = 0;
            if (Data.tasks != null)
            {
                foreach (TaskItem item in Data.tasks)
                {
                    AddRow(item, index++);
                }
            }
            blank.Visible = index == 0;

            ApplyColor();
            ApplyMetricsOnly();
            RefreshTimerUi();
            RelayoutRows(false);
            FitPaper(new Point(Coordinate(Data.x), Coordinate(Data.y)));
        }
        finally
        {
            ResumeLayout(true);
        }

        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    public void ChangeOverlayOpacity(double opacity)
    {
        double clamped = Math.Max(0.15, Math.Min(0.85, opacity));
        Data.overlayOpacity = clamped;
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    public void ChangeOverlayContrast(string mode)
    {
        if (mode == "light" || mode == "force-dark")
        {
            Data.overlayContrast = mode;
        }
        else
        {
            Data.overlayContrast = "auto";
        }
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    public void SetLogicalWidth(int logicalWidth)
    {
        int clamped = Math.Max(MinWidth96, Math.Min(MaxWidth96, logicalWidth));
        if (Data.width == clamped)
        {
            return;
        }
        Data.width = clamped;
        ApplyDpiLayout(true);
        app.Save();
    }

    public void RefreshPin()
    {
        pinButton.Locked = Data.pinned;
        pinButton.AccessibleName = Data.pinned ? "取消置顶" : "锁定在其他窗口上方";
        tips.SetToolTip(pinButton, pinButton.AccessibleName);
        pinButton.Invalidate();
    }

    private static int Coordinate(double value)
    {
        return (int)Math.Max(-100000.0, Math.Min(100000.0, value));
    }

    public void FitPaper(Point point)
    {
        int targetWidth = S(LogicalWidth);
        Rectangle probe = new Rectangle(point, new Size(targetWidth, topBar.Height));
        Rectangle workingArea = Screen.FromRectangle(probe).WorkingArea;

        int extraBarH = Data.timerVisible ? timerBar.Height : 0;
        int undoH = undoBarActive ? undoBar.Height : 0;
        int contentHeight = tasks.AutoScrollMinSize.Height;
        int minHeight = S(MinimumPaperHeight96) + extraBarH + undoH;
        int desiredHeight = minHeight;
        int count = CountRowPanels();
        if (count > 1)
        {
            int byContent = topBar.Height + extraBarH + undoH + Padding.Bottom + contentHeight + S(8);
            int byLegacy = minHeight + (count - 1) * S(MinRowHeight96 + RowGap96);
            desiredHeight = Math.Max(byContent, byLegacy);
        }
        else if (count == 1)
        {
            int byContent = topBar.Height + extraBarH + undoH + Padding.Bottom + contentHeight + S(8);
            desiredHeight = Math.Max(minHeight, byContent);
        }

        int finalHeight = Math.Min(desiredHeight, workingArea.Height);

        int x = Math.Max(workingArea.Left, Math.Min(point.X, workingArea.Right - targetWidth));
        int y = Math.Max(workingArea.Top, Math.Min(point.Y, workingArea.Bottom - finalHeight));

        SetBounds(x, y, targetWidth, finalHeight);
        Data.x = Left;
        Data.y = Top;
    }

    public void EnsureOnScreen()
    {
        if (IsDisposed || Data.closed)
        {
            return;
        }
        float latestScale = DpiHelper.GetScaleForControl(this);
        if (latestScale >= 0.5f && Math.Abs(latestScale - dpiScale) > 0.01f)
        {
            dpiScale = latestScale;
            ApplyDpiLayout(true);
        }
        else
        {
            FitPaper(Location);
        }
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    private static Color Blend(Color a, Color b, double weightB)
    {
        int r = (int)Math.Round(a.R * (1.0 - weightB) + b.R * weightB);
        int g = (int)Math.Round(a.G * (1.0 - weightB) + b.G * weightB);
        int bl = (int)Math.Round(a.B * (1.0 - weightB) + b.B * weightB);
        return Color.FromArgb(255, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, g)), Math.Max(0, Math.Min(255, bl)));
    }

    private ContextMenuStrip BuildTimerMenu()
    {
        ContextMenuStrip m = new ContextMenuStrip();
        ToolStripMenuItem countdownItem = new ToolStripMenuItem("倒计时模式", null, delegate
        {
            timerController.SetMode(NoteTimerController.ModeCountdown);
            OnTimerSettingsChanged();
        });
        ToolStripMenuItem pomodoroItem = new ToolStripMenuItem("番茄钟循环", null, delegate
        {
            timerController.SetMode(NoteTimerController.ModePomodoro);
            OnTimerSettingsChanged();
        });
        ToolStripMenuItem stopwatchItem = new ToolStripMenuItem("正计时模式", null, delegate
        {
            timerController.SetMode(NoteTimerController.ModeStopwatch);
            OnTimerSettingsChanged();
        });

        m.Items.Add(countdownItem);
        m.Items.Add(pomodoroItem);
        m.Items.Add(stopwatchItem);
        m.Items.Add(new ToolStripSeparator());

        int[] quickMins = new int[] { 5, 15, 25, 45 };
        for (int i = 0; i < quickMins.Length; i++)
        {
            int qm = quickMins[i];
            ToolStripMenuItem qItem = new ToolStripMenuItem("快速倒计时 " + qm + " 分钟", null, delegate
            {
                timerController.SetMode(NoteTimerController.ModeCountdown);
                timerController.SetCountdownMinutes(qm);
                OnTimerSettingsChanged();
            });
            m.Items.Add(qItem);
        }

        m.Items.Add("自定义倒计时...", null, delegate
        {
            int customMins;
            if (TimerConfigDialog.ShowCountdownDialog(this, timerController.CountdownMinutes, dpiScale, out customMins))
            {
                timerController.SetMode(NoteTimerController.ModeCountdown);
                timerController.SetCountdownMinutes(customMins);
                OnTimerSettingsChanged();
            }
        });

        m.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem pomoConfigItem = new ToolStripMenuItem("设置番茄周期...", null, delegate
        {
            int nf;
            int nb;
            if (TimerConfigDialog.ShowPomodoroDialog(
                    this,
                    timerController.PomodoroFocusMinutes,
                    timerController.PomodoroBreakMinutes,
                    dpiScale,
                    out nf,
                    out nb))
            {
                timerController.SetMode(NoteTimerController.ModePomodoro);
                timerController.SetPomodoroConfig(nf, nb);
                OnTimerSettingsChanged();
            }
        });
        m.Items.Add(pomoConfigItem);

        m.Opening += delegate
        {
            countdownItem.Checked = timerController.Mode == NoteTimerController.ModeCountdown;
            pomodoroItem.Checked = timerController.Mode == NoteTimerController.ModePomodoro;
            stopwatchItem.Checked = timerController.Mode == NoteTimerController.ModeStopwatch;
            pomoConfigItem.Text = string.Format(
                "设置番茄周期（当前 {0}+{1} 分）...",
                timerController.PomodoroFocusMinutes,
                timerController.PomodoroBreakMinutes);
        };

        return m;
    }

    private void OnTimerSettingsChanged()
    {
        timerTicker.Stop();
        timerController.SaveToNote(Data);
        RefreshTimerUi();
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    private void AttachTopBarHoverTracking(Control c)
    {
        c.MouseEnter += delegate { RefreshTopBarHover(); };
        c.MouseLeave += delegate { RefreshTopBarHover(); };
    }

    private bool IsPointerInTopBar()
    {
        if (!Visible || topBar.IsDisposed || !topBar.Visible)
        {
            return false;
        }
        return topBar.ClientRectangle.Contains(topBar.PointToClient(Cursor.Position));
    }

    private void RefreshTopBarHover()
    {
        if (timerToggleButton.IsDisposed)
        {
            return;
        }
        timerToggleButton.Visible = Data.timerVisible || timerController.Running || IsPointerInTopBar();
    }

    private Color GetTimerAccentColor()
    {
        if (timerController.Mode == NoteTimerController.ModePomodoro)
        {
            return timerController.IsPomodoroBreak
                ? Color.FromArgb(46, 125, 79)
                : Color.FromArgb(196, 68, 56);
        }
        if (timerController.Running)
        {
            return Color.FromArgb(48, 98, 176);
        }
        return Color.FromArgb(48, 44, 40);
    }

    private void SyncTimerTicker()
    {
        if (timerController.Running)
        {
            if (!timerTicker.Enabled)
            {
                timerTicker.Start();
            }
        }
        else if (timerTicker.Enabled)
        {
            timerTicker.Stop();
        }
    }

    public void RefreshTimerUi()
    {
        if (timerBar.IsDisposed)
        {
            return;
        }
        timerModeButton.Text = timerController.FormatModeLabel() + " ▾";
        timerClockLabel.Text = timerController.FormatBarText(LogicalWidth < 220);
        timerClockLabel.ForeColor = GetTimerAccentColor();
        timerPlayButton.Locked = timerController.Running;
        timerPlayButton.Invalidate();
        timerToggleButton.Locked = timerController.Running;
        timerToggleButton.Invalidate();
        RefreshTopBarHover();
    }

    public void ToggleTimerBar()
    {
        SetTimerBarVisible(!Data.timerVisible);
    }

    public void SetTimerBarVisible(bool visible)
    {
        Data.timerVisible = visible;
        timerBar.Visible = visible;
        LayoutTimerBarControls();
        RefreshTimerUi();
        FitPaper(Location);
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    public void ToggleTimerRunning()
    {
        timerController.ToggleRun();
        SyncTimerTicker();
        RefreshTimerUi();
        if (ClickThrough && NoteVisible && overlay != null)
        {
            overlay.UpdateTimerText(
                (Data.timerVisible || timerController.Running) ? timerController.FormatOverlayText() : null,
                GetTimerAccentColor());
        }
    }

    public void ResetTimer()
    {
        timerController.Reset();
        SyncTimerTicker();
        RefreshTimerUi();
        if (ClickThrough && NoteVisible && overlay != null)
        {
            overlay.UpdateTimerText(
                (Data.timerVisible || timerController.Running) ? timerController.FormatOverlayText() : null,
                GetTimerAccentColor());
        }
    }

    public void PauseTimerFromToast()
    {
        timerController.Pause();
        SyncTimerTicker();
        RefreshTimerUi();
        if (ClickThrough && NoteVisible && overlay != null)
        {
            overlay.UpdateTimerText(
                (Data.timerVisible || timerController.Running) ? timerController.FormatOverlayText() : null,
                GetTimerAccentColor());
        }
    }

    public void SkipPomodoroPhaseFromToast()
    {
        timerController.SkipPomodoroPhase();
        SyncTimerTicker();
        RefreshTimerUi();
        if (ClickThrough && NoteVisible && overlay != null)
        {
            overlay.UpdateTimerText(
                (Data.timerVisible || timerController.Running) ? timerController.FormatOverlayText() : null,
                GetTimerAccentColor());
        }
    }

    public void StartExtraCountdownFromToast(int minutes)
    {
        Data.timerVisible = true;
        timerBar.Visible = true;
        LayoutTimerBarControls();
        timerController.StartExtraCountdown(minutes);
        timerController.SaveToNote(Data);
        SyncTimerTicker();
        RefreshTimerUi();
        FitPaper(Location);
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    private void OnTimerTick()
    {
        TimerTickEvent ev = timerController.StepSecond();
        SyncTimerTicker();
        RefreshTimerUi();
        if (ClickThrough && NoteVisible && overlay != null)
        {
            overlay.UpdateTimerText(
                (Data.timerVisible || timerController.Running) ? timerController.FormatOverlayText() : null,
                GetTimerAccentColor());
        }
        if (ev != TimerTickEvent.None)
        {
            app.OnNoteTimerEvent(this, ev);
        }
    }

    private int CountRowPanels()
    {
        int count = 0;
        foreach (Control c in tasks.Controls)
        {
            if (c is Panel)
            {
                count++;
            }
        }
        return count;
    }

    private void AttachDrag(Control surface)
    {
        surface.Cursor = Cursors.SizeAll;
        surface.MouseDown += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            if (surface == this && IsInRightResizeZone(e.X))
            {
                return;
            }
            originalPointer = Cursor.Position;
            originalLocation = Location;
            moved = false;
            dragging = true;
            surface.Capture = true;
        };

        surface.MouseMove += delegate(object sender, MouseEventArgs e)
        {
            if (surface == this && !dragging && !resizing)
            {
                Cursor = IsInRightResizeZone(e.X) ? Cursors.SizeWE : Cursors.SizeAll;
            }
            if (!dragging || !surface.Capture)
            {
                return;
            }
            Point pos = Cursor.Position;
            Point next = new Point(
                originalLocation.X + pos.X - originalPointer.X,
                originalLocation.Y + pos.Y - originalPointer.Y);
            if (!moved)
            {
                if (Math.Abs(next.X - originalLocation.X) + Math.Abs(next.Y - originalLocation.Y) < 4)
                {
                    return;
                }
                moved = true;
            }
            Location = next;
        };

        surface.MouseUp += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && surface.Capture)
            {
                surface.Capture = false;
            }
        };

        surface.MouseCaptureChanged += delegate
        {
            if (!dragging || surface.Capture)
            {
                return;
            }
            dragging = false;
            if (moved)
            {
                MovePaper(Location);
            }
        };

        surface.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !moved)
            {
                if (surface == this && IsInRightResizeZone(e.X))
                {
                    return;
                }
                AddTask();
            }
        };
    }

    private bool IsInRightResizeZone(int clientX)
    {
        int grip = Math.Max(S(6), Padding.Right);
        return clientX >= Width - grip;
    }

    private void AttachResize()
    {
        MouseDown += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && IsInRightResizeZone(e.X))
            {
                resizing = true;
                resizeStartPointerX = Cursor.Position.X;
                resizeStartWidth96 = LogicalWidth;
                Capture = true;
            }
        };

        MouseMove += delegate
        {
            if (!resizing || !Capture)
            {
                return;
            }
            int deltaPx = Cursor.Position.X - resizeStartPointerX;
            int delta96 = (int)Math.Round(deltaPx / dpiScale);
            int nextWidth96 = Math.Max(MinWidth96, Math.Min(MaxWidth96, resizeStartWidth96 + delta96));
            if (nextWidth96 != Data.width)
            {
                Data.width = nextWidth96;
                ApplyDpiLayout(false);
            }
        };

        MouseUp += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && resizing)
            {
                Capture = false;
            }
        };

        MouseCaptureChanged += delegate
        {
            if (!resizing || Capture)
            {
                return;
            }
            resizing = false;
            FitPaper(Location);
            app.Save();
        };
    }

    public void MovePaper(Point requested)
    {
        FitPaper(requested);
        app.Save();
    }

    public void Recolor(string color)
    {
        Data.color = color;
        ApplyColor();
        app.Save();
    }

    public void ApplyColor()
    {
        BackColor = ColorTranslator.FromHtml(Data.color);
        timerBar.BackColor = Blend(BackColor, Color.Black, 0.04);
        timerModeButton.BackColor = Blend(BackColor, Color.White, 0.25);
        timerBar.Invalidate();
        undoBar.BackColor = Blend(BackColor, Color.Black, 0.05);
        undoActionBtn.BackColor = undoBar.BackColor;
        undoDismissBtn.BackColor = undoBar.BackColor;
        undoBar.Invalidate();
        foreach (Control c in tasks.Controls)
        {
            foreach (Control child in c.Controls)
            {
                if (child is TextBox)
                {
                    child.BackColor = BackColor;
                }
            }
        }
    }

    public TextBox AddTask()
    {
        TaskItem task = new TaskItem();
        task.text = "";
        int insertIndex = Data.tasks.Count;
        TextBox edit = AddRow(task, insertIndex);
        Control row = edit.Parent;
        Data.tasks.Add(task);
        blank.Hide();
        RelayoutRows(true);
        edit.Focus();
        tasks.ScrollControlIntoView(row);
        return edit;
    }

    public void DeleteTaskAt(int index)
    {
        if (index < 0 || index >= Data.tasks.Count)
        {
            return;
        }
        TaskItem target = Data.tasks[index];
        int panelIndex = 0;
        foreach (Control c in tasks.Controls)
        {
            Panel row = c as Panel;
            if (row == null)
            {
                continue;
            }
            if (panelIndex == index)
            {
                RemoveTaskRow(target, row, true);
                app.Save();
                return;
            }
            panelIndex++;
        }
    }

    private void RemoveTaskRow(TaskItem task, Control row, bool offerUndo)
    {
        int oldIndex = Data.tasks.IndexOf(task);
        if (oldIndex < 0)
        {
            return;
        }
        Data.tasks.RemoveAt(oldIndex);
        if (row != null && !row.IsDisposed)
        {
            tasks.Controls.Remove(row);
            row.Dispose();
        }
        if (offerUndo && !string.IsNullOrWhiteSpace(task.text))
        {
            ShowUndoBar(task, oldIndex);
        }
        RelayoutRows(true);
    }

    private void ShowUndoBar(TaskItem deletedTask, int deletedIndex)
    {
        lastDeletedTask = deletedTask;
        lastDeletedIndex = deletedIndex;
        string snippet = (deletedTask.text ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        undoLabel.Text = "已删除：" + snippet;
        undoBarActive = true;
        undoBar.Visible = true;
        LayoutUndoBarControls();
        undoHideTimer.Stop();
        undoHideTimer.Start();
        FitPaper(Location);
    }

    public void HideUndoBar()
    {
        undoHideTimer.Stop();
        if (!undoBarActive && !undoBar.Visible)
        {
            return;
        }
        undoBarActive = false;
        undoBar.Visible = false;
        lastDeletedTask = null;
        FitPaper(Location);
    }

    public bool UndoLastTaskDelete()
    {
        if (!undoBarActive || lastDeletedTask == null)
        {
            return false;
        }
        TaskItem restored = lastDeletedTask;
        int insertIndex = Math.Max(0, Math.Min(Data.tasks.Count, lastDeletedIndex));
        undoHideTimer.Stop();
        undoBarActive = false;
        undoBar.Visible = false;
        lastDeletedTask = null;

        Data.tasks.Insert(insertIndex, restored);
        TextBox edit = AddRow(restored, insertIndex);
        SyncRowOrderWithData();
        blank.Hide();
        RelayoutRows(true);
        tasks.ScrollControlIntoView(edit.Parent);
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
        return true;
    }

    public bool MoveTask(TaskItem task, int delta)
    {
        int curIdx = Data.tasks.IndexOf(task);
        if (curIdx < 0)
        {
            return false;
        }
        int targetIdx = Math.Max(0, Math.Min(Data.tasks.Count - 1, curIdx + delta));
        if (targetIdx == curIdx)
        {
            return false;
        }
        return MoveTaskToIndex(task, targetIdx);
    }

    public bool MoveTaskToIndex(TaskItem task, int targetIndex)
    {
        int curIdx = Data.tasks.IndexOf(task);
        if (curIdx < 0)
        {
            return false;
        }
        int clamped = Math.Max(0, Math.Min(Data.tasks.Count - 1, targetIndex));
        if (clamped == curIdx)
        {
            return false;
        }
        Data.tasks.RemoveAt(curIdx);
        Data.tasks.Insert(clamped, task);
        SyncRowOrderWithData();
        RelayoutRows(false);
        return true;
    }

    private void SyncRowOrderWithData()
    {
        tasks.SuspendLayout();
        try
        {
            tasks.Controls.SetChildIndex(blank, 0);
            for (int i = 0; i < Data.tasks.Count; i++)
            {
                TaskItem item = Data.tasks[i];
                foreach (Control c in tasks.Controls)
                {
                    Panel row = c as Panel;
                    if (row != null && row.Tag == item)
                    {
                        tasks.Controls.SetChildIndex(row, i + 1);
                        break;
                    }
                }
            }
        }
        finally
        {
            tasks.ResumeLayout(false);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Z) && undoBarActive)
        {
            TextBox tb = ActiveControl as TextBox;
            if (tb == null || !tb.CanUndo)
            {
                if (UndoLastTaskDelete())
                {
                    return true;
                }
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private int GetRowAvailableWidth()
    {
        int paddingTotal = Padding.Left + Padding.Right;
        int w = S(LogicalWidth) - paddingTotal;
        if (tasks.VerticalScroll.Visible)
        {
            w -= SystemInformation.VerticalScrollBarWidth;
        }
        return Math.Max(S(140), w);
    }

    private int MeasureTextAreaHeight(string text, int textWidth)
    {
        string sample = string.IsNullOrEmpty(text) ? "测试" : (text.EndsWith("\n") ? text + " " : text);
        Size measured = TextRenderer.MeasureText(
            sample,
            noteFont,
            new Size(Math.Max(S(40), textWidth), int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
        return Math.Max(S(24), measured.Height + S(8));
    }

    private int MeasureRowHeight(string text, int textWidth, bool hasReminderBadge)
    {
        int editH = MeasureTextAreaHeight(text, textWidth);
        int needed = editH + S(4) + (hasReminderBadge ? S(18) : 0);
        return Math.Max(S(MinRowHeight96) + (hasReminderBadge ? S(14) : 0), needed);
    }

    public void RelayoutRows(bool fitPaper)
    {
        int rowWidth = GetRowAvailableWidth();
        int gripW = S(10);
        int checkX = S(11);
        int checkY = S(3);
        int checkW = S(18);
        int checkH = S(21);
        int actionWidth = S(40);
        int textX = S(32);
        int textY = S(3);
        int textWidth = Math.Max(S(80), rowWidth - textX - actionWidth);
        int gap = S(RowGap96);

        int y = tasks.AutoScrollPosition.Y;
        int totalHeight = 0;
        int count = 0;

        foreach (Control c in tasks.Controls)
        {
            Panel row = c as Panel;
            if (row == null)
            {
                continue;
            }

            CheckBox check = row.Controls.Count > 0 ? row.Controls[0] as CheckBox : null;
            TextBox edit = row.Controls.Count > 1 ? row.Controls[1] as TextBox : null;
            PaperButton delBtn = row.Controls.Count > 2 ? row.Controls[2] as PaperButton : null;
            PaperButton remBtn = row.Controls.Count > 3 ? row.Controls[3] as PaperButton : null;
            Label badge = row.Controls.Count > 4 ? row.Controls[4] as Label : null;
            Control grip = row.Controls.Count > 5 ? row.Controls[5] : null;

            bool hasBadge = badge != null && !string.IsNullOrEmpty(badge.Text);
            string txt = edit != null ? edit.Text : string.Empty;
            int editHeight = MeasureTextAreaHeight(txt, textWidth);
            int rowHeight = MeasureRowHeight(txt, textWidth, hasBadge);

            row.Bounds = new Rectangle(0, y + totalHeight, rowWidth, rowHeight);

            if (grip != null)
            {
                grip.Bounds = new Rectangle(0, S(3), gripW, S(22));
            }
            if (check != null)
            {
                check.Bounds = new Rectangle(checkX, checkY, checkW, checkH);
            }
            if (edit != null)
            {
                int boxH = hasBadge ? editHeight : Math.Max(S(24), rowHeight - S(4));
                edit.Bounds = new Rectangle(textX, textY, textWidth, boxH);
            }
            if (delBtn != null)
            {
                delBtn.ApplyScale(dpiScale);
                delBtn.Location = new Point(rowWidth - delBtn.Width - S(1), S(3));
            }
            if (remBtn != null && delBtn != null)
            {
                remBtn.ApplyScale(dpiScale);
                remBtn.Location = new Point(delBtn.Left - remBtn.Width - S(2), S(3));
            }
            if (badge != null)
            {
                badge.Bounds = new Rectangle(textX, textY + editHeight, textWidth, hasBadge ? S(17) : 0);
            }

            totalHeight += rowHeight + gap;
            count++;
        }

        blank.Visible = count == 0;
        tasks.AutoScrollMinSize = new Size(0, totalHeight);

        if (fitPaper)
        {
            FitPaper(Location);
        }
    }

    public void Rearrange()
    {
        RelayoutRows(false);
    }

    public void RefreshTaskReminderUi(TaskItem task)
    {
        if (task == null)
        {
            return;
        }
        bool changed = false;
        foreach (Control c in tasks.Controls)
        {
            Panel row = c as Panel;
            if (row == null || row.Tag != task)
            {
                continue;
            }
            PaperButton remBtn = row.Controls.Count > 3 ? row.Controls[3] as PaperButton : null;
            Label badge = row.Controls.Count > 4 ? row.Controls[4] as Label : null;
            ApplyRowReminderState(task, remBtn, badge);
            changed = true;
            break;
        }
        if (changed)
        {
            RelayoutRows(true);
            if (ClickThrough && NoteVisible)
            {
                ShowNote(true);
            }
        }
    }

    public void RefreshAllReminderBadges()
    {
        bool any = false;
        foreach (Control c in tasks.Controls)
        {
            Panel row = c as Panel;
            if (row == null)
            {
                continue;
            }
            TaskItem task = row.Tag as TaskItem;
            if (task == null)
            {
                continue;
            }
            PaperButton remBtn = row.Controls.Count > 3 ? row.Controls[3] as PaperButton : null;
            Label badge = row.Controls.Count > 4 ? row.Controls[4] as Label : null;
            ApplyRowReminderState(task, remBtn, badge);
            any = true;
        }
        if (any && ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    public void MarkTaskDone(TaskItem task)
    {
        if (task == null)
        {
            return;
        }
        task.done = true;
        foreach (Control c in tasks.Controls)
        {
            Panel row = c as Panel;
            if (row != null && row.Tag == task)
            {
                CheckBox check = row.Controls.Count > 0 ? row.Controls[0] as CheckBox : null;
                if (check != null && !check.Checked)
                {
                    check.Checked = true;
                    return;
                }
                PaperButton remBtn = row.Controls.Count > 3 ? row.Controls[3] as PaperButton : null;
                Label badge = row.Controls.Count > 4 ? row.Controls[4] as Label : null;
                ApplyRowReminderState(task, remBtn, badge);
                break;
            }
        }
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    private void ApplyRowReminderState(TaskItem task, PaperButton remBtn, Label badge)
    {
        DateTime now = DateTime.Now;
        string text = ReminderSchedule.FormatBadge(task, now);
        bool hasReminder = !string.IsNullOrEmpty(text);

        if (remBtn != null && !remBtn.IsDisposed)
        {
            remBtn.Locked = hasReminder;
            remBtn.AccessibleName = hasReminder ? "编辑或清除提醒" : "设置定时提醒";
            tips.SetToolTip(remBtn, hasReminder ? ("已设提醒：" + text) : "设置定时提醒");
            remBtn.Invalidate();
        }
        if (badge != null && !badge.IsDisposed)
        {
            badge.Text = text;
            badge.Visible = hasReminder;
            if (task.done)
            {
                badge.ForeColor = Color.DimGray;
            }
            else if (ReminderSchedule.IsOverdue(task, now))
            {
                badge.ForeColor = Color.FromArgb(182, 46, 42);
            }
            else
            {
                badge.ForeColor = Color.FromArgb(42, 92, 166);
            }
        }
    }

    private void EditTaskReminder(Panel row, TaskItem task, PaperButton remBtn, Label badge)
    {
        activeReminderRow = row;
        try
        {
            using (ReminderDialog dlg = new ReminderDialog(task, dpiScale))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                if (dlg.Cleared)
                {
                    task.remindAt = null;
                    task.remindRepeat = ReminderSchedule.RepeatNone;
                    task.lastRemindedAt = null;
                }
                else
                {
                    task.remindAt = ReminderSchedule.FormatIso(dlg.SelectedDateTime);
                    task.remindRepeat = dlg.SelectedRepeat;
                    task.lastRemindedAt = null;
                }
                ApplyRowReminderState(task, remBtn, badge);
                RelayoutRows(true);
                app.Save();
            }
        }
        finally
        {
            activeReminderRow = null;
        }
    }

    private TextBox AddRow(TaskItem task, int index)
    {
        Panel row = new Panel();
        row.Tag = task;

        CheckBox check = new CheckBox();
        check.Checked = task.done;
        check.AccessibleName = "完成待办";

        TextBox edit = new TextBox();
        edit.Multiline = true;
        edit.WordWrap = true;
        edit.BorderStyle = BorderStyle.None;
        edit.BackColor = BackColor;
        edit.Text = task.text;
        edit.AccessibleName = "待办内容";

        PaperButton deleteBtn = new PaperButton("delete-task");
        deleteBtn.AccessibleName = "删除待办";
        deleteBtn.Visible = false;
        tips.SetToolTip(deleteBtn, "删除此待办");

        PaperButton remindBtn = new PaperButton("remind");
        remindBtn.AccessibleName = "设置定时提醒";
        remindBtn.Visible = false;

        Label remindBadge = new Label();
        remindBadge.Font = badgeFont;
        remindBadge.AutoEllipsis = true;
        remindBadge.Cursor = Cursors.Hand;
        remindBadge.TextAlign = ContentAlignment.MiddleLeft;
        tips.SetToolTip(remindBadge, "点击修改或清除提醒");

        Panel dragGrip = new Panel();
        dragGrip.AccessibleName = "拖动排序";
        dragGrip.Cursor = Cursors.SizeNS;
        dragGrip.Visible = false;
        tips.SetToolTip(dragGrip, "上下拖动调整顺序（编辑时也可按 Alt+↑ / ↓）");
        dragGrip.Paint += delegate(object sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(148, 138, 126)))
            {
                float dotR = Math.Max(1.4f, 1.5f * dpiScale);
                float col1 = dragGrip.Width * 0.25f;
                float col2 = dragGrip.Width * 0.65f;
                for (int rIdx = 0; rIdx < 3; rIdx++)
                {
                    float py = dragGrip.Height * 0.25f + rIdx * dragGrip.Height * 0.23f;
                    e.Graphics.FillEllipse(dotBrush, col1, py, dotR, dotR);
                    e.Graphics.FillEllipse(dotBrush, col2, py, dotR, dotR);
                }
            }
        };

        bool draggingTask = false;
        dragGrip.MouseDown += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            draggingTask = true;
            dragGrip.Capture = true;
        };
        dragGrip.MouseMove += delegate
        {
            if (!draggingTask || !dragGrip.Capture)
            {
                return;
            }
            int cursorY = tasks.PointToClient(Cursor.Position).Y;
            int targetIdx = 0;
            int panelIdx = 0;
            foreach (Control c in tasks.Controls)
            {
                Panel p = c as Panel;
                if (p == null)
                {
                    continue;
                }
                int midY = p.Top + p.Height / 2;
                if (cursorY > midY)
                {
                    targetIdx = panelIdx + 1;
                }
                panelIdx++;
            }
            if (targetIdx >= Data.tasks.Count)
            {
                targetIdx = Data.tasks.Count - 1;
            }
            MoveTaskToIndex(task, targetIdx);
        };
        dragGrip.MouseUp += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && dragGrip.Capture)
            {
                dragGrip.Capture = false;
            }
        };
        dragGrip.MouseCaptureChanged += delegate
        {
            if (!draggingTask || dragGrip.Capture)
            {
                return;
            }
            draggingTask = false;
            app.Save();
        };

        Action syncStyle = delegate
        {
            edit.Font = check.Checked ? strike : noteFont;
            edit.ForeColor = check.Checked ? Color.DimGray : Color.FromArgb(44, 40, 36);
            ApplyRowReminderState(task, remindBtn, remindBadge);
        };
        syncStyle();

        Action refreshActionButtons = delegate
        {
            if (row.IsDisposed || deleteBtn.IsDisposed || remindBtn.IsDisposed || dragGrip.IsDisposed)
            {
                return;
            }
            bool pointerInside = row.Visible && row.ClientRectangle.Contains(row.PointToClient(Cursor.Position));
            bool show = pointerInside || edit.Focused || draggingTask;
            deleteBtn.Visible = show;
            remindBtn.Visible = show;
            dragGrip.Visible = show;
        };

        check.CheckedChanged += delegate
        {
            task.done = check.Checked;
            syncStyle();
            app.Save();
        };

        int lastRowHeight = 0;
        edit.TextChanged += delegate
        {
            task.text = edit.Text;
            int rowWidth = GetRowAvailableWidth();
            int textW = Math.Max(S(80), rowWidth - S(32) - S(40));
            bool hasBadge = !string.IsNullOrEmpty(remindBadge.Text);
            int nextHeight = MeasureRowHeight(edit.Text, textW, hasBadge);
            if (lastRowHeight != 0 && nextHeight != lastRowHeight)
            {
                RelayoutRows(true);
                tasks.ScrollControlIntoView(row);
            }
            lastRowHeight = nextHeight;
            app.ScheduleSave();
        };

        edit.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.Alt && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                int delta = e.KeyCode == Keys.Up ? -1 : 1;
                if (MoveTask(task, delta))
                {
                    tasks.ScrollControlIntoView(row);
                    edit.Focus();
                    app.Save();
                }
                return;
            }
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;
                ActiveControl = null;
            }
        };

        edit.GotFocus += delegate { refreshActionButtons(); };

        edit.LostFocus += delegate
        {
            bool interactingWithRowAction = activeReminderRow == row ||
                ActiveControl == remindBtn ||
                ActiveControl == deleteBtn ||
                ActiveControl == remindBadge ||
                draggingTask;
            if (!interactingWithRowAction && string.IsNullOrWhiteSpace(edit.Text))
            {
                RemoveTaskRow(task, row, false);
                app.Save();
                return;
            }
            app.FlushPendingSave();
            refreshActionButtons();
        };

        row.MouseEnter += delegate { refreshActionButtons(); };
        row.MouseLeave += delegate { refreshActionButtons(); };
        edit.MouseEnter += delegate { refreshActionButtons(); };
        edit.MouseLeave += delegate { refreshActionButtons(); };
        check.MouseEnter += delegate { refreshActionButtons(); };
        check.MouseLeave += delegate { refreshActionButtons(); };
        deleteBtn.MouseEnter += delegate { refreshActionButtons(); };
        deleteBtn.MouseLeave += delegate { refreshActionButtons(); };
        remindBtn.MouseEnter += delegate { refreshActionButtons(); };
        remindBtn.MouseLeave += delegate { refreshActionButtons(); };
        remindBadge.MouseEnter += delegate { refreshActionButtons(); };
        remindBadge.MouseLeave += delegate { refreshActionButtons(); };
        dragGrip.MouseEnter += delegate { refreshActionButtons(); };
        dragGrip.MouseLeave += delegate { refreshActionButtons(); };

        remindBtn.Click += delegate { EditTaskReminder(row, task, remindBtn, remindBadge); };
        remindBadge.Click += delegate { EditTaskReminder(row, task, remindBtn, remindBadge); };

        deleteBtn.Click += delegate
        {
            RemoveTaskRow(task, row, true);
            app.Save();
        };

        row.Controls.AddRange(new Control[] { check, edit, deleteBtn, remindBtn, remindBadge, dragGrip });
        tasks.Controls.Add(row);

        // Position this row immediately; RelayoutRows adjusts exact dynamic height.
        int rowW = GetRowAvailableWidth();
        bool initBadge = !string.IsNullOrEmpty(remindBadge.Text);
        int textAreaW = Math.Max(S(80), rowW - S(32) - S(40));
        int editH = MeasureTextAreaHeight(task.text, textAreaW);
        int rowH = MeasureRowHeight(task.text, textAreaW, initBadge);
        row.Bounds = new Rectangle(0, index * (rowH + S(RowGap96)) + tasks.AutoScrollPosition.Y, rowW, rowH);
        dragGrip.Bounds = new Rectangle(0, S(3), S(10), S(22));
        check.Bounds = new Rectangle(S(11), S(3), S(18), S(21));
        edit.Bounds = new Rectangle(S(32), S(3), textAreaW, initBadge ? editH : Math.Max(S(24), rowH - S(4)));
        deleteBtn.ApplyScale(dpiScale);
        deleteBtn.Location = new Point(rowW - deleteBtn.Width - S(1), S(3));
        remindBtn.ApplyScale(dpiScale);
        remindBtn.Location = new Point(deleteBtn.Left - remindBtn.Width - S(2), S(3));
        remindBadge.Bounds = new Rectangle(S(32), S(3) + editH, textAreaW, initBadge ? S(17) : 0);
        lastRowHeight = rowH;

        return edit;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (undoHideTimer != null)
            {
                undoHideTimer.Stop();
                undoHideTimer.Dispose();
            }
            if (undoFont != null)
            {
                undoFont.Dispose();
            }
            if (timerTicker != null)
            {
                timerTicker.Stop();
                timerTicker.Dispose();
            }
            if (timerMenu != null)
            {
                timerMenu.Dispose();
            }
            if (badgeFont != null)
            {
                badgeFont.Dispose();
            }
            if (timerModeFont != null)
            {
                timerModeFont.Dispose();
            }
            if (timerClockFont != null)
            {
                timerClockFont.Dispose();
            }
            if (overlay != null)
            {
                overlay.Dispose();
            }
            menu.Dispose();
            tips.Dispose();
        }
        base.Dispose(disposing);
    }
}
