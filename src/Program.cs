using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        DpiHelper.EnablePerMonitorDpi();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
        {
            string logPath = AppLogger.LogException("UI ThreadException", e.Exception, null);
            string msg = Lang.T("程序发生意外错误：", "Unexpected error: ") + (e.Exception != null ? e.Exception.Message : Lang.T("未知错误", "Unknown error"));
            if (!string.IsNullOrEmpty(logPath))
            {
                msg += Lang.T("\r\n\r\n已记录错误日志：\r\n", "\r\n\r\nError log saved to:\r\n") + logPath;
            }
            MessageBox.Show(msg, Lang.T("浮笺 · AirSlip", "AirSlip"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        };

        AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
        {
            AppLogger.LogException("AppDomain UnhandledException", e.ExceptionObject as Exception, null);
        };

        if (args.Length == 2 && args[0] == "--verify")
        {
            return Verify(args[1]);
        }

        using (EventWaitHandle reopen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ZedStickyNotesReopen"))
        {
            bool created;
            using (Mutex mutex = new Mutex(true, @"Local\ZedDesktopStickyNotes", out created))
            {
                if (!created)
                {
                    DpiHelper.AllowAnyForegroundWindow();
                    reopen.Set();
                    return 0;
                }

                try
                {
                    string defaultDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "DesktopStickyNotes");
                    string defaultNotesPath = Path.Combine(defaultDir, "notes.json");
                    string bootstrapSettingsPath = Path.Combine(defaultDir, "settings.json");

                    NotesStore bootstrap = new NotesStore(defaultNotesPath, bootstrapSettingsPath);
                    AppSettings bootSettings = bootstrap.ReadSettings();
                    Lang.SetPreference(bootSettings.language);
                    string effectiveDir = defaultDir;
                    if (!string.IsNullOrWhiteSpace(bootSettings.customDataDir))
                    {
                        try
                        {
                            Directory.CreateDirectory(bootSettings.customDataDir);
                            effectiveDir = bootSettings.customDataDir;
                        }
                        catch (Exception dirEx)
                        {
                            AppLogger.LogException("CustomDataDir fallback", dirEx, null);
                            effectiveDir = defaultDir;
                        }
                    }

                    NotesStore store = new NotesStore(Path.Combine(effectiveDir, "notes.json"), bootstrapSettingsPath);
                    using (DesktopNotes app = new DesktopNotes(store, reopen, false))
                    {
                        Application.Run(app);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    string logPath = AppLogger.LogException("Startup fatal error", ex, null);
                    string msg = Lang.T("无法打开便签：", "Failed to open AirSlip: ") + ex.Message;
                    if (!string.IsNullOrEmpty(logPath))
                    {
                        msg += Lang.T("\r\n\r\n日志路径：", "\r\n\r\nLog path: ") + logPath;
                    }
                    MessageBox.Show(msg, Lang.T("浮笺 · AirSlip", "AirSlip"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }
        }
    }

    private static int Verify(string report)
    {
        try
        {
            report = Path.GetFullPath(report);
            string dataPath = report + ".data";
            CleanupTestArtifacts(dataPath);

            NotesStore store = new NotesStore(dataPath);
            string legacyJson = "[{\"id\":1720000000000,\"color\":\"#fdfbd4\",\"x\":38,\"y\":40,\"tasks\":[{\"text\":\"旧便签\",\"done\":false}]}]";
            store.Save(store.Parse(legacyJson));

            Point savedLoc;
            using (DesktopNotes app1 = new DesktopNotes(store, null, true))
            {
                Paper first = app1.Papers[0];
                Paper second = app1.Add(DesktopNotes.Colors[3]);

                if (first.Handle == second.Handle ||
                    first.FormBorderStyle != FormBorderStyle.None ||
                    second.FormBorderStyle != FormBorderStyle.None ||
                    first.ShowInTaskbar ||
                    second.ShowInTaskbar)
                {
                    throw new InvalidOperationException("Paper window chrome regression.");
                }

                TextBox edit = second.AddTask();
                edit.Text = "测试 <待办> ✓";
                ((CheckBox)edit.Parent.Controls[0]).Checked = true;
                second.MovePaper(new Point(95, 110));
                savedLoc = second.Location;

                FindButton(second, "pin").PerformClick();
                if (!second.TopMost || !second.Data.pinned)
                {
                    throw new InvalidOperationException("Pin did not activate.");
                }
                FindButton(second, "pin").PerformClick();
                if (second.TopMost || second.Data.pinned)
                {
                    throw new InvalidOperationException("Pin did not release.");
                }
                FindButton(second, "pin").PerformClick();

                FindButton(second, "minimize").PerformClick();
                if (second.Visible || second.Data.closed)
                {
                    throw new InvalidOperationException("Minimize did not hide.");
                }
                app1.ShowAll();
                if (!second.Visible || !second.TopMost)
                {
                    throw new InvalidOperationException("Minimized paper did not restore.");
                }

                FindButton(first, "close").PerformClick();
                app1.ShowAll();
                if (first.Visible || !first.Data.closed)
                {
                    throw new InvalidOperationException("Closed paper was displayed.");
                }

                // Verify debounced save flushes cleanly before restart
                second.SetLogicalWidth(310);
                second.ChangeOverlayOpacity(0.50);
                TextBox tempEdit = second.AddTask();
                tempEdit.Text = "防抖保存校验";
                app1.ScheduleSave();
                app1.FlushPendingSave();
            }

            using (DesktopNotes app2 = new DesktopNotes(store, null, true))
            {
                Paper restored = app2.Papers[0];
                if (app2.Papers.Count != 1 ||
                    !restored.TopMost ||
                    restored.Location != savedLoc ||
                    restored.LogicalWidth != 310 ||
                    Math.Abs(restored.Data.overlayOpacity - 0.50) > 0.01 ||
                    restored.Data.tasks[0].text != "测试 <待办> ✓" ||
                    !restored.Data.tasks[0].done ||
                    restored.Data.tasks[1].text != "防抖保存校验")
                {
                    throw new InvalidDataException("Saved data did not survive restart.");
                }

                // Restore original width for standard preview checks
                restored.SetLogicalWidth(Paper.DefaultWidth96);

                // Verify persisted old task can be deleted via DeleteTaskAt
                int countBeforeDelete = restored.Data.tasks.Count;
                restored.DeleteTaskAt(1);
                if (restored.Data.tasks.Count != countBeforeDelete - 1)
                {
                    throw new InvalidOperationException("Persisted task deletion failed.");
                }

                // Verify persisted task cleared to whitespace disappears on LostFocus
                TextBox clearEdit = restored.AddTask();
                clearEdit.Text = "待清空旧项";
                app2.Save();
            }

            using (DesktopNotes app2b = new DesktopNotes(store, null, true))
            {
                Paper loadedPaper = app2b.Papers[0];
                loadedPaper.Show();
                loadedPaper.Activate();
                Application.DoEvents();

                // Focus the second task (loaded from disk), clear it to spaces, then clear ActiveControl -> LostFocus must delete it
                Control secondRowPanel = FindTaskRowPanel(loadedPaper, 1);
                TextBox loadedEdit = (TextBox)secondRowPanel.Controls[1];
                loadedEdit.Focus();
                Application.DoEvents();
                loadedEdit.Text = "   ";
                loadedPaper.ActiveControl = null;
                Application.DoEvents();
                if (loadedPaper.Data.tasks.Count != 1)
                {
                    throw new InvalidOperationException("Cleared loaded task was not removed on LostFocus.");
                }

                app2b.ReopenClosed();
                if (app2b.Papers.Count != 2 ||
                    !app2b.Papers[1].Visible ||
                    app2b.Papers[1].Data.tasks[0].text != "旧便签")
                {
                    throw new InvalidDataException("Closed paper did not reopen.");
                }

                int heightBefore = loadedPaper.Height;
                Rectangle area = Screen.FromControl(loadedPaper).WorkingArea;
                loadedPaper.MovePaper(new Point(loadedPaper.Left, area.Bottom - heightBefore));
                loadedPaper.AddTask().Text = "整理课堂笔记";
                if (loadedPaper.Height <= heightBefore || loadedPaper.Bottom > area.Bottom)
                {
                    throw new InvalidOperationException("Paper did not grow within the screen near the bottom.");
                }

                // Verify dynamic multi-line row height growth
                int heightBeforeLong = loadedPaper.Height;
                loadedPaper.AddTask().Text = "这是一段比较长的多行待办内容，用于验证动态行高会自动撑开，不会在第三行被硬编码高度截断显示。";
                if (loadedPaper.Height <= heightBeforeLong + (int)Math.Round(12 * loadedPaper.CurrentDpiScale))
                {
                    throw new InvalidOperationException("Multiline task row did not expand dynamically.");
                }

                loadedPaper.AddTask().Text = "复习晶体缺陷";
                loadedPaper.AddTask().Text = "整理本周待办";
                RenderPreview(report + ".png", loadedPaper, app2b.Papers[1]);

                TextBox lastScrollBox = null;
                int extraCount = area.Height / Paper.MinRowHeight96 + 3;
                for (int i = 0; i < extraCount; i++)
                {
                    lastScrollBox = loadedPaper.AddTask();
                    lastScrollBox.Text = "滚动测试 " + (i + 1);
                }

                Panel scrollHost = (Panel)lastScrollBox.Parent.Parent;
                if (loadedPaper.Height > area.Height ||
                    !scrollHost.VerticalScroll.Visible ||
                    !scrollHost.ClientRectangle.Contains(lastScrollBox.Parent.Location))
                {
                    throw new InvalidOperationException("Overflow did not remain scrollable.");
                }

                // Verify import deduplication (identical snapshot skips, modified snapshot adds new copy)
                app2b.Save();
                string snapPath = report + ".snap.json";
                File.WriteAllText(snapPath, File.ReadAllText(dataPath), new UTF8Encoding(false));
                ImportResult dupRes = app2b.ImportFromFile(snapPath);
                if (dupRes.AddedCount != 0 || dupRes.SkippedCount < 2)
                {
                    throw new InvalidOperationException("Import deduplication did not skip identical notes.");
                }
                string modJson = File.ReadAllText(snapPath).Replace("旧便签", "旧便签（历史修改版）");
                string modSnapPath = report + ".mod.snap.json";
                File.WriteAllText(modSnapPath, modJson, new UTF8Encoding(false));
                ImportResult modRes = app2b.ImportFromFile(modSnapPath);
                if (modRes.AddedCount != 1 || modRes.SkippedCount < 1)
                {
                    throw new InvalidOperationException("Import did not import modified note while skipping unchanged note.");
                }
            }

            // Verify archive pruning keeps newest files
            string archiveDir = store.ArchiveDirectory;
            Directory.CreateDirectory(archiveDir);
            string pruneDir = Path.Combine(archiveDir, "2020-01-01");
            Directory.CreateDirectory(pruneDir);
            for (int i = 0; i < 40; i++)
            {
                string f = Path.Combine(pruneDir, string.Format("2020-01-01_00-00-{0:D2}-0000000_test.json", i));
                File.WriteAllText(f, "[]", new UTF8Encoding(false));
            }
            int pruned = store.PruneArchives(32, 30);
            if (pruned <= 0)
            {
                throw new InvalidOperationException("Archive pruning did not trim excess snapshots.");
            }

            VerifyOverlay(report + ".overlay.data", report + ".arrow.png", report + ".arrow.hover.png", report + ".arrow.dark.png");
            VerifyHistoryWindow(report + ".history.data", report + ".history.png");
            VerifyTimerAndReminders(report + ".timer.data", report);
            VerifyV29Polish(report + ".v29.data", report);
            VerifyV210Theme(report);
            VerifyProductivityFeatures(report + ".prod.data", report);
            VerifyBilingualEnglish(report + ".en.data", report);
            VerifyQuickCapture(report + ".qc.data", report);
            VerifyPinImages(report + ".pin.data", report);
            VerifyLaunchReopen(report + ".reopen.data", report);

            File.WriteAllText(
                report,
                "PASS: PerMonitorV2 manifest enabled, borderless notes verified, persisted task deletion & LostFocus cleanup verified, dynamic multiline height verified, width & opacity/contrast persistence verified, debounced save & import deduplication verified, archive pruning verified, transparent overlay, hover auto-fade, real-time bg sensing & hit tests verified, history viewer & selective restore/overwrite verified, timer (countdown/stopwatch/pomodoro) & scheduled reminders/toast/mute verified, v2.9 polish verified, v2.10 rounded UI, adaptive check/toast themes & title/collapse/sort/clear-undo/markdown verified, v2.11 bilingual Chinese/English verified, v2.11b iOS depth micro-scale spring & toast animation verified, v3.0 Quick Capture & AirSlip branding verified, v3.0 Pin Image Notes verified, launch/reopen restore & tray history verified.",
                Encoding.UTF8);
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(report, ex.ToString(), Encoding.UTF8);
            return 1;
        }
    }

    private static Control FindTaskRowPanel(Paper paper, int index)
    {
        int seen = 0;
        foreach (Control container in paper.Controls)
        {
            Panel tasksPanel = container as Panel;
            if (tasksPanel == null || !tasksPanel.AutoScroll)
            {
                continue;
            }
            foreach (Control c in tasksPanel.Controls)
            {
                Panel row = c as Panel;
                if (row == null)
                {
                    continue;
                }
                if (seen == index)
                {
                    return row;
                }
                seen++;
            }
        }
        throw new InvalidOperationException("Task row not found at index " + index);
    }

    private static void CleanupTestArtifacts(string dataPath)
    {
        try
        {
            if (File.Exists(dataPath))
            {
                File.Delete(dataPath);
            }
            string hist = Path.Combine(Path.GetDirectoryName(dataPath), "history");
            if (Directory.Exists(hist))
            {
                Directory.Delete(hist, true);
            }
        }
        catch
        {
        }
    }

    private static void VerifyOverlay(string path, string previewLightPath, string previewHoverPath, string previewDarkPath)
    {
        CleanupTestArtifacts(path);
        NotesStore store = new NotesStore(path);
        store.Save(store.Parse("[{\"color\":\"#fdfbd4\",\"x\":90,\"y\":90,\"tasks\":[{\"text\":\"复习晶体缺陷\",\"done\":false},{\"text\":\"整理课堂笔记（已完成）\",\"done\":true},{\"text\":\"验证透明穿透下的超长多行文本自动换行与清晰度表现\",\"done\":false}]}]"));

        using (Form below = new Form())
        {
            below.StartPosition = FormStartPosition.Manual;
            below.FormBorderStyle = FormBorderStyle.None;
            below.BackColor = Color.FromArgb(245, 246, 248);
            below.TopMost = true;
            below.Bounds = new Rectangle(40, 40, 500, 360);
            below.Show();

            using (DesktopNotes app = new DesktopNotes(store, null, true))
            {
                Paper first = app.Papers[0];
                ToolStripMenuItem fontMenu = (ToolStripMenuItem)first.ContextMenuStrip.Items["fontChoices"];
                if (fontMenu == null || fontMenu.DropDownItems.Count < 2)
                {
                    throw new InvalidOperationException("Font menu did not provide Chinese fonts.");
                }
                fontMenu.DropDownItems[1].PerformClick();
                string chosenName = first.Font.Name;
                if (chosenName == "Microsoft YaHei UI" ||
                    store.Read()[0].fontFamily != first.Font.FontFamily.GetName(1033))
                {
                    throw new InvalidOperationException("The chosen font was not saved.");
                }

                Paper other = app.Add(DesktopNotes.Colors[3]);
                other.MovePaper(new Point(480, 90));
                below.Activate();
                Application.DoEvents();

                Control[] found = first.Controls.Find("passthrough", true);
                if (found.Length != 1)
                {
                    throw new InvalidOperationException("Paper click-through button is missing.");
                }
                Point toggleCenter = found[0].PointToScreen(new Point(found[0].Width / 2, found[0].Height / 2));

                ((Button)found[0]).PerformClick();
                Application.DoEvents();
                if (!other.Visible)
                {
                    throw new InvalidOperationException("The button affected a different note.");
                }

                NoteOverlay layer = first.Overlay;
                layer.SetHoverOverrideForTest(0);
                if (layer.DisplayFont != chosenName)
                {
                    throw new InvalidOperationException("Transparent mode did not use the selected font.");
                }

                NoteTint tint = layer.Backdrop;
                IntPtr fgBefore = NoteOverlay.GetForegroundWindow();

                if (first.Visible || !layer.Visible || !layer.TopMost)
                {
                    throw new InvalidOperationException("Overlay did not replace the editable paper.");
                }

                uint key;
                byte alpha;
                uint flags;
                if (!tint.Visible ||
                    tint.Bounds != layer.Bounds ||
                    tint.BackColor != first.BackColor ||
                    !NoteOverlay.GetLayeredWindowAttributes(tint.Handle, out key, out alpha, out flags) ||
                    (flags & 2) == 0 ||
                    alpha < 175 ||
                    alpha > 205)
                {
                    throw new InvalidOperationException("Tint did not use the original paper color at about 75% default opacity.");
                }

                using (Bitmap textBmp = layer.RenderText())
                {
                    bool hasAntiAlias = false;
                    int scanTop = DpiHelper.Scale(34, first.CurrentDpiScale);
                    for (int y = scanTop; y < layer.Height && !hasAntiAlias; y++)
                    {
                        for (int x = 0; x < layer.Width; x++)
                        {
                            byte a = textBmp.GetPixel(x, y).A;
                            if (a > 0 && a < 255)
                            {
                                hasAntiAlias = true;
                                break;
                            }
                        }
                    }
                    if (!hasAntiAlias)
                    {
                        throw new InvalidOperationException("Transparent glyphs have no anti-aliased alpha edges.");
                    }

                    Point inkPoint = Point.Empty;
                    for (int y = scanTop; y < layer.Height && inkPoint.IsEmpty; y++)
                    {
                        for (int x = DpiHelper.Scale(13, first.CurrentDpiScale); x < layer.Width; x++)
                        {
                            if (textBmp.GetPixel(x, y).A >= 200)
                            {
                                inkPoint = new Point(x, y);
                                break;
                            }
                        }
                    }
                    if (inkPoint.IsEmpty || textBmp.GetPixel(0, 0).A != 0)
                    {
                        throw new InvalidOperationException("Overlay did not draw text on a transparent surface.");
                    }

                    IntPtr inkWin = NoteOverlay.WindowFromPoint(layer.PointToScreen(inkPoint));
                    IntPtr clearWin = NoteOverlay.WindowFromPoint(layer.PointToScreen(new Point(5, 5)));
                    if (inkWin != below.Handle || clearWin != below.Handle)
                    {
                        throw new InvalidOperationException(string.Format(
                            "Hit test: ink={0}, clear={1}, below={2}, overlay={3}, styles={4:X}/{5:X}, foreground={6}, bounds={7}/{8}",
                            inkWin,
                            clearWin,
                            below.Handle,
                            layer.Handle,
                            NoteOverlay.GetWindowLong(layer.Handle, -20),
                            NoteOverlay.GetWindowLong(below.Handle, -16),
                            NoteOverlay.GetForegroundWindow(),
                            below.Bounds,
                            layer.Bounds));
                    }

                    int origLayerStyle = NoteOverlay.GetWindowLong(layer.Handle, -20);
                    try
                    {
                        NoteOverlay.SetWindowLong(layer.Handle, -20, origLayerStyle & ~0x20);
                        if (NoteOverlay.WindowFromPoint(layer.PointToScreen(inkPoint)) != layer.Handle)
                        {
                            throw new InvalidOperationException("Hit test did not exercise the overlay's visible text.");
                        }
                    }
                    finally
                    {
                        NoteOverlay.SetWindowLong(layer.Handle, -20, origLayerStyle);
                    }

                    int origTintStyle = NoteOverlay.GetWindowLong(tint.Handle, -20);
                    try
                    {
                        NoteOverlay.SetWindowLong(tint.Handle, -20, origTintStyle & ~0x20);
                        if (NoteOverlay.WindowFromPoint(tint.PointToScreen(new Point(5, 5))) != tint.Handle)
                        {
                            throw new InvalidOperationException("Hit test did not exercise the tinted background.");
                        }
                    }
                    finally
                    {
                        NoteOverlay.SetWindowLong(tint.Handle, -20, origTintStyle);
                    }
                }

                IntPtr fgAfter = NoteOverlay.GetForegroundWindow();
                if (layer.IsOverlayWindow(fgBefore) || layer.IsOverlayWindow(fgAfter))
                {
                    throw new InvalidOperationException("Overlay took foreground focus.");
                }

                OverlayToggle toggle = layer.Toggle;
                IntPtr toggleHit = NoteOverlay.WindowFromPoint(toggleCenter);
                if (!toggle.Visible || toggleHit != toggle.Handle)
                {
                    throw new InvalidOperationException(string.Format(
                        "The original button position does not receive clicks in transparent mode. hit={0}, toggle={1}, below={2}, exStyle={3:X}",
                        toggleHit,
                        toggle.Handle,
                        below.Handle,
                        NoteOverlay.GetWindowLong(toggle.Handle, -20)));
                }

                using (Bitmap toggleBmp = toggle.RenderIcon())
                {
                    if (toggleBmp.GetPixel(2, 2).A > 0 ||
                        toggleBmp.GetPixel(toggleBmp.Width / 2, toggleBmp.Height / 2).A < 200)
                    {
                        throw new InvalidOperationException("Transparent toggle still paints a rectangular background.");
                    }
                }

                using (Bitmap lightBmp = layer.RenderText())
                {
                    int midX = lightBmp.Width / 2;
                    if (lightBmp.GetPixel(midX, 0).A != 0 || lightBmp.GetPixel(midX, 1).A != 0 || lightBmp.GetPixel(midX, 2).A != 0)
                    {
                        throw new InvalidOperationException("Light-background overlay should remain borderless.");
                    }
                }

                RenderArrowPreview(previewLightPath, layer, false);

                // Verify hover auto-fade + iOS depth micro-scale on note body + toggle brightening + disable toggle
                layer.ApplyFadeImmediateForTest(1.0, false);
                if (tint.Opacity > 0.08 ||
                    layer.CurrentTextAlpha > 55 ||
                    layer.CurrentTextAlpha < 38 ||
                    toggle.CurrentPresentedOpacity != layer.CurrentTextAlpha ||
                    layer.CurrentScale < 0.955 ||
                    layer.CurrentScale > 0.965 ||
                    tint.Width >= layer.BaseBounds.Width)
                {
                    throw new InvalidOperationException("Hover fade did not dim and shrink overlay background, text, and toggle together.");
                }
                RenderArrowPreview(previewHoverPath, layer, false);

                layer.ApplyFadeImmediateForTest(1.0, true);
                if (tint.Opacity > 0.08 ||
                    layer.CurrentTextAlpha > 55 ||
                    toggle.CurrentPresentedOpacity != 255)
                {
                    throw new InvalidOperationException("Hovering the exit toggle did not restore toggle brightness.");
                }

                layer.ApplyFadeImmediateForTest(0.0, false);
                if (Math.Abs(layer.CurrentScale - 1.0) > 0.001 ||
                    tint.Width != layer.BaseBounds.Width)
                {
                    throw new InvalidOperationException("Restoring overlay fade did not restore 100% scale.");
                }

                // Unit-check critically damped spring step & smooth interruption
                double spX = 0.0;
                double spV = 0.0;
                for (int step = 0; step < 10; step++)
                {
                    NoteOverlay.StepCriticallyDampedSpring(ref spX, ref spV, 1.0, 18.0, 0.016);
                }
                if (double.IsNaN(spX) || spX <= 0.0 || spX >= 1.0 || spV <= 0.0)
                {
                    throw new InvalidOperationException("Spring curve did not advance smoothly toward target.");
                }
                NoteOverlay.StepCriticallyDampedSpring(ref spX, ref spV, 0.0, 14.0, 0.016);
                if (double.IsNaN(spX) || double.IsNaN(spV) || spX < 0.0 || spX > 1.0)
                {
                    throw new InvalidOperationException("Spring reversal produced invalid state.");
                }
                layer.HoverFadeEnabled = false;
                layer.SetHoverOverrideForTest(1);
                if (layer.CurrentFadeProgress != 0.0 || tint.Opacity < 0.65)
                {
                    throw new InvalidOperationException("Hover fade did not respect disabled setting.");
                }
                layer.HoverFadeEnabled = true;
                layer.SetHoverOverrideForTest(0);

                // Verify real-time background brightness switching while staying in click-through auto mode
                layer.SetBackgroundDarkOverrideForTest(1);
                layer.ApplyFadeImmediateForTest(1.0, false);
                using (Bitmap dynamicDarkBmp = layer.RenderText())
                {
                    int midX = dynamicDarkBmp.Width / 2;
                    bool hasDynamicBorder = false;
                    for (int y = 0; y <= 3 && y < dynamicDarkBmp.Height; y++)
                    {
                        if (dynamicDarkBmp.GetPixel(midX, y).A >= 40)
                        {
                            hasDynamicBorder = true;
                            break;
                        }
                    }
                    if (!layer.IsDarkBackground || !hasDynamicBorder)
                    {
                        throw new InvalidOperationException("Real-time background sensing did not switch hovered overlay to dark ghost style.");
                    }
                }
                layer.SetBackgroundDarkOverrideForTest(0);
                using (Bitmap dynamicLightBmp = layer.RenderText())
                {
                    int midX = dynamicLightBmp.Width / 2;
                    if (layer.IsDarkBackground ||
                        dynamicLightBmp.GetPixel(midX, 0).A != 0 ||
                        dynamicLightBmp.GetPixel(midX, 1).A != 0 ||
                        dynamicLightBmp.GetPixel(midX, 2).A != 0)
                    {
                        throw new InvalidOperationException("Real-time background sensing did not switch back to light borderless style.");
                    }
                }
                layer.SetBackgroundDarkOverrideForTest(-1);
                layer.ApplyFadeImmediateForTest(0.0, false);

                // Verify automatic dark-background detection keeps original paper color when idle, then fades to light ghost text + silver border on hover
                below.BackColor = Color.FromArgb(16, 18, 22);
                other.HideNote();
                first.SetClickThrough(false);
                Application.DoEvents();
                first.SetClickThrough(true);
                Application.DoEvents();
                if (!layer.IsDarkBackground || layer.UsesDarkGlassIdle || tint.BackColor != first.BackColor)
                {
                    throw new InvalidOperationException("Auto contrast over dark background should keep original note color when idle.");
                }
                using (Bitmap darkIdleBmp = layer.RenderText())
                {
                    int midX = darkIdleBmp.Width / 2;
                    if (darkIdleBmp.GetPixel(midX, 0).A != 0 || darkIdleBmp.GetPixel(midX, 1).A != 0 || darkIdleBmp.GetPixel(midX, 2).A != 0)
                    {
                        throw new InvalidOperationException("Auto dark-background idle overlay should remain borderless.");
                    }
                }
                string darkIdlePath = previewDarkPath.EndsWith(".dark.png")
                    ? previewDarkPath.Substring(0, previewDarkPath.Length - 9) + ".dark-idle.png"
                    : previewDarkPath + ".idle.png";
                string darkHoverPath = previewDarkPath.EndsWith(".dark.png")
                    ? previewDarkPath.Substring(0, previewDarkPath.Length - 9) + ".dark-hover.png"
                    : previewDarkPath + ".hover.png";
                RenderArrowPreview(darkIdlePath, layer, true);

                layer.ApplyFadeImmediateForTest(1.0, false);
                if (tint.Opacity > 0.08 || layer.CurrentTextAlpha < 45 || layer.CurrentTextAlpha > 68)
                {
                    throw new InvalidOperationException("Hover fade over dark background did not reach light ghost alpha.");
                }
                using (Bitmap darkGhostBmp = layer.RenderText())
                {
                    int midX = darkGhostBmp.Width / 2;
                    bool hasTopBorder = false;
                    for (int y = 0; y <= 3 && y < darkGhostBmp.Height; y++)
                    {
                        if (darkGhostBmp.GetPixel(midX, y).A >= 40)
                        {
                            hasTopBorder = true;
                            break;
                        }
                    }
                    if (!hasTopBorder || darkGhostBmp.GetPixel(0, 0).A != 0)
                    {
                        throw new InvalidOperationException("Hovered dark-background overlay did not render a silver rounded border.");
                    }
                }
                RenderArrowPreview(darkHoverPath, layer, true);
                layer.ApplyFadeImmediateForTest(0.0, false);

                // Also verify explicit light-on-dark glass contrast style persistence
                first.ChangeOverlayContrast("light");
                Application.DoEvents();
                if (layer.ContrastMode != "light" || !layer.IsDarkBackground || !layer.UsesDarkGlassIdle || tint.BackColor == first.BackColor)
                {
                    throw new InvalidOperationException("Overlay contrast mode did not switch to fixed dark glass.");
                }
                using (Bitmap darkBmp = layer.RenderText())
                {
                    int midX = darkBmp.Width / 2;
                    bool hasTopBorder = false;
                    for (int y = 0; y <= 3 && y < darkBmp.Height; y++)
                    {
                        if (darkBmp.GetPixel(midX, y).A >= 40)
                        {
                            hasTopBorder = true;
                            break;
                        }
                    }
                    if (!hasTopBorder || darkBmp.GetPixel(0, 0).A != 0)
                    {
                        throw new InvalidOperationException("Fixed dark glass overlay did not render a rounded glass border.");
                    }
                }
                RenderArrowPreview(previewDarkPath, layer, true);

                toggle.TriggerRestore();
                if (!first.Visible ||
                    layer.Visible ||
                    tint.Visible ||
                    toggle.Visible ||
                    first.TopMost ||
                    first.Data.tasks.Count != 3)
                {
                    throw new InvalidOperationException("Editor did not restore.");
                }
            }
        }
    }

    private static void DrawWithAlpha(Graphics g, Bitmap bmp, int destX, int destY, float alphaFactor)
    {
        if (alphaFactor >= 0.999f)
        {
            g.DrawImageUnscaled(bmp, destX, destY);
            return;
        }
        ColorMatrix cm = new ColorMatrix();
        cm.Matrix33 = Math.Max(0f, Math.Min(1f, alphaFactor));
        using (ImageAttributes ia = new ImageAttributes())
        {
            ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
            g.DrawImage(
                bmp,
                new Rectangle(destX, destY, bmp.Width, bmp.Height),
                0,
                0,
                bmp.Width,
                bmp.Height,
                GraphicsUnit.Pixel,
                ia);
        }
    }

    private static void RenderArrowPreview(string path, NoteOverlay layer, bool darkBackdrop)
    {
        int canvasWidth = Math.Max(460, 150 + layer.Width + 32);
        int canvasHeight = Math.Max(295, 62 + layer.Height + 32);
        int cardWidth = canvasWidth - 48;
        int cardHeight = canvasHeight - 44;
        using (Bitmap canvas = new Bitmap(canvasWidth, canvasHeight))
        using (Graphics g = Graphics.FromImage(canvas))
        using (Font titleFont = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold))
        using (Font bodyFont = new Font("Microsoft YaHei UI", 10f))
        using (SolidBrush tintBrush = new SolidBrush(Color.FromArgb((int)(255 * layer.Backdrop.Opacity), layer.Backdrop.BackColor)))
        using (Bitmap textBmp = layer.RenderText())
        using (Bitmap iconBmp = layer.Toggle.RenderIcon())
        {
            if (darkBackdrop)
            {
                g.Clear(Color.FromArgb(24, 26, 32));
                using (SolidBrush card = new SolidBrush(Color.FromArgb(34, 38, 46)))
                using (SolidBrush header = new SolidBrush(Color.FromArgb(44, 49, 60)))
                using (Pen codeLine = new Pen(Color.FromArgb(70, 78, 94)))
                {
                    g.FillRectangle(card, 24, 22, cardWidth, cardHeight);
                    g.FillRectangle(header, 24, 22, cardWidth, 38);
                    g.DrawString("Code Editor (Dark Theme)", titleFont, Brushes.Gainsboro, 40f, 30f);
                    g.DrawString("public class NoteOverlay : ClickThroughWindow", bodyFont, Brushes.Silver, 40f, 72f);
                    for (int i = 0; i < 4; i++)
                    {
                        g.DrawLine(codeLine, 41, 107 + 29 * i, cardWidth - 5 - 18 * i, 107 + 29 * i);
                    }
                }
            }
            else
            {
                g.Clear(Color.FromArgb(222, 228, 236));
                g.FillRectangle(Brushes.White, 24, 22, cardWidth, cardHeight);
                g.FillRectangle(Brushes.AliceBlue, 24, 22, cardWidth, 38);
                g.DrawString("学习资料", titleFont, Brushes.DarkSlateGray, 40f, 30f);
                g.DrawString("无机材料科学基础", bodyFont, Brushes.SlateGray, 40f, 72f);
                for (int i = 0; i < 4; i++)
                {
                    g.DrawLine(Pens.Gainsboro, 41, 107 + 29 * i, cardWidth - 5 - 18 * i, 107 + 29 * i);
                }
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cornerR = UiTheme.GetVisualCornerRadius(layer.DpiScale);
            using (GraphicsPath tintPath = UiTheme.CreateRoundedRect(150f, 62f, layer.Width, layer.Height, cornerR))
            {
                g.FillPath(tintBrush, tintPath);
            }
            DrawWithAlpha(g, textBmp, 150, 62, layer.CurrentTextAlpha / 255f);
            DrawWithAlpha(g, iconBmp, 150 + layer.Toggle.Left - layer.Left, 62 + layer.Toggle.Top - layer.Top, layer.Toggle.CurrentPresentedOpacity / 255f);
            canvas.Save(path, ImageFormat.Png);
        }
    }

    private static Button FindButton(Paper paper, string name)
    {
        return (Button)paper.Controls.Find(name, true)[0];
    }

    private static void RenderPreview(string path, Paper pinned, Paper unpinned)
    {
        using (Bitmap bmpPinned = new Bitmap(pinned.Width, pinned.Height))
        using (Bitmap bmpUnpinned = new Bitmap(unpinned.Width, unpinned.Height))
        using (Bitmap canvas = new Bitmap(bmpPinned.Width + bmpUnpinned.Width + 108, Math.Max(bmpPinned.Height, bmpUnpinned.Height) + 76))
        using (Graphics g = Graphics.FromImage(canvas))
        {
            pinned.DrawToBitmap(bmpPinned, new Rectangle(Point.Empty, bmpPinned.Size));
            unpinned.DrawToBitmap(bmpUnpinned, new Rectangle(Point.Empty, bmpUnpinned.Size));
            g.Clear(Color.FromArgb(231, 234, 240));
            g.DrawImageUnscaled(bmpUnpinned, 36, 38);
            g.DrawImageUnscaled(bmpPinned, bmpUnpinned.Width + 72, 38);
            canvas.Save(path, ImageFormat.Png);
        }
    }

    private static void VerifyHistoryWindow(string dataPath, string previewPath)
    {
        CleanupTestArtifacts(dataPath);
        NotesStore store = new NotesStore(dataPath);
        string initJson = "["
            + "{\"id\":\"note-open-1\",\"color\":\"#fdfbd4\",\"x\":80,\"y\":80,\"tasks\":[{\"text\":\"原始任务内容\",\"done\":false},{\"text\":\"已完成任务\",\"done\":true}]},"
            + "{\"id\":\"note-closed-a\",\"color\":\"#b5ead7\",\"x\":120,\"y\":120,\"closed\":true,\"tasks\":[{\"text\":\"已关闭便签A\",\"done\":false}]},"
            + "{\"id\":\"note-closed-b\",\"color\":\"#ffdac1\",\"x\":160,\"y\":160,\"closed\":true,\"tasks\":[{\"text\":\"已关闭便签B\",\"done\":true}]}"
            + "]";
        store.Save(store.Parse(initJson));

        using (DesktopNotes app = new DesktopNotes(store, null, true))
        {
            app.ArchiveNow();
            Paper openPaper = app.Papers[0];
            openPaper.Recolor(DesktopNotes.Colors[4]);
            openPaper.AddTask().Text = "后续新增修改";
            app.Save();
            System.Threading.Thread.Sleep(30);
            app.ArchiveNow();

            List<ArchiveSnapshotInfo> snapshots = store.ListSnapshots();
            if (snapshots.Count < 2)
            {
                throw new InvalidOperationException("History snapshots were not listed.");
            }
            ArchiveSnapshotInfo olderSnapshot = snapshots[snapshots.Count - 1];
            List<Note> olderNotes = store.ReadSnapshot(olderSnapshot.FilePath);
            Note snapOpenNote = olderNotes[0];

            string formatted = NotesStore.FormatPlainText(snapOpenNote);
            if (!formatted.Contains("- [ ] 原始任务内容") || !formatted.Contains("- [x] 已完成任务"))
            {
                throw new InvalidOperationException("FormatPlainText output mismatch.");
            }

            List<Note> closedBefore = app.GetClosedNotes();
            if (closedBefore.Count != 2)
            {
                throw new InvalidOperationException("Expected 2 closed notes.");
            }
            app.ReopenSingleNote(closedBefore[0]);
            List<Note> closedAfterOne = app.GetClosedNotes();
            if (closedAfterOne.Count != 1 || closedAfterOne[0].id != "note-closed-b")
            {
                throw new InvalidOperationException("Single note reopen did not keep the other closed note closed.");
            }

            int countBeforeAsNew = app.Papers.Count;
            Paper asNewPaper = app.RestoreNoteFromSnapshot(snapOpenNote, false);
            if (app.Papers.Count != countBeforeAsNew + 1 ||
                asNewPaper.Data.id == "note-open-1" ||
                openPaper.Data.color != DesktopNotes.Colors[4])
            {
                throw new InvalidOperationException("Restore as new note altered original note or failed to duplicate.");
            }

            Paper overwritten = app.RestoreNoteFromSnapshot(snapOpenNote, true);
            if (overwritten != openPaper ||
                openPaper.Data.color != "#fdfbd4" ||
                openPaper.Data.tasks.Count != 2 ||
                openPaper.Data.tasks[0].text != "原始任务内容")
            {
                throw new InvalidOperationException("Restore with overwrite did not update existing note.");
            }

            if (!app.DeleteNotePermanently(closedAfterOne[0]) || app.GetClosedNotes().Count != 0)
            {
                throw new InvalidOperationException("Permanent deletion of closed note failed.");
            }

            asNewPaper.ClosePaper();

            using (HistoryForm hf = new HistoryForm(app))
            {
                hf.RefreshData();
                if (hf.VisibleClosedCardCount != 1)
                {
                    throw new InvalidOperationException("HistoryForm closed tab card count mismatch.");
                }
                hf.SetSearchQuery("不存在的关键词_XYZ");
                if (hf.VisibleClosedCardCount != 0 || hf.VisibleSnapshotCount != 0)
                {
                    throw new InvalidOperationException("HistoryForm search filter did not hide non-matching items.");
                }
                hf.SetSearchQuery(string.Empty);
                if (hf.VisibleClosedCardCount != 1 || hf.VisibleSnapshotCount < 2)
                {
                    throw new InvalidOperationException("HistoryForm clearing search did not restore items.");
                }

                hf.Show();
                hf.SelectTab(1);
                Application.DoEvents();

                using (Bitmap bmp = new Bitmap(hf.Width, hf.Height))
                {
                    hf.DrawToBitmap(bmp, new Rectangle(Point.Empty, hf.Size));
                    bmp.Save(previewPath, ImageFormat.Png);
                }
                hf.AllowRealClose();
            }
        }
    }

    private static void VerifyTimerAndReminders(string dataPath, string reportPrefix)
    {
        CleanupTestArtifacts(dataPath);
        try
        {
            string settingsPath = new NotesStore(dataPath).SettingsFilePath;
            if (File.Exists(settingsPath))
            {
                File.Delete(settingsPath);
            }
        }
        catch
        {
        }

        // 1. Unit tests for NoteTimerController (countdown, stopwatch, pomodoro cycle)
        NoteTimerController tc = new NoteTimerController();
        tc.SetCountdownMinutes(1);
        tc.Start();
        TimerTickEvent lastEv = TimerTickEvent.None;
        for (int i = 0; i < 60; i++)
        {
            lastEv = tc.StepSecond();
        }
        if (lastEv != TimerTickEvent.CountdownFinished || tc.Running || tc.RemainingSeconds != 0)
        {
            throw new InvalidOperationException("Countdown timer did not finish at 0.");
        }
        tc.StartExtraCountdown(5);
        if (!tc.Running || tc.FormatClock() != "05:00")
        {
            throw new InvalidOperationException("StartExtraCountdown failed.");
        }

        tc.SetMode(NoteTimerController.ModeStopwatch);
        tc.Start();
        for (int i = 0; i < 65; i++)
        {
            tc.StepSecond();
        }
        if (tc.FormatClock() != "01:05")
        {
            throw new InvalidOperationException("Stopwatch elapsed formatting mismatch.");
        }
        tc.Reset();
        if (tc.Running || tc.FormatClock() != "00:00")
        {
            throw new InvalidOperationException("Stopwatch reset failed.");
        }

        tc.SetMode(NoteTimerController.ModePomodoro);
        tc.SetPomodoroConfig(1, 1);
        tc.Start();
        TimerTickEvent focusEv = TimerTickEvent.None;
        for (int i = 0; i < 60; i++)
        {
            focusEv = tc.StepSecond();
        }
        if (focusEv != TimerTickEvent.PomodoroFocusFinished ||
            !tc.IsPomodoroBreak ||
            !tc.Running ||
            tc.CompletedPomodoroCycles != 1 ||
            tc.FormatOverlayText() != Lang.T("休息 01:00", "Break 01:00"))
        {
            throw new InvalidOperationException("Pomodoro focus-to-break transition failed.");
        }

        TimerTickEvent breakEv = TimerTickEvent.None;
        for (int i = 0; i < 60; i++)
        {
            breakEv = tc.StepSecond();
        }
        if (breakEv != TimerTickEvent.PomodoroBreakFinished ||
            tc.IsPomodoroBreak ||
            !tc.Running ||
            tc.FormatOverlayText() != Lang.T("专注 01:00", "Focus 01:00"))
        {
            throw new InvalidOperationException("Pomodoro break-to-focus transition failed.");
        }
        tc.SkipPomodoroPhase();
        if (!tc.IsPomodoroBreak)
        {
            throw new InvalidOperationException("Pomodoro SkipPomodoroPhase failed.");
        }
        tc.Pause();

        // 2. Unit tests for repeat schedules (daily, weekdays Fri->Mon, weekly)
        DateTime thu = new DateTime(2026, 11, 26, 9, 0, 0);
        DateTime nextDaily = ReminderSchedule.ComputeNextOccurrence(thu, ReminderSchedule.RepeatDaily, thu.AddMinutes(5));
        if (nextDaily != thu.AddDays(1))
        {
            throw new InvalidOperationException("Daily next occurrence mismatch.");
        }
        DateTime fri = new DateTime(2026, 11, 27, 9, 0, 0);
        DateTime nextWeekday = ReminderSchedule.ComputeNextOccurrence(fri, ReminderSchedule.RepeatWeekdays, fri.AddMinutes(1));
        if (nextWeekday.DayOfWeek != DayOfWeek.Monday || nextWeekday != new DateTime(2026, 11, 30, 9, 0, 0))
        {
            throw new InvalidOperationException("Weekdays repeat did not skip weekend.");
        }
        DateTime nextWeekly = ReminderSchedule.ComputeNextOccurrence(thu, ReminderSchedule.RepeatWeekly, thu.AddMinutes(1));
        if (nextWeekly != thu.AddDays(7))
        {
            throw new InvalidOperationException("Weekly next occurrence mismatch.");
        }

        // 3. Integration tests: catch-up, completion suppression, snooze, mute persistence, timer bar + overlay previews
        DateTime baseNow = DateTime.Now;
        DateTime twoHoursAgo = baseNow.AddHours(-2);
        DateTime thirtyHoursAgo = baseNow.AddHours(-30);
        DateTime oneHourAgo = baseNow.AddHours(-1);
        DateTime futureTwoHours = baseNow.AddHours(2);

        NotesStore store = new NotesStore(dataPath);
        Note seed = new Note();
        seed.color = DesktopNotes.Colors[0];
        seed.x = 120;
        seed.y = 100;
        seed.timerVisible = true;
        seed.timerMode = NoteTimerController.ModePomodoro;
        seed.pomodoroFocusMinutes = 25;
        seed.pomodoroBreakMinutes = 5;
        seed.tasks = new List<TaskItem>
        {
            new TaskItem { text = "提交周报（2小时前到期）", done = false, remindAt = ReminderSchedule.FormatIso(twoHoursAgo), remindRepeat = ReminderSchedule.RepeatNone },
            new TaskItem { text = "每日站会（30小时前跨天）", done = false, remindAt = ReminderSchedule.FormatIso(thirtyHoursAgo), remindRepeat = ReminderSchedule.RepeatDaily },
            new TaskItem { text = "已完成待办（应静音屏蔽）", done = true, remindAt = ReminderSchedule.FormatIso(oneHourAgo), remindRepeat = ReminderSchedule.RepeatNone },
            new TaskItem { text = "准备下午评审材料", done = false, remindAt = ReminderSchedule.FormatIso(futureTwoHours), remindRepeat = ReminderSchedule.RepeatWeekdays }
        };
        NotesStore.EnsureMetadata(seed);
        store.Save(new List<Note> { seed });

        using (Form ownerWin = new Form())
        {
            ownerWin.StartPosition = FormStartPosition.Manual;
            ownerWin.Bounds = new Rectangle(40, 40, 200, 120);
            ownerWin.Show();
            ownerWin.Activate();
            Application.DoEvents();

            using (DesktopNotes app = new DesktopNotes(store, null, true))
            {
                Paper paper = app.Papers[0];
                if (!paper.TimerController.Mode.Equals(NoteTimerController.ModePomodoro) ||
                    !paper.Data.timerVisible)
                {
                    throw new InvalidOperationException("Timer state did not restore from saved note.");
                }

                // Step timer once so preview shows live timer value
                paper.TimerController.Start();
                paper.TimerController.StepSecond();
                paper.TimerController.Pause();
                paper.RefreshTimerUi();
                Application.DoEvents();

                // Verify reminder badge height and non-scrolling layout when timer bar is expanded
                Panel tasksHost = null;
                for (int rIdx = 0; rIdx < 4; rIdx++)
                {
                    Control rowCtrl = FindTaskRowPanel(paper, rIdx);
                    tasksHost = rowCtrl.Parent as Panel;
                    Label badgeCtrl = rowCtrl.Controls[4] as Label;
                    if (badgeCtrl == null || string.IsNullOrEmpty(badgeCtrl.Text) || badgeCtrl.Height <= 0)
                    {
                        throw new InvalidOperationException("Reminder badge was not laid out with visible height.");
                    }
                }
                if (tasksHost == null || tasksHost.VerticalScroll.Visible)
                {
                    throw new InvalidOperationException("Paper with timer bar and 4 reminder tasks should fit without unexpected scrollbar.");
                }

                // Save normal note preview with expanded timer bar & reminder badges
                using (Bitmap normalBmp = new Bitmap(paper.Width, paper.Height))
                using (Bitmap canvas = new Bitmap(paper.Width + 64, paper.Height + 64))
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    paper.DrawToBitmap(normalBmp, new Rectangle(Point.Empty, paper.Size));
                    g.Clear(Color.FromArgb(231, 234, 240));
                    g.DrawImageUnscaled(normalBmp, 32, 32);
                    canvas.Save(reportPrefix + ".timer-normal.png", ImageFormat.Png);
                }

                // Trigger startup catchup check
                IntPtr fgBeforeToast = NoteOverlay.GetForegroundWindow();
                int fired = app.CheckRemindersAt(baseNow, true);
                Application.DoEvents();
                if (fired != 1 || app.ActiveToasts.Count != 1)
                {
                    throw new InvalidOperationException("Startup catch-up expected exactly 1 toast.");
                }
                ReminderToastForm toast = app.ActiveToasts[0];
                if (NoteOverlay.GetForegroundWindow() == toast.Handle)
                {
                    throw new InvalidOperationException("Reminder toast stole foreground focus.");
                }
                using (Bitmap toastBmp = toast.RenderToBitmap())
                using (Bitmap toastCanvas = new Bitmap(toastBmp.Width + 48, toastBmp.Height + 48))
                using (Graphics tg = Graphics.FromImage(toastCanvas))
                {
                    tg.Clear(Color.FromArgb(30, 34, 42));
                    tg.DrawImageUnscaled(toastBmp, 24, 24);
                    toastCanvas.Save(reportPrefix + ".toast.png", ImageFormat.Png);
                }
                toast.Close();
                Application.DoEvents();

                // Verify second check does not duplicate
                if (app.CheckRemindersAt(baseNow, false) != 0)
                {
                    throw new InvalidOperationException("Duplicate reminder fired.");
                }

                // Verify >24h daily task rolled forward into future
                DateTime rolled;
                if (!ReminderSchedule.TryParseIso(paper.Data.tasks[1].remindAt, out rolled) || rolled <= baseNow)
                {
                    throw new InvalidOperationException("Overdue recurring task did not silently roll forward.");
                }

                // Verify snooze +5m triggers later
                DateTime snoozeAt = baseNow.AddMinutes(5);
                app.SnoozeTaskReminder(paper.Data, paper.Data.tasks[0], snoozeAt);
                if (app.CheckRemindersAt(snoozeAt.AddSeconds(-1), false) != 0)
                {
                    throw new InvalidOperationException("Snoozed reminder fired too early.");
                }
                if (app.CheckRemindersAt(snoozeAt, false) != 1)
                {
                    throw new InvalidOperationException("Snoozed reminder did not fire at snooze time.");
                }
                while (app.ActiveToasts.Count > 0)
                {
                    app.ActiveToasts[0].Close();
                }

                // Verify MarkTaskDone updates checkbox & task
                paper.MarkTaskDone(paper.Data.tasks[3]);
                if (!paper.Data.tasks[3].done)
                {
                    throw new InvalidOperationException("MarkTaskDone did not mark task done.");
                }

                // Verify mute setting persistence
                app.ToggleMuteReminders();
                if (!app.RemindersMuted || !store.ReadSettings().muteReminders)
                {
                    throw new InvalidOperationException("Mute reminder setting did not persist.");
                }

                // Reset task[0] back to overdue so overlay previews demonstrate overdue red + daily blue + done gray badges together
                paper.Data.tasks[0].remindAt = ReminderSchedule.FormatIso(twoHoursAgo);
                paper.RefreshTaskReminderUi(paper.Data.tasks[0]);

                // Verify transparent overlay with timer readout + task reminder badges (light & dark)
                paper.ChangeOverlayContrast("force-dark");
                paper.SetClickThrough(true);
                Application.DoEvents();
                RenderArrowPreview(reportPrefix + ".timer-overlay-light.png", paper.Overlay, false);

                paper.ChangeOverlayContrast("light");
                Application.DoEvents();
                RenderArrowPreview(reportPrefix + ".timer-overlay-dark.png", paper.Overlay, true);
                paper.SetClickThrough(false);
            }
        }
    }

    private static void VerifyV29Polish(string dataPath, string reportPrefix)
    {
        CleanupTestArtifacts(dataPath);
        string logDir = Path.Combine(Path.GetDirectoryName(dataPath), "test-logs");
        try
        {
            if (Directory.Exists(logDir))
            {
                Directory.Delete(logDir, true);
            }
        }
        catch
        {
        }

        // 1. Verify AppLogger writes UTF-8 crash log cleanly
        string logFile = AppLogger.LogException("VerifyContext", new InvalidOperationException("模拟异常"), logDir);
        if (string.IsNullOrEmpty(logFile) || !File.Exists(logFile))
        {
            throw new InvalidOperationException("AppLogger did not write log file.");
        }
        string logText = File.ReadAllText(logFile, Encoding.UTF8);
        if (!logText.Contains("VerifyContext") || !logText.Contains("模拟异常"))
        {
            throw new InvalidOperationException("AppLogger content mismatch.");
        }

        // 2. Verify GlobalHotkeyWindow.FormatHotkey
        string hkText = GlobalHotkeyWindow.FormatHotkey(
            GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_SHIFT,
            Keys.S);
        if (hkText != "Ctrl+Shift+S")
        {
            throw new InvalidOperationException("FormatHotkey output mismatch: " + hkText);
        }

        // 3. Verify 2-arg NotesStore with separated settings.json + customDataDir persistence
        string isolatedSettingsPath = dataPath + ".settings.json";
        try
        {
            if (File.Exists(isolatedSettingsPath)) File.Delete(isolatedSettingsPath);
        }
        catch
        {
        }
        NotesStore store = new NotesStore(dataPath, isolatedSettingsPath);
        Note initNote = new Note();
        initNote.color = DesktopNotes.Colors[0];
        initNote.x = 120;
        initNote.y = 120;
        initNote.tasks = new List<TaskItem>
        {
            new TaskItem { text = "第一项任务", done = false, remindAt = ReminderSchedule.FormatIso(DateTime.Now.AddHours(3)), remindRepeat = ReminderSchedule.RepeatDaily },
            new TaskItem { text = "第二项任务", done = false },
            new TaskItem { text = "第三项任务", done = false }
        };
        NotesStore.EnsureMetadata(initNote);
        store.Save(new List<Note> { initNote });

        using (DesktopNotes app = new DesktopNotes(store, null, true))
        {
            Paper p = app.Papers[0];

            // Verify deleting a non-empty task triggers undoBar and UndoLastTaskDelete restores it in-place with reminder metadata
            p.DeleteTaskAt(1);
            if (!p.UndoBarActive || p.Data.tasks.Count != 2)
            {
                throw new InvalidOperationException("Deleting non-empty task did not activate undo bar.");
            }
            Application.DoEvents();
            using (Bitmap undoBmp = new Bitmap(p.Width, p.Height))
            using (Bitmap canvas = new Bitmap(p.Width + 64, p.Height + 64))
            using (Graphics g = Graphics.FromImage(canvas))
            {
                p.DrawToBitmap(undoBmp, new Rectangle(Point.Empty, p.Size));
                g.Clear(Color.FromArgb(231, 234, 240));
                g.DrawImageUnscaled(undoBmp, 32, 32);
                canvas.Save(reportPrefix + ".undo.png", ImageFormat.Png);
            }

            if (!p.UndoLastTaskDelete() ||
                p.UndoBarActive ||
                p.Data.tasks.Count != 3 ||
                p.Data.tasks[1].text != "第二项任务")
            {
                throw new InvalidOperationException("UndoLastTaskDelete did not restore task in original position.");
            }

            // Verify blank task LostFocus cleanup does NOT trigger undo bar
            TextBox blankEdit = p.AddTask();
            blankEdit.Focus();
            Application.DoEvents();
            blankEdit.Text = "   ";
            p.ActiveControl = null;
            Application.DoEvents();
            if (p.UndoBarActive || p.Data.tasks.Count != 3)
            {
                throw new InvalidOperationException("Clearing blank task unexpectedly triggered undo bar.");
            }

            // Verify task reordering via MoveTask
            if (!p.MoveTask(p.Data.tasks[0], 2) ||
                p.Data.tasks[2].text != "第一项任务" ||
                p.Data.tasks[0].text != "第二项任务")
            {
                throw new InvalidOperationException("MoveTask did not reorder tasks as expected.");
            }
            app.Save();

            // Verify EnsureAllPapersOnScreen pulls off-screen notes back into working area
            p.Data.x = 50000;
            p.Data.y = 50000;
            p.Location = new Point(50000, 50000);
            app.EnsureAllPapersOnScreen();
            Rectangle wa = Screen.FromControl(p).WorkingArea;
            if (!wa.Contains(p.Location) || p.Right > wa.Right || p.Bottom > wa.Bottom)
            {
                throw new InvalidOperationException("EnsureAllPapersOnScreen did not clamp off-screen paper back into screen.");
            }

            // Verify ApplySettings persists extended settings & render SettingsForm preview
            bool hkOk;
            app.ApplySettings(
                true,
                false,
                DesktopNotes.Colors[3],
                "Microsoft YaHei",
                true,
                (int)(GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_SHIFT),
                (int)Keys.S,
                @"D:\Sync\StickyNotes",
                out hkOk);

            AppSettings reloadedSettings = store.ReadSettings();
            if (!reloadedSettings.muteReminders ||
                !reloadedSettings.hoverFadeDisabled ||
                reloadedSettings.defaultColor != DesktopNotes.Colors[3] ||
                reloadedSettings.defaultFontFamily != "Microsoft YaHei" ||
                reloadedSettings.hotkeyModifiers != (int)(GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_SHIFT) ||
                reloadedSettings.hotkeyKey != (int)Keys.S ||
                reloadedSettings.customDataDir != @"D:\Sync\StickyNotes")
            {
                throw new InvalidOperationException("Extended AppSettings failed persistence check.");
            }

            // Re-enable hover auto-fade so the settings preview reflects default behavior
            app.ApplySettings(
                true,
                true,
                DesktopNotes.Colors[3],
                "Microsoft YaHei",
                true,
                (int)(GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_SHIFT),
                (int)Keys.S,
                @"D:\Sync\StickyNotes",
                out hkOk);

            using (SettingsForm sf = new SettingsForm(app, true))
            {
                sf.Show();
                Application.DoEvents();
                using (Bitmap sfBmp = sf.RenderToBitmap())
                {
                    sfBmp.Save(reportPrefix + ".settings.png", ImageFormat.Png);
                }
            }
        }

        // Verify reordered task order survived disk reload
        using (DesktopNotes appReloaded = new DesktopNotes(store, null, true))
        {
            Note loaded = appReloaded.Papers[0].Data;
            if (loaded.tasks.Count != 3 ||
                loaded.tasks[0].text != "第二项任务" ||
                loaded.tasks[2].text != "第一项任务" ||
                loaded.tasks[2].remindRepeat != ReminderSchedule.RepeatDaily)
            {
                throw new InvalidOperationException("Reordered task order did not persist across restart.");
            }
        }
    }

    private static void VerifyV210Theme(string reportPrefix)
    {
        // Verify adaptive checkbox accent colors map uniquely per built-in color
        HashSet<int> argbs = new HashSet<int>();
        for (int i = 0; i < DesktopNotes.Colors.Length; i++)
        {
            Color paperClr = ColorTranslator.FromHtml(DesktopNotes.Colors[i]);
            Color accent = UiTheme.GetNoteCheckAccent(DesktopNotes.Colors[i], paperClr);
            if (!argbs.Add(accent.ToArgb()))
            {
                throw new InvalidOperationException("Expected distinct adaptive check accent for each color.");
            }
        }

        float scale = DpiHelper.GetDpiForControl(null) / 96f;
        List<ToastActionItem> toastActs = new List<ToastActionItem>();
        toastActs.Add(new ToastActionItem { Text = "知道了", Primary = false, Handler = null });
        toastActs.Add(new ToastActionItem { Text = "稍后 5 分钟", Primary = false, Handler = null });
        toastActs.Add(new ToastActionItem { Text = "标记完成", Primary = true, Handler = null });

        // Render both light & dark toast previews (show first so all child controls handle & paint)
        using (ReminderToastForm lightToast = new ReminderToastForm(
            "定时提醒",
            "21:30 · 每天",
            "准备下周例会汇报材料并更新进度",
            Color.FromArgb(62, 108, 176),
            toastActs,
            scale,
            false))
        {
            lightToast.Location = new Point(120, 120);
            lightToast.Show();
            Application.DoEvents();
            using (Bitmap lb = lightToast.RenderToBitmap())
            using (Bitmap lc = new Bitmap(lb.Width + 48, lb.Height + 48))
            using (Graphics lg = Graphics.FromImage(lc))
            {
                if (lightToast.IsDarkTheme)
                {
                    throw new InvalidOperationException("Expected light theme toast.");
                }
                lg.Clear(Color.FromArgb(238, 241, 246));
                lg.DrawImageUnscaled(lb, 24, 24);
                lc.Save(reportPrefix + ".toast-light.png", ImageFormat.Png);
            }
            lightToast.Close();
        }

        using (ReminderToastForm darkToast = new ReminderToastForm(
            "定时提醒",
            "21:30 · 每天",
            "准备下周例会汇报材料并更新进度",
            Color.FromArgb(62, 108, 176),
            toastActs,
            scale,
            true))
        {
            darkToast.Location = new Point(120, 320);
            darkToast.Show();
            Application.DoEvents();
            using (Bitmap db = darkToast.RenderToBitmap())
            using (Bitmap dc = new Bitmap(db.Width + 48, db.Height + 48))
            using (Graphics dg = Graphics.FromImage(dc))
            {
                if (!darkToast.IsDarkTheme)
                {
                    throw new InvalidOperationException("Expected dark theme toast.");
                }
                dg.Clear(Color.FromArgb(26, 29, 36));
                dg.DrawImageUnscaled(db, 24, 24);
                dc.Save(reportPrefix + ".toast-dark.png", ImageFormat.Png);
            }
            darkToast.Close();
        }

        // Render updated ReminderDialog with non-wrapping "明早 09:00"
        TaskItem sampleTask = new TaskItem();
        sampleTask.text = "准备下午评审材料并发送会议纪要";
        sampleTask.remindAt = ReminderSchedule.FormatIso(DateTime.Now.AddMinutes(45));
        sampleTask.remindRepeat = ReminderSchedule.RepeatWeekdays;
        using (ReminderDialog dlg = new ReminderDialog(sampleTask, scale))
        {
            dlg.StartPosition = FormStartPosition.Manual;
            dlg.Location = new Point(120, 120);
            dlg.Show();
            Application.DoEvents();
            using (Bitmap rb = new Bitmap(dlg.Width, dlg.Height))
            {
                dlg.DrawToBitmap(rb, new Rectangle(Point.Empty, dlg.Size));
                rb.Save(reportPrefix + ".reminder-dlg.png", ImageFormat.Png);
            }
        }
    }

    private static void VerifyProductivityFeatures(string dataPath, string reportPrefix)
    {
        CleanupTestArtifacts(dataPath);
        NotesStore store = new NotesStore(dataPath);
        Note seed = new Note();
        seed.color = DesktopNotes.Colors[3];
        seed.x = 120;
        seed.y = 120;
        seed.tasks = new List<TaskItem>
        {
            new TaskItem
            {
                text = "已完成任务A",
                done = true,
                remindAt = ReminderSchedule.FormatIso(DateTime.Now.AddHours(2)),
                remindRepeat = ReminderSchedule.RepeatDaily
            },
            new TaskItem { text = "未完成任务B", done = false },
            new TaskItem { text = "已完成任务C", done = true },
            new TaskItem { text = "未完成任务D", done = false }
        };
        NotesStore.EnsureMetadata(seed);
        store.Save(new List<Note> { seed });

        using (DesktopNotes app1 = new DesktopNotes(store, null, true))
        {
            Paper p1 = app1.Papers[0];
            if (p1.IsTitleLabelVisible)
            {
                throw new InvalidOperationException("Untitled note should keep title label hidden.");
            }
            p1.SetTitle("今日工作");
            if (!p1.IsTitleLabelVisible || p1.TitleDisplayText != "今日工作")
            {
                throw new InvalidOperationException("Setting note title did not show title label.");
            }
            p1.SetTitle("   ");
            if (p1.IsTitleLabelVisible || p1.Data.title != null)
            {
                throw new InvalidOperationException("Clearing note title did not hide title label.");
            }
            p1.SetTitle("今日工作");
        }

        using (DesktopNotes app2 = new DesktopNotes(store, null, true))
        {
            Paper p2 = app2.Papers[0];
            if (p2.Data.title != "今日工作" || !p2.IsTitleLabelVisible)
            {
                throw new InvalidOperationException("Note title did not persist across reload.");
            }
            p2.Show();
            Application.DoEvents();
            using (Bitmap tb = new Bitmap(p2.Width, p2.Height))
            using (Bitmap tc = new Bitmap(p2.Width + 64, p2.Height + 64))
            using (Graphics tg = Graphics.FromImage(tc))
            {
                p2.DrawToBitmap(tb, new Rectangle(Point.Empty, p2.Size));
                tg.Clear(Color.FromArgb(231, 234, 240));
                tg.DrawImageUnscaled(tb, 32, 32);
                tc.Save(reportPrefix + ".titled.png", ImageFormat.Png);
            }

            // 1. Sort done tasks to bottom
            if (!p2.SortDoneTasksToBottom())
            {
                throw new InvalidOperationException("SortDoneTasksToBottom returned false unexpectedly.");
            }
            if (p2.Data.tasks[0].text != "未完成任务B" ||
                p2.Data.tasks[1].text != "未完成任务D" ||
                p2.Data.tasks[2].text != "已完成任务A" ||
                p2.Data.tasks[3].text != "已完成任务C")
            {
                throw new InvalidOperationException("SortDoneTasksToBottom produced unexpected order.");
            }

            // 2. Collapse to strip & collapsed transparent overlay preview
            p2.SetCollapsed(true);
            Application.DoEvents();
            if (p2.Height > DpiHelper.Scale(52, p2.CurrentDpiScale) ||
                !p2.TitleDisplayText.Contains("今日工作") ||
                !p2.TitleDisplayText.Contains("2/4"))
            {
                throw new InvalidOperationException("Collapsed note did not shrink into summary strip.");
            }
            using (Bitmap cb = new Bitmap(p2.Width, p2.Height))
            using (Bitmap cc = new Bitmap(p2.Width + 64, p2.Height + 64))
            using (Graphics cg = Graphics.FromImage(cc))
            {
                p2.DrawToBitmap(cb, new Rectangle(Point.Empty, p2.Size));
                cg.Clear(Color.FromArgb(231, 234, 240));
                cg.DrawImageUnscaled(cb, 32, 32);
                cc.Save(reportPrefix + ".collapsed.png", ImageFormat.Png);
            }

            p2.SetClickThrough(true);
            p2.Overlay.SetHoverOverrideForTest(0);
            Application.DoEvents();
            RenderArrowPreview(reportPrefix + ".collapsed-overlay.png", p2.Overlay, false);
            p2.SetClickThrough(false);

            p2.SetCollapsed(false);
            Application.DoEvents();
            if (p2.Height < DpiHelper.Scale(120, p2.CurrentDpiScale))
            {
                throw new InvalidOperationException("Expanding collapsed note did not restore full height.");
            }

            // 3. Batch clear completed + batch undo restore in-place with reminder metadata
            int cleared = p2.ClearCompletedTasks();
            if (cleared != 2 || p2.Data.tasks.Count != 2 || !p2.UndoBarActive)
            {
                throw new InvalidOperationException("ClearCompletedTasks did not remove done items cleanly with undo bar.");
            }
            if (!p2.UndoLastTaskDelete() ||
                p2.Data.tasks.Count != 4 ||
                p2.Data.tasks[0].text != "未完成任务B" ||
                p2.Data.tasks[1].text != "未完成任务D" ||
                p2.Data.tasks[2].text != "已完成任务A" ||
                p2.Data.tasks[2].remindRepeat != ReminderSchedule.RepeatDaily ||
                p2.Data.tasks[3].text != "已完成任务C")
            {
                throw new InvalidOperationException("Batch undo did not restore cleared completed tasks with metadata.");
            }

            // 4. Markdown checklist formatting check
            string expectedMd =
                "# 今日工作\r\n" +
                "- [ ] 未完成任务B\r\n" +
                "- [ ] 未完成任务D\r\n" +
                "- [x] 已完成任务A\r\n" +
                "- [x] 已完成任务C";
            string actualMd = p2.FormatAsMarkdownChecklist();
            if (actualMd != expectedMd)
            {
                throw new InvalidOperationException("FormatAsMarkdownChecklist mismatch: " + actualMd);
            }
        }
    }

    private static void VerifyBilingualEnglish(string dataPath, string reportPrefix)
    {
        CleanupTestArtifacts(dataPath);
        string settingsPath = dataPath + ".settings.json";
        try
        {
            if (File.Exists(settingsPath)) File.Delete(settingsPath);
        }
        catch
        {
        }

        try
        {
            Lang.SetPreference(Lang.ModeEn);
            if (!Lang.IsEnglish)
            {
                throw new InvalidOperationException("Lang did not switch to English.");
            }
            Lang.SetPreference(Lang.ModeZh);
            if (Lang.IsEnglish)
            {
                throw new InvalidOperationException("Lang did not switch to Chinese.");
            }

            NotesStore store = new NotesStore(dataPath, settingsPath);
            AppSettings enSettings = store.ReadSettings();
            enSettings.language = Lang.ModeEn;
            enSettings.muteReminders = true;
            store.SaveSettings(enSettings);

            Note openNote = new Note();
            openNote.title = "Today's Tasks";
            openNote.color = DesktopNotes.Colors[3];
            openNote.x = 120;
            openNote.y = 120;
            openNote.timerVisible = true;
            openNote.timerMode = NoteTimerController.ModePomodoro;
            openNote.pomodoroFocusMinutes = 25;
            openNote.pomodoroBreakMinutes = 5;
            openNote.tasks = new List<TaskItem>
            {
                new TaskItem
                {
                    text = "Finish weekly report",
                    done = false,
                    remindAt = ReminderSchedule.FormatIso(DateTime.Now.AddHours(2)),
                    remindRepeat = ReminderSchedule.RepeatDaily
                },
                new TaskItem
                {
                    text = "Review pull requests",
                    done = false,
                    remindAt = ReminderSchedule.FormatIso(DateTime.Now.AddHours(-1)),
                    remindRepeat = ReminderSchedule.RepeatNone
                },
                new TaskItem
                {
                    text = "Send meeting notes",
                    done = true
                }
            };
            NotesStore.EnsureMetadata(openNote);

            Note closedNote = new Note();
            closedNote.title = "Reading List";
            closedNote.color = DesktopNotes.Colors[1];
            closedNote.x = 160;
            closedNote.y = 160;
            closedNote.closed = true;
            closedNote.tasks = new List<TaskItem>
            {
                new TaskItem { text = "Clean Architecture", done = false }
            };
            NotesStore.EnsureMetadata(closedNote);

            store.Save(new List<Note> { openNote, closedNote });

            using (DesktopNotes app = new DesktopNotes(store, null, true))
            {
                if (!Lang.IsEnglish || app.Papers.Count != 1)
                {
                    throw new InvalidOperationException("English DesktopNotes did not initialize cleanly.");
                }
                Paper p = app.Papers[0];
                if (p.Text != "AirSlip" || p.TimerController.FormatModeLabel() != "Pomo")
                {
                    throw new InvalidOperationException("Paper English localization mismatch.");
                }

                p.TimerController.Start();
                p.TimerController.StepSecond();
                p.TimerController.Pause();
                p.RefreshTimerUi();
                Application.DoEvents();

                if (p.ClearCompletedTasks() != 1 || !p.UndoBarActive)
                {
                    throw new InvalidOperationException("English ClearCompletedTasks failed.");
                }
                Application.DoEvents();
                using (Bitmap nb = new Bitmap(p.Width, p.Height))
                using (Bitmap nc = new Bitmap(p.Width + 64, p.Height + 64))
                using (Graphics ng = Graphics.FromImage(nc))
                {
                    p.DrawToBitmap(nb, new Rectangle(Point.Empty, p.Size));
                    ng.Clear(Color.FromArgb(231, 234, 240));
                    ng.DrawImageUnscaled(nb, 32, 32);
                    nc.Save(reportPrefix + ".en-note.png", ImageFormat.Png);
                }
                p.UndoLastTaskDelete();

                // Collapsed English strip
                p.SetCollapsed(true);
                Application.DoEvents();
                if (!p.TitleDisplayText.Contains("Today's Tasks") || !p.TitleDisplayText.Contains("1/3"))
                {
                    throw new InvalidOperationException("English collapsed summary mismatch: " + p.TitleDisplayText);
                }
                using (Bitmap cb = new Bitmap(p.Width, p.Height))
                using (Bitmap cc = new Bitmap(p.Width + 64, p.Height + 64))
                using (Graphics cg = Graphics.FromImage(cc))
                {
                    p.DrawToBitmap(cb, new Rectangle(Point.Empty, p.Size));
                    cg.Clear(Color.FromArgb(231, 234, 240));
                    cg.DrawImageUnscaled(cb, 32, 32);
                    cc.Save(reportPrefix + ".en-collapsed.png", ImageFormat.Png);
                }
                p.SetCollapsed(false);

                // Verify live language switch Zh <-> En
                app.ChangeLanguagePreference(Lang.ModeZh);
                if (Lang.IsEnglish || p.Text != "浮笺 · AirSlip")
                {
                    throw new InvalidOperationException("Live switch to Chinese failed.");
                }
                app.ChangeLanguagePreference(Lang.ModeEn);
                if (!Lang.IsEnglish || p.Text != "AirSlip")
                {
                    throw new InvalidOperationException("Live switch back to English failed.");
                }

                // English SettingsForm preview
                using (SettingsForm sf = new SettingsForm(app, true))
                {
                    sf.Show();
                    Application.DoEvents();
                    using (Bitmap sb = sf.RenderToBitmap())
                    {
                        sb.Save(reportPrefix + ".en-settings.png", ImageFormat.Png);
                    }
                }

                // English HistoryForm preview
                app.ArchiveNow();
                using (HistoryForm hf = new HistoryForm(app))
                {
                    hf.RefreshData();
                    hf.Show();
                    Application.DoEvents();
                    using (Bitmap hb = new Bitmap(hf.Width, hf.Height))
                    {
                        hf.DrawToBitmap(hb, new Rectangle(Point.Empty, hf.Size));
                        hb.Save(reportPrefix + ".en-history.png", ImageFormat.Png);
                    }
                    hf.AllowRealClose();
                }

                // English ReminderDialog preview
                float scale = p.CurrentDpiScale;
                using (ReminderDialog rd = new ReminderDialog(p.Data.tasks[0], scale))
                {
                    rd.StartPosition = FormStartPosition.Manual;
                    rd.Location = new Point(120, 120);
                    rd.Show();
                    Application.DoEvents();
                    using (Bitmap rb = new Bitmap(rd.Width, rd.Height))
                    {
                        rd.DrawToBitmap(rb, new Rectangle(Point.Empty, rd.Size));
                        rb.Save(reportPrefix + ".en-reminder-dlg.png", ImageFormat.Png);
                    }
                }

                // English Light & Dark ReminderToastForm previews
                List<ToastActionItem> acts = new List<ToastActionItem>();
                acts.Add(new ToastActionItem { Text = "Got it", Primary = false, Handler = null });
                acts.Add(new ToastActionItem { Text = "Snooze 5m", Primary = false, Handler = null });
                acts.Add(new ToastActionItem { Text = "Mark Done", Primary = true, Handler = null });

                using (ReminderToastForm lt = new ReminderToastForm(
                    "Reminder",
                    "09:00 · Daily",
                    "Finish weekly report and share notes",
                    Color.FromArgb(62, 108, 176),
                    acts,
                    scale,
                    false))
                {
                    lt.Location = new Point(120, 120);
                    lt.Show();
                    Application.DoEvents();
                    using (Bitmap lb = lt.RenderToBitmap())
                    using (Bitmap lc = new Bitmap(lb.Width + 48, lb.Height + 48))
                    using (Graphics lg = Graphics.FromImage(lc))
                    {
                        lg.Clear(Color.FromArgb(238, 241, 246));
                        lg.DrawImageUnscaled(lb, 24, 24);
                        lc.Save(reportPrefix + ".en-toast-light.png", ImageFormat.Png);
                    }
                    lt.Close();
                }

                using (ReminderToastForm dt = new ReminderToastForm(
                    "Reminder",
                    "09:00 · Daily",
                    "Finish weekly report and share notes",
                    Color.FromArgb(62, 108, 176),
                    acts,
                    scale,
                    true))
                {
                    dt.Location = new Point(120, 320);
                    dt.Show();
                    Application.DoEvents();
                    using (Bitmap db = dt.RenderToBitmap())
                    using (Bitmap dc = new Bitmap(db.Width + 48, db.Height + 48))
                    using (Graphics dg = Graphics.FromImage(dc))
                    {
                        dg.Clear(Color.FromArgb(26, 29, 36));
                        dg.DrawImageUnscaled(db, 24, 24);
                        dc.Save(reportPrefix + ".en-toast-dark.png", ImageFormat.Png);
                    }
                    dt.Close();
                }
            }
        }
        finally
        {
            Lang.SetPreference(Lang.ModeAuto);
        }
    }

    private static void VerifyQuickCapture(string path, string reportPrefix)
    {
        if (File.Exists(path)) File.Delete(path);
        string settingsPath = path + ".settings.json";
        if (File.Exists(settingsPath)) File.Delete(settingsPath);
        string archiveDir = Path.Combine(Path.GetDirectoryName(path), "history");
        if (Directory.Exists(archiveDir)) Directory.Delete(archiveDir, true);

        DateTime baseline = new DateTime(2026, 12, 8, 8, 15, 0, DateTimeKind.Local);
        Lang.SetPreference(Lang.ModeZh);
        try
        {
            QuickCaptureParseResult r1 = QuickCaptureParser.Parse("30分钟后 开会", baseline);
            if (!r1.HasReminder || r1.CleanText != "开会" || r1.RemindAt != baseline.AddMinutes(30))
            {
                throw new InvalidOperationException("CN relative QuickCapture parse failed.");
            }

            QuickCaptureParseResult r2 = QuickCaptureParser.Parse("半小时后喝水", baseline);
            if (!r2.HasReminder || r2.CleanText != "喝水" || r2.RemindAt != baseline.AddMinutes(30))
            {
                throw new InvalidOperationException("CN half-hour compact QuickCapture parse failed.");
            }

            QuickCaptureParseResult r3 = QuickCaptureParser.Parse("明天 9:00 交实验报告", baseline);
            if (!r3.HasReminder || r3.CleanText != "交实验报告" || r3.RemindAt != new DateTime(2026, 12, 9, 9, 0, 0, DateTimeKind.Local))
            {
                throw new InvalidOperationException("CN day+time QuickCapture parse failed.");
            }

            QuickCaptureParseResult r4 = QuickCaptureParser.Parse("明天9点开会", baseline);
            if (!r4.HasReminder || r4.CleanText != "开会" || r4.RemindAt != new DateTime(2026, 12, 9, 9, 0, 0, DateTimeKind.Local))
            {
                throw new InvalidOperationException("CN compact clock QuickCapture parse failed.");
            }

            QuickCaptureParseResult r5 = QuickCaptureParser.Parse("工作日 09:30 站会", baseline);
            if (!r5.HasReminder || r5.CleanText != "站会" || r5.Repeat != ReminderSchedule.RepeatWeekdays)
            {
                throw new InvalidOperationException("CN recurring QuickCapture parse failed.");
            }

            QuickCaptureParseResult r6 = QuickCaptureParser.Parse("in 20m check build", baseline);
            if (!r6.HasReminder || r6.CleanText != "check build" || r6.RemindAt != baseline.AddMinutes(20))
            {
                throw new InvalidOperationException("EN relative QuickCapture parse failed.");
            }

            QuickCaptureParseResult r7 = QuickCaptureParser.Parse("tomorrow 9am send email", baseline);
            if (!r7.HasReminder || r7.CleanText != "send email" || r7.RemindAt != new DateTime(2026, 12, 9, 9, 0, 0, DateTimeKind.Local))
            {
                throw new InvalidOperationException("EN day+time QuickCapture parse failed.");
            }

            QuickCaptureParseResult r8 = QuickCaptureParser.Parse("daily 08:30 review", baseline);
            if (!r8.HasReminder || r8.CleanText != "review" || r8.Repeat != ReminderSchedule.RepeatDaily)
            {
                throw new InvalidOperationException("EN recurring QuickCapture parse failed.");
            }

            QuickCaptureParseResult rPlain = QuickCaptureParser.Parse("买2个苹果", baseline);
            if (rPlain.HasReminder || rPlain.CleanText != "买2个苹果")
            {
                throw new InvalidOperationException("Plain text false-triggered reminder parser.");
            }

            NotesStore store = new NotesStore(path, settingsPath);
            Note initNote = new Note();
            initNote.color = "#fdfbd4";
            initNote.title = "工作清单";
            initNote.tasks = new List<TaskItem> { new TaskItem { text = "原有任务", done = false } };
            NotesStore.EnsureMetadata(initNote);
            store.Save(new List<Note> { initNote });

            using (DesktopNotes app = new DesktopNotes(store, null, true))
            {
                // 1. Capture onto existing transparent note with reminder
                Paper p = app.Papers[0];
                p.SetClickThrough(true);
                Application.DoEvents();

                TaskItem captured = app.CaptureQuickTask(
                    initNote.id,
                    r3.CleanText,
                    true,
                    r3.RemindAt,
                    r3.Repeat);
                if (captured == null ||
                    p.Data.tasks.Count != 2 ||
                    p.Data.tasks[1].text != "交实验报告" ||
                    string.IsNullOrEmpty(p.Data.tasks[1].remindAt) ||
                    app.Settings.lastQuickCaptureNoteId != p.Data.id)
                {
                    throw new InvalidOperationException("CaptureQuickTask did not append task/reminder onto target note.");
                }

                // 2. Capture onto "+ New Note" (null id)
                TaskItem createdTask = app.CaptureQuickTask(null, "新灵感记录", false, DateTime.MinValue, ReminderSchedule.RepeatNone);
                if (createdTask == null || app.Papers.Count != 2 || app.Papers[1].Data.tasks[0].text != "新灵感记录")
                {
                    throw new InvalidOperationException("CaptureQuickTask did not create a new note when target id was null.");
                }

                // 3. Persist Quick Capture hotkey preferences via Settings
                bool hkReg, qcReg;
                app.ApplySettings(
                    app.Settings.muteReminders,
                    !app.Settings.hoverFadeDisabled,
                    app.Settings.language,
                    app.Settings.defaultColor,
                    app.Settings.defaultFontFamily,
                    true,
                    app.Settings.hotkeyModifiers,
                    app.Settings.hotkeyKey,
                    false,
                    (int)(GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_SHIFT),
                    (int)Keys.Q,
                    app.Settings.customDataDir,
                    out hkReg,
                    out qcReg);

                // 4. Render Light & Dark QuickCaptureForm previews
                List<QuickCaptureTargetItem> targets = app.BuildQuickCaptureTargets();
                using (QuickCaptureForm qfLight = new QuickCaptureForm(targets, initNote.id, null, null, true, false))
                {
                    qfLight.Show();
                    qfLight.SetInputTextForTest("明天 9:00 交实验报告");
                    Application.DoEvents();
                    using (Bitmap qb = qfLight.RenderToBitmap())
                    using (Bitmap qc = new Bitmap(qb.Width + 48, qb.Height + 48))
                    using (Graphics qg = Graphics.FromImage(qc))
                    {
                        qg.Clear(Color.FromArgb(238, 241, 246));
                        qg.DrawImageUnscaled(qb, 24, 24);
                        qc.Save(reportPrefix + ".quick-capture-light.png", ImageFormat.Png);
                    }
                    qfLight.Close();
                }

                Lang.SetPreference(Lang.ModeEn);
                using (QuickCaptureForm qfDark = new QuickCaptureForm(app.BuildQuickCaptureTargets(), initNote.id, null, null, true, true))
                {
                    qfDark.Show();
                    qfDark.SetInputTextForTest("tomorrow 9am send email");
                    Application.DoEvents();
                    using (Bitmap qb = qfDark.RenderToBitmap())
                    using (Bitmap qc = new Bitmap(qb.Width + 48, qb.Height + 48))
                    using (Graphics qg = Graphics.FromImage(qc))
                    {
                        qg.Clear(Color.FromArgb(24, 27, 34));
                        qg.DrawImageUnscaled(qb, 24, 24);
                        qc.Save(reportPrefix + ".quick-capture-dark.png", ImageFormat.Png);
                    }
                    qfDark.Close();
                }
            }

            AppSettings reloaded = store.ReadSettings();
            if (!reloaded.quickCaptureDisabled || reloaded.quickCaptureKey != (int)Keys.Q)
            {
                throw new InvalidOperationException("Quick Capture hotkey settings did not persist cleanly.");
            }
        }
        finally
        {
            Lang.SetPreference(Lang.ModeAuto);
        }
    }

    private static void VerifyPinImages(string path, string reportPrefix)
    {
        if (File.Exists(path)) File.Delete(path);
        string settingsPath = path + ".settings.json";
        if (File.Exists(settingsPath)) File.Delete(settingsPath);
        string dir = Path.GetDirectoryName(path);
        string archiveDir = Path.Combine(dir, "history");
        string imagesDir = Path.Combine(dir, "images");
        if (Directory.Exists(archiveDir)) Directory.Delete(archiveDir, true);
        if (Directory.Exists(imagesDir)) Directory.Delete(imagesDir, true);

        Lang.SetPreference(Lang.ModeZh);
        try
        {
            NotesStore store = new NotesStore(path, settingsPath);
            using (Bitmap sample = new Bitmap(320, 200, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(sample))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new Rectangle(0, 0, 320, 200),
                    Color.FromArgb(245, 249, 255),
                    Color.FromArgb(224, 236, 252),
                    45f))
                {
                    g.FillRectangle(bg, 0, 0, 320, 200);
                }
                using (SolidBrush bar1 = new SolidBrush(Color.FromArgb(74, 134, 232)))
                using (SolidBrush bar2 = new SolidBrush(Color.FromArgb(56, 178, 138)))
                using (SolidBrush ink = new SolidBrush(Color.FromArgb(38, 48, 66)))
                using (Font f = new Font(Lang.UiFontName, 14f, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    g.FillRectangle(bar1, 36, 92, 44, 72);
                    g.FillRectangle(bar2, 98, 58, 44, 106);
                    g.FillRectangle(bar1, 160, 74, 44, 90);
                    g.DrawString("AirSlip 贴图示例 320x200", f, ink, 34f, 22f);
                }

                string createdId;
                using (DesktopNotes app = new DesktopNotes(store, null, true))
                {
                    PinImageForm pin = app.PinImageFromBitmap(sample);
                    if (pin == null || !pin.Data.IsImageNote())
                    {
                        throw new InvalidOperationException("PinImageFromBitmap did not create image note.");
                    }
                    createdId = pin.Data.id;

                    string diskFile = store.ResolveImageFullPath(pin.Data.imagePath);
                    if (string.IsNullOrEmpty(diskFile) || !File.Exists(diskFile))
                    {
                        throw new InvalidOperationException("Pinned image PNG file missing on disk.");
                    }
                    if (pin.Data.imageWidth != 320 || pin.Data.imageHeight != 200)
                    {
                        throw new InvalidOperationException("Pinned image natural dimensions mismatch.");
                    }
                    app.FlushPendingSave();
                    string rawJson = File.ReadAllText(path);
                    if (rawJson.Length >= 4096)
                    {
                        throw new InvalidOperationException("notes.json unexpectedly large for image note: " + rawJson.Length);
                    }

                    using (Bitmap nb = pin.RenderToBitmap())
                    using (Bitmap nc = new Bitmap(nb.Width + 48, nb.Height + 48))
                    using (Graphics ng = Graphics.FromImage(nc))
                    {
                        ng.Clear(Color.FromArgb(231, 234, 240));
                        ng.DrawImageUnscaled(nb, 24, 24);
                        nc.Save(reportPrefix + ".pin-image-normal.png", ImageFormat.Png);
                    }

                    pin.AdjustScale(1.25);
                    if (pin.Width <= 350)
                    {
                        throw new InvalidOperationException("PinImageForm zoom-in did not grow width.");
                    }
                    pin.ResetScale();
                    if (Math.Abs(pin.Data.imageScale - 1.0) > 0.001)
                    {
                        throw new InvalidOperationException("PinImageForm ResetScale failed.");
                    }

                    pin.SetClickThrough(true);
                    Application.DoEvents();
                    pin.Overlay.ApplyFadeImmediateForTest(1.0, false);
                    if (pin.Overlay.CurrentScale < 0.955 || pin.Overlay.CurrentScale > 0.965 || pin.Overlay.CurrentAlpha > 40)
                    {
                        throw new InvalidOperationException("PinImageOverlay hover fade + 96% scale failed.");
                    }
                    using (Bitmap ob = pin.Overlay.RenderCurrentFrame())
                    using (Bitmap oc = new Bitmap(ob.Width + 48, ob.Height + 48))
                    using (Graphics og = Graphics.FromImage(oc))
                    {
                        og.Clear(Color.FromArgb(28, 32, 40));
                        og.DrawImageUnscaled(ob, 24, 24);
                        oc.Save(reportPrefix + ".pin-image-overlay.png", ImageFormat.Png);
                    }
                    pin.Overlay.ApplyFadeImmediateForTest(0.0, false);
                    if (Math.Abs(pin.Overlay.CurrentScale - 1.0) > 0.001)
                    {
                        throw new InvalidOperationException("PinImageOverlay restore to 100% scale failed.");
                    }
                    pin.SetClickThrough(false);

                    // Close to History & verify History thumbnail card + reopen
                    pin.Data.closed = true;
                    pin.HideNote();
                    app.Save();
                    app.ArchiveNow();

                    using (HistoryForm hf = new HistoryForm(app))
                    {
                        hf.RefreshData();
                        hf.Show();
                        Application.DoEvents();
                        using (Bitmap hb = new Bitmap(hf.Width, hf.Height))
                        {
                            hf.DrawToBitmap(hb, new Rectangle(Point.Empty, hf.Size));
                            hb.Save(reportPrefix + ".pin-image-history.png", ImageFormat.Png);
                        }
                        hf.AllowRealClose();
                    }

                    app.ReopenAnyNote(pin.Data);
                    if (pin.Data.closed || !pin.NoteVisible)
                    {
                        throw new InvalidOperationException("ReopenAnyNote did not reopen pinned image.");
                    }

                    bool hkReg, qcReg, pinReg;
                    app.ApplySettings(
                        app.Settings.muteReminders,
                        !app.Settings.hoverFadeDisabled,
                        app.Settings.language,
                        app.Settings.defaultColor,
                        app.Settings.defaultFontFamily,
                        true,
                        app.Settings.hotkeyModifiers,
                        app.Settings.hotkeyKey,
                        true,
                        app.Settings.quickCaptureModifiers,
                        app.Settings.quickCaptureKey,
                        false,
                        (int)(GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_SHIFT),
                        (int)Keys.B,
                        app.Settings.customDataDir,
                        out hkReg,
                        out qcReg,
                        out pinReg);
                }

                // Reload in fresh app instance
                using (DesktopNotes app2 = new DesktopNotes(store, null, true))
                {
                    if (app2.PinImages.Count != 1 || app2.PinImages[0].Data.id != createdId)
                    {
                        throw new InvalidOperationException("Pinned image did not reload cleanly across restart.");
                    }
                }
            }

            AppSettings reloadedSet = store.ReadSettings();
            if (!reloadedSet.pinImageDisabled || reloadedSet.pinImageKey != (int)Keys.B)
            {
                throw new InvalidOperationException("Pin Image hotkey settings did not persist cleanly.");
            }
        }
        finally
        {
            Lang.SetPreference(Lang.ModeAuto);
        }
    }

    private static void VerifyLaunchReopen(string dataPath, string reportPrefix)
    {
        CleanupTestArtifacts(dataPath);
        string settingsPath = Path.Combine(Path.GetDirectoryName(dataPath) ?? ".", "reopen_settings.json");
        try
        {
            if (File.Exists(settingsPath))
            {
                File.Delete(settingsPath);
            }
        }
        catch
        {
        }

        try
        {
            Lang.SetPreference(Lang.ModeZh);
            NotesStore store = new NotesStore(dataPath, settingsPath);

            // 1. Create two notes, close A then close B; fresh launch must reopen B (most recently closed).
            string idA;
            string idB;
            using (DesktopNotes app1 = new DesktopNotes(store, null, true))
            {
                Paper paperA = app1.Papers[0];
                paperA.AddTask().Text = "便签 A";
                idA = paperA.Data.id;

                Paper paperB = app1.Add(DesktopNotes.Colors[1]);
                paperB.AddTask().Text = "便签 B（最近关闭）";
                idB = paperB.Data.id;

                paperA.ClosePaper();
                Thread.Sleep(30);
                paperB.ClosePaper();
                if (string.IsNullOrEmpty(paperA.Data.closedAt) ||
                    string.IsNullOrEmpty(paperB.Data.closedAt) ||
                    paperA.Data.closedAt == paperB.Data.closedAt)
                {
                    throw new InvalidOperationException("ClosePaper did not record distinct closedAt timestamps.");
                }
            }

            // Cold start with all notes closed
            using (DesktopNotes app2 = new DesktopNotes(store, null, true))
            {
                if (app2.Papers.Count != 1 || app2.Papers[0].Data.id != idB)
                {
                    throw new InvalidOperationException("Cold start did not reopen the most recently closed note B.");
                }
                Paper restoredB = app2.Papers[0];
                if (restoredB.Data.closed || !string.IsNullOrEmpty(restoredB.Data.closedAt) || !restoredB.Visible)
                {
                    throw new InvalidOperationException("Reopened note B did not clear closed/closedAt or become visible.");
                }

                // A must remain closed
                List<Note> closed = app2.GetClosedNotes();
                if (closed.Count != 1 || closed[0].id != idA)
                {
                    throw new InvalidOperationException("Older closed note A did not remain in closed list.");
                }

                // 2. Close B again while running -> ReopenFromLaunch restores B immediately
                restoredB.ClosePaper();
                if (restoredB.Visible || !restoredB.Data.closed)
                {
                    throw new InvalidOperationException("ClosePaper did not close B.");
                }
                app2.ReopenFromLaunch();
                if (restoredB.Data.closed || !restoredB.Visible || restoredB.WindowState == FormWindowState.Minimized)
                {
                    throw new InvalidOperationException("ReopenFromLaunch did not restore recently closed note B.");
                }

                // 3. Default keepTransparentOnReopen == false: ReopenFromLaunch exits transparent mode
                app2.SetOverlayMode(true);
                if (!app2.HasClickThrough || !restoredB.ClickThrough)
                {
                    throw new InvalidOperationException("SetOverlayMode(true) failed before ReopenFromLaunch test.");
                }
                app2.ReopenFromLaunch();
                if (app2.HasClickThrough || restoredB.ClickThrough || !restoredB.Visible)
                {
                    throw new InvalidOperationException("ReopenFromLaunch did not exit transparent mode when configured to exit.");
                }

                // Render zh SettingsForm with new checkbox
                using (SettingsForm sfZh = new SettingsForm(app2, true))
                {
                    sfZh.Show();
                    Application.DoEvents();
                    using (Bitmap bmp = sfZh.RenderToBitmap())
                    {
                        bmp.Save(reportPrefix + ".reopen-settings-zh.png", ImageFormat.Png);
                    }
                    sfZh.Close();
                }

                // 4. Configure keepTransparentOnReopen == true via ApplySettings(exitTransparentOnReopen: false)
                bool hkReg, qcReg, pinReg;
                app2.ApplySettings(
                    app2.Settings.muteReminders,
                    !app2.Settings.hoverFadeDisabled,
                    false,
                    Lang.ModeEn,
                    app2.Settings.defaultColor,
                    app2.Settings.defaultFontFamily,
                    true,
                    app2.Settings.hotkeyModifiers,
                    app2.Settings.hotkeyKey,
                    true,
                    app2.Settings.quickCaptureModifiers,
                    app2.Settings.quickCaptureKey,
                    true,
                    app2.Settings.pinImageModifiers,
                    app2.Settings.pinImageKey,
                    app2.Settings.customDataDir,
                    out hkReg,
                    out qcReg,
                    out pinReg);

                if (!store.ReadSettings().keepTransparentOnReopen)
                {
                    throw new InvalidOperationException("keepTransparentOnReopen setting did not persist.");
                }

                // Render en SettingsForm with new checkbox
                using (SettingsForm sfEn = new SettingsForm(app2, true))
                {
                    sfEn.Show();
                    Application.DoEvents();
                    using (Bitmap bmp = sfEn.RenderToBitmap())
                    {
                        bmp.Save(reportPrefix + ".reopen-settings-en.png", ImageFormat.Png);
                    }
                    sfEn.Close();
                }

                Paper paperC = app2.Add(DesktopNotes.Colors[2]);
                paperC.HideNote();
                restoredB.SetClickThrough(true);
                app2.ReopenFromLaunch();
                if (!restoredB.ClickThrough || !paperC.Visible)
                {
                    throw new InvalidOperationException("ReopenFromLaunch with keepTransparentOnReopen=true failed to keep B transparent or surface hidden C.");
                }

                // 5. Verify ShowHistoryWindow opens cleanly
                app2.ShowHistoryWindow();
                Application.DoEvents();
            }

            // 6. Legacy closed notes without closedAt -> falls back to last closed note
            string legacyClosedJson = "["
                + "{\"id\":\"legacy1\",\"color\":\"#fdfbd4\",\"x\":40,\"y\":40,\"closed\":true,\"tasks\":[{\"text\":\"旧关闭1\",\"done\":false}]},"
                + "{\"id\":\"legacy2\",\"color\":\"#fdfbd4\",\"x\":80,\"y\":80,\"closed\":true,\"tasks\":[{\"text\":\"旧关闭2\",\"done\":false}]}"
                + "]";
            store.Save(store.Parse(legacyClosedJson));
            using (DesktopNotes appLegacy = new DesktopNotes(store, null, true))
            {
                if (appLegacy.Papers.Count != 1 || appLegacy.Papers[0].Data.id != "legacy2" || !appLegacy.Papers[0].Visible)
                {
                    throw new InvalidOperationException("Legacy closed notes fallback did not reopen last closed note.");
                }
            }
        }
        finally
        {
            Lang.SetPreference(Lang.ModeAuto);
            try
            {
                if (File.Exists(settingsPath))
                {
                    File.Delete(settingsPath);
                }
            }
            catch
            {
            }
        }
    }
}
