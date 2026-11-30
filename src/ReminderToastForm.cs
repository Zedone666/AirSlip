using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public class ToastActionItem
{
    public string Text { get; set; }
    public bool Primary { get; set; }
    public Action Handler { get; set; }
}

public class ReminderToastForm : Form
{
    private const int TopMostStyle = 0x08;
    private const int ToolWindowStyle = 0x80;
    private const int NoActivateStyle = 0x08000000;
    private const int WM_MOUSEACTIVATE = 0x21;
    private const int MA_NOACTIVATE = 3;

    private sealed class NoActivateButton : Control
    {
        private readonly Color normalBack;
        private readonly Color hoverBack;
        private readonly Color borderColor;
        private readonly Color textColor;
        private readonly Color parentBack;
        private readonly bool hasBorder;
        private readonly float cornerRadiusPx;
        private bool hovering;

        public NoActivateButton(
            string text,
            Font font,
            Color back,
            Color hover,
            Color fore,
            Color border,
            Color cardBg,
            bool drawBorder,
            float radiusPx)
        {
            Text = text;
            Font = font;
            normalBack = back;
            hoverBack = hover;
            textColor = fore;
            borderColor = border;
            parentBack = cardBg;
            hasBorder = drawBorder;
            cornerRadiusPx = radiusPx;
            Cursor = Cursors.Hand;
            SetStyle(
                ControlStyles.Selectable | ControlStyles.StandardDoubleClick,
                false);
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint,
                true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovering = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovering = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(parentBack);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color bg = hovering ? hoverBack : normalBack;
            RectangleF rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 2f), Math.Max(1f, Height - 2f));
            using (GraphicsPath path = UiTheme.CreateRoundedRect(rect.X, rect.Y, rect.Width, rect.Height, cornerRadiusPx))
            {
                using (SolidBrush bgBrush = new SolidBrush(bg))
                {
                    g.FillPath(bgBrush, path);
                }
                if (hasBorder)
                {
                    using (Pen pen = new Pen(borderColor, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                ClientRectangle,
                textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }
    }

    private readonly Color accentColor;
    private readonly Color cardBackColor;
    private readonly Color cardBorderColor;
    private readonly bool darkMode;
    private readonly Font titleFont;
    private readonly Font subFont;
    private readonly Font bodyFont;
    private readonly Font btnFont;
    private readonly Font closeFont;
    private readonly Timer animTimer;
    private float dpiScale;
    private Point targetLocation;
    private bool hasTargetLocation;
    private long lastAnimStamp;
    private double animOffsetY;
    private double animVelocityY;
    private double animOpacity;
    private double animVelocityOp;
    private bool dismissing;
    private bool actionInvoked;

    public ReminderToastForm(
        string title,
        string subtitle,
        string body,
        Color accent,
        List<ToastActionItem> actions,
        float scale)
        : this(title, subtitle, body, accent, actions, scale, UiTheme.IsWindowsDarkMode())
    {
    }

    public ReminderToastForm(
        string title,
        string subtitle,
        string body,
        Color accent,
        List<ToastActionItem> actions,
        float scale,
        bool isDarkTheme)
    {
        dpiScale = scale >= 0.5f ? scale : DpiHelper.GetScaleForControl(this);
        accentColor = accent;
        darkMode = isDarkTheme;

        cardBackColor = darkMode ? Color.FromArgb(44, 48, 60) : Color.White;
        cardBorderColor = darkMode ? Color.FromArgb(74, 80, 96) : Color.FromArgb(216, 212, 204);
        Color titleColor = darkMode ? Color.White : Color.FromArgb(36, 34, 30);
        Color subColor = darkMode ? Color.FromArgb(165, 172, 188) : Color.FromArgb(130, 124, 116);
        Color bodyColor = darkMode ? Color.FromArgb(224, 228, 236) : Color.FromArgb(62, 58, 52);

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = cardBackColor;
        DoubleBuffered = true;

        animTimer = new Timer();
        animTimer.Interval = 16;
        animTimer.Tick += delegate { OnAnimTick(); };

        int cardW = Lang.IsEnglish ? S(348) : S(328);
        int padL = S(16);
        int padR = S(14);
        int padT = S(12);
        int padB = S(12);
        int contentW = cardW - padL - padR;

        string uiFont = Lang.UiFontName;
        titleFont = new Font(uiFont, 10f, FontStyle.Bold);
        subFont = new Font(uiFont, 8.5f, FontStyle.Regular);
        bodyFont = new Font(uiFont, 9.5f, FontStyle.Regular);
        btnFont = new Font(uiFont, 8.5f, FontStyle.Regular);
        closeFont = new Font(uiFont, 10.5f, FontStyle.Bold);

        float btnRadius = DpiHelper.ScaleF(6f, dpiScale);

        NoActivateButton closeBtn = new NoActivateButton(
            "×",
            closeFont,
            cardBackColor,
            darkMode ? Color.FromArgb(62, 68, 84) : Color.FromArgb(240, 236, 230),
            subColor,
            Color.Empty,
            cardBackColor,
            false,
            DpiHelper.ScaleF(5f, dpiScale));
        closeBtn.Bounds = new Rectangle(cardW - S(28), S(7), S(22), S(22));
        closeBtn.Click += delegate { DismissAnimated(); };
        Controls.Add(closeBtn);

        int dotPx = S(8);
        int titleX = padL + dotPx + S(7);

        Label titleLbl = new Label();
        titleLbl.Text = title ?? Lang.T("提醒", "Reminder");
        titleLbl.Font = titleFont;
        titleLbl.ForeColor = titleColor;
        titleLbl.BackColor = cardBackColor;
        titleLbl.AutoSize = true;
        titleLbl.Location = new Point(titleX, padT);
        Controls.Add(titleLbl);

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            Label subLbl = new Label();
            subLbl.Text = subtitle;
            subLbl.Font = subFont;
            subLbl.ForeColor = subColor;
            subLbl.BackColor = cardBackColor;
            subLbl.AutoSize = true;
            subLbl.Location = new Point(titleX + titleLbl.PreferredWidth + S(8), padT + S(2));
            Controls.Add(subLbl);
        }

        int bodyY = padT + S(24);
        string safeBody = string.IsNullOrWhiteSpace(body) ? Lang.T("时间到了", "Time's up") : body.Trim();
        Size measured = TextRenderer.MeasureText(
            safeBody,
            bodyFont,
            new Size(contentW, S(48)),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        int bodyH = Math.Max(S(22), Math.Min(S(46), measured.Height + S(4)));

        Label bodyLbl = new Label();
        bodyLbl.Text = safeBody;
        bodyLbl.Font = bodyFont;
        bodyLbl.ForeColor = bodyColor;
        bodyLbl.BackColor = cardBackColor;
        bodyLbl.AutoEllipsis = true;
        bodyLbl.Bounds = new Rectangle(padL, bodyY, contentW, bodyH);
        Controls.Add(bodyLbl);

        int btnY = bodyY + bodyH + S(10);
        int btnH = S(27);

        if (actions != null && actions.Count > 0)
        {
            int rightX = cardW - padR;
            for (int i = actions.Count - 1; i >= 0; i--)
            {
                ToastActionItem act = actions[i];
                if (act == null || string.IsNullOrEmpty(act.Text))
                {
                    continue;
                }
                Size textSz = TextRenderer.MeasureText(act.Text, btnFont);
                int btnW = Math.Max(S(64), textSz.Width + S(18));
                rightX -= btnW;

                Color btnBack;
                Color btnHover;
                Color btnFore;
                Color btnBorder;
                if (act.Primary)
                {
                    btnBack = accentColor;
                    btnHover = UiTheme.BlendColor(accentColor, Color.Black, 0.14);
                    btnFore = Color.White;
                    btnBorder = accentColor;
                }
                else if (darkMode)
                {
                    btnBack = Color.FromArgb(58, 63, 78);
                    btnHover = Color.FromArgb(72, 78, 96);
                    btnFore = Color.FromArgb(228, 232, 240);
                    btnBorder = Color.FromArgb(90, 96, 114);
                }
                else
                {
                    btnBack = Color.FromArgb(248, 247, 244);
                    btnHover = Color.FromArgb(238, 235, 229);
                    btnFore = Color.FromArgb(56, 52, 46);
                    btnBorder = Color.FromArgb(212, 206, 198);
                }

                NoActivateButton btn = new NoActivateButton(
                    act.Text,
                    btnFont,
                    btnBack,
                    btnHover,
                    btnFore,
                    btnBorder,
                    cardBackColor,
                    !act.Primary,
                    btnRadius);
                btn.Bounds = new Rectangle(rightX, btnY, btnW, btnH);

                ToastActionItem captured = act;
                btn.Click += delegate
                {
                    if (actionInvoked)
                    {
                        return;
                    }
                    actionInvoked = true;
                    try
                    {
                        if (captured.Handler != null)
                        {
                            captured.Handler();
                        }
                    }
                    finally
                    {
                        if (!IsDisposed)
                        {
                            DismissAnimated();
                        }
                    }
                };
                Controls.Add(btn);
                rightX -= S(6);
            }
        }

        int cardH = btnY + btnH + padB;
        Size = new Size(cardW, cardH);

        Paint += delegate(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Minimalist colored status dot next to title (variant 2)
            float dotSize = DpiHelper.ScaleF(7.5f, dpiScale);
            float dotY = padT + (titleLbl.PreferredHeight - dotSize) / 2f;
            using (SolidBrush dotBrush = new SolidBrush(accentColor))
            {
                g.FillEllipse(dotBrush, padL, dotY, dotSize, dotSize);
            }

            float radius = UiTheme.GetVisualCornerRadius(dpiScale);
            RectangleF rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 2f), Math.Max(1f, Height - 2f));
            using (GraphicsPath borderPath = UiTheme.CreateRoundedRect(rect.X, rect.Y, rect.Width, rect.Height, radius))
            using (Pen borderPen = new Pen(cardBorderColor, DpiHelper.ScaleF(1.05f, dpiScale)))
            {
                g.DrawPath(borderPen, borderPath);
            }
        };
    }

    public bool IsDarkTheme
    {
        get { return darkMode; }
    }

    public void SetTargetLocation(Point loc)
    {
        targetLocation = loc;
        hasTargetLocation = true;
        if (!Visible)
        {
            Location = new Point(loc.X, loc.Y + S(10));
        }
        else
        {
            Location = new Point(loc.X, loc.Y + (int)Math.Round(animOffsetY));
        }
    }

    public void DismissAnimated()
    {
        if (dismissing || IsDisposed)
        {
            return;
        }
        dismissing = true;
        lastAnimStamp = Stopwatch.GetTimestamp();
        if (!animTimer.Enabled)
        {
            animTimer.Start();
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
        dismissing = false;
        animOffsetY = S(10);
        animVelocityY = 0.0;
        animOpacity = 0.0;
        animVelocityOp = 0.0;
        Opacity = 0.0;
        Location = new Point(targetLocation.X, targetLocation.Y + S(10));
        lastAnimStamp = Stopwatch.GetTimestamp();
        animTimer.Start();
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
        if (dtSec < 0.001)
        {
            dtSec = 0.001;
        }
        else if (dtSec > 0.040)
        {
            dtSec = 0.040;
        }

        if (!dismissing)
        {
            NoteOverlay.StepCriticallyDampedSpring(ref animOffsetY, ref animVelocityY, 0.0, 20.0, dtSec);
            NoteOverlay.StepCriticallyDampedSpring(ref animOpacity, ref animVelocityOp, 1.0, 18.0, dtSec);
            double op = Math.Max(0.0, Math.Min(1.0, animOpacity));
            Opacity = op;
            Location = new Point(targetLocation.X, targetLocation.Y + (int)Math.Round(animOffsetY));
            if (Math.Abs(animOffsetY) < 0.25 && Math.Abs(animVelocityY) < 1.0 && op > 0.995)
            {
                animOffsetY = 0.0;
                animVelocityY = 0.0;
                animOpacity = 1.0;
                animVelocityOp = 0.0;
                Opacity = 1.0;
                Location = targetLocation;
                animTimer.Stop();
            }
        }
        else
        {
            double exitTargetY = -S(6);
            NoteOverlay.StepCriticallyDampedSpring(ref animOffsetY, ref animVelocityY, exitTargetY, 22.0, dtSec);
            NoteOverlay.StepCriticallyDampedSpring(ref animOpacity, ref animVelocityOp, 0.0, 22.0, dtSec);
            double op = Math.Max(0.0, Math.Min(1.0, animOpacity));
            Opacity = op;
            Location = new Point(targetLocation.X, targetLocation.Y + (int)Math.Round(animOffsetY));
            if (op < 0.015)
            {
                animTimer.Stop();
                Close();
            }
        }
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= NoActivateStyle | TopMostStyle | ToolWindowStyle;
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
        ApplyWindowShape();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplyWindowShape();
    }

    private int S(int px96)
    {
        return DpiHelper.Scale(px96, dpiScale);
    }

    public Bitmap RenderToBitmap()
    {
        Bitmap bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
        DrawToBitmap(bmp, new Rectangle(Point.Empty, Size));
        return bmp;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEACTIVATE)
        {
            m.Result = new IntPtr(MA_NOACTIVATE);
            return;
        }
        if (m.Msg == DpiHelper.WM_DPICHANGED)
        {
            base.WndProc(ref m);
            float nextScale = DpiHelper.ExtractNewDpiFromMessage(m) / 96f;
            if (nextScale >= 0.5f)
            {
                dpiScale = nextScale;
                ApplyWindowShape();
            }
            return;
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (animTimer != null)
            {
                animTimer.Stop();
                animTimer.Dispose();
            }
            if (titleFont != null) titleFont.Dispose();
            if (subFont != null) subFont.Dispose();
            if (bodyFont != null) bodyFont.Dispose();
            if (btnFont != null) btnFont.Dispose();
            if (closeFont != null) closeFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
