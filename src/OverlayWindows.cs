using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public class ClickThroughWindow : Form
{
    private const int MouseTransparentStyle = 0x20;
    private const int ToolWindowStyle = 0x80;
    private const int LayeredStyle = 0x80000;
    private const int NoActivateStyle = 0x08000000;

    public ClickThroughWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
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
            cp.ExStyle |= NoActivateStyle | LayeredStyle | ToolWindowStyle | MouseTransparentStyle;
            return cp;
        }
    }
}

public class NoteTint : ClickThroughWindow
{
    public NoteTint()
    {
        Opacity = 0.34;
    }

    public void ApplyOpacity(double value)
    {
        if (value <= 0)
        {
            Opacity = 0.34;
            return;
        }
        double clamped = Math.Max(0.15, Math.Min(0.85, value));
        if (Math.Abs(Opacity - clamped) > 0.001)
        {
            Opacity = clamped;
        }
    }
}

public class OverlayToggle : Form
{
    private const int TopMostStyle = 0x08;
    private const int ToolWindowStyle = 0x80;
    private const int LayeredStyle = 0x80000;
    private const int NoActivateStyle = 0x08000000;
    private const int WM_MOUSEACTIVATE = 0x21;
    private const int MA_NOACTIVATE = 3;

    private readonly Action restoreAction;
    private bool hovering;
    private bool darkTheme;
    private float scale = 1f;

    public OverlayToggle(Form owner, Action restore)
    {
        restoreAction = restore;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Owner = owner;
        Cursor = Cursors.Hand;
        AccessibleName = "退出透明穿透，恢复编辑";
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
            cp.ExStyle |= NoActivateStyle | LayeredStyle | ToolWindowStyle | TopMostStyle;
            return cp;
        }
    }

    public void SetScale(float newScale)
    {
        if (newScale >= 0.5f)
        {
            scale = newScale;
        }
    }

    public void SetDarkTheme(bool dark)
    {
        darkTheme = dark;
    }

    public void TriggerRestore()
    {
        if (restoreAction != null)
        {
            restoreAction();
        }
    }

    public void PresentIcon()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0)
        {
            return;
        }
        using (Bitmap bmp = RenderIcon())
        {
            LayeredTextSurface.Present(Handle, Bounds, bmp);
        }
    }

    public Bitmap RenderIcon()
    {
        int w = Math.Max(1, Width);
        int h = Math.Max(1, Height);
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float sx = w / 28f;
            float sy = h / 26f;
            float strokeScale = Math.Max(1f, Math.Min(sx, sy));

            if (hovering)
            {
                Color pillColor = darkTheme
                    ? Color.FromArgb(215, 34, 38, 48)
                    : Color.FromArgb(205, 255, 255, 255);
                Color borderColor = darkTheme
                    ? Color.FromArgb(170, 190, 200, 218)
                    : Color.FromArgb(140, 90, 82, 72);
                using (GraphicsPath pill = CreateRoundedRect(1f * sx, 2f * sy, w - 2f * sx, h - 4f * sy, 6f * strokeScale))
                using (SolidBrush pillBrush = new SolidBrush(pillColor))
                using (Pen pillBorder = new Pen(borderColor, 1f * strokeScale))
                {
                    g.FillPath(pillBrush, pill);
                    g.DrawPath(pillBorder, pill);
                }
            }
            else
            {
                // Keep corners fully transparent (A=0) to cut accidental clicks while keeping the arrow core easy to hit.
                using (SolidBrush hitBrush = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
                {
                    g.FillEllipse(hitBrush, 5f * sx, 5f * sy, 18f * sx, 16f * sy);
                }
            }

            PointF[] head = new PointF[]
            {
                new PointF(17f * sx, 9f * sy),
                new PointF(21f * sx, 13f * sy),
                new PointF(17f * sx, 17f * sy)
            };

            Color haloColor = darkTheme ? Color.FromArgb(200, 10, 12, 16) : Color.FromArgb(235, Color.White);
            Color coreColor = darkTheme ? Color.FromArgb(248, 250, 255) : Color.FromArgb(50, 47, 42);

            using (Pen halo = new Pen(haloColor, 3.45f * strokeScale))
            using (Pen core = new Pen(coreColor, 1.65f * strokeScale))
            {
                halo.LineJoin = LineJoin.Round;
                halo.StartCap = LineCap.Round;
                halo.EndCap = LineCap.Round;
                core.LineJoin = LineJoin.Round;
                core.StartCap = LineCap.Round;
                core.EndCap = LineCap.Round;

                g.DrawLine(halo, 8f * sx, 13f * sy, 21f * sx, 13f * sy);
                g.DrawLines(halo, head);
                g.DrawLine(core, 8f * sx, 13f * sy, 21f * sx, 13f * sy);
                g.DrawLines(core, head);
            }
        }
        return bmp;
    }

    private static GraphicsPath CreateRoundedRect(float x, float y, float width, float height, float radius)
    {
        GraphicsPath path = new GraphicsPath();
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

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (!hovering)
        {
            hovering = true;
            PresentIcon();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hovering)
        {
            hovering = false;
            PresentIcon();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location))
        {
            hovering = false;
            TriggerRestore();
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == WM_MOUSEACTIVATE)
        {
            message.Result = new IntPtr(MA_NOACTIVATE);
            return;
        }
        base.WndProc(ref message);
    }
}

public class NoteOverlay : ClickThroughWindow
{
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

    private readonly NoteTint backdrop;
    private readonly OverlayToggle toggle;
    private List<OverlayTaskLayout> items;
    private Rectangle viewport;
    private Color basePaperColor = Color.FromArgb(253, 251, 212);
    private string fontName;
    private string contrastMode;
    private bool darkBg;
    private float dpiScale = 1f;
    private bool hasMoreBelow;
    private string timerHeaderText;
    private Color timerDotColor = Color.FromArgb(62, 108, 176);
    private Rectangle timerHeaderRect;

    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(Point point);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    public static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    public static extern int SetWindowLong(IntPtr window, int index, int style);

    [DllImport("user32.dll")]
    public static extern bool GetLayeredWindowAttributes(IntPtr window, out uint key, out byte alpha, out uint flags);

    public NoteOverlay(Action restore)
    {
        backdrop = new NoteTint();
        Owner = backdrop;
        toggle = new OverlayToggle(this, restore);
        items = new List<OverlayTaskLayout>();
        fontName = "Microsoft YaHei UI";
        contrastMode = "auto";
    }

    public NoteTint Backdrop
    {
        get { return backdrop; }
    }

    public OverlayToggle Toggle
    {
        get { return toggle; }
    }

    public string DisplayFont
    {
        get { return fontName; }
    }

    public string ContrastMode
    {
        get { return contrastMode; }
    }

    public bool IsDarkBackground
    {
        get { return darkBg; }
    }

    private static Color BlendColor(Color a, Color b, double weightB)
    {
        double t = Math.Max(0.0, Math.Min(1.0, weightB));
        int r = (int)Math.Round(a.R * (1.0 - t) + b.R * t);
        int g = (int)Math.Round(a.G * (1.0 - t) + b.G * t);
        int bl = (int)Math.Round(a.B * (1.0 - t) + b.B * t);
        return Color.FromArgb(255, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, g)), Math.Max(0, Math.Min(255, bl)));
    }

    public void Display(
        Rectangle bounds,
        Rectangle toggleBounds,
        Color paperColor,
        string fontFamily,
        string contrast,
        bool darkBackground,
        double opacity,
        float scale,
        List<OverlayTaskLayout> layouts,
        Rectangle area,
        bool moreBelow)
    {
        Display(
            bounds,
            toggleBounds,
            paperColor,
            fontFamily,
            contrast,
            darkBackground,
            opacity,
            scale,
            layouts,
            area,
            moreBelow,
            null,
            Color.FromArgb(62, 108, 176),
            Rectangle.Empty);
    }

    public void Display(
        Rectangle bounds,
        Rectangle toggleBounds,
        Color paperColor,
        string fontFamily,
        string contrast,
        bool darkBackground,
        double opacity,
        float scale,
        List<OverlayTaskLayout> layouts,
        Rectangle area,
        bool moreBelow,
        string timerText,
        Color timerAccent,
        Rectangle timerArea)
    {
        IntPtr previousForeground = GetForegroundWindow();

        basePaperColor = paperColor;
        darkBg = darkBackground;
        double effectiveOpacity = opacity > 0 ? opacity : 0.34;
        if (darkBg)
        {
            backdrop.BackColor = BlendColor(Color.FromArgb(16, 18, 24), paperColor, 0.14);
            backdrop.ApplyOpacity(Math.Min(0.85, effectiveOpacity + 0.22));
        }
        else
        {
            backdrop.BackColor = paperColor;
            backdrop.ApplyOpacity(effectiveOpacity);
        }
        backdrop.Bounds = bounds;
        Bounds = bounds;

        items = layouts ?? new List<OverlayTaskLayout>();
        fontName = string.IsNullOrEmpty(fontFamily) ? "Microsoft YaHei UI" : fontFamily;
        contrastMode = (contrast == "light" || contrast == "force-dark") ? contrast : "auto";
        dpiScale = scale >= 0.5f ? scale : 1f;
        viewport = area;
        hasMoreBelow = moreBelow;
        timerHeaderText = timerText;
        timerDotColor = timerAccent.IsEmpty ? Color.FromArgb(62, 108, 176) : timerAccent;
        timerHeaderRect = timerArea;

        if (!backdrop.Visible)
        {
            backdrop.Show();
        }
        if (!Visible)
        {
            Show();
        }

        using (Bitmap textSurface = RenderText())
        {
            LayeredTextSurface.Present(Handle, bounds, textSurface);
        }

        toggle.Bounds = toggleBounds;
        toggle.SetScale(dpiScale);
        toggle.SetDarkTheme(darkBg);
        if (!toggle.Visible)
        {
            toggle.Show();
        }
        toggle.PresentIcon();

        IntPtr currentForeground = GetForegroundWindow();
        if (previousForeground != IntPtr.Zero &&
            currentForeground != previousForeground &&
            IsOverlayWindow(currentForeground))
        {
            SetForegroundWindow(previousForeground);
        }

        SetWindowPos(backdrop.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        SetWindowPos(toggle.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public void UpdateTimerText(string timerText, Color timerAccent)
    {
        timerHeaderText = timerText;
        if (!timerAccent.IsEmpty)
        {
            timerDotColor = timerAccent;
        }
        if (!Visible || !IsHandleCreated)
        {
            return;
        }
        using (Bitmap textSurface = RenderText())
        {
            LayeredTextSurface.Present(Handle, Bounds, textSurface);
        }
    }

    public bool IsOverlayWindow(IntPtr window)
    {
        return window == Handle || window == backdrop.Handle || window == toggle.Handle;
    }

    public void HideOverlay()
    {
        toggle.Hide();
        Hide();
        backdrop.Hide();
    }

    public Bitmap RenderText()
    {
        int w = Math.Max(1, Width);
        int h = Math.Max(1, Height);
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);

        float textPx = 10f * 96f * dpiScale / 72f;
        float timerPx = 9.2f * 96f * dpiScale / 72f;
        float badgePx = 8.2f * 96f * dpiScale / 72f;
        float glyphPx = 10.5f * 96f * dpiScale / 72f;
        bool lightOnDark = darkBg;

        Color haloColor = lightOnDark
            ? Color.FromArgb(190, 6, 8, 12)
            : Color.FromArgb(140, 255, 255, 255);
        Color activeColor = lightOnDark
            ? Color.FromArgb(255, 255, 255, 255)
            : Color.FromArgb(250, 28, 25, 22);
        Color doneColor = lightOnDark
            ? Color.FromArgb(235, 188, 196, 208)
            : Color.FromArgb(220, 96, 92, 86);
        Color activeBulletColor = lightOnDark
            ? BlendColor(basePaperColor, Color.White, 0.45)
            : activeColor;
        Color doneBulletColor = lightOnDark
            ? Color.FromArgb(230, 148, 214, 170)
            : doneColor;
        Color hintColor = lightOnDark
            ? Color.FromArgb(225, 218, 225, 236)
            : Color.FromArgb(200, 86, 80, 74);
        Color badgeNormalColor = lightOnDark
            ? Color.FromArgb(245, 146, 206, 255)
            : Color.FromArgb(235, 42, 92, 166);
        Color badgeOverdueColor = lightOnDark
            ? Color.FromArgb(255, 255, 138, 128)
            : Color.FromArgb(245, 184, 44, 40);

        using (Graphics g = Graphics.FromImage(bmp))
        using (Font baseFont = CreateSafeFont(fontName, textPx, FontStyle.Regular))
        using (Font strikeFont = new Font(baseFont, FontStyle.Strikeout))
        using (Font timerFont = CreateSafeFont("Microsoft YaHei UI", timerPx, FontStyle.Bold))
        using (Font badgeFont = CreateSafeFont("Microsoft YaHei UI", badgePx, FontStyle.Regular))
        using (Font iconFont = CreateSafeFont("Segoe UI", glyphPx, FontStyle.Bold))
        using (SolidBrush haloBrush = new SolidBrush(haloColor))
        using (SolidBrush activeBrush = new SolidBrush(activeColor))
        using (SolidBrush doneBrush = new SolidBrush(doneColor))
        using (SolidBrush activeBulletBrush = new SolidBrush(activeBulletColor))
        using (SolidBrush doneBulletBrush = new SolidBrush(doneBulletColor))
        using (SolidBrush hintBrush = new SolidBrush(hintColor))
        using (SolidBrush badgeNormalBrush = new SolidBrush(badgeNormalColor))
        using (SolidBrush badgeOverdueBrush = new SolidBrush(badgeOverdueColor))
        using (SolidBrush dotBrush = new SolidBrush(timerDotColor))
        using (StringFormat textFormat = new StringFormat(StringFormat.GenericDefault))
        using (StringFormat iconFormat = new StringFormat(StringFormat.GenericDefault))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            int haloShift = Math.Max(1, (int)Math.Floor(dpiScale));
            Point[] offsets = lightOnDark
                ? new Point[]
                {
                    new Point(0, haloShift),
                    new Point(haloShift, haloShift)
                }
                : new Point[]
                {
                    new Point(-haloShift, 0), new Point(haloShift, 0),
                    new Point(0, -haloShift), new Point(0, haloShift)
                };

            textFormat.FormatFlags = StringFormatFlags.LineLimit;
            textFormat.Trimming = StringTrimming.EllipsisCharacter;

            if (!string.IsNullOrWhiteSpace(timerHeaderText) && timerHeaderRect.Width > 0 && timerHeaderRect.Height > 0)
            {
                float dotSize = DpiHelper.ScaleF(6.5f, dpiScale);
                float dotY = timerHeaderRect.Top + (timerHeaderRect.Height - dotSize) / 2f;
                g.FillEllipse(dotBrush, timerHeaderRect.Left + 1f, dotY, dotSize, dotSize);

                float textLeft = timerHeaderRect.Left + dotSize + DpiHelper.ScaleF(5f, dpiScale);
                float textW = Math.Max(10f, timerHeaderRect.Right - textLeft);
                RectangleF headerRect = new RectangleF(textLeft, timerHeaderRect.Top, textW, timerHeaderRect.Height);
                using (StringFormat headerFmt = new StringFormat(StringFormat.GenericDefault))
                {
                    headerFmt.LineAlignment = StringAlignment.Center;
                    headerFmt.FormatFlags = StringFormatFlags.NoWrap;
                    headerFmt.Trimming = StringTrimming.EllipsisCharacter;
                    for (int k = 0; k < offsets.Length; k++)
                    {
                        RectangleF shiftedHeader = headerRect;
                        shiftedHeader.Offset(offsets[k].X, offsets[k].Y);
                        g.DrawString(timerHeaderText, timerFont, haloBrush, shiftedHeader, headerFmt);
                    }
                    g.DrawString(timerHeaderText, timerFont, activeBrush, headerRect, headerFmt);
                }
            }

            g.SetClip(viewport);

            iconFormat.Alignment = StringAlignment.Center;
            iconFormat.LineAlignment = StringAlignment.Near;

            int drawnCount = 0;
            for (int i = 0; i < items.Count; i++)
            {
                OverlayTaskLayout item = items[i];
                if (item == null || string.IsNullOrWhiteSpace(item.Text))
                {
                    continue;
                }
                if (item.TextBounds.Bottom <= viewport.Top || item.TextBounds.Top >= viewport.Bottom)
                {
                    continue;
                }

                drawnCount++;
                string glyph = item.Done ? "✓" : "•";
                Brush fgBrush = item.Done ? doneBrush : activeBrush;
                Brush bulletBrush = item.Done ? doneBulletBrush : activeBulletBrush;
                Font fgFont = item.Done ? strikeFont : baseFont;

                RectangleF glyphRect = new RectangleF(
                    item.CheckBounds.Left,
                    item.CheckBounds.Top,
                    item.CheckBounds.Width,
                    item.CheckBounds.Height);
                RectangleF textRect = new RectangleF(
                    item.TextBounds.Left,
                    item.TextBounds.Top,
                    item.TextBounds.Width,
                    item.TextBounds.Height);

                for (int k = 0; k < offsets.Length; k++)
                {
                    RectangleF shiftedGlyph = glyphRect;
                    shiftedGlyph.Offset(offsets[k].X, offsets[k].Y);
                    g.DrawString(glyph, iconFont, haloBrush, shiftedGlyph, iconFormat);

                    RectangleF shiftedText = textRect;
                    shiftedText.Offset(offsets[k].X, offsets[k].Y);
                    g.DrawString(item.Text, baseFont, haloBrush, shiftedText, textFormat);
                }

                g.DrawString(glyph, iconFont, bulletBrush, glyphRect, iconFormat);
                g.DrawString(item.Text, fgFont, fgBrush, textRect, textFormat);

                if (!string.IsNullOrWhiteSpace(item.ReminderBadge) && item.ReminderBounds.Height > 0 && item.ReminderBounds.Top < viewport.Bottom)
                {
                    RectangleF badgeRect = new RectangleF(
                        item.ReminderBounds.Left,
                        item.ReminderBounds.Top,
                        item.ReminderBounds.Width,
                        item.ReminderBounds.Height);
                    Brush bBrush = item.Done ? doneBrush : (item.ReminderOverdue ? badgeOverdueBrush : badgeNormalBrush);
                    using (StringFormat badgeFmt = new StringFormat(StringFormat.GenericDefault))
                    {
                        badgeFmt.FormatFlags = StringFormatFlags.NoWrap;
                        badgeFmt.Trimming = StringTrimming.EllipsisCharacter;
                        for (int k = 0; k < offsets.Length; k++)
                        {
                            RectangleF shiftedBadge = badgeRect;
                            shiftedBadge.Offset(offsets[k].X, offsets[k].Y);
                            g.DrawString(item.ReminderBadge, badgeFont, haloBrush, shiftedBadge, badgeFmt);
                        }
                        g.DrawString(item.ReminderBadge, badgeFont, bBrush, badgeRect, badgeFmt);
                    }
                }
            }

            if (drawnCount == 0)
            {
                using (StringFormat centerFormat = new StringFormat(StringFormat.GenericDefault))
                {
                    centerFormat.Alignment = StringAlignment.Center;
                    centerFormat.LineAlignment = StringAlignment.Center;
                    RectangleF areaF = new RectangleF(viewport.Left, viewport.Top, viewport.Width, viewport.Height);
                    for (int k = 0; k < offsets.Length; k++)
                    {
                        RectangleF shifted = areaF;
                        shifted.Offset(offsets[k].X, offsets[k].Y);
                        g.DrawString("空白便签（穿透中）", baseFont, haloBrush, shifted, centerFormat);
                    }
                    g.DrawString("空白便签（穿透中）", baseFont, hintBrush, areaF, centerFormat);
                }
            }
            else if (hasMoreBelow)
            {
                using (StringFormat moreFormat = new StringFormat(StringFormat.GenericDefault))
                {
                    moreFormat.Alignment = StringAlignment.Center;
                    moreFormat.LineAlignment = StringAlignment.Far;
                    float band = DpiHelper.ScaleF(16f, dpiScale);
                    RectangleF moreRect = new RectangleF(viewport.Left, viewport.Bottom - band, viewport.Width, band);
                    for (int k = 0; k < offsets.Length; k++)
                    {
                        RectangleF shifted = moreRect;
                        shifted.Offset(offsets[k].X, offsets[k].Y);
                        g.DrawString("···", iconFont, haloBrush, shifted, moreFormat);
                    }
                    g.DrawString("···", iconFont, hintBrush, moreRect, moreFormat);
                }
            }
        }

        return bmp;
    }

    private static Font CreateSafeFont(string familyName, float pixelSize, FontStyle style)
    {
        try
        {
            return new Font(familyName, pixelSize, style, GraphicsUnit.Pixel);
        }
        catch
        {
            return new Font("Microsoft YaHei UI", pixelSize, style, GraphicsUnit.Pixel);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            toggle.Dispose();
            backdrop.Dispose();
        }
    }
}

public static class LayeredTextSurface
{
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint ImageSize;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ColorsUsed;
        public uint ImportantColors;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blend
    {
        public byte Operation;
        public byte Flags;
        public byte Opacity;
        public byte AlphaFormat;
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(
        IntPtr dc,
        ref BitmapHeader header,
        uint usage,
        out IntPtr bits,
        IntPtr section,
        uint offset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteObject(IntPtr item);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(
        IntPtr window,
        IntPtr destinationDC,
        ref Point destination,
        ref Size size,
        IntPtr sourceDC,
        ref Point source,
        uint colorKey,
        ref Blend blend,
        uint flags);

    public static void Present(IntPtr window, Rectangle bounds, Bitmap image)
    {
        IntPtr memDc = CreateCompatibleDC(IntPtr.Zero);
        if (memDc == IntPtr.Zero)
        {
            throw new Win32Exception();
        }

        IntPtr dib = IntPtr.Zero;
        IntPtr previous = IntPtr.Zero;
        try
        {
            BitmapHeader header = new BitmapHeader();
            header.Size = 40;
            header.Width = image.Width;
            header.Height = -image.Height;
            header.Planes = 1;
            header.BitCount = 32;

            IntPtr bits;
            dib = CreateDIBSection(memDc, ref header, 0, out bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero)
            {
                throw new Win32Exception();
            }

            previous = SelectObject(memDc, dib);
            if (previous == IntPtr.Zero || previous == new IntPtr(-1))
            {
                throw new Win32Exception();
            }

            BitmapData data = image.LockBits(
                new Rectangle(Point.Empty, image.Size),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppPArgb);
            try
            {
                int rowBytes = image.Width * 4;
                byte[] buffer = new byte[rowBytes];
                for (int y = 0; y < image.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), buffer, 0, rowBytes);
                    Marshal.Copy(buffer, 0, IntPtr.Add(bits, y * rowBytes), rowBytes);
                }
            }
            finally
            {
                image.UnlockBits(data);
            }

            Point source = Point.Empty;
            Point dest = bounds.Location;
            Size size = bounds.Size;
            Blend blend = new Blend();
            blend.Opacity = 255;
            blend.AlphaFormat = 1;

            if (!UpdateLayeredWindow(window, IntPtr.Zero, ref dest, ref size, memDc, ref source, 0, ref blend, 2))
            {
                throw new Win32Exception();
            }
        }
        finally
        {
            if (previous != IntPtr.Zero && previous != new IntPtr(-1))
            {
                SelectObject(memDc, previous);
            }
            if (dib != IntPtr.Zero)
            {
                DeleteObject(dib);
            }
            DeleteDC(memDc);
        }
    }
}
