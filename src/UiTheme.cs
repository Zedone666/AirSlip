using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

public static class UiTheme
{
    public const int CS_DROPSHADOW = 0x00020000;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static GraphicsPath CreateRoundedRect(float x, float y, float width, float height, float radius)
    {
        GraphicsPath path = new GraphicsPath();
        if (width <= 0.5f || height <= 0.5f)
        {
            return path;
        }
        float d = Math.Min(radius * 2f, Math.Min(width, height));
        if (d <= 0.5f)
        {
            path.AddRectangle(new RectangleF(x, y, width, height));
            return path;
        }
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color BlendColor(Color a, Color b, double weightB)
    {
        double t = Math.Max(0.0, Math.Min(1.0, weightB));
        int r = (int)Math.Round(a.R * (1.0 - t) + b.R * t);
        int g = (int)Math.Round(a.G * (1.0 - t) + b.G * t);
        int bl = (int)Math.Round(a.B * (1.0 - t) + b.B * t);
        return Color.FromArgb(
            255,
            Math.Max(0, Math.Min(255, r)),
            Math.Max(0, Math.Min(255, g)),
            Math.Max(0, Math.Min(255, bl)));
    }

    public static Color GetNoteBorderColor(Color paperColor)
    {
        return BlendColor(paperColor, Color.FromArgb(90, 82, 68), 0.24);
    }

    public static Color GetNoteCheckAccent(string colorHtml, Color paperColor)
    {
        string key = string.IsNullOrEmpty(colorHtml) ? string.Empty : colorHtml.Trim().ToLowerInvariant();
        if (key == "#fdfbd4")
        {
            return Color.FromArgb(204, 134, 24);
        }
        if (key == "#ffdac1")
        {
            return Color.FromArgb(204, 102, 52);
        }
        if (key == "#e2f0cb")
        {
            return Color.FromArgb(88, 146, 56);
        }
        if (key == "#b5ead7")
        {
            return Color.FromArgb(42, 138, 102);
        }
        if (key == "#c7ceea")
        {
            return Color.FromArgb(88, 100, 178);
        }
        if (key == "#f8d9d6")
        {
            return Color.FromArgb(196, 84, 96);
        }
        return BlendColor(paperColor, Color.FromArgb(60, 52, 42), 0.52);
    }

    public static bool IsWindowsDarkMode()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                false))
            {
                if (key == null)
                {
                    return false;
                }
                object val = key.GetValue("AppsUseLightTheme");
                if (val is int)
                {
                    return ((int)val) == 0;
                }
            }
        }
        catch
        {
        }
        return false;
    }

    public static bool IsWindows11OrLater()
    {
        try
        {
            Version v = Environment.OSVersion.Version;
            return v.Major > 10 || (v.Major == 10 && v.Build >= 22000);
        }
        catch
        {
            return false;
        }
    }

    public static bool ApplyDwmRoundedCorners(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindows11OrLater())
        {
            return false;
        }
        try
        {
            int pref = DWMWCP_ROUND;
            return DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)) == 0;
        }
        catch
        {
            return false;
        }
    }

    public static void ApplyFormRegionFallback(Form form, float radiusPx)
    {
        if (form == null || form.IsDisposed || form.Width <= 0 || form.Height <= 0)
        {
            return;
        }
        using (GraphicsPath gp = CreateRoundedRect(0f, 0f, form.Width, form.Height, radiusPx))
        {
            Region prev = form.Region;
            form.Region = new Region(gp);
            if (prev != null)
            {
                prev.Dispose();
            }
        }
    }

    public static float GetVisualCornerRadius(float dpiScale)
    {
        float safeScale = dpiScale >= 0.5f ? dpiScale : 1f;
        return IsWindows11OrLater()
            ? DpiHelper.ScaleF(8f, safeScale)
            : DpiHelper.ScaleF(12f, safeScale);
    }
}

public class RoundedCheckBox : CheckBox
{
    private Color accentColorField = Color.FromArgb(204, 134, 24);
    private Color paperBackColorField = Color.FromArgb(253, 251, 212);
    private float dpiScaleField = 1f;
    private bool hovering;

    public RoundedCheckBox()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        Cursor = Cursors.Hand;
        AutoSize = false;
    }

    public Color AccentColor
    {
        get { return accentColorField; }
        set
        {
            if (accentColorField != value)
            {
                accentColorField = value;
                Invalidate();
            }
        }
    }

    public Color PaperBackColor
    {
        get { return paperBackColorField; }
        set
        {
            if (paperBackColorField != value)
            {
                paperBackColorField = value;
                BackColor = value;
                Invalidate();
            }
        }
    }

    public float DpiScale
    {
        get { return dpiScaleField; }
        set
        {
            if (value >= 0.5f && Math.Abs(dpiScaleField - value) > 0.01f)
            {
                dpiScaleField = value;
                Invalidate();
            }
        }
    }

    protected override void OnMouseEnter(EventArgs eventargs)
    {
        base.OnMouseEnter(eventargs);
        hovering = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs eventargs)
    {
        base.OnMouseLeave(eventargs);
        hovering = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        Color clearBg = Parent != null ? Parent.BackColor : paperBackColorField;
        g.Clear(clearBg);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float boxSize = Math.Min(Math.Min(Width - 2f, Height - 2f), DpiHelper.ScaleF(14.5f, dpiScaleField));
        if (boxSize < 10f)
        {
            boxSize = 10f;
        }
        float x = (Width - boxSize) / 2f;
        float y = (Height - boxSize) / 2f;
        float radius = DpiHelper.ScaleF(4.0f, dpiScaleField);

        using (GraphicsPath path = UiTheme.CreateRoundedRect(x, y, boxSize, boxSize, radius))
        {
            if (Checked)
            {
                using (SolidBrush fill = new SolidBrush(accentColorField))
                using (Pen checkPen = new Pen(Color.White, DpiHelper.ScaleF(1.75f, dpiScaleField)))
                {
                    g.FillPath(fill, path);
                    checkPen.StartCap = LineCap.Round;
                    checkPen.EndCap = LineCap.Round;
                    checkPen.LineJoin = LineJoin.Round;
                    PointF[] pts = new PointF[]
                    {
                        new PointF(x + boxSize * 0.23f, y + boxSize * 0.52f),
                        new PointF(x + boxSize * 0.43f, y + boxSize * 0.72f),
                        new PointF(x + boxSize * 0.77f, y + boxSize * 0.30f)
                    };
                    g.DrawLines(checkPen, pts);
                }
            }
            else
            {
                if (hovering)
                {
                    using (SolidBrush hoverFill = new SolidBrush(Color.FromArgb(28, accentColorField)))
                    {
                        g.FillPath(hoverFill, path);
                    }
                }
                Color borderClr = hovering
                    ? accentColorField
                    : UiTheme.BlendColor(clearBg, Color.FromArgb(95, 88, 78), 0.48);
                float penW = DpiHelper.ScaleF(hovering ? 1.45f : 1.2f, dpiScaleField);
                using (Pen borderPen = new Pen(borderClr, penW))
                {
                    g.DrawPath(borderPen, path);
                }
            }
        }

        if (Focused && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(g, new Rectangle(1, 1, Math.Max(1, Width - 2), Math.Max(1, Height - 2)));
        }
    }
}

public class RoundedButton : Button
{
    private float cornerRadius96Field = 6f;
    private float dpiScaleField = 1f;
    private Color fillColorField = Color.White;
    private Color hoverColorField = Color.FromArgb(242, 240, 236);
    private Color pressedColorField = Color.FromArgb(230, 226, 220);
    private Color borderColorField = Color.FromArgb(204, 198, 188);
    private Color textColorField = Color.FromArgb(56, 52, 46);
    private Color disabledBackColorField = Color.FromArgb(245, 244, 240);
    private Color disabledTextColorField = Color.FromArgb(165, 160, 152);
    private Color clearColorField = Color.Empty;
    private bool drawBorderField = true;

    private bool hovering;
    private bool pressing;

    public RoundedButton()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
    }

    public float CornerRadius96
    {
        get { return cornerRadius96Field; }
        set { cornerRadius96Field = value; Invalidate(); }
    }

    public float DpiScale
    {
        get { return dpiScaleField; }
        set { if (value >= 0.5f) { dpiScaleField = value; Invalidate(); } }
    }

    public Color FillColor
    {
        get { return fillColorField; }
        set { fillColorField = value; Invalidate(); }
    }

    public Color HoverColor
    {
        get { return hoverColorField; }
        set { hoverColorField = value; Invalidate(); }
    }

    public Color PressedColor
    {
        get { return pressedColorField; }
        set { pressedColorField = value; Invalidate(); }
    }

    public Color BorderColor
    {
        get { return borderColorField; }
        set { borderColorField = value; Invalidate(); }
    }

    public Color TextColor
    {
        get { return textColorField; }
        set { textColorField = value; Invalidate(); }
    }

    public Color DisabledBackColor
    {
        get { return disabledBackColorField; }
        set { disabledBackColorField = value; Invalidate(); }
    }

    public Color DisabledTextColor
    {
        get { return disabledTextColorField; }
        set { disabledTextColorField = value; Invalidate(); }
    }

    public Color ClearColor
    {
        get { return clearColorField; }
        set { clearColorField = value; Invalidate(); }
    }

    public bool DrawBorder
    {
        get { return drawBorderField; }
        set { drawBorderField = value; Invalidate(); }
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
        pressing = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        if (mevent.Button == MouseButtons.Left)
        {
            pressing = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        pressing = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        Color parentBg = !clearColorField.IsEmpty
            ? clearColorField
            : (Parent != null ? Parent.BackColor : SystemColors.Control);
        g.Clear(parentBg);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float radius = DpiHelper.ScaleF(cornerRadius96Field, dpiScaleField);
        Color bg;
        Color fg;
        if (!Enabled)
        {
            bg = disabledBackColorField;
            fg = disabledTextColorField;
        }
        else if (pressing)
        {
            bg = pressedColorField;
            fg = textColorField;
        }
        else if (hovering)
        {
            bg = hoverColorField;
            fg = textColorField;
        }
        else
        {
            bg = fillColorField;
            fg = textColorField;
        }

        RectangleF rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 2f), Math.Max(1f, Height - 2f));
        using (GraphicsPath path = UiTheme.CreateRoundedRect(rect.X, rect.Y, rect.Width, rect.Height, radius))
        {
            using (SolidBrush fill = new SolidBrush(bg))
            {
                g.FillPath(fill, path);
            }
            if (drawBorderField)
            {
                Color bd = Enabled ? borderColorField : UiTheme.BlendColor(disabledBackColorField, borderColorField, 0.5);
                using (Pen pen = new Pen(bd, 1f))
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
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        if (Focused && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(g, new Rectangle(3, 3, Math.Max(1, Width - 6), Math.Max(1, Height - 6)));
        }
    }
}

public class RoundedCardPanel : Panel
{
    private Color cardFillColorField = Color.White;
    private Color cardBorderColorField = Color.FromArgb(204, 198, 188);
    private float cornerRadius96Field = 10f;
    private float dpiScaleField = 1f;

    public RoundedCardPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    public Color CardFillColor
    {
        get { return cardFillColorField; }
        set { cardFillColorField = value; Invalidate(); }
    }

    public Color CardBorderColor
    {
        get { return cardBorderColorField; }
        set { cardBorderColorField = value; Invalidate(); }
    }

    public float CornerRadius96
    {
        get { return cornerRadius96Field; }
        set { cornerRadius96Field = value; Invalidate(); }
    }

    public float DpiScale
    {
        get { return dpiScaleField; }
        set { if (value >= 0.5f) { dpiScaleField = value; Invalidate(); } }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Color parentBg = Parent != null ? Parent.BackColor : BackColor;
        g.Clear(parentBg);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float radius = DpiHelper.ScaleF(cornerRadius96Field, dpiScaleField);
        RectangleF rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 2f), Math.Max(1f, Height - 2f));
        using (GraphicsPath path = UiTheme.CreateRoundedRect(rect.X, rect.Y, rect.Width, rect.Height, radius))
        using (SolidBrush fill = new SolidBrush(cardFillColorField))
        using (Pen border = new Pen(cardBorderColorField, 1.15f))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }
    }
}
