using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

public class DesktopNotes : ApplicationContext
{
    public static readonly string[] Colors = new string[]
    {
        "#fdfbd4",
        "#ffdac1",
        "#e2f0cb",
        "#b5ead7",
        "#c7ceea",
        "#f8d9d6"
    };

    public static readonly string[] ColorNames = new string[]
    {
        "浅黄",
        "杏色",
        "浅绿",
        "薄荷",
        "淡紫",
        "粉色"
    };

    public static readonly string[] ColorNamesEn = new string[]
    {
        "Yellow",
        "Peach",
        "Green",
        "Mint",
        "Lavender",
        "Pink"
    };

    public static string[] GetLocalizedColorNames()
    {
        return Lang.IsEnglish ? ColorNamesEn : ColorNames;
    }

    private class SnoozedReminder
    {
        public Note Note { get; set; }
        public TaskItem Task { get; set; }
        public DateTime FireAt { get; set; }
    }

    private readonly NotesStore store;
    private readonly List<Note> notes;
    private readonly List<Paper> papers;
    private readonly List<PinImageForm> pinImages;
    private readonly ContextMenuStrip trayMenu;
    private readonly Icon icon;
    private readonly NotifyIcon tray;
    private ToolStripMenuItem overlayToggle;
    private ToolStripMenuItem muteRemindersItem;
    private ToolStripMenuItem startupToggleItem;
    private readonly System.Windows.Forms.Timer archiveTimer;
    private readonly System.Windows.Forms.Timer saveTimer;
    private readonly System.Windows.Forms.Timer reminderTimer;
    private readonly System.Windows.Forms.Timer startupCatchupTimer;
    private readonly List<ReminderToastForm> activeToasts;
    private readonly List<SnoozedReminder> snoozedReminders;
    private readonly bool testingMode;
    private readonly Control uiInvoker;
    private readonly RegisteredWaitHandle reopenRegistration;
    private readonly GlobalHotkeyWindow hotkeyWindow;
    private readonly GlobalHotkeyWindow quickCaptureHotkeyWindow;
    private readonly GlobalHotkeyWindow pinImageHotkeyWindow;
    private readonly EventHandler displaySettingsHandler;

    private AppSettings settings;
    private HistoryForm historyForm;
    private SettingsForm settingsForm;
    private QuickCaptureForm quickCaptureForm;
    private IntPtr quickCaptureReturnWindow;
    private bool overlayMode;
    private bool savePending;
    private int lastBadgeRefreshMinute = -1;

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    public DesktopNotes(NotesStore store, EventWaitHandle reopen, bool testing)
    {
        this.store = store;
        this.testingMode = testing;
        this.papers = new List<Paper>();
        this.pinImages = new List<PinImageForm>();
        this.trayMenu = new ContextMenuStrip();
        this.activeToasts = new List<ReminderToastForm>();
        this.snoozedReminders = new List<SnoozedReminder>();
        this.settings = store.ReadSettings();
        Lang.SetPreference(this.settings.language);

        this.archiveTimer = new System.Windows.Forms.Timer();
        this.archiveTimer.Interval = 3000;
        this.archiveTimer.Tick += delegate { ArchiveNow(); };

        this.saveTimer = new System.Windows.Forms.Timer();
        this.saveTimer.Interval = 400;
        this.saveTimer.Tick += delegate { Save(); };

        this.reminderTimer = new System.Windows.Forms.Timer();
        this.reminderTimer.Interval = 1000;
        this.reminderTimer.Tick += delegate
        {
            DateTime now = DateTime.Now;
            CheckRemindersAt(now, false);
            int curMin = now.Hour * 60 + now.Minute;
            if (curMin != lastBadgeRefreshMinute)
            {
                lastBadgeRefreshMinute = curMin;
                RefreshAllPaperBadges();
            }
        };

        this.startupCatchupTimer = new System.Windows.Forms.Timer();
        this.startupCatchupTimer.Interval = 1500;
        this.startupCatchupTimer.Tick += delegate
        {
            startupCatchupTimer.Stop();
            CheckRemindersAt(DateTime.Now, true);
        };

        this.notes = store.Read();
        foreach (Note n in notes)
        {
            NotesStore.EnsureMetadata(n);
        }

        this.icon = LoadApplicationIcon();

        BuildTrayMenu();

        tray = new NotifyIcon();
        tray.Text = Lang.T("浮笺 · AirSlip（左键历史 / 右键菜单）", "AirSlip (Left: History / Right: Menu)");
        tray.Icon = icon;
        tray.ContextMenuStrip = trayMenu;
        tray.Visible = !testing;
        tray.MouseClick += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowHistoryWindow();
            }
        };

        ArchiveNow();

        foreach (Note note in notes)
        {
            if (!note.closed)
            {
                OpenAny(note);
            }
        }
        EnsureAtLeastOneActiveNote();
        if (!testing)
        {
            SurfaceActiveWindows();
        }

        if (!testing)
        {
            hotkeyWindow = new GlobalHotkeyWindow(
                delegate { ToggleOverlayMode(); },
                !settings.hotkeyDisabled,
                (uint)settings.hotkeyModifiers,
                (Keys)settings.hotkeyKey,
                GlobalHotkeyWindow.DefaultOverlayHotkeyId);
            quickCaptureHotkeyWindow = new GlobalHotkeyWindow(
                delegate { ShowQuickCapture(); },
                !settings.quickCaptureDisabled,
                (uint)settings.quickCaptureModifiers,
                (Keys)settings.quickCaptureKey,
                GlobalHotkeyWindow.QuickCaptureHotkeyId);
            pinImageHotkeyWindow = new GlobalHotkeyWindow(
                delegate { PinClipboardImage(); },
                !settings.pinImageDisabled,
                (uint)settings.pinImageModifiers,
                (Keys)settings.pinImageKey,
                GlobalHotkeyWindow.PinImageHotkeyId);
            reminderTimer.Start();
            startupCatchupTimer.Start();
        }
        RefreshOverlayMenu();

        if (!testing || reopen != null)
        {
            uiInvoker = new Control();
            uiInvoker.CreateControl();
        }

        if (!testing)
        {
            displaySettingsHandler = delegate
            {
                try
                {
                    if (uiInvoker != null && !uiInvoker.IsDisposed && uiInvoker.IsHandleCreated)
                    {
                        uiInvoker.BeginInvoke((Action)delegate { EnsureAllPapersOnScreen(); });
                    }
                }
                catch
                {
                }
            };
            SystemEvents.DisplaySettingsChanged += displaySettingsHandler;
        }

        if (reopen != null)
        {
            reopenRegistration = ThreadPool.RegisterWaitForSingleObject(
                reopen,
                delegate(object state, bool timedOut)
                {
                    try
                    {
                        if (uiInvoker != null && !uiInvoker.IsDisposed && uiInvoker.IsHandleCreated)
                        {
                            uiInvoker.BeginInvoke((Action)delegate { ReopenFromLaunch(); });
                        }
                    }
                    catch
                    {
                    }
                },
                null,
                -1,
                false);
        }
    }

    public bool HasClickThrough
    {
        get
        {
            if (overlayMode)
            {
                return true;
            }
            if (papers.Exists(delegate(Paper p) { return p.ClickThrough; }))
            {
                return true;
            }
            return pinImages.Exists(delegate(PinImageForm pin) { return pin.ClickThrough; });
        }
    }

    public IList<Paper> Papers
    {
        get { return papers.AsReadOnly(); }
    }

    public IList<PinImageForm> PinImages
    {
        get { return pinImages.AsReadOnly(); }
    }

    public NotesStore Store
    {
        get { return store; }
    }

    public AppSettings Settings
    {
        get { return settings; }
    }

    public Icon AppIcon
    {
        get { return icon; }
    }

    public GlobalHotkeyWindow HotkeyWindow
    {
        get { return hotkeyWindow; }
    }

    public GlobalHotkeyWindow QuickCaptureHotkeyWindow
    {
        get { return quickCaptureHotkeyWindow; }
    }

    public GlobalHotkeyWindow PinImageHotkeyWindow
    {
        get { return pinImageHotkeyWindow; }
    }

    public void MarkLastActiveNote(string noteId)
    {
        if (string.IsNullOrWhiteSpace(noteId) || string.Equals(settings.lastQuickCaptureNoteId, noteId, StringComparison.Ordinal))
        {
            return;
        }
        settings.lastQuickCaptureNoteId = noteId;
        try
        {
            store.SaveSettings(settings);
        }
        catch
        {
        }
    }

    public List<QuickCaptureTargetItem> BuildQuickCaptureTargets()
    {
        List<QuickCaptureTargetItem> list = new List<QuickCaptureTargetItem>();
        for (int i = 0; i < papers.Count; i++)
        {
            Note n = papers[i].Data;
            if (n == null || n.closed || n.IsImageNote())
            {
                continue;
            }
            string name = n.title != null ? n.title.Trim() : string.Empty;
            if (string.IsNullOrEmpty(name) && n.tasks != null)
            {
                for (int t = 0; t < n.tasks.Count; t++)
                {
                    if (!string.IsNullOrWhiteSpace(n.tasks[t].text))
                    {
                        string raw = n.tasks[t].text.Trim().Replace("\r\n", " ").Replace("\n", " ");
                        name = raw.Length > 14 ? raw.Substring(0, 14) + "…" : raw;
                        break;
                    }
                }
            }
            if (string.IsNullOrEmpty(name))
            {
                name = GetColorDisplayName(n.color) + Lang.T("便签", " Note");
            }
            QuickCaptureTargetItem item = new QuickCaptureTargetItem();
            item.NoteId = n.id;
            item.DisplayName = name;
            list.Add(item);
        }
        return list;
    }

    public void ShowQuickCapture()
    {
        IntPtr prevFg = NoteOverlay.GetForegroundWindow();
        if (prevFg != IntPtr.Zero && !IsAppManagedWindow(prevFg))
        {
            quickCaptureReturnWindow = prevFg;
        }
        else if (quickCaptureForm == null || quickCaptureForm.IsDisposed)
        {
            quickCaptureReturnWindow = IntPtr.Zero;
        }

        if (quickCaptureForm != null && !quickCaptureForm.IsDisposed)
        {
            quickCaptureForm.FocusInputFromHotkey();
            return;
        }

        quickCaptureForm = new QuickCaptureForm(
            BuildQuickCaptureTargets(),
            settings.lastQuickCaptureNoteId,
            delegate(string targetId, string text, bool hasReminder, DateTime remindAt, string repeat)
            {
                CaptureQuickTask(targetId, text, hasReminder, remindAt, repeat);
                RestoreQuickCaptureFocus();
            },
            delegate
            {
                quickCaptureForm = null;
                RestoreQuickCaptureFocus();
            },
            testingMode);
        quickCaptureForm.Show();
        quickCaptureForm.Activate();
    }

    private bool IsAppManagedWindow(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return false;
        if (quickCaptureForm != null && !quickCaptureForm.IsDisposed && quickCaptureForm.Handle == handle) return true;
        for (int i = 0; i < papers.Count; i++)
        {
            if (papers[i].Handle == handle || papers[i].Overlay.IsOverlayWindow(handle))
            {
                return true;
            }
        }
        for (int i = 0; i < pinImages.Count; i++)
        {
            if (pinImages[i].Handle == handle || pinImages[i].Overlay.IsOverlayWindow(handle))
            {
                return true;
            }
        }
        return false;
    }

    public PinImageForm PinClipboardImage()
    {
        Image clipImg = null;
        try
        {
            if (Clipboard.ContainsImage())
            {
                clipImg = Clipboard.GetImage();
            }
            else if (Clipboard.ContainsFileDropList())
            {
                System.Collections.Specialized.StringCollection files = Clipboard.GetFileDropList();
                if (files != null && files.Count == 1)
                {
                    string file = files[0];
                    string ext = Path.GetExtension(file);
                    if (ext != null && (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase)))
                    {
                        byte[] bytes = File.ReadAllBytes(file);
                        using (MemoryStream ms = new MemoryStream(bytes))
                        using (Image loaded = Image.FromStream(ms))
                        {
                            clipImg = new Bitmap(loaded);
                        }
                    }
                }
            }
        }
        catch
        {
            clipImg = null;
        }

        if (clipImg == null)
        {
            if (!testingMode)
            {
                tray.ShowBalloonTip(
                    2500,
                    Lang.T("未检测到剪贴板图片", "No Clipboard Image"),
                    Lang.T("请先截图或复制一张图片后再按快捷键贴图。", "Copy a screenshot or image first, then press the pin hotkey."),
                    ToolTipIcon.Info);
            }
            return null;
        }

        using (clipImg)
        {
            return PinImageFromBitmap(clipImg);
        }
    }

    public PinImageForm PinImageFromBitmap(Image source)
    {
        if (source == null)
        {
            return null;
        }
        Note note = new Note();
        note.color = settings.defaultColor;
        note.fontFamily = settings.defaultFontFamily;
        note.pinned = true;
        note.overlayOpacity = NoteTint.DefaultIdleOpacity;
        note.tasks = new List<TaskItem>();
        NotesStore.EnsureMetadata(note);

        int natW, natH;
        string relPath = store.SavePinImage(note.id, source, out natW, out natH);
        note.imagePath = relPath;
        note.imageWidth = natW;
        note.imageHeight = natH;

        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        double fitScale = 1.0;
        if (natW > work.Width * 0.72 || natH > work.Height * 0.72)
        {
            fitScale = Math.Max(0.25, Math.Min((work.Width * 0.72) / natW, (work.Height * 0.72) / natH));
        }
        note.imageScale = fitScale;

        int estW = Math.Max(64, (int)Math.Round(natW * fitScale));
        int estH = Math.Max(64, (int)Math.Round(natH * fitScale));
        Point cursor = Cursor.Position;
        if (work.Contains(cursor))
        {
            note.x = Math.Max(work.Left, Math.Min(work.Right - estW, cursor.X - estW / 2));
            note.y = Math.Max(work.Top, Math.Min(work.Bottom - estH, cursor.Y - estH / 2));
        }
        else
        {
            note.x = work.Left + (work.Width - estW) / 2;
            note.y = work.Top + (work.Height - estH) / 2;
        }

        notes.Add(note);
        PinImageForm pin = OpenPinImage(note);
        Save();
        return pin;
    }

    private void RestoreQuickCaptureFocus()
    {
        IntPtr target = quickCaptureReturnWindow;
        quickCaptureReturnWindow = IntPtr.Zero;
        if (!testingMode && target != IntPtr.Zero && !IsAppManagedWindow(target))
        {
            NoteOverlay.SetForegroundWindow(target);
        }
    }

    public TaskItem CaptureQuickTask(
        string targetNoteId,
        string text,
        bool hasReminder,
        DateTime remindAt,
        string repeat)
    {
        Paper targetPaper = null;
        if (!string.IsNullOrEmpty(targetNoteId))
        {
            for (int i = 0; i < papers.Count; i++)
            {
                if (!papers[i].Data.closed && string.Equals(papers[i].Data.id, targetNoteId, StringComparison.Ordinal))
                {
                    targetPaper = papers[i];
                    break;
                }
            }
        }

        if (targetPaper == null)
        {
            targetPaper = Add(settings.defaultColor);
        }

        if (targetPaper == null)
        {
            return null;
        }

        settings.lastQuickCaptureNoteId = targetPaper.Data.id;
        try
        {
            store.SaveSettings(settings);
        }
        catch
        {
        }

        return targetPaper.AppendTaskDirect(text, hasReminder ? (DateTime?)remindAt : null, repeat);
    }

    private static Icon LoadApplicationIcon()
    {
        try
        {
            Icon embedded = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (embedded != null)
            {
                return embedded;
            }
        }
        catch
        {
        }

        using (Bitmap bmp = new Bitmap(32, 32))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.FillRectangle(Brushes.Khaki, 3, 3, 26, 26);
                g.DrawRectangle(Pens.DarkGoldenrod, 3, 3, 25, 25);
                for (int y = 10; y <= 22; y += 6)
                {
                    g.DrawLine(Pens.DarkGoldenrod, 8, y, 23, y);
                }
            }
            IntPtr hIcon = bmp.GetHicon();
            try
            {
                using (Icon temp = Icon.FromHandle(hIcon))
                {
                    return (Icon)temp.Clone();
                }
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }
    }

    public void ShowSettingsWindow()
    {
        if (settingsForm == null || settingsForm.IsDisposed)
        {
            settingsForm = new SettingsForm(this, testingMode);
        }
        if (settingsForm.WindowState == FormWindowState.Minimized)
        {
            settingsForm.WindowState = FormWindowState.Normal;
        }
        if (!settingsForm.Visible)
        {
            settingsForm.Show();
        }
        settingsForm.Activate();
    }

    private void BuildTrayMenu()
    {
        trayMenu.Items.Clear();
        trayMenu.Items.Add(Lang.T("极速速记...", "Quick Capture..."), null, delegate { ShowQuickCapture(); });
        trayMenu.Items.Add(Lang.T("剪贴板贴图", "Pin Clipboard Image"), null, delegate { PinClipboardImage(); });
        trayMenu.Items.Add(Lang.T("立即归档", "Archive Now"), null, delegate { ArchiveNow(); });
        trayMenu.Items.Add(Lang.T("历史便签...", "History && Snapshots..."), null, delegate { ShowHistoryWindow(); });
        trayMenu.Items.Add(ColorChoices(Lang.T("新建便签", "New Note"), delegate(string color) { Add(color); }));
        trayMenu.Items.Add(Lang.T("显示全部", "Show All"), null, delegate { ShowAll(); });
        trayMenu.Items.Add(Lang.T("隐藏全部", "Hide All"), null, delegate
        {
            foreach (Paper p in papers)
            {
                p.HideNote();
            }
            foreach (PinImageForm pin in pinImages)
            {
                pin.HideNote();
            }
        });
        overlayToggle = (ToolStripMenuItem)trayMenu.Items.Add(
            Lang.T("全部便签进入透明穿透", "Transparent Mode (All Notes)"),
            null,
            delegate { ToggleOverlayMode(); });
        RefreshOverlayMenu();

        muteRemindersItem = (ToolStripMenuItem)trayMenu.Items.Add(
            Lang.T("提醒静音", "Mute Reminders"),
            null,
            delegate { ToggleMuteReminders(); });
        muteRemindersItem.Checked = settings.muteReminders;

        ToolStripItem reopenClosed = trayMenu.Items.Add(
            Lang.T("重新打开已关闭的便签", "Reopen Closed Notes"),
            null,
            delegate { ReopenClosed(); });

        trayMenu.Items.Add(Lang.T("导入旧便签", "Import Notes..."), null, delegate { Import(); });
        trayMenu.Items.Add(new ToolStripSeparator());

        startupToggleItem = (ToolStripMenuItem)trayMenu.Items.Add(
            Lang.T("开机自动启动", "Launch at Startup"),
            null,
            delegate { ToggleStartupFromTray(); });
        trayMenu.Items.Add(Lang.T("设置...", "Settings..."), null, delegate { ShowSettingsWindow(); });

        ToolStripMenuItem langMenu = new ToolStripMenuItem(Lang.T("界面语言 (Language)", "Language (语言)"));
        ToolStripMenuItem langAuto = new ToolStripMenuItem(Lang.T("跟随系统", "Auto (Follow System)"), null, delegate { ChangeLanguagePreference(Lang.ModeAuto); });
        ToolStripMenuItem langZh = new ToolStripMenuItem("简体中文", null, delegate { ChangeLanguagePreference(Lang.ModeZh); });
        ToolStripMenuItem langEn = new ToolStripMenuItem("English", null, delegate { ChangeLanguagePreference(Lang.ModeEn); });
        langMenu.DropDownItems.AddRange(new ToolStripItem[] { langAuto, langZh, langEn });
        trayMenu.Items.Add(langMenu);

        trayMenu.Items.Add(Lang.T("关于...", "About..."), null, delegate { ShowAboutDialog(); });
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add(Lang.T("退出", "Exit"), null, delegate { ExitThread(); });

        trayMenu.Opening += delegate
        {
            RefreshOverlayMenu();
            muteRemindersItem.Checked = settings.muteReminders;
            reopenClosed.Enabled = notes.Exists(delegate(Note n) { return n.closed; });
            startupToggleItem.Checked = !testingMode && StartupManager.IsEnabled();
            string curLang = Lang.NormalizePreference(settings.language);
            langAuto.Checked = curLang == Lang.ModeAuto;
            langZh.Checked = curLang == Lang.ModeZh;
            langEn.Checked = curLang == Lang.ModeEn;
        };
    }

    public void ChangeLanguagePreference(string pref)
    {
        settings.language = Lang.NormalizePreference(pref);
        NotesStore.NormalizeSettings(settings);
        Lang.SetPreference(settings.language);
        try
        {
            store.SaveSettings(settings);
        }
        catch
        {
        }
        RefreshLanguageUi();
    }

    public void RefreshLanguageUi()
    {
        if (tray != null)
        {
            tray.Text = Lang.T("浮笺 · AirSlip（左键历史 / 右键菜单）", "AirSlip (Left: History / Right: Menu)");
        }
        BuildTrayMenu();
        for (int i = 0; i < papers.Count; i++)
        {
            papers[i].RefreshLanguageUi();
        }
        for (int i = 0; i < pinImages.Count; i++)
        {
            pinImages[i].RefreshLanguageUi();
        }
        if (historyForm != null && !historyForm.IsDisposed)
        {
            bool wasVisible = historyForm.Visible;
            historyForm.AllowRealClose();
            historyForm.Dispose();
            historyForm = null;
            if (wasVisible)
            {
                ShowHistoryWindow();
            }
        }
    }

    public void ToggleStartupFromTray()
    {
        if (testingMode)
        {
            return;
        }
        bool next = !StartupManager.IsEnabled();
        string err;
        if (!StartupManager.SetEnabled(next, Application.ExecutablePath, out err))
        {
            MessageBox.Show(
                Lang.T("无法修改开机自启设置：", "Could not update startup setting: ") + err,
                Lang.T("浮笺 · AirSlip", "AirSlip"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        startupToggleItem.Checked = StartupManager.IsEnabled();
    }

    public void OpenLogDirectory()
    {
        try
        {
            Directory.CreateDirectory(AppLogger.DefaultLogDirectory);
            Process.Start("explorer.exe", "\"" + AppLogger.DefaultLogDirectory + "\"");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, Lang.T("无法打开日志目录", "Could not open log folder"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public void ShowAboutDialog()
    {
        string hotkeyText = (!settings.hotkeyDisabled)
            ? GlobalHotkeyWindow.FormatHotkey((uint)settings.hotkeyModifiers, (Keys)settings.hotkeyKey)
            : Lang.T("已禁用", "Disabled");
        string qcHotkeyText = (!settings.quickCaptureDisabled)
            ? GlobalHotkeyWindow.FormatHotkey((uint)settings.quickCaptureModifiers, (Keys)settings.quickCaptureKey)
            : Lang.T("已禁用", "Disabled");
        string pinHotkeyText = (!settings.pinImageDisabled)
            ? GlobalHotkeyWindow.FormatHotkey((uint)settings.pinImageModifiers, (Keys)settings.pinImageKey)
            : Lang.T("已禁用", "Disabled");
        string info = string.Format(
            Lang.T(
                "浮笺 · AirSlip v3.0.0-beta.1\r\n\r\n"
                + "当前数据目录：\r\n{0}\r\n\r\n"
                + "全局透明穿透快捷键：{1}\r\n"
                + "全局极速速记快捷键：{2}\r\n"
                + "全局剪贴板贴图快捷键：{3}\r\n"
                + "行内排序快捷键：Alt + ↑ / ↓\r\n"
                + "误删待办撤销：Ctrl + Z\r\n\r\n"
                + "数据默认保存在本机。选择网盘目录后，便签和归档由网盘客户端同步。",
                "AirSlip v3.0.0-beta.1\r\n\r\n"
                + "Data Folder:\r\n{0}\r\n\r\n"
                + "Global Transparent Hotkey: {1}\r\n"
                + "Quick Capture Hotkey: {2}\r\n"
                + "Pin Clipboard Image Hotkey: {3}\r\n"
                + "Reorder Task: Alt + Up / Down\r\n"
                + "Undo Task Delete: Ctrl + Z\r\n\r\n"
                + "Data is stored locally by default. If you choose a cloud-sync folder, notes and archives are synced by your cloud client."),
            Path.GetDirectoryName(store.FilePath),
            hotkeyText,
            qcHotkeyText,
            pinHotkeyText);
        MessageBox.Show(info, Lang.T("关于 浮笺 · AirSlip", "About AirSlip"), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    public void ApplySettings(
        bool mute,
        string defaultColor,
        string defaultFont,
        bool hotkeyEnabled,
        int hotkeyMods,
        int hotkeyKey,
        string customDataDir,
        out bool hotkeyRegistered)
    {
        ApplySettings(
            mute,
            !settings.hoverFadeDisabled,
            settings.language,
            defaultColor,
            defaultFont,
            hotkeyEnabled,
            hotkeyMods,
            hotkeyKey,
            customDataDir,
            out hotkeyRegistered);
    }

    public void ApplySettings(
        bool mute,
        bool hoverFadeEnabled,
        string defaultColor,
        string defaultFont,
        bool hotkeyEnabled,
        int hotkeyMods,
        int hotkeyKey,
        string customDataDir,
        out bool hotkeyRegistered)
    {
        ApplySettings(
            mute,
            hoverFadeEnabled,
            settings.language,
            defaultColor,
            defaultFont,
            hotkeyEnabled,
            hotkeyMods,
            hotkeyKey,
            customDataDir,
            out hotkeyRegistered);
    }

    public void ApplySettings(
        bool mute,
        bool hoverFadeEnabled,
        string languagePref,
        string defaultColor,
        string defaultFont,
        bool hotkeyEnabled,
        int hotkeyMods,
        int hotkeyKey,
        string customDataDir,
        out bool hotkeyRegistered)
    {
        bool unusedQcReg;
        ApplySettings(
            mute,
            hoverFadeEnabled,
            languagePref,
            defaultColor,
            defaultFont,
            hotkeyEnabled,
            hotkeyMods,
            hotkeyKey,
            !settings.quickCaptureDisabled,
            settings.quickCaptureModifiers,
            settings.quickCaptureKey,
            customDataDir,
            out hotkeyRegistered,
            out unusedQcReg);
    }

    public void ApplySettings(
        bool mute,
        bool hoverFadeEnabled,
        string languagePref,
        string defaultColor,
        string defaultFont,
        bool hotkeyEnabled,
        int hotkeyMods,
        int hotkeyKey,
        bool quickCaptureEnabled,
        int quickCaptureMods,
        int quickCaptureKeyVal,
        string customDataDir,
        out bool hotkeyRegistered,
        out bool quickCaptureRegistered)
    {
        bool unusedPinReg;
        ApplySettings(
            mute,
            hoverFadeEnabled,
            languagePref,
            defaultColor,
            defaultFont,
            hotkeyEnabled,
            hotkeyMods,
            hotkeyKey,
            quickCaptureEnabled,
            quickCaptureMods,
            quickCaptureKeyVal,
            !settings.pinImageDisabled,
            settings.pinImageModifiers,
            settings.pinImageKey,
            customDataDir,
            out hotkeyRegistered,
            out quickCaptureRegistered,
            out unusedPinReg);
    }

    public void ApplySettings(
        bool mute,
        bool hoverFadeEnabled,
        string languagePref,
        string defaultColor,
        string defaultFont,
        bool hotkeyEnabled,
        int hotkeyMods,
        int hotkeyKey,
        bool quickCaptureEnabled,
        int quickCaptureMods,
        int quickCaptureKeyVal,
        bool pinImageEnabled,
        int pinImageMods,
        int pinImageKeyVal,
        string customDataDir,
        out bool hotkeyRegistered,
        out bool quickCaptureRegistered,
        out bool pinImageRegistered)
    {
        ApplySettings(
            mute,
            hoverFadeEnabled,
            !settings.keepTransparentOnReopen,
            languagePref,
            defaultColor,
            defaultFont,
            hotkeyEnabled,
            hotkeyMods,
            hotkeyKey,
            quickCaptureEnabled,
            quickCaptureMods,
            quickCaptureKeyVal,
            pinImageEnabled,
            pinImageMods,
            pinImageKeyVal,
            customDataDir,
            out hotkeyRegistered,
            out quickCaptureRegistered,
            out pinImageRegistered);
    }

    public void ApplySettings(
        bool mute,
        bool hoverFadeEnabled,
        bool exitTransparentOnReopen,
        string languagePref,
        string defaultColor,
        string defaultFont,
        bool hotkeyEnabled,
        int hotkeyMods,
        int hotkeyKey,
        bool quickCaptureEnabled,
        int quickCaptureMods,
        int quickCaptureKeyVal,
        bool pinImageEnabled,
        int pinImageMods,
        int pinImageKeyVal,
        string customDataDir,
        out bool hotkeyRegistered,
        out bool quickCaptureRegistered,
        out bool pinImageRegistered)
    {
        bool prevEnglish = Lang.IsEnglish;
        string prevPref = Lang.CurrentPreference;

        settings.muteReminders = mute;
        settings.hoverFadeDisabled = !hoverFadeEnabled;
        settings.keepTransparentOnReopen = !exitTransparentOnReopen;
        settings.language = Lang.NormalizePreference(languagePref);
        settings.defaultColor = defaultColor;
        settings.defaultFontFamily = defaultFont;
        settings.hotkeyDisabled = !hotkeyEnabled;
        settings.hotkeyModifiers = hotkeyMods;
        settings.hotkeyKey = hotkeyKey;
        settings.quickCaptureDisabled = !quickCaptureEnabled;
        settings.quickCaptureModifiers = quickCaptureMods;
        settings.quickCaptureKey = quickCaptureKeyVal;
        settings.pinImageDisabled = !pinImageEnabled;
        settings.pinImageModifiers = pinImageMods;
        settings.pinImageKey = pinImageKeyVal;
        settings.customDataDir = customDataDir;
        NotesStore.NormalizeSettings(settings);

        Lang.SetPreference(settings.language);
        muteRemindersItem.Checked = settings.muteReminders;
        for (int i = 0; i < papers.Count; i++)
        {
            papers[i].RefreshHoverFadeSetting();
        }
        for (int i = 0; i < pinImages.Count; i++)
        {
            pinImages[i].RefreshHoverFadeSetting();
        }

        hotkeyRegistered = true;
        if (hotkeyWindow != null)
        {
            hotkeyRegistered = hotkeyWindow.Reconfigure(
                !settings.hotkeyDisabled,
                (uint)settings.hotkeyModifiers,
                (Keys)settings.hotkeyKey);
        }
        quickCaptureRegistered = true;
        if (quickCaptureHotkeyWindow != null)
        {
            quickCaptureRegistered = quickCaptureHotkeyWindow.Reconfigure(
                !settings.quickCaptureDisabled,
                (uint)settings.quickCaptureModifiers,
                (Keys)settings.quickCaptureKey);
        }
        pinImageRegistered = true;
        if (pinImageHotkeyWindow != null)
        {
            pinImageRegistered = pinImageHotkeyWindow.Reconfigure(
                !settings.pinImageDisabled,
                (uint)settings.pinImageModifiers,
                (Keys)settings.pinImageKey);
        }
        RefreshOverlayMenu();

        if (prevEnglish != Lang.IsEnglish || !string.Equals(prevPref, Lang.CurrentPreference, StringComparison.Ordinal))
        {
            RefreshLanguageUi();
        }

        try
        {
            store.SaveSettings(settings);
        }
        catch (Exception ex)
        {
            if (!testingMode)
            {
                tray.ShowBalloonTip(3000, Lang.T("设置保存失败", "Failed to save settings"), ex.Message, ToolTipIcon.Warning);
            }
        }
    }

    public void EnsureAllPapersOnScreen()
    {
        for (int i = 0; i < papers.Count; i++)
        {
            papers[i].EnsureOnScreen();
        }
        for (int i = 0; i < pinImages.Count; i++)
        {
            pinImages[i].EnsureOnScreen();
        }
        RepositionToasts();
    }

    public static string GetColorDisplayName(string colorHtml)
    {
        int idx = Array.IndexOf(Colors, colorHtml);
        string[] names = GetLocalizedColorNames();
        if (idx >= 0 && idx < names.Length)
        {
            return names[idx];
        }
        return Lang.T("便签", "Note");
    }

    public void ShowHistoryWindow()
    {
        if (historyForm == null || historyForm.IsDisposed)
        {
            historyForm = new HistoryForm(this);
        }
        historyForm.RefreshData();
        if (historyForm.WindowState == FormWindowState.Minimized)
        {
            historyForm.WindowState = FormWindowState.Normal;
        }
        if (!historyForm.Visible)
        {
            historyForm.Show();
        }
        DpiHelper.ForceBringToFront(historyForm, false);
    }

    public void OpenArchiveDirectory()
    {
        try
        {
            Directory.CreateDirectory(store.ArchiveDirectory);
            Process.Start("explorer.exe", "\"" + store.ArchiveDirectory + "\"");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, Lang.T("无法打开历史归档", "Could not open archive folder"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public List<Note> GetClosedNotes()
    {
        List<Note> list = new List<Note>();
        for (int i = 0; i < notes.Count; i++)
        {
            if (notes[i].closed)
            {
                list.Add(notes[i]);
            }
        }
        return list;
    }

    public bool HasNoteWithId(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }
        return FindNoteById(id) != null;
    }

    private Note FindNoteById(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }
        for (int i = 0; i < notes.Count; i++)
        {
            if (string.Equals(notes[i].id, id, StringComparison.OrdinalIgnoreCase))
            {
                return notes[i];
            }
        }
        return null;
    }

    public void RefreshHistoryIfOpen()
    {
        if (historyForm != null && !historyForm.IsDisposed && historyForm.Visible && !historyForm.IsRefreshing)
        {
            historyForm.RefreshData();
        }
    }

    private ToolStripMenuItem ColorChoices(string title, Action<string> choose)
    {
        ToolStripMenuItem parent = new ToolStripMenuItem(title);
        string[] names = GetLocalizedColorNames();
        for (int i = 0; i < Colors.Length; i++)
        {
            string color = Colors[i];
            ToolStripMenuItem item = new ToolStripMenuItem(
                names[i],
                null,
                delegate { choose(color); });
            item.BackColor = ColorTranslator.FromHtml(color);
            parent.DropDownItems.Add(item);
        }
        return parent;
    }

    public ContextMenuStrip PaperMenu(Paper paper)
    {
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add(Lang.T("添加待办", "Add Task"), null, delegate { paper.AddTask(); });
        ToolStripMenuItem titleItem = new ToolStripMenuItem(Lang.T("设置标题...", "Set Title..."), null, delegate { paper.BeginTitleEdit(); });
        ToolStripMenuItem collapseItem = new ToolStripMenuItem(Lang.T("折叠便签", "Collapse Note"), null, delegate { paper.ToggleCollapsed(); });
        menu.Items.Add(titleItem);
        menu.Items.Add(collapseItem);
        menu.Items.Add(new ToolStripSeparator());

        ToolStripMenuItem organizeMenu = new ToolStripMenuItem(Lang.T("整理待办", "Organize Tasks"));
        ToolStripMenuItem sortDoneItem = new ToolStripMenuItem(Lang.T("已完成沉底", "Move Completed to Bottom"), null, delegate { paper.SortDoneTasksToBottom(); });
        ToolStripMenuItem clearDoneItem = new ToolStripMenuItem(Lang.T("清理已完成待办", "Clear Completed Tasks"), null, delegate { paper.ClearCompletedTasks(); });
        ToolStripMenuItem copyMdItem = new ToolStripMenuItem(Lang.T("复制为清单（Markdown）", "Copy as Markdown Checklist"), null, delegate { paper.CopyChecklistToClipboard(); });
        organizeMenu.DropDownItems.Add(sortDoneItem);
        organizeMenu.DropDownItems.Add(clearDoneItem);
        organizeMenu.DropDownItems.Add(new ToolStripSeparator());
        organizeMenu.DropDownItems.Add(copyMdItem);
        menu.Items.Add(organizeMenu);
        menu.Items.Add(new ToolStripSeparator());

        menu.Opening += delegate
        {
            titleItem.Text = string.IsNullOrWhiteSpace(paper.Data.title)
                ? Lang.T("设置标题...", "Set Title...")
                : Lang.T("修改标题...", "Edit Title...");
            collapseItem.Text = paper.Data.collapsed
                ? Lang.T("展开便签", "Expand Note")
                : Lang.T("折叠便签", "Collapse Note");
            int doneCount = paper.CountCompletedTasks();
            sortDoneItem.Enabled = doneCount > 0 && paper.Data.tasks.Count > 1;
            clearDoneItem.Enabled = doneCount > 0;
            clearDoneItem.Text = doneCount > 0
                ? string.Format(Lang.T("清理已完成待办（{0} 项）", "Clear Completed ({0})"), doneCount)
                : Lang.T("清理已完成待办", "Clear Completed Tasks");
            copyMdItem.Enabled = !string.IsNullOrWhiteSpace(paper.FormatAsMarkdownChecklist());
        };

        menu.Items.Add(ColorChoices(Lang.T("更换颜色", "Color"), delegate(string color) { paper.Recolor(color); }));

        ToolStripMenuItem fontMenu = new ToolStripMenuItem(Lang.T("更换字体", "Font"));
        fontMenu.Name = "fontChoices";

        string[][] candidates = Lang.IsEnglish
            ? new string[][]
            {
                new string[] { "Segoe UI", "Segoe UI" },
                new string[] { "Arial", "Arial" },
                new string[] { "Microsoft YaHei UI", "Microsoft YaHei UI" },
                new string[] { "Microsoft YaHei", "Microsoft YaHei" },
                new string[] { "DengXian", "DengXian" },
                new string[] { "SimSun", "SimSun" }
            }
            : new string[][]
            {
                new string[] { "微软雅黑 UI", "Microsoft YaHei UI" },
                new string[] { "微软雅黑", "Microsoft YaHei" },
                new string[] { "等线", "DengXian" },
                new string[] { "宋体", "SimSun" },
                new string[] { "Segoe UI", "Segoe UI" },
                new string[] { "Arial", "Arial" }
            };

        foreach (string[] entry in candidates)
        {
            string display = entry[0];
            string family = entry[1];
            using (Font probe = new Font(family, 10f))
            {
                if (!string.Equals(probe.FontFamily.GetName(1033), family, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }
            ToolStripMenuItem fontItem = new ToolStripMenuItem(display, null, delegate { paper.ChangeFont(family); });
            fontMenu.DropDownItems.Add(fontItem);
            menu.Opening += delegate
            {
                fontItem.Checked = string.Equals(
                    paper.Font.FontFamily.GetName(1033),
                    family,
                    StringComparison.OrdinalIgnoreCase);
            };
        }

        if (fontMenu.DropDownItems.Count > 0)
        {
            menu.Items.Add(fontMenu);
        }

        // Overlay opacity submenu
        ToolStripMenuItem opacityMenu = new ToolStripMenuItem(Lang.T("穿透透明度", "Overlay Opacity"));
        double[] opacityValues = new double[] { 0.34, 0.55, 0.75, 0.88 };
        string[] opacityLabels = Lang.IsEnglish
            ? new string[] { "34% (Lighter)", "55% (Balanced)", "75% (Default)", "88% (Crisp)" }
            : new string[] { "34%（偏透）", "55%（适中）", "75%（默认）", "88%（清晰）" };
        for (int i = 0; i < opacityValues.Length; i++)
        {
            double val = opacityValues[i];
            ToolStripMenuItem opItem = new ToolStripMenuItem(opacityLabels[i], null, delegate { paper.ChangeOverlayOpacity(val); });
            opacityMenu.DropDownItems.Add(opItem);
            menu.Opening += delegate
            {
                double cur = paper.Data.overlayOpacity > 0 ? paper.Data.overlayOpacity : NoteOverlay.DefaultIdleOpacity;
                opItem.Checked = Math.Abs(cur - val) < 0.03;
            };
        }
        menu.Items.Add(opacityMenu);

        // Overlay contrast submenu
        ToolStripMenuItem contrastMenu = new ToolStripMenuItem(Lang.T("穿透文字样式", "Overlay Style"));
        ToolStripMenuItem autoTextItem = new ToolStripMenuItem(
            Lang.T("自动（平时原色，黑底悬停浅色轮廓）（默认）", "Auto (Pastel Idle, Light Ghost on Dark Hover)"),
            null,
            delegate { paper.ChangeOverlayContrast("auto"); });
        ToolStripMenuItem darkTextItem = new ToolStripMenuItem(
            Lang.T("固定原色纸底（始终深色字）", "Pastel Paper (Dark Text)"),
            null,
            delegate { paper.ChangeOverlayContrast("force-dark"); });
        ToolStripMenuItem lightTextItem = new ToolStripMenuItem(
            Lang.T("固定深色玻璃（始终浅色字）", "Dark Glass (Light Text)"),
            null,
            delegate { paper.ChangeOverlayContrast("light"); });
        contrastMenu.DropDownItems.Add(autoTextItem);
        contrastMenu.DropDownItems.Add(darkTextItem);
        contrastMenu.DropDownItems.Add(lightTextItem);
        menu.Opening += delegate
        {
            string curContrast = paper.Data.overlayContrast;
            autoTextItem.Checked = curContrast != "light" && curContrast != "force-dark";
            darkTextItem.Checked = curContrast == "force-dark";
            lightTextItem.Checked = curContrast == "light";
        };
        menu.Items.Add(contrastMenu);

        ToolStripMenuItem pinItem = (ToolStripMenuItem)menu.Items.Add(Lang.T("置顶", "Always on Top"), null, delegate { paper.TogglePin(); });
        menu.Opening += delegate { pinItem.Checked = paper.Data.pinned; };

        ToolStripMenuItem timerBarItem = (ToolStripMenuItem)menu.Items.Add(Lang.T("显示计时条", "Show Timer Bar"), null, delegate { paper.ToggleTimerBar(); });
        menu.Opening += delegate
        {
            timerBarItem.Checked = paper.Data.timerVisible;
            timerBarItem.Text = paper.Data.timerVisible
                ? Lang.T("隐藏计时条", "Hide Timer Bar")
                : Lang.T("显示计时条", "Show Timer Bar");
        };

        menu.Items.Add(ColorChoices(Lang.T("新建便签", "New Note"), delegate(string color) { Add(color); }));
        menu.Items.Add(Lang.T("切换全部便签到透明穿透", "Transparent Mode (All Notes)"), null, delegate { SetOverlayMode(true); });
        menu.Items.Add(Lang.T("历史便签...", "History && Snapshots..."), null, delegate { ShowHistoryWindow(); });
        menu.Items.Add(Lang.T("设置...", "Settings..."), null, delegate { ShowSettingsWindow(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Lang.T("暂时隐藏", "Hide Note"), null, delegate { paper.HideNote(); });
        menu.Items.Add(Lang.T("删除便签", "Delete Note"), null, delegate
        {
            if (MessageBox.Show(
                    paper,
                    Lang.T("删除这张便签及其中的待办？", "Delete this note and all its tasks?"),
                    Lang.T("删除便签", "Delete Note"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }
            if (!ArchiveNow())
            {
                return;
            }
            notes.Remove(paper.Data);
            papers.Remove(paper);
            paper.Dispose();
            Save();
            RefreshHistoryIfOpen();
        });

        return menu;
    }

    private bool HasActiveNotes()
    {
        for (int i = 0; i < notes.Count; i++)
        {
            if (notes[i] != null && !notes[i].closed)
            {
                return true;
            }
        }
        return false;
    }

    private Note FindMostRecentlyClosedNote()
    {
        Note bestDated = null;
        DateTime bestTime = DateTime.MinValue;
        Note lastFallback = null;

        for (int i = 0; i < notes.Count; i++)
        {
            Note n = notes[i];
            if (n == null || !n.closed)
            {
                continue;
            }
            lastFallback = n;
            if (!string.IsNullOrWhiteSpace(n.closedAt))
            {
                DateTime parsed;
                if (DateTime.TryParse(
                        n.closedAt,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,
                        out parsed))
                {
                    DateTime utc = parsed.ToUniversalTime();
                    if (bestDated == null || utc >= bestTime)
                    {
                        bestTime = utc;
                        bestDated = n;
                    }
                }
            }
        }
        return bestDated ?? lastFallback;
    }

    private bool EnsureAtLeastOneActiveNote()
    {
        if (HasActiveNotes())
        {
            return false;
        }
        Note recentClosed = FindMostRecentlyClosedNote();
        if (recentClosed != null)
        {
            ReopenAnyNote(recentClosed);
            return true;
        }
        Add(settings.defaultColor);
        return true;
    }

    private void SurfaceActiveWindows()
    {
        for (int i = 0; i < papers.Count; i++)
        {
            if (!papers[i].Data.closed)
            {
                papers[i].BringToFrontActive();
            }
        }
        for (int i = 0; i < pinImages.Count; i++)
        {
            if (!pinImages[i].Data.closed)
            {
                pinImages[i].BringToFrontActive();
            }
        }
    }

    public void ReopenFromLaunch()
    {
        EnsureAtLeastOneActiveNote();
        if (!settings.keepTransparentOnReopen && HasClickThrough)
        {
            SetOverlayMode(false);
        }
        SurfaceActiveWindows();
    }

    public void ShowAll()
    {
        EnsureAtLeastOneActiveNote();
        SurfaceActiveWindows();
    }

    public void ReopenClosed()
    {
        foreach (Note note in notes)
        {
            if (!note.closed)
            {
                continue;
            }
            ReopenAnyNote(note);
        }
        Save();
        RefreshHistoryIfOpen();
    }

    public void ReopenAnyNote(Note note)
    {
        if (note == null)
        {
            return;
        }
        if (!note.IsImageNote())
        {
            ReopenSingleNote(note);
            return;
        }
        note.closed = false;
        note.closedAt = null;
        PinImageForm existingPin = pinImages.Find(delegate(PinImageForm w) { return w.Data == note; });
        if (existingPin == null)
        {
            OpenPinImage(note);
        }
        else
        {
            existingPin.ShowNote(existingPin.ClickThrough);
        }
        Save();
        RefreshHistoryIfOpen();
    }

    public Paper ReopenSingleNote(Note note)
    {
        if (note == null)
        {
            return null;
        }
        if (note.IsImageNote())
        {
            ReopenAnyNote(note);
            return null;
        }
        note.closed = false;
        note.closedAt = null;
        Paper existing = papers.Find(delegate(Paper window) { return window.Data == note; });
        if (existing == null)
        {
            existing = Open(note);
        }
        else
        {
            existing.ShowNote(existing.ClickThrough);
        }
        Save();
        RefreshHistoryIfOpen();
        return existing;
    }

    public bool DeleteNotePermanently(Note note)
    {
        if (note == null)
        {
            return false;
        }
        if (!ArchiveNow())
        {
            return false;
        }
        notes.Remove(note);
        Paper existing = papers.Find(delegate(Paper window) { return window.Data == note; });
        if (existing != null)
        {
            papers.Remove(existing);
            existing.Dispose();
        }
        PinImageForm existingPin = pinImages.Find(delegate(PinImageForm w) { return w.Data == note; });
        if (existingPin != null)
        {
            pinImages.Remove(existingPin);
            existingPin.Dispose();
        }
        Save();
        RefreshHistoryIfOpen();
        return true;
    }

    public void RestoreAnyNoteFromSnapshot(Note snapshotNote, bool overwriteExisting)
    {
        if (snapshotNote == null)
        {
            return;
        }
        if (!snapshotNote.IsImageNote())
        {
            RestoreNoteFromSnapshot(snapshotNote, overwriteExisting);
            return;
        }

        Note existing = FindNoteById(snapshotNote.id);
        if (existing != null && overwriteExisting)
        {
            if (!ArchiveNow())
            {
                return;
            }
            Note cloned = NotesStore.CloneNote(snapshotNote, false);
            existing.imagePath = cloned.imagePath;
            existing.imageWidth = cloned.imageWidth;
            existing.imageHeight = cloned.imageHeight;
            existing.imageScale = cloned.imageScale;
            existing.x = cloned.x;
            existing.y = cloned.y;
            existing.pinned = cloned.pinned;
            existing.overlayOpacity = cloned.overlayOpacity;
            existing.closed = false;
            existing.closedAt = null;

            PinImageForm target = pinImages.Find(delegate(PinImageForm w) { return w.Data == existing; });
            if (target == null)
            {
                target = OpenPinImage(existing);
            }
            target.ShowNote(false);
            Save();
            RefreshHistoryIfOpen();
            return;
        }

        bool assignNewId = (existing != null) || string.IsNullOrWhiteSpace(snapshotNote.id);
        Note copy = NotesStore.CloneNote(snapshotNote, assignNewId);
        copy.closed = false;
        copy.closedAt = null;
        if (existing != null)
        {
            copy.x += 24;
            copy.y += 24;
        }
        notes.Add(copy);
        PinImageForm restored = OpenPinImage(copy);
        restored.ShowNote(false);
        Save();
        RefreshHistoryIfOpen();
    }

    public Paper RestoreNoteFromSnapshot(Note snapshotNote, bool overwriteExisting)
    {
        if (snapshotNote == null)
        {
            return null;
        }

        Note existing = FindNoteById(snapshotNote.id);
        if (existing != null && overwriteExisting)
        {
            if (!ArchiveNow())
            {
                return null;
            }

            Note cloned = NotesStore.CloneNote(snapshotNote, false);
            existing.title = cloned.title;
            existing.collapsed = cloned.collapsed;
            existing.color = cloned.color;
            existing.fontFamily = cloned.fontFamily;
            existing.x = cloned.x;
            existing.y = cloned.y;
            existing.width = cloned.width;
            existing.pinned = cloned.pinned;
            existing.overlayOpacity = cloned.overlayOpacity;
            existing.overlayContrast = cloned.overlayContrast;
            existing.timerVisible = cloned.timerVisible;
            existing.timerMode = cloned.timerMode;
            existing.timerMinutes = cloned.timerMinutes;
            existing.pomodoroFocusMinutes = cloned.pomodoroFocusMinutes;
            existing.pomodoroBreakMinutes = cloned.pomodoroBreakMinutes;
            existing.tasks = cloned.tasks;
            existing.closed = false;
            existing.closedAt = null;

            Paper target = papers.Find(delegate(Paper window) { return window.Data == existing; });
            if (target == null)
            {
                target = Open(existing);
                target.ShowNote(false);
            }
            else
            {
                target.ReloadFromData();
                target.ShowNote(false);
            }

            Save();
            RefreshHistoryIfOpen();
            return target;
        }

        bool assignNewId = (existing != null) || string.IsNullOrWhiteSpace(snapshotNote.id);
        Note copy = NotesStore.CloneNote(snapshotNote, assignNewId);
        copy.closed = false;
        copy.closedAt = null;
        if (existing != null)
        {
            copy.x += 24;
            copy.y += 24;
        }

        notes.Add(copy);
        Paper restored = new Paper(this, copy);
        papers.Add(restored);
        restored.ShowNote(false);
        Save();
        RefreshHistoryIfOpen();
        return restored;
    }

    public Paper Add(string color)
    {
        Rectangle workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        int stagger = (notes.Count % 9) * 25;

        Note note = new Note();
        note.color = color;
        note.fontFamily = settings.defaultFontFamily;
        note.x = workingArea.Right - Paper.DefaultWidth96 - 35 - stagger;
        note.y = workingArea.Top + 50 + stagger;
        note.tasks = new List<TaskItem>();
        NotesStore.EnsureMetadata(note);

        notes.Add(note);
        Paper paper = Open(note);
        Save();
        return paper;
    }

    private void OpenAny(Note note)
    {
        if (note == null)
        {
            return;
        }
        if (note.IsImageNote())
        {
            OpenPinImage(note);
        }
        else
        {
            Open(note);
        }
    }

    private PinImageForm OpenPinImage(Note note)
    {
        PinImageForm pin = new PinImageForm(this, note);
        pinImages.Add(pin);
        pin.ShowNote(overlayMode);
        return pin;
    }

    private Paper Open(Note note)
    {
        Paper paper = new Paper(this, note);
        papers.Add(paper);
        paper.ShowNote(overlayMode);
        return paper;
    }

    public ContextMenuStrip BuildPinImageMenu(PinImageForm pin)
    {
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add(Lang.T("进入透明穿透", "Transparent Mode"), null, delegate { pin.SetClickThrough(true); });

        ToolStripMenuItem pinTopItem = (ToolStripMenuItem)menu.Items.Add(Lang.T("置顶", "Always on Top"), null, delegate { pin.TogglePin(); });
        menu.Opening += delegate { pinTopItem.Checked = pin.Data.pinned; };

        ToolStripMenuItem opMenu = new ToolStripMenuItem(Lang.T("穿透透明度", "Overlay Opacity"));
        double[] levels = new double[] { 0.34, 0.55, 0.75, 0.88 };
        string[] labels = new string[]
        {
            Lang.T("很淡 (34%)", "Ultra Light (34%)"),
            Lang.T("柔和 (55%)", "Soft (55%)"),
            Lang.T("适中 (75% 默认)", "Balanced (75% Default)"),
            Lang.T("清晰 (88%)", "Crisp (88%)")
        };
        List<ToolStripMenuItem> opItems = new List<ToolStripMenuItem>();
        for (int i = 0; i < levels.Length; i++)
        {
            double lv = levels[i];
            ToolStripMenuItem item = new ToolStripMenuItem(labels[i], null, delegate { pin.ChangeOverlayOpacity(lv); });
            item.Tag = lv;
            opItems.Add(item);
            opMenu.DropDownItems.Add(item);
        }
        menu.Opening += delegate
        {
            double cur = pin.Data.overlayOpacity > 0 ? pin.Data.overlayOpacity : NoteTint.DefaultIdleOpacity;
            for (int i = 0; i < opItems.Count; i++)
            {
                opItems[i].Checked = Math.Abs(cur - (double)opItems[i].Tag) < 0.06;
            }
        };
        menu.Items.Add(opMenu);

        menu.Items.Add(Lang.T("恢复 100% 原尺寸", "Reset Size (100%)"), null, delegate { pin.ResetScale(); });
        menu.Items.Add(Lang.T("复制图片", "Copy Image"), null, delegate { pin.CopyImageToClipboard(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Lang.T("暂时隐藏", "Hide Pin"), null, delegate { pin.HideNote(); });
        menu.Items.Add(Lang.T("关闭到历史", "Close to History"), null, delegate
        {
            pin.ClosePinToHistory();
        });
        menu.Items.Add(Lang.T("删除贴图", "Delete Pin"), null, delegate
        {
            if (MessageBox.Show(
                    pin,
                    Lang.T("删除这张贴图？（删除前会自动归档当前记录）", "Delete this pinned image? (Current notes will be archived first.)"),
                    Lang.T("删除贴图", "Delete Pin"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            {
                DeleteNotePermanently(pin.Data);
            }
        });
        return menu;
    }

    public void SetOverlayMode(bool enabled)
    {
        overlayMode = enabled;
        foreach (Paper p in papers)
        {
            p.SetClickThrough(enabled);
        }
        foreach (PinImageForm pin in pinImages)
        {
            pin.SetClickThrough(enabled);
        }
        RefreshOverlayMenu();
    }

    public void ToggleOverlayMode()
    {
        SetOverlayMode(!HasClickThrough);
    }

    private void RefreshOverlayMenu()
    {
        bool active = HasClickThrough;
        string hotkeyHint = (hotkeyWindow != null && hotkeyWindow.IsEnabled && hotkeyWindow.IsRegistered)
            ? (" (" + hotkeyWindow.CurrentDisplayText + ")")
            : string.Empty;
        overlayToggle.Checked = active;
        overlayToggle.Text = (active
            ? Lang.T("退出透明穿透，恢复编辑", "Exit Transparent Mode")
            : Lang.T("全部便签进入透明穿透", "Transparent Mode (All Notes)")) + hotkeyHint;
    }

    public bool RemindersMuted
    {
        get { return settings.muteReminders; }
    }

    public IList<ReminderToastForm> ActiveToasts
    {
        get { return activeToasts.AsReadOnly(); }
    }

    public void ToggleMuteReminders()
    {
        settings.muteReminders = !settings.muteReminders;
        muteRemindersItem.Checked = settings.muteReminders;
        try
        {
            store.SaveSettings(settings);
        }
        catch (Exception ex)
        {
            if (!testingMode)
            {
                tray.ShowBalloonTip(4000, Lang.T("设置保存失败", "Failed to save settings"), ex.Message, ToolTipIcon.Warning);
            }
        }
    }

    public void RefreshAllPaperBadges()
    {
        for (int i = 0; i < papers.Count; i++)
        {
            papers[i].RefreshAllReminderBadges();
        }
    }

    private Paper FindPaperForNote(Note note)
    {
        if (note == null)
        {
            return null;
        }
        for (int i = 0; i < papers.Count; i++)
        {
            if (papers[i].Data == note)
            {
                return papers[i];
            }
        }
        return null;
    }

    public int CheckRemindersAt(DateTime now, bool startupCatchup)
    {
        int firedCount = 0;
        bool dirty = false;

        for (int i = snoozedReminders.Count - 1; i >= 0; i--)
        {
            SnoozedReminder sr = snoozedReminders[i];
            if (sr.FireAt > now)
            {
                continue;
            }
            snoozedReminders.RemoveAt(i);
            if (sr.Note != null && !sr.Note.closed && sr.Task != null && !sr.Task.done)
            {
                firedCount++;
                ShowTaskReminderToast(sr.Note, sr.Task, sr.FireAt, false);
            }
        }

        for (int i = 0; i < notes.Count; i++)
        {
            Note note = notes[i];
            if (note == null || note.closed || note.tasks == null)
            {
                continue;
            }
            Paper paper = FindPaperForNote(note);

            for (int j = 0; j < note.tasks.Count; j++)
            {
                TaskItem task = note.tasks[j];
                DateTime scheduledAt;
                ReminderEvalResult eval = ReminderSchedule.EvaluateAndAdvance(task, now, startupCatchup, out scheduledAt);
                if (eval == ReminderEvalResult.None)
                {
                    continue;
                }

                dirty = true;
                if (paper != null)
                {
                    paper.RefreshTaskReminderUi(task);
                }

                if (eval == ReminderEvalResult.FireDue)
                {
                    firedCount++;
                    bool isCatchup = startupCatchup && (now - scheduledAt) > TimeSpan.FromMinutes(2);
                    ShowTaskReminderToast(note, task, scheduledAt, isCatchup);
                }
            }
        }

        if (dirty)
        {
            Save();
        }
        return firedCount;
    }

    public void SnoozeTaskReminder(Note note, TaskItem task, DateTime fireAt)
    {
        if (note == null || task == null)
        {
            return;
        }
        string repeat = ReminderSchedule.NormalizeRepeat(task.remindRepeat);
        if (repeat == ReminderSchedule.RepeatNone)
        {
            task.remindAt = ReminderSchedule.FormatIso(fireAt);
            task.lastRemindedAt = null;
            Paper paper = FindPaperForNote(note);
            if (paper != null)
            {
                paper.RefreshTaskReminderUi(task);
            }
            Save();
        }
        else
        {
            for (int i = snoozedReminders.Count - 1; i >= 0; i--)
            {
                if (snoozedReminders[i].Task == task)
                {
                    snoozedReminders.RemoveAt(i);
                }
            }
            SnoozedReminder entry = new SnoozedReminder();
            entry.Note = note;
            entry.Task = task;
            entry.FireAt = fireAt;
            snoozedReminders.Add(entry);
        }
    }

    public void ShowTaskReminderToast(Note note, TaskItem task, DateTime scheduledAt, bool isCatchup)
    {
        string title = isCatchup ? Lang.T("补发提醒", "Missed Reminder") : Lang.T("定时提醒", "Reminder");
        string repeatName = ReminderSchedule.GetRepeatDisplayName(task.remindRepeat);
        string sub = string.Format(
            CultureInfo.InvariantCulture,
            "{0} · {1}",
            scheduledAt.ToString("HH:mm", CultureInfo.InvariantCulture),
            repeatName);
        Color accent = Color.FromArgb(62, 108, 176);

        List<ToastActionItem> actions = new List<ToastActionItem>();
        actions.Add(new ToastActionItem
        {
            Text = Lang.T("知道了", "Got it"),
            Primary = false,
            Handler = null
        });
        actions.Add(new ToastActionItem
        {
            Text = Lang.T("稍后 5 分钟", "Snooze 5m"),
            Primary = false,
            Handler = delegate
            {
                SnoozeTaskReminder(note, task, DateTime.Now.AddMinutes(5));
            }
        });
        actions.Add(new ToastActionItem
        {
            Text = Lang.T("标记完成", "Mark Done"),
            Primary = true,
            Handler = delegate
            {
                Paper paper = FindPaperForNote(note);
                if (paper != null)
                {
                    paper.MarkTaskDone(task);
                }
                else
                {
                    task.done = true;
                    Save();
                }
            }
        });

        float scale = DpiHelper.GetDpiForControl(FindPaperForNote(note)) / 96f;
        ReminderToastForm toast = new ReminderToastForm(title, sub, task.text, accent, actions, scale);
        ShowToast(toast);
    }

    public void OnNoteTimerEvent(Paper paper, TimerTickEvent ev)
    {
        if (paper == null || ev == TimerTickEvent.None)
        {
            return;
        }

        float scale = paper.CurrentDpiScale;
        List<ToastActionItem> actions = new List<ToastActionItem>();
        string title;
        string sub = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
        string body;
        Color accent;

        if (ev == TimerTickEvent.CountdownFinished)
        {
            title = Lang.T("倒计时结束", "Countdown Finished");
            body = string.Format(
                Lang.T("设定的 {0} 分钟倒计时已结束。", "Your {0}-minute countdown is up."),
                paper.TimerController.CountdownMinutes);
            accent = Color.FromArgb(48, 98, 176);
            actions.Add(new ToastActionItem { Text = Lang.T("知道了", "Got it"), Primary = true, Handler = null });
            actions.Add(new ToastActionItem
            {
                Text = Lang.T("再计 5 分钟", "+5 Min"),
                Primary = false,
                Handler = delegate { paper.StartExtraCountdownFromToast(5); }
            });
        }
        else if (ev == TimerTickEvent.PomodoroFocusFinished)
        {
            title = Lang.T("番茄专注完成", "Focus Complete");
            body = string.Format(
                Lang.T("已完成第 {0} 轮专注，自动进入 {1} 分钟休息。", "Focus round #{0} done! Starting {1}-min break."),
                paper.TimerController.CompletedPomodoroCycles,
                paper.TimerController.PomodoroBreakMinutes);
            accent = Color.FromArgb(196, 68, 56);
            actions.Add(new ToastActionItem { Text = Lang.T("知道了", "Got it"), Primary = true, Handler = null });
            actions.Add(new ToastActionItem
            {
                Text = Lang.T("暂停计时", "Pause"),
                Primary = false,
                Handler = delegate { paper.PauseTimerFromToast(); }
            });
            actions.Add(new ToastActionItem
            {
                Text = Lang.T("跳过休息", "Skip Break"),
                Primary = false,
                Handler = delegate { paper.SkipPomodoroPhaseFromToast(); }
            });
        }
        else
        {
            title = Lang.T("休息结束", "Break Over");
            body = string.Format(
                Lang.T("已自动开始新一轮 {0} 分钟番茄专注。", "Started a new {0}-min focus session."),
                paper.TimerController.PomodoroFocusMinutes);
            accent = Color.FromArgb(46, 125, 79);
            actions.Add(new ToastActionItem { Text = Lang.T("知道了", "Got it"), Primary = true, Handler = null });
            actions.Add(new ToastActionItem
            {
                Text = Lang.T("暂停计时", "Pause"),
                Primary = false,
                Handler = delegate { paper.PauseTimerFromToast(); }
            });
            actions.Add(new ToastActionItem
            {
                Text = Lang.T("跳过专注", "Skip Focus"),
                Primary = false,
                Handler = delegate { paper.SkipPomodoroPhaseFromToast(); }
            });
        }

        ReminderToastForm toast = new ReminderToastForm(title, sub, body, accent, actions, scale);
        ShowToast(toast);
    }

    private void ShowToast(ReminderToastForm toast)
    {
        if (toast == null || toast.IsDisposed)
        {
            return;
        }
        while (activeToasts.Count >= 4)
        {
            ReminderToastForm oldest = activeToasts[0];
            activeToasts.RemoveAt(0);
            if (!oldest.IsDisposed)
            {
                oldest.Close();
            }
        }

        activeToasts.Add(toast);
        toast.FormClosed += delegate
        {
            activeToasts.Remove(toast);
            RepositionToasts();
        };

        IntPtr previousForeground = NoteOverlay.GetForegroundWindow();
        RepositionToasts();
        toast.Show();
        IntPtr currentForeground = NoteOverlay.GetForegroundWindow();
        if (previousForeground != IntPtr.Zero && currentForeground == toast.Handle)
        {
            NoteOverlay.SetForegroundWindow(previousForeground);
        }
        NoteOverlay.SetWindowPos(toast.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);

        if (!settings.muteReminders && !testingMode)
        {
            try
            {
                SystemSounds.Asterisk.Play();
            }
            catch
            {
            }
        }
    }

    private void RepositionToasts()
    {
        Rectangle work = Screen.PrimaryScreen.WorkingArea;
        int margin = DpiHelper.Scale(14, DpiHelper.GetDpiForControl(null) / 96f);
        int gap = DpiHelper.Scale(10, DpiHelper.GetDpiForControl(null) / 96f);
        int bottomY = work.Bottom - margin;

        for (int i = activeToasts.Count - 1; i >= 0; i--)
        {
            ReminderToastForm t = activeToasts[i];
            if (t.IsDisposed)
            {
                continue;
            }
            int x = work.Right - margin - t.Width;
            int y = bottomY - t.Height;
            t.SetTargetLocation(new Point(x, Math.Max(work.Top + margin, y)));
            bottomY = y - gap;
        }
    }

    public void ScheduleSave()
    {
        savePending = true;
        saveTimer.Stop();
        saveTimer.Start();
    }

    public void FlushPendingSave()
    {
        if (savePending)
        {
            Save();
        }
    }

    public void Save()
    {
        savePending = false;
        saveTimer.Stop();
        try
        {
            store.Save(notes);
            archiveTimer.Stop();
            archiveTimer.Start();
            RefreshHistoryIfOpen();
        }
        catch (Exception ex)
        {
            if (!testingMode)
            {
                tray.ShowBalloonTip(4000, Lang.T("便签保存失败", "Failed to save notes"), ex.Message, ToolTipIcon.Error);
            }
        }
    }

    public bool ArchiveNow()
    {
        FlushPendingSave();
        archiveTimer.Stop();
        try
        {
            store.ArchiveLatest();
            return true;
        }
        catch (Exception ex)
        {
            if (!testingMode)
            {
                tray.ShowBalloonTip(4000, Lang.T("历史归档失败", "Failed to archive history"), ex.Message, ToolTipIcon.Error);
            }
            archiveTimer.Start();
            return false;
        }
    }

    public ImportResult ImportFromFile(string filePath)
    {
        ImportResult result = new ImportResult();
        if (!ArchiveNow())
        {
            return result;
        }

        List<Note> imported = store.Parse(File.ReadAllText(filePath));
        Dictionary<string, string> idToSig = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> existingSigs = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < notes.Count; i++)
        {
            Note cur = notes[i];
            string sig = NotesStore.ComputeContentSignature(cur);
            existingSigs.Add(sig);
            if (!string.IsNullOrWhiteSpace(cur.id) && !idToSig.ContainsKey(cur.id))
            {
                idToSig.Add(cur.id, sig);
            }
        }

        List<Note> toAdd = new List<Note>();
        for (int i = 0; i < imported.Count; i++)
        {
            Note candidate = imported[i];
            NotesStore.NormalizeOptionalFields(candidate);
            string sig = NotesStore.ComputeContentSignature(candidate);

            if (!string.IsNullOrWhiteSpace(candidate.id))
            {
                string existingSig;
                if (idToSig.TryGetValue(candidate.id, out existingSig))
                {
                    if (existingSig == sig)
                    {
                        result.SkippedCount++;
                        continue;
                    }
                    // Same id with edited content: treat as distinct imported copy without overwriting current note.
                    candidate.id = Guid.NewGuid().ToString("N");
                }
            }
            else if (existingSigs.Contains(sig))
            {
                result.SkippedCount++;
                continue;
            }

            NotesStore.EnsureMetadata(candidate);
            toAdd.Add(candidate);
            existingSigs.Add(sig);
            idToSig[candidate.id] = sig;
            result.AddedCount++;
        }

        if (toAdd.Count > 0)
        {
            List<Note> combined = new List<Note>(notes);
            combined.AddRange(toAdd);
            store.Save(combined);

            notes.AddRange(toAdd);
            foreach (Note n in toAdd)
            {
                if (!n.closed)
                {
                    Open(n);
                }
            }
            Save();
        }

        return result;
    }

    public void Import()
    {
        using (OpenFileDialog dialog = new OpenFileDialog())
        {
            dialog.Filter = Lang.T("便签备份 (*.json)|*.json", "Sticky Notes Backup (*.json)|*.json");
            dialog.Title = Lang.T("导入旧便签", "Import Notes");
            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            try
            {
                ImportResult result = ImportFromFile(dialog.FileName);
                if (!testingMode)
                {
                    string summary = string.Format(
                        Lang.T("新增 {0} 张，跳过重复 {1} 张。", "Added {0} notes, skipped {1} duplicates."),
                        result.AddedCount,
                        result.SkippedCount);
                    tray.ShowBalloonTip(3500, Lang.T("便签导入完成", "Import Complete"), summary, ToolTipIcon.Info);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Lang.T("导入失败", "Import Failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            FlushPendingSave();
            ArchiveNow();
            if (displaySettingsHandler != null)
            {
                SystemEvents.DisplaySettingsChanged -= displaySettingsHandler;
            }
            if (reopenRegistration != null)
            {
                reopenRegistration.Unregister(null);
            }
            if (hotkeyWindow != null)
            {
                hotkeyWindow.Dispose();
            }
            if (quickCaptureHotkeyWindow != null)
            {
                quickCaptureHotkeyWindow.Dispose();
            }
            if (pinImageHotkeyWindow != null)
            {
                pinImageHotkeyWindow.Dispose();
            }
            if (quickCaptureForm != null && !quickCaptureForm.IsDisposed)
            {
                quickCaptureForm.Dispose();
            }
            if (historyForm != null && !historyForm.IsDisposed)
            {
                historyForm.AllowRealClose();
                historyForm.Dispose();
            }
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                settingsForm.Dispose();
            }
            if (uiInvoker != null)
            {
                uiInvoker.Dispose();
            }
            saveTimer.Dispose();
            archiveTimer.Dispose();
            reminderTimer.Dispose();
            startupCatchupTimer.Dispose();
            ReminderToastForm[] toastSnapshot = activeToasts.ToArray();
            for (int i = 0; i < toastSnapshot.Length; i++)
            {
                if (!toastSnapshot[i].IsDisposed)
                {
                    toastSnapshot[i].Dispose();
                }
            }
            activeToasts.Clear();
            tray.Dispose();
            trayMenu.Dispose();
            icon.Dispose();
            foreach (Paper p in papers)
            {
                p.Dispose();
            }
            foreach (PinImageForm pin in pinImages)
            {
                pin.Dispose();
            }
        }
        base.Dispose(disposing);
    }
}
