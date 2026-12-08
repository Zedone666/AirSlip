using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public static class DpiHelper
{
    public const int WM_DPICHANGED = 0x02E0;
    private const uint ASFW_ANY = 0xFFFFFFFF;
    private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    public static void AllowAnyForegroundWindow()
    {
        try
        {
            AllowSetForegroundWindow(ASFW_ANY);
        }
        catch
        {
        }
    }

    public static void ForceBringToFront(Form form, bool keepTopMost)
    {
        if (form == null || form.IsDisposed)
        {
            return;
        }
        try
        {
            if (form.WindowState == FormWindowState.Minimized)
            {
                form.WindowState = FormWindowState.Normal;
            }
            if (!form.Visible)
            {
                form.Show();
            }
            if (keepTopMost)
            {
                form.TopMost = true;
            }
            else
            {
                // Brief topmost nudge overcomes Explorer/foreground locks on unpinned windows.
                form.TopMost = true;
                form.TopMost = false;
            }
            form.BringToFront();
            form.Activate();
            if (form.IsHandleCreated)
            {
                SetForegroundWindow(form.Handle);
            }
        }
        catch
        {
        }
    }

    public static void EnablePerMonitorDpi()
    {
        try
        {
            if (SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
            {
                return;
            }
        }
        catch
        {
        }

        try
        {
            SetProcessDPIAware();
        }
        catch
        {
        }
    }

    public static float GetDpiForControl(Control control)
    {
        if (control != null && control.IsHandleCreated)
        {
            try
            {
                uint dpi = GetDpiForWindow(control.Handle);
                if (dpi >= 72 && dpi <= 480)
                {
                    return (float)dpi;
                }
            }
            catch
            {
            }

            try
            {
                using (Graphics g = Graphics.FromHwnd(control.Handle))
                {
                    if (g.DpiX >= 72f && g.DpiX <= 480f)
                    {
                        return g.DpiX;
                    }
                }
            }
            catch
            {
            }
        }

        try
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                if (g.DpiX >= 72f && g.DpiX <= 480f)
                {
                    return g.DpiX;
                }
            }
        }
        catch
        {
        }

        return 96f;
    }

    public static float GetScaleForControl(Control control)
    {
        return GetDpiForControl(control) / 96f;
    }

    public static float ExtractNewDpiFromMessage(Message message)
    {
        int raw = message.WParam.ToInt32();
        int dpi = raw & 0xFFFF;
        if (dpi >= 72 && dpi <= 480)
        {
            return (float)dpi;
        }
        return 96f;
    }

    public static int Scale(int px96, float scale)
    {
        if (px96 == 0)
        {
            return 0;
        }
        int sign = px96 < 0 ? -1 : 1;
        int scaled = (int)Math.Round(Math.Abs(px96) * scale);
        if (scaled < 1)
        {
            scaled = 1;
        }
        return sign * scaled;
    }

    public static float ScaleF(float v96, float scale)
    {
        return v96 * scale;
    }

    public static bool IsDarkBackgroundAround(Rectangle bounds)
    {
        try
        {
            Rectangle work = Screen.FromRectangle(bounds).WorkingArea;
            int offset = 6;
            int x1 = bounds.Left + bounds.Width / 4;
            int x2 = bounds.Left + (bounds.Width * 3) / 4;
            int y1 = bounds.Top + bounds.Height / 4;
            int y2 = bounds.Top + (bounds.Height * 3) / 4;

            Point[] probes = new Point[]
            {
                new Point(x1, bounds.Top - offset),
                new Point(x2, bounds.Top - offset),
                new Point(x1, bounds.Bottom + offset),
                new Point(x2, bounds.Bottom + offset),
                new Point(bounds.Left - offset, y1),
                new Point(bounds.Left - offset, y2),
                new Point(bounds.Right + offset, y1),
                new Point(bounds.Right + offset, y2)
            };

            double totalLuma = 0.0;
            int count = 0;
            using (Bitmap px = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(px))
            {
                for (int i = 0; i < probes.Length; i++)
                {
                    Point p = probes[i];
                    if (!work.Contains(p))
                    {
                        continue;
                    }
                    g.CopyFromScreen(p.X, p.Y, 0, 0, new Size(1, 1), CopyPixelOperation.SourceCopy);
                    Color c = px.GetPixel(0, 0);
                    totalLuma += 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                    count++;
                }
            }

            if (count == 0)
            {
                return false;
            }
            return (totalLuma / count) < 135.0;
        }
        catch
        {
            return false;
        }
    }
}

public sealed class GlobalHotkeyWindow : NativeWindow, IDisposable
{
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    private const int WM_HOTKEY = 0x0312;
    public const int DefaultOverlayHotkeyId = 0x5A4E;
    public const int QuickCaptureHotkeyId = 0x5A4F;
    public const int PinImageHotkeyId = 0x5A50;
    private const uint MOD_NOREPEAT = 0x4000;

    private readonly Action callback;
    private readonly int hotkeyId;
    private readonly Keys defaultFallbackKey;
    private bool registered;
    private bool enabledField;
    private uint modifiersField;
    private Keys keyField;
    private bool disposed;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public GlobalHotkeyWindow(Action onPressed)
        : this(onPressed, true, MOD_CONTROL | MOD_ALT, Keys.P, DefaultOverlayHotkeyId)
    {
    }

    public GlobalHotkeyWindow(Action onPressed, bool enabled, uint modifiers, Keys key)
        : this(onPressed, enabled, modifiers, key, DefaultOverlayHotkeyId)
    {
    }

    public GlobalHotkeyWindow(Action onPressed, bool enabled, uint modifiers, Keys key, int id)
    {
        callback = onPressed;
        hotkeyId = id != 0 ? id : DefaultOverlayHotkeyId;
        defaultFallbackKey = (key != Keys.None) ? key : Keys.P;
        CreateHandle(new CreateParams());
        Reconfigure(enabled, modifiers, key);
    }

    public bool IsRegistered
    {
        get { return registered; }
    }

    public bool IsEnabled
    {
        get { return enabledField; }
    }

    public uint CurrentModifiers
    {
        get { return modifiersField; }
    }

    public Keys CurrentKey
    {
        get { return keyField; }
    }

    public string CurrentDisplayText
    {
        get { return FormatHotkey(modifiersField, keyField); }
    }

    public bool Reconfigure(bool enabled, uint modifiers, Keys key)
    {
        if (disposed || Handle == IntPtr.Zero)
        {
            return false;
        }
        if (registered)
        {
            try
            {
                UnregisterHotKey(Handle, hotkeyId);
            }
            catch
            {
            }
            registered = false;
        }

        enabledField = enabled;
        modifiersField = modifiers & (MOD_ALT | MOD_CONTROL | MOD_SHIFT);
        if (modifiersField == 0)
        {
            modifiersField = MOD_CONTROL | MOD_ALT;
        }
        keyField = key == Keys.None ? defaultFallbackKey : key;

        if (!enabledField)
        {
            return true;
        }

        try
        {
            registered = RegisterHotKey(Handle, hotkeyId, modifiersField | MOD_NOREPEAT, (uint)keyField);
        }
        catch
        {
            registered = false;
        }
        return registered;
    }

    public static string FormatHotkey(uint modifiers, Keys key)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        if ((modifiers & MOD_CONTROL) != 0)
        {
            sb.Append("Ctrl+");
        }
        if ((modifiers & MOD_ALT) != 0)
        {
            sb.Append("Alt+");
        }
        if ((modifiers & MOD_SHIFT) != 0)
        {
            sb.Append("Shift+");
        }
        sb.Append(FormatKeyName(key));
        return sb.ToString();
    }

    private static string FormatKeyName(Keys key)
    {
        if (key >= Keys.D0 && key <= Keys.D9)
        {
            return ((char)('0' + (key - Keys.D0))).ToString();
        }
        if (key == Keys.Oemtilde) return "`";
        if (key == Keys.OemMinus) return "-";
        if (key == Keys.Oemplus) return "=";
        if (key == Keys.Space) return "Space";
        return key.ToString();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == hotkeyId)
        {
            if (callback != null)
            {
                callback();
            }
            return;
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        if (Handle != IntPtr.Zero)
        {
            if (registered)
            {
                try
                {
                    UnregisterHotKey(Handle, hotkeyId);
                }
                catch
                {
                }
                registered = false;
            }
            DestroyHandle();
        }
    }
}
