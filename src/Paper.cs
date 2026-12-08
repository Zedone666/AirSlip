using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

public class Paper : Form
{
    private class DeletedTaskEntry
    {
        public TaskItem Task;
        public int Index;
    }

    public const int DefaultWidth96 = 255;
    public const int MinWidth96 = 200;
    public const int MaxWidth96 = 640;
    public const int MinimumPaperHeight96 = 124;
    public const int TopBarHeight96 = 34;
    public const int TimerBarHeight96 = 38;
    public const int MinRowHeight96 = 44;
    public const int RowGap96 = 2;

    private const int UndoBarHeight96 = 32;

    private readonly DesktopNotes app;
    private readonly Panel topBar;
    private readonly PaperButton timerToggleButton;
    private readonly Label titleLabel;
    private readonly TextBox titleEdit;
    private readonly FlowLayoutPanel topButtons;
    private readonly Panel timerBar;
    private readonly RoundedButton timerModeButton;
    private readonly Label timerClockLabel;
    private readonly PaperButton timerPlayButton;
    private readonly PaperButton timerResetButton;
    private ContextMenuStrip timerMenu;
    private readonly System.Windows.Forms.Timer timerTicker;
    private readonly NoteTimerController timerController;
    private readonly Panel undoBar;
    private readonly Label undoLabel;
    private readonly RoundedButton undoActionBtn;
    private readonly Button undoDismissBtn;
    private readonly System.Windows.Forms.Timer undoHideTimer;
    private readonly Panel tasks;
    private readonly Label blank;
    private Font noteFont;
    private Font strike;
    private Font titleFont;
    private Font badgeFont;
    private Font timerModeFont;
    private Font timerClockFont;
    private Font undoFont;
    private ContextMenuStrip menu;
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
    private bool titleEditing;

    private bool resizing;
    private int resizeStartPointerX;
    private int resizeStartWidth96;
    private Panel activeReminderRow;
    private List<DeletedTaskEntry> lastDeletedBatch;
    private bool undoBarActive;

    private Note dataField;
    private bool clickThroughField;

    public Paper(DesktopNotes app, Note note)
    {
        this.app = app;
        Data = note;
        NotesStore.EnsureMetadata(Data);

        AutoScaleMode = AutoScaleMode.None;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        Text = "浮笺 · AirSlip";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = note.pinned;
        Activated += delegate { app.MarkLastActiveNote(Data.id); };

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

        string uiFontName = Lang.UiFontName;
        string family = string.IsNullOrEmpty(note.fontFamily) ? uiFontName : note.fontFamily;
        noteFont = CreateSafeFont(family, 10f, FontStyle.Regular);
        Font = noteFont;
        strike = new Font(noteFont, FontStyle.Strikeout);
        titleFont = new Font(uiFontName, 9.2f, FontStyle.Bold);
        badgeFont = new Font(uiFontName, 8.2f, FontStyle.Regular);
        timerModeFont = new Font(uiFontName, 8.2f, FontStyle.Regular);
        timerClockFont = new Font(uiFontName, 10.5f, FontStyle.Bold);
        undoFont = new Font(uiFontName, 8.4f, FontStyle.Regular);

        undoHideTimer = new System.Windows.Forms.Timer();
        undoHideTimer.Interval = 6000;
        undoHideTimer.Tick += delegate { HideUndoBar(); };

        undoBar = new Panel();
        undoBar.Dock = DockStyle.Bottom;
        undoBar.Visible = false;
        undoBar.Paint += delegate(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float padV = S(2);
            float hRect = Math.Max(4f, undoBar.Height - padV * 2f);
            using (GraphicsPath pill = UiTheme.CreateRoundedRect(0.5f, padV, Math.Max(4f, undoBar.Width - 2f), hRect, DpiHelper.ScaleF(7.5f, dpiScale)))
            using (SolidBrush pillBrush = new SolidBrush(UiTheme.BlendColor(BackColor, Color.Black, 0.055)))
            {
                g.FillPath(pillBrush, pill);
            }
        };

        undoLabel = new Label();
        undoLabel.Font = undoFont;
        undoLabel.BackColor = Color.Transparent;
        undoLabel.ForeColor = Color.FromArgb(62, 56, 49);
        undoLabel.AutoEllipsis = true;
        undoLabel.TextAlign = ContentAlignment.MiddleLeft;

        undoActionBtn = new RoundedButton();
        undoActionBtn.Text = "撤销 (Ctrl+Z)";
        undoActionBtn.Font = undoFont;
        undoActionBtn.CornerRadius96 = 5f;
        undoActionBtn.DrawBorder = false;
        undoActionBtn.TextColor = Color.FromArgb(42, 92, 166);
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

        titleLabel = new Label();
        titleLabel.Font = titleFont;
        titleLabel.ForeColor = Color.FromArgb(52, 47, 42);
        titleLabel.BackColor = Color.Transparent;
        titleLabel.AutoEllipsis = true;
        titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        titleLabel.Visible = false;
        titleLabel.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || moved)
            {
                return;
            }
            if (Data.collapsed)
            {
                ToggleCollapsed();
            }
            else
            {
                BeginTitleEdit();
            }
        };
        topBar.Controls.Add(titleLabel);

        titleEdit = new TextBox();
        titleEdit.Font = titleFont;
        titleEdit.BorderStyle = BorderStyle.FixedSingle;
        titleEdit.MaxLength = 60;
        titleEdit.Visible = false;
        titleEdit.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                CommitTitleEdit(true);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                CommitTitleEdit(false);
            }
        };
        titleEdit.LostFocus += delegate { CommitTitleEdit(true); };
        topBar.Controls.Add(titleEdit);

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
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float padV = S(3);
            float hRect = Math.Max(4f, timerBar.Height - padV * 2f);
            using (GraphicsPath pill = UiTheme.CreateRoundedRect(0.5f, padV, Math.Max(4f, timerBar.Width - 2f), hRect, DpiHelper.ScaleF(8f, dpiScale)))
            using (SolidBrush pillBrush = new SolidBrush(UiTheme.BlendColor(BackColor, Color.Black, 0.045)))
            {
                g.FillPath(pillBrush, pill);
            }
        };

        timerModeButton = new RoundedButton();
        timerModeButton.CornerRadius96 = 5.5f;
        timerModeButton.Font = timerModeFont;
        timerModeButton.TextColor = Color.FromArgb(52, 48, 42);
        timerModeButton.BorderColor = Color.FromArgb(65, 60, 52, 40);
        timerModeButton.TabStop = false;
        timerModeButton.Click += delegate
        {
            timerMenu.Show(timerModeButton, new Point(0, timerModeButton.Height + 2));
        };
        tips.SetToolTip(timerModeButton, "切换计时模式与预设时长");

        timerClockLabel = new Label();
        timerClockLabel.Font = timerClockFont;
        timerClockLabel.BackColor = Color.Transparent;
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
        AttachTopBarHoverTracking(titleLabel);
        AttachTopBarHoverTracking(passthroughButton);
        AttachTopBarHoverTracking(pinButton);
        AttachTopBarHoverTracking(minimizeButton);
        AttachTopBarHoverTracking(closeButton);

        menu = app.PaperMenu(this);
        ContextMenuStrip = menu;

        AttachDrag(topBar, false);
        AttachDrag(titleLabel, false);
        AttachDrag(blank, true);
        AttachDrag(tasks, true);
        AttachDrag(this, true);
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
        ApplyLocalizedStaticUi();
        RefreshPin();
        RefreshTitleUi();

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

    public bool IsTitleLabelVisible
    {
        get { return titleLabel != null && titleLabel.Visible; }
    }

    public string TitleDisplayText
    {
        get { return titleLabel != null ? titleLabel.Text : string.Empty; }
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
            return new Font(Lang.UiFontName, ptSize, style);
        }
    }

    private void ApplyLocalizedStaticUi()
    {
        Text = Lang.T("浮笺 · AirSlip", "AirSlip");
        blank.Text = Lang.T("双击添加待办", "Double-click to add a task");
        undoActionBtn.Text = Lang.T("撤销 (Ctrl+Z)", "Undo (Ctrl+Z)");

        timerToggleButton.AccessibleName = Lang.T("展开或收起计时器", "Show or hide timer");
        tips.SetToolTip(timerToggleButton, Lang.T("计时器（倒计时 / 番茄钟 / 正计时）", "Timer (Countdown / Pomodoro / Stopwatch)"));
        tips.SetToolTip(timerModeButton, Lang.T("切换计时模式与预设时长", "Switch timer mode and presets"));
        tips.SetToolTip(timerClockLabel, Lang.T("点击开始或暂停计时", "Click to start or pause timer"));
        timerPlayButton.AccessibleName = Lang.T("开始或暂停计时", "Start or pause timer");
        tips.SetToolTip(timerPlayButton, Lang.T("开始 / 暂停", "Start / Pause"));
        timerResetButton.AccessibleName = Lang.T("复位计时器", "Reset timer");
        tips.SetToolTip(timerResetButton, Lang.T("复位", "Reset"));

        passthroughButton.AccessibleName = Lang.T("开启这张便签的透明穿透", "Enable transparent click-through for this note");
        minimizeButton.AccessibleName = Lang.T("最小化到系统托盘", "Minimize to tray");
        closeButton.AccessibleName = Lang.T("关闭便签", "Close note");
        tips.SetToolTip(passthroughButton, Lang.T("开启透明穿透", "Transparent click-through"));
        tips.SetToolTip(minimizeButton, minimizeButton.AccessibleName);
        tips.SetToolTip(closeButton, closeButton.AccessibleName);
    }

    public void RefreshLanguageUi()
    {
        if (IsDisposed)
        {
            return;
        }
        ApplyLocalizedStaticUi();

        if (undoBarActive && lastDeletedBatch != null && lastDeletedBatch.Count > 0)
        {
            if (lastDeletedBatch.Count > 1)
            {
                undoLabel.Text = string.Format(Lang.T("已清理 {0} 项已完成", "Cleared {0} done"), lastDeletedBatch.Count);
            }
            else if (lastDeletedBatch[0] != null && lastDeletedBatch[0].Task != null)
            {
                string snippet = (lastDeletedBatch[0].Task.text ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
                undoLabel.Text = Lang.T("已删除：", "Deleted: ") + snippet;
            }
        }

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
            TaskItem task = row.Tag as TaskItem;

            if (check != null) check.AccessibleName = Lang.T("完成待办", "Complete task");
            if (edit != null) edit.AccessibleName = Lang.T("待办内容", "Task content");
            if (delBtn != null)
            {
                delBtn.AccessibleName = Lang.T("删除待办", "Delete task");
                tips.SetToolTip(delBtn, Lang.T("删除此待办", "Delete task"));
            }
            if (badge != null)
            {
                tips.SetToolTip(badge, Lang.T("点击修改或清除提醒", "Click to edit or clear reminder"));
            }
            if (grip != null)
            {
                grip.AccessibleName = Lang.T("拖动排序", "Drag to reorder");
                tips.SetToolTip(grip, Lang.T("上下拖动调整顺序（编辑时也可按 Alt+↑ / ↓）", "Drag vertically to reorder (or Alt+Up/Down while editing)"));
            }
            if (task != null)
            {
                ApplyRowReminderState(task, remBtn, badge);
            }
        }

        ContextMenuStrip prevMenu = menu;
        menu = app.PaperMenu(this);
        ContextMenuStrip = menu;
        if (prevMenu != null)
        {
            prevMenu.Dispose();
        }

        RefreshPin();
        RefreshTimerUi();
        RefreshTitleUi();
        LayoutUndoBarControls();
        LayoutTimerBarControls();
        RelayoutRows(true);
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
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
        float createdScale = DpiHelper.GetScaleForControl(this);
        if (Math.Abs(createdScale - dpiScale) > 0.01f)
        {
            dpiScale = createdScale;
            ApplyDpiLayout(false);
        }
        ApplyWindowShape();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        LayoutTopBarTitle();
        ApplyWindowShape();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float radius = UiTheme.GetVisualCornerRadius(dpiScale);
        RectangleF rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 2f), Math.Max(1f, Height - 2f));
        Color borderColor = UiTheme.GetNoteBorderColor(BackColor);
        using (GraphicsPath path = UiTheme.CreateRoundedRect(rect.X, rect.Y, rect.Width, rect.Height, radius))
        using (Pen pen = new Pen(borderColor, DpiHelper.ScaleF(1.05f, dpiScale)))
        {
            g.DrawPath(pen, path);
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
        Padding = new Padding(S(12), S(2), S(12), Data.collapsed ? S(1) : S(11));
        topBar.Height = S(32);

        timerToggleButton.ApplyScale(dpiScale);
        timerToggleButton.Location = new Point(0, S(2));

        passthroughButton.ApplyScale(dpiScale);
        pinButton.ApplyScale(dpiScale);
        minimizeButton.ApplyScale(dpiScale);
        closeButton.ApplyScale(dpiScale);

        topButtons.Padding = new Padding(0, S(2), 0, 0);
        topButtons.Width = passthroughButton.Width + pinButton.Width + minimizeButton.Width + closeButton.Width;

        Width = S(LogicalWidth);

        tasks.Visible = !Data.collapsed;
        timerBar.Visible = !Data.collapsed && Data.timerVisible;
        timerBar.Height = S(TimerBarHeight96);
        timerModeButton.DpiScale = dpiScale;
        timerPlayButton.ApplyScale(dpiScale);
        timerResetButton.ApplyScale(dpiScale);
        LayoutTimerBarControls();

        undoBar.Height = S(UndoBarHeight96);
        undoActionBtn.DpiScale = dpiScale;
        LayoutUndoBarControls();
        LayoutTopBarTitle();
    }

    private void LayoutTopBarTitle()
    {
        if (topBar == null || titleLabel == null || titleEdit == null)
        {
            return;
        }
        int left = (timerToggleButton != null && timerToggleButton.Visible)
            ? (timerToggleButton.Right + S(4))
            : 0;
        int innerW = Math.Max(S(140), Width - Padding.Left - Padding.Right);
        int right = Math.Max(left + S(24), innerW - topButtons.Width - S(4));
        int titleW = Math.Max(S(24), right - left);
        titleLabel.Bounds = new Rectangle(left, S(2), titleW, S(26));
        titleEdit.Bounds = new Rectangle(left, S(4), titleW, S(22));
    }

    private void LayoutUndoBarControls()
    {
        int barW = Math.Max(S(140), Width - Padding.Left - Padding.Right);
        int barH = undoBar.Height > 0 ? undoBar.Height : S(UndoBarHeight96);
        int padH = S(6);
        int dismissW = S(20);
        int actionW = Lang.IsEnglish ? S(96) : S(82);
        int btnH = S(22);
        int btnY = (barH - btnH) / 2;
        undoDismissBtn.Bounds = new Rectangle(barW - dismissW - S(4), btnY, dismissW, btnH);
        undoActionBtn.Bounds = new Rectangle(undoDismissBtn.Left - actionW - S(2), btnY, actionW, btnH);
        undoLabel.Bounds = new Rectangle(padH + S(2), btnY, Math.Max(S(40), undoActionBtn.Left - padH - S(6)), btnH);
    }

    private void LayoutTimerBarControls()
    {
        int barW = Math.Max(S(140), Width - Padding.Left - Padding.Right);
        int barH = timerBar.Height > 0 ? timerBar.Height : S(TimerBarHeight96);
        int padX = S(6);
        int modeW = Lang.IsEnglish
            ? (barW < S(230) ? S(56) : S(68))
            : (barW < S(215) ? S(50) : S(58));
        int modeH = S(24);
        int ctrlTop = (barH - modeH) / 2;

        timerModeButton.Bounds = new Rectangle(padX, ctrlTop, modeW, modeH);

        int btnY = (barH - timerPlayButton.Height) / 2;
        timerResetButton.Location = new Point(barW - timerResetButton.Width - S(4), btnY);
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
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Show();
            BringToFront();
            return;
        }

        app.FlushPendingSave();

        Rectangle viewport = tasks.Bounds;
        List<OverlayTaskLayout> layouts = new List<OverlayTaskLayout>();
        bool hasMoreBelow = false;

        if (!Data.collapsed)
        {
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
        }

        Rectangle toggleBounds = new Rectangle(
            passthroughButton.PointToScreen(Point.Empty),
            passthroughButton.Size);

        string overlayTimerText = (Data.timerVisible || timerController.Running)
            ? timerController.FormatOverlayText()
            : null;
        string overlayTitle = Data.collapsed
            ? BuildCollapsedSummary()
            : (!string.IsNullOrWhiteSpace(Data.title) ? Data.title.Trim() : null);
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

        double opacity = Data.overlayOpacity > 0 ? Data.overlayOpacity : NoteOverlay.DefaultIdleOpacity;
        string contrast = Data.overlayContrast;
        if (contrast != "light" && contrast != "force-dark")
        {
            contrast = "auto";
        }
        bool darkBg = contrast == "light" || (contrast == "auto" && DpiHelper.IsDarkBackgroundAround(Bounds));

        overlay.HoverFadeEnabled = !app.Settings.hoverFadeDisabled;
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
            timerArea,
            overlayTitle,
            Data.collapsed);
    }

    public void BringToFrontActive()
    {
        EnsureOnScreen();
        if (ClickThrough)
        {
            ShowNote(true);
            return;
        }
        ShowNote(false);
        DpiHelper.ForceBringToFront(this, Data.pinned);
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
        Data.closedAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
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
            RefreshTitleUi();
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
        double clamped = Math.Max(0.15, Math.Min(0.95, opacity));
        Data.overlayOpacity = clamped;
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    public void RefreshHoverFadeSetting()
    {
        if (overlay != null && !overlay.IsDisposed)
        {
            overlay.HoverFadeEnabled = !app.Settings.hoverFadeDisabled;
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
        pinButton.AccessibleName = Data.pinned
            ? Lang.T("取消置顶", "Unpin")
            : Lang.T("锁定在其他窗口上方", "Keep on top");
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

        int undoH = undoBarActive ? undoBar.Height : 0;
        int finalHeight;
        if (Data.collapsed)
        {
            finalHeight = Math.Min(Padding.Top + topBar.Height + Padding.Bottom + undoH, workingArea.Height);
        }
        else
        {
            int extraBarH = Data.timerVisible ? timerBar.Height : 0;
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

            finalHeight = Math.Min(desiredHeight, workingArea.Height);
        }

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
        List<ToolStripMenuItem> quickItems = new List<ToolStripMenuItem>();
        for (int i = 0; i < quickMins.Length; i++)
        {
            int qm = quickMins[i];
            ToolStripMenuItem qItem = new ToolStripMenuItem("快速倒计时 " + qm + " 分钟", null, delegate
            {
                timerController.SetMode(NoteTimerController.ModeCountdown);
                timerController.SetCountdownMinutes(qm);
                OnTimerSettingsChanged();
            });
            quickItems.Add(qItem);
            m.Items.Add(qItem);
        }

        ToolStripItem customCountdownItem = m.Items.Add("自定义倒计时...", null, delegate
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
            countdownItem.Text = Lang.T("倒计时模式", "Countdown");
            pomodoroItem.Text = Lang.T("番茄钟循环", "Pomodoro Cycle");
            stopwatchItem.Text = Lang.T("正计时模式", "Stopwatch");
            for (int i = 0; i < quickItems.Count; i++)
            {
                int qm = quickMins[i];
                quickItems[i].Text = string.Format(Lang.T("快速倒计时 {0} 分钟", "Quick {0} min countdown"), qm);
            }
            customCountdownItem.Text = Lang.T("自定义倒计时...", "Custom Countdown...");
            countdownItem.Checked = timerController.Mode == NoteTimerController.ModeCountdown;
            pomodoroItem.Checked = timerController.Mode == NoteTimerController.ModePomodoro;
            stopwatchItem.Checked = timerController.Mode == NoteTimerController.ModeStopwatch;
            pomoConfigItem.Text = string.Format(
                Lang.T("设置番茄周期（当前 {0}+{1} 分）...", "Pomodoro Settings ({0}+{1} min)..."),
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
        LayoutTopBarTitle();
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
        if (visible && Data.collapsed)
        {
            Data.collapsed = false;
            tasks.Visible = true;
            Padding = new Padding(S(12), S(2), S(12), S(11));
            RefreshTitleUi();
        }
        timerBar.Visible = !Data.collapsed && visible;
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

    private void AttachDrag(Control surface, bool doubleClickAddsTask)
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

        if (doubleClickAddsTask)
        {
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
        else if (surface == topBar)
        {
            surface.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && !moved)
                {
                    ToggleCollapsed();
                }
            };
        }
    }

    public void BeginTitleEdit()
    {
        if (titleEditing)
        {
            return;
        }
        titleEditing = true;
        titleEdit.Text = Data.title ?? string.Empty;
        titleEdit.BackColor = UiTheme.BlendColor(BackColor, Color.White, 0.45);
        titleLabel.Visible = false;
        LayoutTopBarTitle();
        titleEdit.Visible = true;
        titleEdit.BringToFront();
        titleEdit.Focus();
        titleEdit.SelectAll();
    }

    public void SetTitle(string newTitle)
    {
        string normalized = string.IsNullOrWhiteSpace(newTitle) ? null : newTitle.Trim();
        if (normalized != null && normalized.Length > 80)
        {
            normalized = normalized.Substring(0, 80);
        }
        Data.title = normalized;
        RefreshTitleUi();
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    private void CommitTitleEdit(bool save)
    {
        if (!titleEditing)
        {
            return;
        }
        titleEditing = false;
        titleEdit.Visible = false;
        if (save)
        {
            SetTitle(titleEdit.Text);
        }
        else
        {
            RefreshTitleUi();
        }
    }

    private string BuildCollapsedSummary()
    {
        int total = 0;
        int done = 0;
        string firstUndone = null;
        string firstAny = null;
        if (Data.tasks != null)
        {
            for (int i = 0; i < Data.tasks.Count; i++)
            {
                TaskItem t = Data.tasks[i];
                if (t == null)
                {
                    continue;
                }
                string txt = (t.text ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
                if (txt.Length == 0)
                {
                    continue;
                }
                total++;
                if (t.done)
                {
                    done++;
                }
                else if (firstUndone == null)
                {
                    firstUndone = txt;
                }
                if (firstAny == null)
                {
                    firstAny = txt;
                }
            }
        }
        string baseLabel = !string.IsNullOrWhiteSpace(Data.title)
            ? Data.title.Trim()
            : (firstUndone ?? firstAny ?? Lang.T("便签", "Note"));
        string progress = total > 0 ? string.Format(" · {0}/{1}", done, total) : string.Empty;
        return "▸ " + baseLabel + progress;
    }

    private void RefreshTitleUi()
    {
        if (titleLabel == null || titleEdit == null || IsDisposed)
        {
            return;
        }
        if (titleEditing)
        {
            titleLabel.Visible = false;
            LayoutTopBarTitle();
            return;
        }
        if (Data.collapsed)
        {
            titleLabel.Text = BuildCollapsedSummary();
            titleLabel.Visible = true;
            tips.SetToolTip(titleLabel, Lang.T("双击顶部展开便签", "Double-click top bar to expand"));
        }
        else if (!string.IsNullOrWhiteSpace(Data.title))
        {
            titleLabel.Text = Data.title.Trim();
            titleLabel.Visible = true;
            tips.SetToolTip(titleLabel, Lang.T("双击标题修改（双击顶部右侧可折叠）", "Double-click title to edit (double-click top bar to collapse)"));
        }
        else
        {
            titleLabel.Text = string.Empty;
            titleLabel.Visible = false;
            tips.SetToolTip(titleLabel, string.Empty);
        }
        LayoutTopBarTitle();
    }

    public void ToggleCollapsed()
    {
        SetCollapsed(!Data.collapsed);
    }

    public void SetCollapsed(bool collapsed)
    {
        if (titleEditing)
        {
            CommitTitleEdit(true);
        }
        Data.collapsed = collapsed;
        Padding = new Padding(S(12), S(2), S(12), collapsed ? S(1) : S(11));
        tasks.Visible = !collapsed;
        timerBar.Visible = !collapsed && Data.timerVisible;
        RefreshTitleUi();
        if (!collapsed)
        {
            RelayoutRows(false);
        }
        FitPaper(Location);
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
    }

    public int CountCompletedTasks()
    {
        int count = 0;
        if (Data.tasks != null)
        {
            for (int i = 0; i < Data.tasks.Count; i++)
            {
                if (Data.tasks[i] != null && Data.tasks[i].done)
                {
                    count++;
                }
            }
        }
        return count;
    }

    public bool SortDoneTasksToBottom()
    {
        if (Data.tasks == null || Data.tasks.Count < 2)
        {
            return false;
        }
        List<TaskItem> undone = new List<TaskItem>();
        List<TaskItem> done = new List<TaskItem>();
        for (int i = 0; i < Data.tasks.Count; i++)
        {
            TaskItem t = Data.tasks[i];
            if (t == null)
            {
                continue;
            }
            if (t.done)
            {
                done.Add(t);
            }
            else
            {
                undone.Add(t);
            }
        }
        if (done.Count == 0 || undone.Count == 0)
        {
            return false;
        }

        List<TaskItem> combined = new List<TaskItem>(Data.tasks.Count);
        combined.AddRange(undone);
        combined.AddRange(done);

        bool changed = false;
        for (int i = 0; i < combined.Count; i++)
        {
            if (Data.tasks[i] != combined[i])
            {
                changed = true;
                break;
            }
        }
        if (!changed)
        {
            return false;
        }

        Data.tasks.Clear();
        Data.tasks.AddRange(combined);
        SyncRowOrderWithData();
        RelayoutRows(false);
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
        return true;
    }

    public int ClearCompletedTasks()
    {
        if (Data.tasks == null || Data.tasks.Count == 0)
        {
            return 0;
        }
        List<DeletedTaskEntry> batch = new List<DeletedTaskEntry>();
        for (int i = 0; i < Data.tasks.Count; i++)
        {
            TaskItem t = Data.tasks[i];
            if (t != null && t.done)
            {
                DeletedTaskEntry entry = new DeletedTaskEntry();
                entry.Task = t;
                entry.Index = i;
                batch.Add(entry);
            }
        }
        if (batch.Count == 0)
        {
            return 0;
        }

        HashSet<TaskItem> removedSet = new HashSet<TaskItem>();
        for (int i = 0; i < batch.Count; i++)
        {
            removedSet.Add(batch[i].Task);
        }
        for (int i = Data.tasks.Count - 1; i >= 0; i--)
        {
            if (removedSet.Contains(Data.tasks[i]))
            {
                Data.tasks.RemoveAt(i);
            }
        }

        List<Control> rowsToRemove = new List<Control>();
        foreach (Control c in tasks.Controls)
        {
            Panel row = c as Panel;
            if (row != null && row.Tag is TaskItem && removedSet.Contains((TaskItem)row.Tag))
            {
                rowsToRemove.Add(row);
            }
        }
        for (int i = 0; i < rowsToRemove.Count; i++)
        {
            tasks.Controls.Remove(rowsToRemove[i]);
            rowsToRemove[i].Dispose();
        }

        ShowUndoBarForBatch(batch, string.Format(Lang.T("已清理 {0} 项已完成", "Cleared {0} done"), batch.Count));
        RelayoutRows(true);
        RefreshTitleUi();
        app.Save();
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
        return batch.Count;
    }

    public string FormatAsMarkdownChecklist()
    {
        StringBuilder sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(Data.title))
        {
            sb.Append("# ");
            sb.Append(Data.title.Trim());
        }
        if (Data.tasks != null)
        {
            for (int i = 0; i < Data.tasks.Count; i++)
            {
                TaskItem t = Data.tasks[i];
                if (t == null || string.IsNullOrWhiteSpace(t.text))
                {
                    continue;
                }
                if (sb.Length > 0)
                {
                    sb.Append("\r\n");
                }
                string normalized = t.text.Replace("\r\n", "\n").Replace("\r", "\n").Trim();
                string[] lines = normalized.Split('\n');
                sb.Append(t.done ? "- [x] " : "- [ ] ");
                sb.Append(lines[0]);
                for (int j = 1; j < lines.Length; j++)
                {
                    sb.Append("\r\n  ");
                    sb.Append(lines[j]);
                }
            }
        }
        return sb.ToString();
    }

    public bool CopyChecklistToClipboard()
    {
        string md = FormatAsMarkdownChecklist();
        if (string.IsNullOrWhiteSpace(md))
        {
            return false;
        }
        try
        {
            Clipboard.SetText(md);
            return true;
        }
        catch
        {
            return false;
        }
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
        if (titleEdit != null && !titleEdit.IsDisposed)
        {
            titleEdit.BackColor = UiTheme.BlendColor(BackColor, Color.White, 0.45);
        }
        timerBar.BackColor = BackColor;
        Color timerPillBg = UiTheme.BlendColor(BackColor, Color.Black, 0.045);
        timerClockLabel.BackColor = timerPillBg;
        timerPlayButton.BackColor = timerPillBg;
        timerPlayButton.ClearColor = timerPillBg;
        timerResetButton.BackColor = timerPillBg;
        timerResetButton.ClearColor = timerPillBg;
        timerModeButton.BackColor = timerPillBg;
        timerModeButton.ClearColor = timerPillBg;
        timerModeButton.FillColor = UiTheme.BlendColor(BackColor, Color.White, 0.35);
        timerModeButton.HoverColor = UiTheme.BlendColor(BackColor, Color.White, 0.55);
        timerModeButton.PressedColor = UiTheme.BlendColor(BackColor, Color.Black, 0.06);
        timerModeButton.BorderColor = UiTheme.BlendColor(BackColor, Color.FromArgb(60, 52, 40), 0.22);
        timerBar.Invalidate();

        undoBar.BackColor = BackColor;
        Color undoPillBg = UiTheme.BlendColor(BackColor, Color.Black, 0.055);
        undoLabel.BackColor = undoPillBg;
        undoDismissBtn.BackColor = undoPillBg;
        undoActionBtn.BackColor = undoPillBg;
        undoActionBtn.ClearColor = undoPillBg;
        undoActionBtn.FillColor = UiTheme.BlendColor(undoPillBg, Color.FromArgb(42, 92, 166), 0.10);
        undoActionBtn.HoverColor = UiTheme.BlendColor(undoPillBg, Color.FromArgb(42, 92, 166), 0.18);
        undoActionBtn.PressedColor = UiTheme.BlendColor(undoPillBg, Color.FromArgb(42, 92, 166), 0.26);
        undoBar.Invalidate();

        Color checkAccent = UiTheme.GetNoteCheckAccent(Data.color, BackColor);
        foreach (Control c in tasks.Controls)
        {
            foreach (Control child in c.Controls)
            {
                if (child is TextBox)
                {
                    child.BackColor = BackColor;
                }
                else
                {
                    RoundedCheckBox rcb = child as RoundedCheckBox;
                    if (rcb != null)
                    {
                        rcb.AccentColor = checkAccent;
                        rcb.PaperBackColor = BackColor;
                    }
                }
            }
        }
        Invalidate();
    }

    public TextBox AddTask()
    {
        if (Data.collapsed)
        {
            SetCollapsed(false);
        }
        TaskItem task = new TaskItem();
        task.text = "";
        int insertIndex = Data.tasks.Count;
        TextBox edit = AddRow(task, insertIndex);
        Control row = edit.Parent;
        Data.tasks.Add(task);
        blank.Hide();
        RelayoutRows(true);
        RefreshTitleUi();
        edit.Focus();
        tasks.ScrollControlIntoView(row);
        return edit;
    }

    public TaskItem AppendTaskDirect(string text, DateTime? remindAt, string repeat)
    {
        if (Data.collapsed)
        {
            SetCollapsed(false);
        }
        TaskItem task = new TaskItem();
        task.text = text == null ? string.Empty : text.Trim();
        if (remindAt.HasValue)
        {
            task.remindAt = ReminderSchedule.FormatIso(remindAt.Value);
            task.remindRepeat = ReminderSchedule.NormalizeRepeat(repeat);
        }
        int insertIndex = Data.tasks.Count;
        TextBox edit = AddRow(task, insertIndex);
        Control row = edit.Parent;
        Data.tasks.Add(task);
        blank.Hide();
        RelayoutRows(true);
        RefreshTitleUi();
        tasks.ScrollControlIntoView(row);
        if (ClickThrough && NoteVisible)
        {
            ShowNote(true);
        }
        app.MarkLastActiveNote(Data.id);
        app.Save();
        return task;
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
        RefreshTitleUi();
    }

    private void ShowUndoBar(TaskItem deletedTask, int deletedIndex)
    {
        List<DeletedTaskEntry> batch = new List<DeletedTaskEntry>(1);
        DeletedTaskEntry entry = new DeletedTaskEntry();
        entry.Task = deletedTask;
        entry.Index = deletedIndex;
        batch.Add(entry);
        string snippet = (deletedTask.text ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        ShowUndoBarForBatch(batch, Lang.T("已删除：", "Deleted: ") + snippet);
    }

    private void ShowUndoBarForBatch(List<DeletedTaskEntry> batch, string message)
    {
        lastDeletedBatch = batch;
        undoLabel.Text = message;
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
        lastDeletedBatch = null;
        FitPaper(Location);
    }

    public bool UndoLastTaskDelete()
    {
        if (!undoBarActive || lastDeletedBatch == null || lastDeletedBatch.Count == 0)
        {
            return false;
        }
        List<DeletedTaskEntry> batch = new List<DeletedTaskEntry>(lastDeletedBatch);
        batch.Sort(delegate(DeletedTaskEntry a, DeletedTaskEntry b)
        {
            return a.Index.CompareTo(b.Index);
        });

        undoHideTimer.Stop();
        undoBarActive = false;
        undoBar.Visible = false;
        lastDeletedBatch = null;

        TextBox lastAdded = null;
        for (int i = 0; i < batch.Count; i++)
        {
            DeletedTaskEntry entry = batch[i];
            if (entry == null || entry.Task == null)
            {
                continue;
            }
            int insertIndex = Math.Max(0, Math.Min(Data.tasks.Count, entry.Index));
            Data.tasks.Insert(insertIndex, entry.Task);
            lastAdded = AddRow(entry.Task, insertIndex);
        }

        SyncRowOrderWithData();
        blank.Hide();
        RelayoutRows(true);
        RefreshTitleUi();
        if (lastAdded != null && !lastAdded.IsDisposed)
        {
            tasks.ScrollControlIntoView(lastAdded.Parent);
        }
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
        if (keyData == (Keys.Control | Keys.V))
        {
            TextBox activeTb = ActiveControl as TextBox;
            bool hasImage = false;
            try
            {
                hasImage = Clipboard.ContainsImage() || Clipboard.ContainsFileDropList();
            }
            catch
            {
                hasImage = false;
            }
            if (hasImage && (activeTb == null || !Clipboard.ContainsText()))
            {
                if (app.PinClipboardImage() != null)
                {
                    return true;
                }
            }
        }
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
                RoundedCheckBox rcb = check as RoundedCheckBox;
                if (rcb != null)
                {
                    rcb.DpiScale = dpiScale;
                }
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
        RefreshTitleUi();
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
            remBtn.AccessibleName = hasReminder
                ? Lang.T("编辑或清除提醒", "Edit or clear reminder")
                : Lang.T("设置定时提醒", "Set reminder");
            tips.SetToolTip(remBtn, hasReminder ? (Lang.T("已设提醒：", "Reminder: ") + text) : Lang.T("设置定时提醒", "Set reminder"));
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

        RoundedCheckBox check = new RoundedCheckBox();
        check.Checked = task.done;
        check.DpiScale = dpiScale;
        check.PaperBackColor = BackColor;
        check.AccentColor = UiTheme.GetNoteCheckAccent(Data.color, BackColor);
        check.AccessibleName = Lang.T("完成待办", "Complete task");

        TextBox edit = new TextBox();
        edit.Multiline = true;
        edit.WordWrap = true;
        edit.BorderStyle = BorderStyle.None;
        edit.BackColor = BackColor;
        edit.Text = task.text;
        edit.AccessibleName = Lang.T("待办内容", "Task content");

        PaperButton deleteBtn = new PaperButton("delete-task");
        deleteBtn.AccessibleName = Lang.T("删除待办", "Delete task");
        deleteBtn.Visible = false;
        tips.SetToolTip(deleteBtn, Lang.T("删除此待办", "Delete task"));

        PaperButton remindBtn = new PaperButton("remind");
        remindBtn.AccessibleName = Lang.T("设置定时提醒", "Set reminder");
        remindBtn.Visible = false;

        Label remindBadge = new Label();
        remindBadge.Font = badgeFont;
        remindBadge.AutoEllipsis = true;
        remindBadge.Cursor = Cursors.Hand;
        remindBadge.TextAlign = ContentAlignment.MiddleLeft;
        tips.SetToolTip(remindBadge, Lang.T("点击修改或清除提醒", "Click to edit or clear reminder"));

        Panel dragGrip = new Panel();
        dragGrip.AccessibleName = Lang.T("拖动排序", "Drag to reorder");
        dragGrip.Cursor = Cursors.SizeNS;
        dragGrip.Visible = false;
        tips.SetToolTip(dragGrip, Lang.T("上下拖动调整顺序（编辑时也可按 Alt+↑ / ↓）", "Drag vertically to reorder (or Alt+Up/Down while editing)"));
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
            RefreshTitleUi();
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
            if (Data.collapsed)
            {
                RefreshTitleUi();
            }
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
            if (titleFont != null)
            {
                titleFont.Dispose();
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
