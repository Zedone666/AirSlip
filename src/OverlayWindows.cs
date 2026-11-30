using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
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
    public const double DefaultIdleOpacity = 0.75;
    private bool dwmRounded;

    public NoteTint()
    {
        Opacity = DefaultIdleOpacity;
    }

    public void ApplyRoundedShape(float dpiScale)
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0)
        {
            return;
        }
        dwmRounded = UiTheme.ApplyDwmRoundedCorners(Handle);
        if (!dwmRounded)
        {
            UiTheme.ApplyFormRegionFallback(this, UiTheme.GetVisualCornerRadius(dpiScale));
        }
    }

    public void RefreshRegionFallbackIfNeeded(float dpiScale)
    {
        if (!dwmRounded && IsHandleCreated && Width > 0 && Height > 0)
        {
            UiTheme.ApplyFormRegionFallback(this, UiTheme.GetVisualCornerRadius(dpiScale));
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyRoundedShape(DpiHelper.GetScaleForControl(this));
    }

    public void ApplyOpacity(double value)
    {
        if (value <= 0)
        {
            Opacity = DefaultIdleOpacity;
            return;
        }
        double clamped = Math.Max(0.15, Math.Min(0.95, value));
        if (Math.Abs(Opacity - clamped) > 0.001)
        {
            Opacity = clamped;
        }
    }

    public void SetLiveOpacity(double value)
    {
        double clamped = Math.Max(0.03, Math.Min(0.95, value));
        if (Math.Abs(Opacity - clamped) > 0.002)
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
    private bool forceHoverHighlight;
    private byte baseOpacity = 255;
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
        RefreshLocale();
    }

    public void RefreshLocale()
    {
        AccessibleName = Lang.T("退出透明穿透，恢复编辑", "Exit transparent click-through mode");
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
        if (darkTheme == dark)
        {
            return;
        }
        darkTheme = dark;
        if (IsHandleCreated && Visible)
        {
            PresentIcon();
        }
    }

    public void TriggerRestore()
    {
        if (restoreAction != null)
        {
            restoreAction();
        }
    }

    public byte CurrentPresentedOpacity
    {
        get { return (hovering || forceHoverHighlight) ? (byte)255 : baseOpacity; }
    }

    public void SetFadeState(byte opacity, bool cursorOverToggle)
    {
        if (baseOpacity == opacity && forceHoverHighlight == cursorOverToggle)
        {
            return;
        }
        baseOpacity = opacity;
        forceHoverHighlight = cursorOverToggle;
        if (IsHandleCreated && Visible)
        {
            PresentIcon();
        }
    }

    public void PresentIcon()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0)
        {
            return;
        }
        byte presentedAlpha = (hovering || forceHoverHighlight) ? (byte)255 : baseOpacity;
        using (Bitmap bmp = RenderIcon())
        {
            LayeredTextSurface.Present(Handle, Bounds, bmp, presentedAlpha);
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

            if (hovering || forceHoverHighlight)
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
        if (hovering || forceHoverHighlight)
        {
            hovering = false;
            forceHoverHighlight = false;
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
    public const double DefaultIdleOpacity = NoteTint.DefaultIdleOpacity;
    private const double HoverBackdropOpacity = 0.05;
    private const byte HoverTextAlpha = 46;
    private const byte HoverDarkGhostAlpha = 56;
    private const byte HybridCrossfadeMinAlpha = 24;
    private const double HybridSwitchThreshold = 0.65;
    private const double HoverMinScale = 0.960;
    private const double OmegaOpacityOut = 25.0;
    private const double OmegaOpacityIn = 13.0;
    private const double OmegaScaleOut = 24.0;
    private const double OmegaScaleIn = 14.5;
    private const int IdlePollMs = 40;
    private const int AnimPollMs = 16;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

    private readonly NoteTint backdrop;
    private readonly OverlayToggle toggle;
    private readonly Timer hoverTimer;
    private List<OverlayTaskLayout> items;
    private Rectangle viewport;
    private Rectangle baseBounds;
    private Rectangle lastBackdropBounds;
    private Color basePaperColor = Color.FromArgb(253, 251, 212);
    private string fontName;
    private string contrastMode;
    private bool darkBg;
    private float dpiScale = 1f;
    private bool hasMoreBelow;
    private string timerHeaderText;
    private string headerTitleText;
    private bool collapsedMode;
    private Color timerDotColor = Color.FromArgb(62, 108, 176);
    private Rectangle timerHeaderRect;

    private Bitmap cachedTextBitmap;
    private Bitmap cachedHoverDarkTextBitmap;
    private Bitmap scaledFrameBitmap;
    private bool presentingHoverDarkBitmap;
    private bool forceDarkGlass;
    private bool hoverFadeEnabled = true;
    private double idleBackdropOpacity = DefaultIdleOpacity;
    private double fadeProgress = 0.0;
    private double fadeVelocity = 0.0;
    private double scaleProgress = 0.0;
    private double scaleVelocity = 0.0;
    private double currentScale = 1.0;
    private double lastPresentedScale = 1.0;
    private double animTargetProgress = 0.0;
    private long lastAnimStamp = 0;
    private bool animating = false;
    private bool lastHovered = false;
    private byte currentTextAlpha = 255;
    private int forcedHoverState = -1;
    private IntPtr lastSampledForeground = IntPtr.Zero;
    private long lastBgSampleStamp = 0;
    private int forcedDarkBgState = -1;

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

        hoverTimer = new Timer();
        hoverTimer.Interval = IdlePollMs;
        hoverTimer.Tick += delegate { OnHoverTick(); };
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

    public bool UsesDarkGlassIdle
    {
        get { return forceDarkGlass; }
    }

    private bool IsAutoDarkHybrid()
    {
        return darkBg && !forceDarkGlass;
    }

    private bool IsShowingHoverDarkGhost()
    {
        return IsAutoDarkHybrid() && fadeProgress >= HybridSwitchThreshold;
    }

    public float DpiScale
    {
        get { return dpiScale; }
    }

    public bool HoverFadeEnabled
    {
        get { return hoverFadeEnabled; }
        set
        {
            if (hoverFadeEnabled == value)
            {
                return;
            }
            hoverFadeEnabled = value;
            if (Visible && IsHandleCreated)
            {
                EvaluateHoverState(true);
            }
        }
    }

    public double CurrentFadeProgress
    {
        get { return fadeProgress; }
    }

    public Rectangle BaseBounds
    {
        get { return baseBounds; }
    }

    public double CurrentScale
    {
        get { return currentScale; }
    }

    public static void StepCriticallyDampedSpring(
        ref double x,
        ref double v,
        double target,
        double omega,
        double dtSec)
    {
        double x0 = x - target;
        double c1 = x0;
        double c2 = v + omega * x0;
        double exp = Math.Exp(-omega * dtSec);
        x = target + (c1 + c2 * dtSec) * exp;
        v = (c2 - omega * (c1 + c2 * dtSec)) * exp;
    }

    private static double Clamp01(double value)
    {
        return value < 0.0 ? 0.0 : (value > 1.0 ? 1.0 : value);
    }

    private static Rectangle ComputeScaledBounds(Rectangle rect, double scale)
    {
        if (rect.Width <= 0 || rect.Height <= 0 || Math.Abs(scale - 1.0) < 0.0005)
        {
            return rect;
        }
        int w = Math.Max(1, (int)Math.Round(rect.Width * scale));
        int h = Math.Max(1, (int)Math.Round(rect.Height * scale));
        int x = rect.X + (rect.Width - w) / 2;
        int y = rect.Y + (rect.Height - h) / 2;
        return new Rectangle(x, y, w, h);
    }

    public byte CurrentTextAlpha
    {
        get { return currentTextAlpha; }
    }

    public void SetHoverOverrideForTest(int state)
    {
        forcedHoverState = state;
        if (state == 0)
        {
            ApplyFadeImmediateForTest(0.0, false);
            lastHovered = false;
            return;
        }
        EvaluateHoverState(false);
    }

    public void ApplyFadeImmediateForTest(double progress, bool cursorOnToggle)
    {
        double clamped = Clamp01(progress);
        animating = false;
        hoverTimer.Interval = IdlePollMs;
        fadeProgress = clamped;
        fadeVelocity = 0.0;
        scaleProgress = clamped;
        scaleVelocity = 0.0;
        animTargetProgress = clamped;
        lastHovered = clamped >= 0.5;
        ApplyFadeVisuals(cursorOnToggle, true);
    }

    public void SetBackgroundDarkOverrideForTest(int state)
    {
        forcedDarkBgState = state;
        RefreshDynamicDarkBackground(true);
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
            timerText,
            timerAccent,
            timerArea,
            null,
            false);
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
        Rectangle timerArea,
        string titleText,
        bool collapsed)
    {
        IntPtr previousForeground = GetForegroundWindow();

        basePaperColor = paperColor;
        darkBg = darkBackground;
        contrastMode = (contrast == "light" || contrast == "force-dark") ? contrast : "auto";
        forceDarkGlass = (contrastMode == "light");
        double effectiveOpacity = opacity > 0
            ? Math.Max(0.15, Math.Min(0.95, opacity))
            : DefaultIdleOpacity;
        if (forceDarkGlass)
        {
            backdrop.BackColor = BlendColor(Color.FromArgb(16, 18, 24), paperColor, 0.14);
            idleBackdropOpacity = Math.Min(0.90, effectiveOpacity + 0.08);
        }
        else
        {
            backdrop.BackColor = paperColor;
            idleBackdropOpacity = effectiveOpacity;
        }
        backdrop.SetLiveOpacity(idleBackdropOpacity);
        baseBounds = bounds;
        lastBackdropBounds = bounds;
        backdrop.Bounds = bounds;
        Bounds = bounds;
        backdrop.ApplyRoundedShape(scale >= 0.5f ? scale : 1f);

        items = layouts ?? new List<OverlayTaskLayout>();
        fontName = string.IsNullOrEmpty(fontFamily) ? "Microsoft YaHei UI" : fontFamily;
        dpiScale = scale >= 0.5f ? scale : 1f;
        viewport = area;
        hasMoreBelow = moreBelow;
        timerHeaderText = timerText;
        timerDotColor = timerAccent.IsEmpty ? Color.FromArgb(62, 108, 176) : timerAccent;
        timerHeaderRect = timerArea;
        headerTitleText = titleText;
        collapsedMode = collapsed;
        lastSampledForeground = previousForeground;
        lastBgSampleStamp = Stopwatch.GetTimestamp();

        if (!backdrop.Visible)
        {
            backdrop.Show();
        }
        if (!Visible)
        {
            Show();
        }

        if (cachedTextBitmap != null)
        {
            cachedTextBitmap.Dispose();
            cachedTextBitmap = null;
        }
        if (cachedHoverDarkTextBitmap != null)
        {
            cachedHoverDarkTextBitmap.Dispose();
            cachedHoverDarkTextBitmap = null;
        }
        if (scaledFrameBitmap != null &&
            (scaledFrameBitmap.Width != bounds.Width || scaledFrameBitmap.Height != bounds.Height))
        {
            scaledFrameBitmap.Dispose();
            scaledFrameBitmap = null;
        }
        cachedTextBitmap = RenderText(forceDarkGlass, false);
        if (IsAutoDarkHybrid())
        {
            cachedHoverDarkTextBitmap = RenderText(true, true);
        }

        fadeProgress = 0.0;
        fadeVelocity = 0.0;
        scaleProgress = 0.0;
        scaleVelocity = 0.0;
        currentScale = 1.0;
        lastPresentedScale = 1.0;
        animTargetProgress = 0.0;
        animating = false;
        lastHovered = false;
        presentingHoverDarkBitmap = false;
        currentTextAlpha = 255;

        LayeredTextSurface.Present(Handle, bounds, cachedTextBitmap, currentTextAlpha);

        toggle.Bounds = toggleBounds;
        toggle.SetScale(dpiScale);
        toggle.RefreshLocale();
        toggle.SetDarkTheme(forceDarkGlass);
        bool cursorOnToggle = IsCursorOverToggle();
        toggle.SetFadeState(currentTextAlpha, cursorOnToggle);
        if (!toggle.Visible)
        {
            toggle.Show();
        }
        toggle.PresentIcon();

        if (hoverFadeEnabled && IsCursorOverOverlay())
        {
            lastHovered = true;
            animTargetProgress = 1.0;
            lastAnimStamp = Stopwatch.GetTimestamp();
            animating = true;
            hoverTimer.Interval = AnimPollMs;
        }
        else
        {
            hoverTimer.Interval = IdlePollMs;
        }
        hoverTimer.Start();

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
        if (cachedTextBitmap != null)
        {
            cachedTextBitmap.Dispose();
            cachedTextBitmap = null;
        }
        if (cachedHoverDarkTextBitmap != null)
        {
            cachedHoverDarkTextBitmap.Dispose();
            cachedHoverDarkTextBitmap = null;
        }
        cachedTextBitmap = RenderText(forceDarkGlass, false);
        if (IsAutoDarkHybrid())
        {
            cachedHoverDarkTextBitmap = RenderText(true, true);
        }
        ApplyFadeVisuals(IsCursorOverToggle(), true);
    }

    public bool IsOverlayWindow(IntPtr window)
    {
        return window == Handle || window == backdrop.Handle || window == toggle.Handle;
    }

    public void HideOverlay()
    {
        hoverTimer.Stop();
        animating = false;
        fadeProgress = 0.0;
        fadeVelocity = 0.0;
        scaleProgress = 0.0;
        scaleVelocity = 0.0;
        currentScale = 1.0;
        lastPresentedScale = 1.0;
        animTargetProgress = 0.0;
        lastHovered = false;
        presentingHoverDarkBitmap = false;
        currentTextAlpha = 255;

        toggle.Hide();
        Hide();
        backdrop.Hide();
    }

    private bool IsCursorOverOverlay()
    {
        if (forcedHoverState == 0)
        {
            return false;
        }
        if (forcedHoverState >= 1)
        {
            return true;
        }
        Rectangle hitBounds = (baseBounds.Width > 0 && baseBounds.Height > 0) ? baseBounds : Bounds;
        return Visible && hitBounds.Contains(Cursor.Position);
    }

    private bool IsCursorOverToggle()
    {
        if (forcedHoverState == 2)
        {
            return true;
        }
        if (forcedHoverState == 0 || forcedHoverState == 1)
        {
            return false;
        }
        return toggle.Visible && toggle.Bounds.Contains(Cursor.Position);
    }

    private void OnHoverTick()
    {
        if (!Visible || IsDisposed)
        {
            hoverTimer.Stop();
            return;
        }
        EvaluateHoverState(true);
    }

    private void RefreshDynamicDarkBackground(bool forceNow)
    {
        if (contrastMode != "auto")
        {
            return;
        }
        bool nextDark;
        if (forcedDarkBgState >= 0)
        {
            nextDark = (forcedDarkBgState == 1);
        }
        else
        {
            IntPtr fg = GetForegroundWindow();
            double elapsedMs = lastBgSampleStamp > 0
                ? (Stopwatch.GetTimestamp() - lastBgSampleStamp) * 1000.0 / Stopwatch.Frequency
                : 999999.0;
            if (!forceNow && fg == lastSampledForeground && elapsedMs < 500.0)
            {
                return;
            }
            lastSampledForeground = fg;
            lastBgSampleStamp = Stopwatch.GetTimestamp();
            nextDark = DpiHelper.IsDarkBackgroundAround(Bounds);
        }

        if (nextDark == darkBg)
        {
            return;
        }
        darkBg = nextDark;
        if (cachedHoverDarkTextBitmap != null)
        {
            cachedHoverDarkTextBitmap.Dispose();
            cachedHoverDarkTextBitmap = null;
        }
        if (IsAutoDarkHybrid())
        {
            cachedHoverDarkTextBitmap = RenderText(true, true);
        }
        ApplyFadeVisuals(IsCursorOverToggle(), true);
    }

    private void EvaluateHoverState(bool advanceAnimation)
    {
        bool hovered = hoverFadeEnabled && IsCursorOverOverlay();
        bool cursorOnToggle = IsCursorOverToggle();

        if (hovered != lastHovered)
        {
            lastHovered = hovered;
            if (hovered)
            {
                RefreshDynamicDarkBackground(true);
            }
            animTargetProgress = hovered ? 1.0 : 0.0;
            if (!animating)
            {
                lastAnimStamp = Stopwatch.GetTimestamp();
                animating = true;
                hoverTimer.Interval = AnimPollMs;
            }
        }
        else if (hovered)
        {
            RefreshDynamicDarkBackground(false);
        }

        if (advanceAnimation && animating)
        {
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

            bool fadingOut = (animTargetProgress > 0.5);
            double omegaOp = fadingOut ? OmegaOpacityOut : OmegaOpacityIn;
            double omegaSc = fadingOut ? OmegaScaleOut : OmegaScaleIn;

            StepCriticallyDampedSpring(ref fadeProgress, ref fadeVelocity, animTargetProgress, omegaOp, dtSec);
            StepCriticallyDampedSpring(ref scaleProgress, ref scaleVelocity, animTargetProgress, omegaSc, dtSec);

            if (Math.Abs(fadeProgress - animTargetProgress) < 0.001 &&
                Math.Abs(fadeVelocity) < 0.005 &&
                Math.Abs(scaleProgress - animTargetProgress) < 0.001 &&
                Math.Abs(scaleVelocity) < 0.005)
            {
                fadeProgress = animTargetProgress;
                fadeVelocity = 0.0;
                scaleProgress = animTargetProgress;
                scaleVelocity = 0.0;
                animating = false;
                hoverTimer.Interval = IdlePollMs;
            }
            ApplyFadeVisuals(cursorOnToggle, false);
        }
        else
        {
            toggle.SetFadeState(currentTextAlpha, cursorOnToggle);
        }
    }

    private void ApplyFadeVisuals(bool cursorOnToggle, bool forceRedraw)
    {
        double p = Clamp01(fadeProgress);
        double sp = Clamp01(scaleProgress);
        currentScale = 1.0 - (1.0 - HoverMinScale) * sp;

        double bgOp = idleBackdropOpacity + (HoverBackdropOpacity - idleBackdropOpacity) * p;
        backdrop.SetLiveOpacity(bgOp);

        Rectangle targetBackdrop = ComputeScaledBounds(baseBounds, currentScale);
        if (targetBackdrop != lastBackdropBounds && backdrop.IsHandleCreated)
        {
            SetWindowPos(
                backdrop.Handle,
                IntPtr.Zero,
                targetBackdrop.X,
                targetBackdrop.Y,
                targetBackdrop.Width,
                targetBackdrop.Height,
                SWP_NOZORDER | SWP_NOACTIVATE);
            backdrop.RefreshRegionFallbackIfNeeded(dpiScale);
            lastBackdropBounds = targetBackdrop;
        }

        bool useHoverDark = false;
        byte nextTextAlpha;
        if (IsAutoDarkHybrid())
        {
            if (p < HybridSwitchThreshold)
            {
                double t1 = p / HybridSwitchThreshold;
                nextTextAlpha = (byte)Math.Round(255.0 + (HybridCrossfadeMinAlpha - 255.0) * t1);
            }
            else
            {
                useHoverDark = true;
                double t2 = (p - HybridSwitchThreshold) / (1.0 - HybridSwitchThreshold);
                nextTextAlpha = (byte)Math.Round(HybridCrossfadeMinAlpha + (HoverDarkGhostAlpha - HybridCrossfadeMinAlpha) * t2);
            }
        }
        else
        {
            nextTextAlpha = (byte)Math.Round(255.0 + (HoverTextAlpha - 255.0) * p);
        }

        bool bitmapChanged = (useHoverDark != presentingHoverDarkBitmap);
        bool scaleChanged = Math.Abs(currentScale - lastPresentedScale) > 0.0004;
        if (nextTextAlpha != currentTextAlpha || bitmapChanged || scaleChanged || forceRedraw)
        {
            currentTextAlpha = nextTextAlpha;
            presentingHoverDarkBitmap = useHoverDark;
            lastPresentedScale = currentScale;
            Bitmap activeBmp = (useHoverDark && cachedHoverDarkTextBitmap != null)
                ? cachedHoverDarkTextBitmap
                : cachedTextBitmap;
            if (activeBmp != null && IsHandleCreated && Visible)
            {
                Rectangle presentBounds = (baseBounds.Width > 0 && baseBounds.Height > 0) ? baseBounds : Bounds;
                if (Math.Abs(currentScale - 1.0) < 0.0005)
                {
                    LayeredTextSurface.Present(Handle, presentBounds, activeBmp, currentTextAlpha);
                }
                else
                {
                    if (scaledFrameBitmap == null ||
                        scaledFrameBitmap.Width != presentBounds.Width ||
                        scaledFrameBitmap.Height != presentBounds.Height)
                    {
                        if (scaledFrameBitmap != null)
                        {
                            scaledFrameBitmap.Dispose();
                        }
                        scaledFrameBitmap = new Bitmap(
                            Math.Max(1, presentBounds.Width),
                            Math.Max(1, presentBounds.Height),
                            PixelFormat.Format32bppPArgb);
                    }
                    using (Graphics sg = Graphics.FromImage(scaledFrameBitmap))
                    {
                        sg.Clear(Color.Transparent);
                        sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        sg.CompositingQuality = CompositingQuality.HighQuality;
                        float sw = (float)(presentBounds.Width * currentScale);
                        float sh = (float)(presentBounds.Height * currentScale);
                        float dx = (presentBounds.Width - sw) * 0.5f;
                        float dy = (presentBounds.Height - sh) * 0.5f;
                        sg.DrawImage(activeBmp, new RectangleF(dx, dy, sw, sh));
                    }
                    LayeredTextSurface.Present(Handle, presentBounds, scaledFrameBitmap, currentTextAlpha);
                }
            }
        }
        toggle.SetDarkTheme(forceDarkGlass || useHoverDark);
        toggle.SetFadeState(currentTextAlpha, cursorOnToggle);
    }

    public Bitmap RenderText()
    {
        bool ghost = IsShowingHoverDarkGhost();
        return RenderText(forceDarkGlass || ghost, ghost);
    }

    private Bitmap RenderText(bool lightOnDark, bool ghostBorderBoost)
    {
        int w = Math.Max(1, Width);
        int h = Math.Max(1, Height);
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);

        float textPx = 10f * 96f * dpiScale / 72f;
        float timerPx = 9.2f * 96f * dpiScale / 72f;
        float badgePx = 8.2f * 96f * dpiScale / 72f;
        float glyphPx = 10.5f * 96f * dpiScale / 72f;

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
        using (Font timerFont = CreateSafeFont(Lang.UiFontName, timerPx, FontStyle.Bold))
        using (Font badgeFont = CreateSafeFont(Lang.UiFontName, badgePx, FontStyle.Regular))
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

            if (lightOnDark)
            {
                float radius = UiTheme.GetVisualCornerRadius(dpiScale);
                float stroke = Math.Max(1f, DpiHelper.ScaleF(1.05f, dpiScale));
                float inset = stroke * 0.5f + 0.25f;
                RectangleF borderRect = new RectangleF(
                    inset,
                    inset,
                    Math.Max(1f, w - inset * 2f),
                    Math.Max(1f, h - inset * 2f));
                Color borderColor = ghostBorderBoost
                    ? Color.FromArgb(220, 226, 232, 244)
                    : Color.FromArgb(92, 226, 232, 244);
                using (GraphicsPath borderPath = UiTheme.CreateRoundedRect(borderRect.X, borderRect.Y, borderRect.Width, borderRect.Height, radius))
                using (Pen borderPen = new Pen(borderColor, stroke))
                {
                    g.DrawPath(borderPen, borderPath);
                }
            }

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

            bool hasHeaderTimer = !string.IsNullOrWhiteSpace(timerHeaderText);
            bool hasHeaderTitle = !string.IsNullOrWhiteSpace(headerTitleText);
            if ((hasHeaderTimer || hasHeaderTitle) && timerHeaderRect.Width > 0 && timerHeaderRect.Height > 0)
            {
                float textLeft = timerHeaderRect.Left;
                string combinedHeader;
                if (hasHeaderTimer && hasHeaderTitle)
                {
                    float dotSize = DpiHelper.ScaleF(6.5f, dpiScale);
                    float dotY = timerHeaderRect.Top + (timerHeaderRect.Height - dotSize) / 2f;
                    g.FillEllipse(dotBrush, timerHeaderRect.Left + 1f, dotY, dotSize, dotSize);
                    textLeft = timerHeaderRect.Left + dotSize + DpiHelper.ScaleF(5f, dpiScale);
                    combinedHeader = timerHeaderText + " · " + headerTitleText;
                }
                else if (hasHeaderTimer)
                {
                    float dotSize = DpiHelper.ScaleF(6.5f, dpiScale);
                    float dotY = timerHeaderRect.Top + (timerHeaderRect.Height - dotSize) / 2f;
                    g.FillEllipse(dotBrush, timerHeaderRect.Left + 1f, dotY, dotSize, dotSize);
                    textLeft = timerHeaderRect.Left + dotSize + DpiHelper.ScaleF(5f, dpiScale);
                    combinedHeader = timerHeaderText;
                }
                else
                {
                    combinedHeader = headerTitleText;
                }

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
                        g.DrawString(combinedHeader, timerFont, haloBrush, shiftedHeader, headerFmt);
                    }
                    g.DrawString(combinedHeader, timerFont, activeBrush, headerRect, headerFmt);
                }
            }

            if (collapsedMode)
            {
                return bmp;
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
                    string emptyHint = Lang.T("空白便签（穿透中）", "Empty note (click-through)");
                    for (int k = 0; k < offsets.Length; k++)
                    {
                        RectangleF shifted = areaF;
                        shifted.Offset(offsets[k].X, offsets[k].Y);
                        g.DrawString(emptyHint, baseFont, haloBrush, shifted, centerFormat);
                    }
                    g.DrawString(emptyHint, baseFont, hintBrush, areaF, centerFormat);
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
            return new Font(Lang.UiFontName, pixelSize, style, GraphicsUnit.Pixel);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            hoverTimer.Stop();
            hoverTimer.Dispose();
            if (cachedTextBitmap != null)
            {
                cachedTextBitmap.Dispose();
                cachedTextBitmap = null;
            }
            if (cachedHoverDarkTextBitmap != null)
            {
                cachedHoverDarkTextBitmap.Dispose();
                cachedHoverDarkTextBitmap = null;
            }
            if (scaledFrameBitmap != null)
            {
                scaledFrameBitmap.Dispose();
                scaledFrameBitmap = null;
            }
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
        Present(window, bounds, image, 255);
    }

    public static void Present(IntPtr window, Rectangle bounds, Bitmap image, byte opacity)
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
            blend.Opacity = opacity;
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
