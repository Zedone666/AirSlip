using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

public class SettingsForm : Form
{
    private readonly DesktopNotes app;
    private readonly bool testingMode;
    private float dpiScale;

    private readonly CheckBox startupCheck;
    private readonly CheckBox muteCheck;
    private readonly CheckBox hoverFadeCheck;
    private readonly ComboBox defaultColorBox;
    private readonly ComboBox defaultFontBox;
    private readonly List<string> fontFamilies;

    private readonly CheckBox hotkeyEnabledCheck;
    private readonly TextBox hotkeyBox;
    private readonly Button hotkeyResetBtn;
    private readonly Label hotkeyStatusLabel;

    private readonly TextBox dataDirBox;
    private readonly Button browseDirBtn;
    private readonly Button resetDirBtn;
    private readonly Button openDirBtn;

    private readonly Button logDirBtn;
    private readonly Button cancelBtn;
    private readonly Button saveBtn;

    private readonly Font sectionFont;
    private readonly Font bodyFont;
    private readonly Font hintFont;

    private bool initialStartupEnabled;
    private uint pendingModifiers;
    private Keys pendingKey;
    private string pendingCustomDir;

    public SettingsForm(DesktopNotes ownerApp, bool testing)
    {
        app = ownerApp;
        testingMode = testing;
        dpiScale = DpiHelper.GetScaleForControl(this);
        fontFamilies = new List<string>();

        AutoScaleMode = AutoScaleMode.None;
        Text = "桌面便签设置";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(248, 247, 244);

        if (app.AppIcon != null)
        {
            Icon = app.AppIcon;
        }

        sectionFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
        bodyFont = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
        hintFont = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular);
        Font = bodyFont;

        AppSettings cur = app.Settings;
        pendingModifiers = (uint)cur.hotkeyModifiers;
        pendingKey = (Keys)cur.hotkeyKey;
        pendingCustomDir = cur.customDataDir;
        initialStartupEnabled = !testingMode && StartupManager.IsEnabled();

        int pad = S(18);
        int width = S(452);
        int innerW = width - pad * 2;
        int y = S(14);

        // Section 1: General
        Label secGeneral = new Label();
        secGeneral.Text = "常规与默认外观";
        secGeneral.Font = sectionFont;
        secGeneral.ForeColor = Color.FromArgb(44, 40, 36);
        secGeneral.Bounds = new Rectangle(pad, y, innerW, S(20));
        Controls.Add(secGeneral);
        y += S(24);

        startupCheck = new CheckBox();
        startupCheck.Text = "开机自动启动（随当前 Windows 用户登录启动）";
        startupCheck.Checked = initialStartupEnabled;
        startupCheck.ForeColor = Color.FromArgb(52, 48, 44);
        startupCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(startupCheck);
        y += S(26);

        muteCheck = new CheckBox();
        muteCheck.Text = "提醒静音（弹出提醒卡片时不播放系统提示音）";
        muteCheck.Checked = cur.muteReminders;
        muteCheck.ForeColor = Color.FromArgb(52, 48, 44);
        muteCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(muteCheck);
        y += S(26);

        hoverFadeCheck = new CheckBox();
        hoverFadeCheck.Text = "透明穿透时鼠标悬停自动淡化（便于操作下方窗口）";
        hoverFadeCheck.Checked = !cur.hoverFadeDisabled;
        hoverFadeCheck.ForeColor = Color.FromArgb(52, 48, 44);
        hoverFadeCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(hoverFadeCheck);
        y += S(30);

        Label colorLbl = new Label();
        colorLbl.Text = "新建便签默认颜色";
        colorLbl.ForeColor = Color.FromArgb(62, 58, 52);
        colorLbl.TextAlign = ContentAlignment.MiddleLeft;
        colorLbl.Bounds = new Rectangle(pad + S(4), y, S(130), S(26));
        Controls.Add(colorLbl);

        defaultColorBox = new ComboBox();
        defaultColorBox.DropDownStyle = ComboBoxStyle.DropDownList;
        for (int i = 0; i < DesktopNotes.ColorNames.Length; i++)
        {
            defaultColorBox.Items.Add(DesktopNotes.ColorNames[i]);
        }
        int colorIdx = Array.IndexOf(DesktopNotes.Colors, cur.defaultColor);
        defaultColorBox.SelectedIndex = colorIdx >= 0 ? colorIdx : 0;
        defaultColorBox.Bounds = new Rectangle(pad + S(138), y, S(124), S(26));
        Controls.Add(defaultColorBox);
        y += S(32);

        Label fontLbl = new Label();
        fontLbl.Text = "新建便签默认字体";
        fontLbl.ForeColor = Color.FromArgb(62, 58, 52);
        fontLbl.TextAlign = ContentAlignment.MiddleLeft;
        fontLbl.Bounds = new Rectangle(pad + S(4), y, S(130), S(26));
        Controls.Add(fontLbl);

        defaultFontBox = new ComboBox();
        defaultFontBox.DropDownStyle = ComboBoxStyle.DropDownList;
        PopulateFontOptions(cur.defaultFontFamily);
        defaultFontBox.Bounds = new Rectangle(pad + S(138), y, S(186), S(26));
        Controls.Add(defaultFontBox);
        y += S(38);

        // Divider 1
        Controls.Add(CreateDivider(pad, y, innerW));
        y += S(12);

        // Section 2: Hotkey
        Label secHotkey = new Label();
        secHotkey.Text = "全局透明穿透快捷键";
        secHotkey.Font = sectionFont;
        secHotkey.ForeColor = Color.FromArgb(44, 40, 36);
        secHotkey.Bounds = new Rectangle(pad, y, innerW, S(20));
        Controls.Add(secHotkey);
        y += S(24);

        hotkeyEnabledCheck = new CheckBox();
        hotkeyEnabledCheck.Text = "启用全局快捷键（一键切换全部便签透明穿透/编辑）";
        hotkeyEnabledCheck.Checked = !cur.hotkeyDisabled;
        hotkeyEnabledCheck.ForeColor = Color.FromArgb(52, 48, 44);
        hotkeyEnabledCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(hotkeyEnabledCheck);
        y += S(28);

        Label hkPrompt = new Label();
        hkPrompt.Text = "按键组合";
        hkPrompt.ForeColor = Color.FromArgb(62, 58, 52);
        hkPrompt.TextAlign = ContentAlignment.MiddleLeft;
        hkPrompt.Bounds = new Rectangle(pad + S(4), y, S(76), S(26));
        Controls.Add(hkPrompt);

        hotkeyBox = new TextBox();
        hotkeyBox.ReadOnly = true;
        hotkeyBox.BackColor = Color.White;
        hotkeyBox.TextAlign = HorizontalAlignment.Center;
        hotkeyBox.Text = GlobalHotkeyWindow.FormatHotkey(pendingModifiers, pendingKey);
        hotkeyBox.Bounds = new Rectangle(pad + S(84), y, S(156), S(26));
        hotkeyBox.KeyDown += OnHotkeyBoxKeyDown;
        Controls.Add(hotkeyBox);

        hotkeyResetBtn = CreateFlatButton("恢复默认", pad + S(248), y, S(78), S(26));
        hotkeyResetBtn.Click += delegate
        {
            pendingModifiers = GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_ALT;
            pendingKey = Keys.P;
            hotkeyEnabledCheck.Checked = true;
            hotkeyBox.Text = GlobalHotkeyWindow.FormatHotkey(pendingModifiers, pendingKey);
            RefreshHotkeyUiState();
        };
        Controls.Add(hotkeyResetBtn);

        hotkeyStatusLabel = new Label();
        hotkeyStatusLabel.Font = hintFont;
        hotkeyStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        hotkeyStatusLabel.Bounds = new Rectangle(pad + S(334), y, innerW - S(334), S(26));
        Controls.Add(hotkeyStatusLabel);

        hotkeyEnabledCheck.CheckedChanged += delegate { RefreshHotkeyUiState(); };
        RefreshHotkeyUiState();
        y += S(30);

        Label hkHint = new Label();
        hkHint.Text = "点击输入框后直接按下新的组合键（需包含 Ctrl / Alt / Shift 之一）。";
        hkHint.Font = hintFont;
        hkHint.ForeColor = Color.FromArgb(124, 118, 110);
        hkHint.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(18));
        Controls.Add(hkHint);
        y += S(26);

        // Divider 2
        Controls.Add(CreateDivider(pad, y, innerW));
        y += S(12);

        // Section 3: Data Directory & Sync
        Label secStorage = new Label();
        secStorage.Text = "数据存储与网盘同步目录";
        secStorage.Font = sectionFont;
        secStorage.ForeColor = Color.FromArgb(44, 40, 36);
        secStorage.Bounds = new Rectangle(pad, y, innerW, S(20));
        Controls.Add(secStorage);
        y += S(24);

        dataDirBox = new TextBox();
        dataDirBox.ReadOnly = true;
        dataDirBox.BackColor = Color.FromArgb(244, 242, 238);
        dataDirBox.ForeColor = Color.FromArgb(52, 48, 44);
        dataDirBox.Text = GetEffectiveDirPreview();
        dataDirBox.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(26));
        Controls.Add(dataDirBox);
        y += S(30);

        browseDirBtn = CreateFlatButton("选择目录...", pad + S(4), y, S(94), S(26));
        browseDirBtn.Click += delegate { BrowseCustomDataDir(); };
        Controls.Add(browseDirBtn);

        resetDirBtn = CreateFlatButton("恢复默认路径", pad + S(104), y, S(102), S(26));
        resetDirBtn.Click += delegate
        {
            pendingCustomDir = null;
            dataDirBox.Text = GetEffectiveDirPreview();
        };
        Controls.Add(resetDirBtn);

        openDirBtn = CreateFlatButton("打开当前目录", pad + S(212), y, S(104), S(26));
        openDirBtn.Click += delegate
        {
            try
            {
                string dir = Path.GetDirectoryName(app.Store.FilePath);
                Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "无法打开目录", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        Controls.Add(openDirBtn);
        y += S(30);

        Label dirHint = new Label();
        dirHint.Text = "提示：将目录设为 OneDrive / 坚果云同步文件夹即可实现多电脑同步（修改后重启生效）。";
        dirHint.Font = hintFont;
        dirHint.ForeColor = Color.FromArgb(124, 118, 110);
        dirHint.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(34));
        Controls.Add(dirHint);
        y += S(40);

        // Footer
        Controls.Add(CreateDivider(pad, y, innerW));
        y += S(12);

        Label versionLbl = new Label();
        versionLbl.Text = "桌面便签 v2.10.0.0";
        versionLbl.Font = hintFont;
        versionLbl.ForeColor = Color.FromArgb(124, 118, 110);
        versionLbl.TextAlign = ContentAlignment.MiddleLeft;
        versionLbl.Bounds = new Rectangle(pad + S(4), y, S(124), S(28));
        Controls.Add(versionLbl);

        logDirBtn = CreateFlatButton("崩溃日志", pad + S(128), y, S(78), S(28));
        logDirBtn.Click += delegate { app.OpenLogDirectory(); };
        Controls.Add(logDirBtn);

        RoundedButton primarySave = new RoundedButton();
        primarySave.Text = "保存设置";
        primarySave.CornerRadius96 = 6f;
        primarySave.DpiScale = dpiScale;
        primarySave.FillColor = Color.FromArgb(62, 108, 176);
        primarySave.HoverColor = Color.FromArgb(50, 92, 156);
        primarySave.PressedColor = Color.FromArgb(40, 76, 132);
        primarySave.TextColor = Color.White;
        primarySave.DrawBorder = false;
        primarySave.Bounds = new Rectangle(width - pad - S(84), y, S(84), S(28));
        primarySave.Click += delegate { OnSaveClicked(); };
        saveBtn = primarySave;
        Controls.Add(saveBtn);

        cancelBtn = CreateFlatButton("取消", width - pad - S(84) - S(8) - S(72), y, S(72), S(28));
        cancelBtn.Click += delegate
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };
        Controls.Add(cancelBtn);

        AcceptButton = saveBtn;
        CancelButton = cancelBtn;
        ClientSize = new Size(width, y + S(28) + S(14));
    }

    private int S(int px96)
    {
        return DpiHelper.Scale(px96, dpiScale);
    }

    private Panel CreateDivider(int x, int y, int width)
    {
        Panel line = new Panel();
        line.BackColor = Color.FromArgb(224, 219, 210);
        line.Bounds = new Rectangle(x, y, width, 1);
        return line;
    }

    private Button CreateFlatButton(string text, int x, int y, int w, int h)
    {
        RoundedButton b = new RoundedButton();
        b.Text = text;
        b.CornerRadius96 = 6f;
        b.DpiScale = dpiScale;
        b.FillColor = Color.White;
        b.HoverColor = Color.FromArgb(244, 242, 238);
        b.PressedColor = Color.FromArgb(234, 231, 224);
        b.BorderColor = Color.FromArgb(204, 198, 188);
        b.TextColor = Color.FromArgb(56, 52, 46);
        b.DrawBorder = true;
        b.Bounds = new Rectangle(x, y, w, h);
        return b;
    }

    private void PopulateFontOptions(string currentFamily)
    {
        string[][] candidates = new string[][]
        {
            new string[] { "微软雅黑 UI", "Microsoft YaHei UI" },
            new string[] { "微软雅黑", "Microsoft YaHei" },
            new string[] { "等线", "DengXian" },
            new string[] { "宋体", "SimSun" }
        };

        int selectedIdx = 0;
        for (int i = 0; i < candidates.Length; i++)
        {
            string display = candidates[i][0];
            string family = candidates[i][1];
            using (Font probe = new Font(family, 10f))
            {
                if (!string.Equals(probe.FontFamily.GetName(1033), family, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }
            if (string.Equals(family, currentFamily, StringComparison.OrdinalIgnoreCase))
            {
                selectedIdx = fontFamilies.Count;
            }
            fontFamilies.Add(family);
            defaultFontBox.Items.Add(display);
        }
        if (defaultFontBox.Items.Count > 0)
        {
            defaultFontBox.SelectedIndex = selectedIdx;
        }
    }

    private void OnHotkeyBoxKeyDown(object sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;

        Keys key = e.KeyCode;
        if (key == Keys.ControlKey || key == Keys.Menu || key == Keys.ShiftKey || key == Keys.LWin || key == Keys.RWin)
        {
            return;
        }

        uint mods = 0;
        if (e.Control) mods |= GlobalHotkeyWindow.MOD_CONTROL;
        if (e.Alt) mods |= GlobalHotkeyWindow.MOD_ALT;
        if (e.Shift) mods |= GlobalHotkeyWindow.MOD_SHIFT;
        if (mods == 0)
        {
            hotkeyStatusLabel.ForeColor = Color.FromArgb(182, 46, 42);
            hotkeyStatusLabel.Text = "需包含修饰键";
            return;
        }

        pendingModifiers = mods;
        pendingKey = key;
        hotkeyBox.Text = GlobalHotkeyWindow.FormatHotkey(mods, key);
        RefreshHotkeyUiState();
    }

    private void RefreshHotkeyUiState()
    {
        bool enabled = hotkeyEnabledCheck.Checked;
        hotkeyBox.Enabled = enabled;
        if (!enabled)
        {
            hotkeyStatusLabel.ForeColor = Color.FromArgb(124, 118, 110);
            hotkeyStatusLabel.Text = "已关闭";
            return;
        }

        if (app.HotkeyWindow == null)
        {
            hotkeyStatusLabel.ForeColor = Color.FromArgb(90, 86, 80);
            hotkeyStatusLabel.Text = "待生效";
            return;
        }

        bool sameAsLive = app.HotkeyWindow.IsEnabled &&
            app.HotkeyWindow.CurrentModifiers == pendingModifiers &&
            app.HotkeyWindow.CurrentKey == pendingKey;

        if (sameAsLive)
        {
            if (app.HotkeyWindow.IsRegistered)
            {
                hotkeyStatusLabel.ForeColor = Color.FromArgb(46, 125, 79);
                hotkeyStatusLabel.Text = "已注册";
            }
            else
            {
                hotkeyStatusLabel.ForeColor = Color.FromArgb(182, 46, 42);
                hotkeyStatusLabel.Text = "已被占用";
            }
        }
        else
        {
            hotkeyStatusLabel.ForeColor = Color.FromArgb(62, 108, 176);
            hotkeyStatusLabel.Text = "保存后生效";
        }
    }

    private string GetEffectiveDirPreview()
    {
        if (!string.IsNullOrWhiteSpace(pendingCustomDir))
        {
            return pendingCustomDir;
        }
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesktopStickyNotes");
    }

    private void BrowseCustomDataDir()
    {
        using (FolderBrowserDialog dlg = new FolderBrowserDialog())
        {
            dlg.Description = "选择桌面便签数据保存目录（可指向 OneDrive / 坚果云等同步目录）";
            dlg.SelectedPath = GetEffectiveDirPreview();
            if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
            {
                pendingCustomDir = dlg.SelectedPath.Trim();
                dataDirBox.Text = pendingCustomDir;
            }
        }
    }

    private void OnSaveClicked()
    {
        string oldDir = app.Settings.customDataDir ?? string.Empty;
        string newDir = pendingCustomDir ?? string.Empty;
        bool dirChanged = !string.Equals(oldDir.Trim(), newDir.Trim(), StringComparison.OrdinalIgnoreCase);

        if (dirChanged && !string.IsNullOrWhiteSpace(newDir))
        {
            try
            {
                Directory.CreateDirectory(newDir);
                if (!testingMode)
                {
                    string targetNotes = Path.Combine(newDir, "notes.json");
                    if (!File.Exists(targetNotes) && File.Exists(app.Store.FilePath))
                    {
                        DialogResult copyChoice = MessageBox.Show(
                            this,
                            "目标目录尚无 notes.json，是否将当前便签数据复制到新目录？",
                            "迁移当前便签",
                            MessageBoxButtons.YesNoCancel,
                            MessageBoxIcon.Question);
                        if (copyChoice == DialogResult.Cancel)
                        {
                            return;
                        }
                        if (copyChoice == DialogResult.Yes)
                        {
                            app.FlushPendingSave();
                            File.Copy(app.Store.FilePath, targetNotes, false);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法使用该目录：" + ex.Message, "目录无效", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }

        if (!testingMode && startupCheck.Checked != initialStartupEnabled)
        {
            string startupErr;
            if (!StartupManager.SetEnabled(startupCheck.Checked, Application.ExecutablePath, out startupErr))
            {
                MessageBox.Show(this, "更新开机自启失败：" + startupErr, "设置提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        string chosenColor = DesktopNotes.Colors[Math.Max(0, Math.Min(DesktopNotes.Colors.Length - 1, defaultColorBox.SelectedIndex))];
        string chosenFont = fontFamilies.Count > 0 && defaultFontBox.SelectedIndex >= 0
            ? fontFamilies[defaultFontBox.SelectedIndex]
            : "Microsoft YaHei UI";

        bool hotkeyRegistered;
        app.ApplySettings(
            muteCheck.Checked,
            hoverFadeCheck.Checked,
            chosenColor,
            chosenFont,
            hotkeyEnabledCheck.Checked,
            (int)pendingModifiers,
            (int)pendingKey,
            string.IsNullOrWhiteSpace(newDir) ? null : newDir,
            out hotkeyRegistered);

        if (!testingMode && hotkeyEnabledCheck.Checked && !hotkeyRegistered && app.HotkeyWindow != null)
        {
            MessageBox.Show(
                this,
                string.Format("快捷键 {0} 已被其他软件占用，其他设置已保存，你可以稍后换一组按键。", GlobalHotkeyWindow.FormatHotkey(pendingModifiers, pendingKey)),
                "快捷键冲突",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        else if (!testingMode && dirChanged)
        {
            MessageBox.Show(
                this,
                "数据目录已保存，将在下次重启桌面便签后生效。",
                "数据目录已更新",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    public Bitmap RenderToBitmap()
    {
        Bitmap bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
        DrawToBitmap(bmp, new Rectangle(Point.Empty, Size));
        return bmp;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == DpiHelper.WM_DPICHANGED)
        {
            base.WndProc(ref m);
            float next = DpiHelper.ExtractNewDpiFromMessage(m) / 96f;
            if (next >= 0.5f)
            {
                dpiScale = next;
            }
            return;
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (sectionFont != null) sectionFont.Dispose();
            if (bodyFont != null) bodyFont.Dispose();
            if (hintFont != null) hintFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
