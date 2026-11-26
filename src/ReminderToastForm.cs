using System;
using System.Collections.Generic;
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
        private readonly bool hasBorder;
        private bool hovering;

        public NoActivateButton(
            string text,
            Font font,
            Color back,
            Color hover,
            Color fore,
            Color border,
            bool drawBorder)
        {
            Text = text;
            Font = font;
            normalBack = back;
            hoverBack = hover;
            textColor = fore;
            borderColor = border;
            hasBorder = drawBorder;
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
            using (SolidBrush bg = new SolidBrush(hovering ? hoverBack : normalBack))
            {
                g.FillRectangle(bg, ClientRectangle);
            }
            if (hasBorder)
            {
                using (Pen pen = new Pen(borderColor, 1f))
                {
                    g.DrawRectangle(pen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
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
    private readonly Font titleFont;
    private readonly Font subFont;
    private readonly Font bodyFont;
    private readonly Font btnFont;
    private readonly Font closeFont;
    private float dpiScale;

    public ReminderToastForm(
        string title,
        string subtitle,
        string body,
        Color accent,
        List<ToastActionItem> actions,
        float scale)
    {
        dpiScale = scale >= 0.5f ? scale : DpiHelper.GetScaleForControl(this);
        accentColor = accent;

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Color.White;
        DoubleBuffered = true;

        int cardW = S(328);
        int stripeW = S(5);
        int padL = stripeW + S(14);
        int padR = S(14);
        int padT = S(12);
        int padB = S(12);
        int contentW = cardW - padL - padR;

        titleFont = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
        subFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
        bodyFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
        btnFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
        closeFont = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);

        NoActivateButton closeBtn = new NoActivateButton(
            "×",
            closeFont,
            Color.White,
            Color.FromArgb(240, 236, 230),
            Color.FromArgb(130, 124, 116),
            Color.Empty,
            false);
        closeBtn.Bounds = new Rectangle(cardW - S(28), S(6), S(22), S(22));
        closeBtn.Click += delegate { Close(); };
        Controls.Add(closeBtn);

        Label titleLbl = new Label();
        titleLbl.Text = title ?? "提醒";
        titleLbl.Font = titleFont;
        titleLbl.ForeColor = Color.FromArgb(38, 35, 31);
        titleLbl.AutoSize = true;
        titleLbl.Location = new Point(padL, padT);
        Controls.Add(titleLbl);

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            Label subLbl = new Label();
            subLbl.Text = subtitle;
            subLbl.Font = subFont;
            subLbl.ForeColor = Color.FromArgb(132, 126, 118);
            subLbl.AutoSize = true;
            subLbl.Location = new Point(padL + titleLbl.PreferredWidth + S(8), padT + S(2));
            Controls.Add(subLbl);
        }

        int bodyY = padT + S(24);
        string safeBody = string.IsNullOrWhiteSpace(body) ? "时间到了" : body.Trim();
        Size measured = TextRenderer.MeasureText(
            safeBody,
            bodyFont,
            new Size(contentW, S(48)),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        int bodyH = Math.Max(S(22), Math.Min(S(46), measured.Height + S(4)));

        Label bodyLbl = new Label();
        bodyLbl.Text = safeBody;
        bodyLbl.Font = bodyFont;
        bodyLbl.ForeColor = Color.FromArgb(62, 58, 52);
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

                Color btnBack = act.Primary ? accentColor : Color.FromArgb(250, 249, 247);
                Color btnHover = act.Primary
                    ? Color.FromArgb(Math.Max(0, accentColor.R - 18), Math.Max(0, accentColor.G - 18), Math.Max(0, accentColor.B - 18))
                    : Color.FromArgb(238, 235, 229);
                Color btnFore = act.Primary ? Color.White : Color.FromArgb(56, 52, 46);
                NoActivateButton btn = new NoActivateButton(
                    act.Text,
                    btnFont,
                    btnBack,
                    btnHover,
                    btnFore,
                    Color.FromArgb(212, 206, 198),
                    !act.Primary);
                btn.Bounds = new Rectangle(rightX, btnY, btnW, btnH);

                ToastActionItem captured = act;
                btn.Click += delegate
                {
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
                            Close();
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
            g.SmoothingMode = SmoothingMode.None;
            using (SolidBrush stripeBrush = new SolidBrush(accentColor))
            {
                g.FillRectangle(stripeBrush, 0, 0, stripeW, Height);
            }
            using (Pen borderPen = new Pen(Color.FromArgb(210, 204, 194), 1f))
            {
                g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }
        };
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
            return cp;
        }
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
            }
            return;
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (titleFont != null) titleFont.Dispose();
            if (subFont != null) subFont.Dispose();
            if (bodyFont != null) bodyFont.Dispose();
            if (btnFont != null) btnFont.Dispose();
            if (closeFont != null) closeFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
