using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;

public class PinImageOverlay : ClickThroughWindow
{
    private const double DefaultIdleOpacity = NoteTint.DefaultIdleOpacity;
    private const byte HoverMinAlpha = 30;
    private const double HoverMinScale = 0.960;
    private const double OmegaOut = 25.0;
    private const double OmegaIn = 13.0;
    private const int IdlePollMs = 40;
    private const int AnimPollMs = 16;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

    private readonly OverlayToggle toggle;
    private readonly Timer hoverTimer;

    private Bitmap roundedBaseBitmap;
    private Bitmap scaledFrameBitmap;
    private Rectangle baseBounds;
    private float dpiScale = 1f;
    private double idleOpacity = DefaultIdleOpacity;
    private bool hoverFadeEnabled = true;

    private double fadeProgress = 0.0;
    private double fadeVelocity = 0.0;
    private double scaleProgress = 0.0;
    private double scaleVelocity = 0.0;
    private double currentScale = 1.0;
    private double lastPresentedScale = 1.0;
    private byte currentAlpha = 191;
    private double animTarget = 0.0;
    private long lastAnimStamp = 0;
    private bool animating = false;
    private bool lastHovered = false;
    private int forcedHoverState = -1;

    public PinImageOverlay(Action restore)
    {
        toggle = new OverlayToggle(this, restore);
        hoverTimer = new Timer();
        hoverTimer.Interval = IdlePollMs;
        hoverTimer.Tick += delegate { OnHoverTick(); };
    }

    public OverlayToggle Toggle
    {
        get { return toggle; }
    }

    public double CurrentScale
    {
        get { return currentScale; }
    }

    public byte CurrentAlpha
    {
        get { return currentAlpha; }
    }

    public double CurrentFadeProgress
    {
        get { return fadeProgress; }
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
        double clamped = Math.Max(0.0, Math.Min(1.0, progress));
        animating = false;
        hoverTimer.Interval = IdlePollMs;
        fadeProgress = clamped;
        fadeVelocity = 0.0;
        scaleProgress = clamped;
        scaleVelocity = 0.0;
        animTarget = clamped;
        lastHovered = clamped >= 0.5;
        ApplyFadeVisuals(cursorOnToggle, true);
    }

    public void Display(
        Rectangle bounds,
        Rectangle toggleBounds,
        Image sourceImage,
        double opacity,
        float scale)
    {
        IntPtr prevFg = NoteOverlay.GetForegroundWindow();

        baseBounds = bounds;
        dpiScale = scale >= 0.5f ? scale : 1f;
        idleOpacity = opacity > 0.0
            ? Math.Max(0.15, Math.Min(0.95, opacity))
            : DefaultIdleOpacity;

        Bounds = bounds;
        if (!Visible)
        {
            Show();
        }

        BuildRoundedBaseBitmap(bounds.Size, sourceImage);

        fadeProgress = 0.0;
        fadeVelocity = 0.0;
        scaleProgress = 0.0;
        scaleVelocity = 0.0;
        currentScale = 1.0;
        lastPresentedScale = 1.0;
        animTarget = 0.0;
        animating = false;
        lastHovered = false;

        byte startAlpha = (byte)Math.Max(30, Math.Min(255, (int)Math.Round(255.0 * idleOpacity)));
        currentAlpha = startAlpha;
        if (roundedBaseBitmap != null && IsHandleCreated)
        {
            LayeredTextSurface.Present(Handle, baseBounds, roundedBaseBitmap, currentAlpha);
        }

        toggle.Bounds = toggleBounds;
        toggle.SetScale(dpiScale);
        toggle.RefreshLocale();
        toggle.SetDarkTheme(false);
        bool cursorOnToggle = IsCursorOverToggle();
        toggle.SetFadeState(currentAlpha, cursorOnToggle);
        if (!toggle.Visible)
        {
            toggle.Show();
        }
        toggle.PresentIcon();

        if (hoverFadeEnabled && IsCursorOverOverlay())
        {
            lastHovered = true;
            animTarget = 1.0;
            lastAnimStamp = Stopwatch.GetTimestamp();
            animating = true;
            hoverTimer.Interval = AnimPollMs;
        }
        else
        {
            hoverTimer.Interval = IdlePollMs;
        }
        hoverTimer.Start();

        IntPtr curFg = NoteOverlay.GetForegroundWindow();
        if (prevFg != IntPtr.Zero && curFg != prevFg && IsOverlayWindow(curFg))
        {
            NoteOverlay.SetForegroundWindow(prevFg);
        }

        NoteOverlay.SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        NoteOverlay.SetWindowPos(toggle.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public bool IsOverlayWindow(IntPtr hwnd)
    {
        return hwnd == Handle || hwnd == toggle.Handle;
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
        lastHovered = false;

        toggle.Hide();
        Hide();
    }

    public Bitmap RenderCurrentFrame()
    {
        Bitmap src = (Math.Abs(currentScale - 1.0) >= 0.0005 && scaledFrameBitmap != null)
            ? scaledFrameBitmap
            : roundedBaseBitmap;
        int w = Math.Max(1, baseBounds.Width);
        int h = Math.Max(1, baseBounds.Height);
        Bitmap outBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        if (src == null)
        {
            return outBmp;
        }
        using (Graphics g = Graphics.FromImage(outBmp))
        {
            float alpha01 = currentAlpha / 255f;
            ColorMatrix cm = new ColorMatrix();
            cm.Matrix33 = alpha01;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
        }
        return outBmp;
    }

    private void BuildRoundedBaseBitmap(Size size, Image sourceImage)
    {
        if (roundedBaseBitmap != null)
        {
            roundedBaseBitmap.Dispose();
            roundedBaseBitmap = null;
        }
        if (scaledFrameBitmap != null &&
            (scaledFrameBitmap.Width != size.Width || scaledFrameBitmap.Height != size.Height))
        {
            scaledFrameBitmap.Dispose();
            scaledFrameBitmap = null;
        }

        int w = Math.Max(1, size.Width);
        int h = Math.Max(1, size.Height);
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float radius = UiTheme.GetVisualCornerRadius(dpiScale);
            using (GraphicsPath clip = UiTheme.CreateRoundedRect(0f, 0f, w - 1f, h - 1f, radius))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip);
                if (sourceImage != null)
                {
                    g.DrawImage(sourceImage, new RectangleF(0f, 0f, w, h));
                }
                else
                {
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(245, 246, 250)))
                    {
                        g.FillRectangle(br, 0, 0, w, h);
                    }
                }
                g.Restore(st);

                using (Pen hairline = new Pen(Color.FromArgb(110, 140, 150, 168), 1f))
                {
                    g.DrawPath(hairline, clip);
                }
            }
        }
        roundedBaseBitmap = bmp;
    }

    private bool IsCursorOverOverlay()
    {
        if (forcedHoverState == 0) return false;
        if (forcedHoverState >= 1) return true;
        Rectangle hit = (baseBounds.Width > 0 && baseBounds.Height > 0) ? baseBounds : Bounds;
        return Visible && hit.Contains(Cursor.Position);
    }

    private bool IsCursorOverToggle()
    {
        if (forcedHoverState == 2) return true;
        if (forcedHoverState == 0 || forcedHoverState == 1) return false;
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

    private void EvaluateHoverState(bool advanceAnimation)
    {
        bool hovered = hoverFadeEnabled && IsCursorOverOverlay();
        bool cursorOnToggle = IsCursorOverToggle();

        if (hovered != lastHovered)
        {
            lastHovered = hovered;
            animTarget = hovered ? 1.0 : 0.0;
            if (!animating)
            {
                lastAnimStamp = Stopwatch.GetTimestamp();
                animating = true;
                hoverTimer.Interval = AnimPollMs;
            }
        }

        if (advanceAnimation && animating)
        {
            long now = Stopwatch.GetTimestamp();
            double dtSec = (now - lastAnimStamp) / (double)Stopwatch.Frequency;
            lastAnimStamp = now;
            if (dtSec < 0.001) dtSec = 0.001;
            else if (dtSec > 0.040) dtSec = 0.040;

            double omega = (animTarget > 0.5) ? OmegaOut : OmegaIn;
            NoteOverlay.StepCriticallyDampedSpring(ref fadeProgress, ref fadeVelocity, animTarget, omega, dtSec);
            NoteOverlay.StepCriticallyDampedSpring(ref scaleProgress, ref scaleVelocity, animTarget, omega, dtSec);

            if (Math.Abs(fadeProgress - animTarget) < 0.001 &&
                Math.Abs(fadeVelocity) < 0.005 &&
                Math.Abs(scaleProgress - animTarget) < 0.001 &&
                Math.Abs(scaleVelocity) < 0.005)
            {
                fadeProgress = animTarget;
                fadeVelocity = 0.0;
                scaleProgress = animTarget;
                scaleVelocity = 0.0;
                animating = false;
                hoverTimer.Interval = IdlePollMs;
            }
            ApplyFadeVisuals(cursorOnToggle, false);
        }
        else
        {
            toggle.SetFadeState(currentAlpha, cursorOnToggle);
        }
    }

    private void ApplyFadeVisuals(bool cursorOnToggle, bool forceRedraw)
    {
        double p = fadeProgress < 0.0 ? 0.0 : (fadeProgress > 1.0 ? 1.0 : fadeProgress);
        double sp = scaleProgress < 0.0 ? 0.0 : (scaleProgress > 1.0 ? 1.0 : scaleProgress);
        currentScale = 1.0 - (1.0 - HoverMinScale) * sp;

        double idleAlpha255 = Math.Max(30.0, Math.Min(255.0, 255.0 * idleOpacity));
        byte nextAlpha = (byte)Math.Round(idleAlpha255 + (HoverMinAlpha - idleAlpha255) * p);
        bool scaleChanged = Math.Abs(currentScale - lastPresentedScale) > 0.0004;

        if (nextAlpha != currentAlpha || scaleChanged || forceRedraw)
        {
            currentAlpha = nextAlpha;
            lastPresentedScale = currentScale;
            if (roundedBaseBitmap != null && IsHandleCreated && Visible)
            {
                if (Math.Abs(currentScale - 1.0) < 0.0005)
                {
                    LayeredTextSurface.Present(Handle, baseBounds, roundedBaseBitmap, currentAlpha);
                }
                else
                {
                    if (scaledFrameBitmap == null ||
                        scaledFrameBitmap.Width != baseBounds.Width ||
                        scaledFrameBitmap.Height != baseBounds.Height)
                    {
                        if (scaledFrameBitmap != null) scaledFrameBitmap.Dispose();
                        scaledFrameBitmap = new Bitmap(
                            Math.Max(1, baseBounds.Width),
                            Math.Max(1, baseBounds.Height),
                            PixelFormat.Format32bppPArgb);
                    }
                    using (Graphics sg = Graphics.FromImage(scaledFrameBitmap))
                    {
                        sg.Clear(Color.Transparent);
                        sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        sg.CompositingQuality = CompositingQuality.HighQuality;
                        float sw = (float)(baseBounds.Width * currentScale);
                        float sh = (float)(baseBounds.Height * currentScale);
                        float dx = (baseBounds.Width - sw) * 0.5f;
                        float dy = (baseBounds.Height - sh) * 0.5f;
                        sg.DrawImage(roundedBaseBitmap, new RectangleF(dx, dy, sw, sh));
                    }
                    LayeredTextSurface.Present(Handle, baseBounds, scaledFrameBitmap, currentAlpha);
                }
            }
        }
        toggle.SetFadeState(currentAlpha, cursorOnToggle);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            hoverTimer.Stop();
            hoverTimer.Dispose();
            if (roundedBaseBitmap != null) roundedBaseBitmap.Dispose();
            if (scaledFrameBitmap != null) scaledFrameBitmap.Dispose();
            toggle.Dispose();
        }
        base.Dispose(disposing);
    }
}

public class PinImageForm : Form
{
    public readonly Note Data;
    private readonly DesktopNotes app;
    private readonly PinImageOverlay overlay;
    private readonly Timer zoomBadgeTimer;
    private readonly Timer hoverCheckTimer;
    private readonly Font badgeFont;
    private readonly Font fallbackFont;

    private Bitmap sourceBitmap;
    private float dpiScale = 1f;
    private bool clickThroughField;
    private bool dragging;
    private Point dragOffsetScreen;
    private Point windowDragStart;
    private bool hoveringForm;
    private int hoveredActionIndex = -1; // 0=passthrough, 1=pin, 2=close
    private bool showZoomBadge;

    private Rectangle btnPassthroughRect;
    private Rectangle btnPinRect;
    private Rectangle btnCloseRect;
    private Rectangle hoverPillRect;

    public PinImageForm(DesktopNotes ownerApp, Note note)
    {
        app = ownerApp;
        Data = note;
        NotesStore.EnsureMetadata(Data);

        overlay = new PinImageOverlay(delegate { SetClickThrough(false); });
        badgeFont = new Font(Lang.UiFontName, 8.5f, FontStyle.Bold);
        fallbackFont = new Font(Lang.UiFontName, 9.5f, FontStyle.Regular);

        zoomBadgeTimer = new Timer();
        zoomBadgeTimer.Interval = 900;
        zoomBadgeTimer.Tick += delegate
        {
            zoomBadgeTimer.Stop();
            showZoomBadge = false;
            Invalidate();
        };

        hoverCheckTimer = new Timer();
        hoverCheckTimer.Interval = 50;
        hoverCheckTimer.Tick += delegate { PollHoverControls(); };

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = Data.pinned;
        DoubleBuffered = true;
        KeyPreview = true;
        BackColor = Color.FromArgb(245, 246, 250);
        Cursor = Cursors.SizeAll;
        Text = Lang.T("贴图 · AirSlip", "Pin · AirSlip");

        LoadImageFromStore();
        dpiScale = DpiHelper.GetScaleForControl(this);
        ApplyBoundsFromData();
        ContextMenuStrip = app.BuildPinImageMenu(this);
    }

    public PinImageOverlay Overlay
    {
        get { return overlay; }
    }

    public bool ClickThrough
    {
        get { return clickThroughField; }
    }

    public bool NoteVisible
    {
        get { return Visible || overlay.Visible; }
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

    private void LoadImageFromStore()
    {
        if (sourceBitmap != null)
        {
            sourceBitmap.Dispose();
            sourceBitmap = null;
        }
        sourceBitmap = app.Store.LoadPinImage(Data.imagePath);
        if (sourceBitmap != null)
        {
            if (Data.imageWidth <= 0) Data.imageWidth = sourceBitmap.Width;
            if (Data.imageHeight <= 0) Data.imageHeight = sourceBitmap.Height;
        }
        if (Data.imageScale < 0.25 || Data.imageScale > 3.0)
        {
            Data.imageScale = 1.0;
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

    private Size ComputeScaledSize(double scaleFactor)
    {
        int baseW = Data.imageWidth > 0 ? Data.imageWidth : 240;
        int baseH = Data.imageHeight > 0 ? Data.imageHeight : 160;

        Screen scr = Screen.FromPoint(new Point((int)Math.Round(Data.x), (int)Math.Round(Data.y)));
        Rectangle work = scr.WorkingArea;
        int maxW = Math.Max(180, (int)(work.Width * 0.88));
        int maxH = Math.Max(140, (int)(work.Height * 0.88));
        int minSide = S(64);

        double w = baseW * scaleFactor;
        double h = baseH * scaleFactor;
        double ratio = (double)baseW / Math.Max(1, baseH);

        if (w > maxW)
        {
            w = maxW;
            h = w / ratio;
        }
        if (h > maxH)
        {
            h = maxH;
            w = h * ratio;
        }
        if (w < minSide && h < minSide)
        {
            if (baseW >= baseH)
            {
                w = minSide;
                h = Math.Max(24.0, w / ratio);
            }
            else
            {
                h = minSide;
                w = Math.Max(24.0, h * ratio);
            }
        }

        return new Size(Math.Max(32, (int)Math.Round(w)), Math.Max(32, (int)Math.Round(h)));
    }

    private void ApplyBoundsFromData()
    {
        Size sz = ComputeScaledSize(Data.imageScale);
        Point pos = new Point((int)Math.Round(Data.x), (int)Math.Round(Data.y));
        Bounds = ClampBoundsToWorkArea(new Rectangle(pos, sz));
        Data.x = Left;
        Data.y = Top;
        UpdateOverlayChromeRects();
        ApplyWindowShape();
    }

    private static Rectangle ClampBoundsToWorkArea(Rectangle rect)
    {
        Screen scr = Screen.FromRectangle(rect);
        Rectangle work = scr.WorkingArea;
        int w = Math.Min(rect.Width, work.Width);
        int h = Math.Min(rect.Height, work.Height);
        int x = Math.Max(work.Left, Math.Min(work.Right - w, rect.X));
        int y = Math.Max(work.Top, Math.Min(work.Bottom - h, rect.Y));
        return new Rectangle(x, y, w, h);
    }

    private void UpdateOverlayChromeRects()
    {
        int btnSz = S(22);
        int gap = S(3);
        int pad = S(6);
        int pillW = btnSz * 3 + gap * 2 + S(8);
        int pillH = btnSz + S(6);
        int px = Math.Max(S(4), Width - pad - pillW);
        int py = pad;

        hoverPillRect = new Rectangle(px, py, pillW, pillH);
        int bx = px + S(4);
        int by = py + S(3);
        btnPassthroughRect = new Rectangle(bx, by, btnSz, btnSz);
        btnPinRect = new Rectangle(bx + btnSz + gap, by, btnSz, btnSz);
        btnCloseRect = new Rectangle(bx + (btnSz + gap) * 2, by, btnSz, btnSz);
    }

    public void EnsureOnScreen()
    {
        Rectangle clamped = ClampBoundsToWorkArea(Bounds);
        if (clamped != Bounds)
        {
            Bounds = clamped;
            Data.x = Left;
            Data.y = Top;
            if (clickThroughField && NoteVisible)
            {
                ShowNote(true);
            }
        }
    }

    public void RefreshHoverFadeSetting()
    {
        overlay.HoverFadeEnabled = !app.Settings.hoverFadeDisabled;
    }

    public void RefreshLanguageUi()
    {
        Text = Lang.T("贴图 · AirSlip", "Pin · AirSlip");
        ContextMenuStrip = app.BuildPinImageMenu(this);
        if (clickThroughField && NoteVisible)
        {
            ShowNote(true);
        }
        Invalidate();
    }

    public void ShowNote(bool asOverlay)
    {
        Data.closed = false;
        clickThroughField = asOverlay;
        TopMost = Data.pinned;

        if (!asOverlay)
        {
            overlay.HideOverlay();
            hoverCheckTimer.Start();
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            if (!Visible)
            {
                Show();
            }
            BringToFront();
            Invalidate();
            return;
        }

        hoverCheckTimer.Stop();
        hoveringForm = false;
        Hide();

        int tSz = S(24);
        Rectangle toggleBounds = new Rectangle(Right - S(6) - tSz, Top + S(6), tSz, tSz);
        overlay.HoverFadeEnabled = !app.Settings.hoverFadeDisabled;
        overlay.Display(Bounds, toggleBounds, sourceBitmap, Data.overlayOpacity, dpiScale);
    }

    public void BringToFrontActive()
    {
        EnsureOnScreen();
        if (clickThroughField)
        {
            ShowNote(true);
            return;
        }
        ShowNote(false);
        DpiHelper.ForceBringToFront(this, Data.pinned);
    }

    public void HideNote()
    {
        hoverCheckTimer.Stop();
        hoveringForm = false;
        overlay.HideOverlay();
        Hide();
    }

    public void SetClickThrough(bool enabled)
    {
        ShowNote(enabled);
        if (!enabled)
        {
            Activate();
        }
    }

    public void TogglePin()
    {
        Data.pinned = !Data.pinned;
        TopMost = Data.pinned;
        if (clickThroughField && NoteVisible)
        {
            ShowNote(true);
        }
        app.Save();
        Invalidate();
    }

    public void ChangeOverlayOpacity(double value)
    {
        Data.overlayOpacity = Math.Max(0.15, Math.Min(0.95, value));
        if (clickThroughField && NoteVisible)
        {
            ShowNote(true);
        }
        app.Save();
    }

    public void AdjustScale(double nextScale)
    {
        double clamped = Math.Max(0.25, Math.Min(3.0, nextScale));
        if (Math.Abs(clamped - Data.imageScale) < 0.005)
        {
            return;
        }
        Point center = new Point(Left + Width / 2, Top + Height / 2);
        Data.imageScale = clamped;
        Size newSz = ComputeScaledSize(clamped);
        Rectangle nextRect = new Rectangle(center.X - newSz.Width / 2, center.Y - newSz.Height / 2, newSz.Width, newSz.Height);
        Bounds = ClampBoundsToWorkArea(nextRect);
        Data.x = Left;
        Data.y = Top;
        UpdateOverlayChromeRects();
        ApplyWindowShape();

        showZoomBadge = true;
        zoomBadgeTimer.Stop();
        zoomBadgeTimer.Start();
        Invalidate();
        app.Save();
    }

    public void ResetScale()
    {
        AdjustScale(1.0);
    }

    public void CopyImageToClipboard()
    {
        if (sourceBitmap == null) return;
        try
        {
            Clipboard.SetImage(sourceBitmap);
        }
        catch
        {
        }
    }

    private void PollHoverControls()
    {
        if (!Visible || IsDisposed)
        {
            hoverCheckTimer.Stop();
            return;
        }
        Point ptScreen = Cursor.Position;
        bool inside = Bounds.Contains(ptScreen);
        int nextIdx = -1;
        if (inside)
        {
            Point local = PointToClient(ptScreen);
            if (btnPassthroughRect.Contains(local)) nextIdx = 0;
            else if (btnPinRect.Contains(local)) nextIdx = 1;
            else if (btnCloseRect.Contains(local)) nextIdx = 2;
        }
        if (inside != hoveringForm || nextIdx != hoveredActionIndex)
        {
            hoveringForm = inside;
            hoveredActionIndex = nextIdx;
            Cursor = nextIdx >= 0 ? Cursors.Hand : Cursors.SizeAll;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        if (btnPassthroughRect.Contains(e.Location))
        {
            SetClickThrough(true);
            return;
        }
        if (btnPinRect.Contains(e.Location))
        {
            TogglePin();
            return;
        }
        if (btnCloseRect.Contains(e.Location))
        {
            ClosePinToHistory();
            return;
        }

        dragging = true;
        dragOffsetScreen = Cursor.Position;
        windowDragStart = Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging)
        {
            Point cur = Cursor.Position;
            int nx = windowDragStart.X + (cur.X - dragOffsetScreen.X);
            int ny = windowDragStart.Y + (cur.Y - dragOffsetScreen.Y);
            Rectangle clamped = ClampBoundsToWorkArea(new Rectangle(nx, ny, Width, Height));
            Location = clamped.Location;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (dragging)
        {
            dragging = false;
            Data.x = Left;
            Data.y = Top;
            app.Save();
        }
    }

    protected override void OnDoubleClick(EventArgs e)
    {
        base.OnDoubleClick(e);
        Point local = PointToClient(Cursor.Position);
        if (!hoverPillRect.Contains(local))
        {
            ResetScale();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        double factor = e.Delta > 0 ? 1.10 : 0.9090909;
        AdjustScale(Data.imageScale * factor);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            ClosePinToHistory();
            return true;
        }
        if (keyData == (Keys.Control | Keys.C))
        {
            CopyImageToClipboard();
            return true;
        }
        if (keyData == Keys.D0 || keyData == Keys.NumPad0)
        {
            ResetScale();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public void ClosePinToHistory()
    {
        Data.closed = true;
        Data.closedAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        HideNote();
        app.Save();
        app.RefreshHistoryIfOpen();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        float radius = UiTheme.GetVisualCornerRadius(dpiScale);
        using (GraphicsPath clip = UiTheme.CreateRoundedRect(0f, 0f, Width - 1f, Height - 1f, radius))
        {
            GraphicsState st = g.Save();
            g.SetClip(clip);
            if (sourceBitmap != null)
            {
                g.DrawImage(sourceBitmap, new RectangleF(0f, 0f, Width, Height));
            }
            else
            {
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(245, 246, 250)))
                using (SolidBrush ft = new SolidBrush(Color.FromArgb(120, 126, 138)))
                using (StringFormat fmt = new StringFormat())
                {
                    fmt.Alignment = StringAlignment.Center;
                    fmt.LineAlignment = StringAlignment.Center;
                    g.FillRectangle(fb, ClientRectangle);
                    g.DrawString(Lang.T("图片文件未找到", "Image file not found"), fallbackFont, ft, ClientRectangle, fmt);
                }
            }
            g.Restore(st);

            using (Pen border = new Pen(Color.FromArgb(90, 110, 120, 138), 1f))
            {
                g.DrawPath(border, clip);
            }
        }

        if (hoveringForm)
        {
            DrawHoverActionPill(g);
        }

        if (showZoomBadge)
        {
            string zText = string.Format("{0}%", (int)Math.Round(Data.imageScale * 100.0));
            Size measured = TextRenderer.MeasureText(zText, badgeFont);
            int bw = measured.Width + S(14);
            int bh = S(22);
            Rectangle zr = new Rectangle(S(8), Height - bh - S(8), bw, bh);
            using (GraphicsPath zp = UiTheme.CreateRoundedRect(zr.X, zr.Y, zr.Width, zr.Height, DpiHelper.ScaleF(6f, dpiScale)))
            using (SolidBrush zb = new SolidBrush(Color.FromArgb(175, 24, 28, 36)))
            {
                g.FillPath(zb, zp);
            }
            TextRenderer.DrawText(g, zText, badgeFont, zr, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    private void DrawHoverActionPill(Graphics g)
    {
        using (GraphicsPath pp = UiTheme.CreateRoundedRect(
            hoverPillRect.X, hoverPillRect.Y, hoverPillRect.Width, hoverPillRect.Height, DpiHelper.ScaleF(7f, dpiScale)))
        using (SolidBrush pb = new SolidBrush(Color.FromArgb(182, 24, 28, 36)))
        {
            g.FillPath(pb, pp);
        }

        Rectangle[] rects = new Rectangle[] { btnPassthroughRect, btnPinRect, btnCloseRect };
        string[] glyphs = new string[] { "→", Data.pinned ? "◆" : "◇", "×" };
        for (int i = 0; i < 3; i++)
        {
            if (hoveredActionIndex == i)
            {
                using (GraphicsPath hp = UiTheme.CreateRoundedRect(
                    rects[i].X, rects[i].Y, rects[i].Width, rects[i].Height, DpiHelper.ScaleF(5f, dpiScale)))
                using (SolidBrush hb = new SolidBrush(i == 2 ? Color.FromArgb(190, 210, 62, 56) : Color.FromArgb(110, 255, 255, 255)))
                {
                    g.FillPath(hb, hp);
                }
            }
            Color fg = (i == 1 && Data.pinned) ? Color.FromArgb(124, 196, 255) : Color.White;
            TextRenderer.DrawText(g, glyphs[i], badgeFont, rects[i], fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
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
            zoomBadgeTimer.Stop();
            zoomBadgeTimer.Dispose();
            hoverCheckTimer.Stop();
            hoverCheckTimer.Dispose();
            if (sourceBitmap != null) sourceBitmap.Dispose();
            if (badgeFont != null) badgeFont.Dispose();
            if (fallbackFont != null) fallbackFont.Dispose();
            overlay.Dispose();
        }
        base.Dispose(disposing);
    }
}
