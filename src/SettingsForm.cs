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
    private readonly CheckBox exitTransparentOnReopenCheck;
    private readonly ComboBox languageBox;
    private readonly ComboBox defaultColorBox;
    private readonly ComboBox defaultFontBox;
    private readonly List<string> fontFamilies;

    private readonly CheckBox hotkeyEnabledCheck;
    private readonly TextBox hotkeyBox;
    private readonly Button hotkeyResetBtn;
    private readonly Label hotkeyStatusLabel;

    private readonly CheckBox qcHotkeyEnabledCheck;
    private readonly TextBox qcHotkeyBox;
    private readonly Button qcHotkeyResetBtn;
    private readonly Label qcHotkeyStatusLabel;

    private readonly CheckBox pinHotkeyEnabledCheck;
    private readonly TextBox pinHotkeyBox;
    private readonly Button pinHotkeyResetBtn;
    private readonly Label pinHotkeyStatusLabel;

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
    private uint pendingQcModifiers;
    private Keys pendingQcKey;
    private uint pendingPinModifiers;
    private Keys pendingPinKey;
    private string pendingCustomDir;

    public SettingsForm(DesktopNotes ownerApp, bool testing)
    {
        app = ownerApp;
        testingMode = testing;
        dpiScale = DpiHelper.GetScaleForControl(this);
        fontFamilies = new List<string>();

        AutoScaleMode = AutoScaleMode.None;
        Text = Lang.T("浮笺 · AirSlip 设置", "AirSlip Settings");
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

        string uiFont = Lang.UiFontName;
        sectionFont = new Font(uiFont, 9.5f, FontStyle.Bold);
        bodyFont = new Font(uiFont, 9f, FontStyle.Regular);
        hintFont = new Font(uiFont, 8.2f, FontStyle.Regular);
        Font = bodyFont;

        AppSettings cur = app.Settings;
        pendingModifiers = (uint)cur.hotkeyModifiers;
        pendingKey = (Keys)cur.hotkeyKey;
        pendingQcModifiers = (uint)cur.quickCaptureModifiers;
        pendingQcKey = (Keys)cur.quickCaptureKey;
        pendingPinModifiers = (uint)cur.pinImageModifiers;
        pendingPinKey = (Keys)cur.pinImageKey;
        pendingCustomDir = cur.customDataDir;
        initialStartupEnabled = !testingMode && StartupManager.IsEnabled();

        int pad = S(18);
        int width = Lang.IsEnglish ? S(504) : S(452);
        int innerW = width - pad * 2;
        int y = S(14);

        // Section 1: General
        Label secGeneral = new Label();
        secGeneral.UseMnemonic = false;
        secGeneral.Text = Lang.T("常规与默认外观", "General & Appearance");
        secGeneral.Font = sectionFont;
        secGeneral.ForeColor = Color.FromArgb(44, 40, 36);
        secGeneral.Bounds = new Rectangle(pad, y, innerW, S(20));
        Controls.Add(secGeneral);
        y += S(24);

        startupCheck = new CheckBox();
        startupCheck.Text = Lang.T("开机自动启动（随当前 Windows 用户登录启动）", "Launch at startup (when signing into Windows)");
        startupCheck.Checked = initialStartupEnabled;
        startupCheck.ForeColor = Color.FromArgb(52, 48, 44);
        startupCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(startupCheck);
        y += S(26);

        muteCheck = new CheckBox();
        muteCheck.Text = Lang.T("提醒静音（弹出提醒卡片时不播放系统提示音）", "Mute reminder sounds (silent notification cards)");
        muteCheck.Checked = cur.muteReminders;
        muteCheck.ForeColor = Color.FromArgb(52, 48, 44);
        muteCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(muteCheck);
        y += S(26);

        hoverFadeCheck = new CheckBox();
        hoverFadeCheck.Text = Lang.T("透明穿透时鼠标悬停自动淡化（便于操作下方窗口）", "Auto-fade on mouse hover in transparent mode");
        hoverFadeCheck.Checked = !cur.hoverFadeDisabled;
        hoverFadeCheck.ForeColor = Color.FromArgb(52, 48, 44);
        hoverFadeCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(hoverFadeCheck);
        y += S(26);

        exitTransparentOnReopenCheck = new CheckBox();
        exitTransparentOnReopenCheck.Text = Lang.T("再次点开程序时自动退出透明穿透（恢复可编辑态）", "Exit transparent mode when reopening app");
        exitTransparentOnReopenCheck.Checked = !cur.keepTransparentOnReopen;
        exitTransparentOnReopenCheck.ForeColor = Color.FromArgb(52, 48, 44);
        exitTransparentOnReopenCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(exitTransparentOnReopenCheck);
        y += S(30);

        int lblW = Lang.IsEnglish ? S(142) : S(130);
        int ctrlX = pad + lblW + S(12);

        Label langLbl = new Label();
        langLbl.Text = Lang.T("界面语言", "Language");
        langLbl.ForeColor = Color.FromArgb(62, 58, 52);
        langLbl.TextAlign = ContentAlignment.MiddleLeft;
        langLbl.Bounds = new Rectangle(pad + S(4), y, lblW, S(26));
        Controls.Add(langLbl);

        languageBox = new ComboBox();
        languageBox.DropDownStyle = ComboBoxStyle.DropDownList;
        languageBox.Items.AddRange(new object[]
        {
            Lang.T("跟随系统（自动识别）", "Auto (Follow System)"),
            "简体中文",
            "English"
        });
        string curLang = Lang.NormalizePreference(cur.language);
        languageBox.SelectedIndex = curLang == Lang.ModeZh ? 1 : (curLang == Lang.ModeEn ? 2 : 0);
        languageBox.Bounds = new Rectangle(ctrlX, y, S(186), S(26));
        Controls.Add(languageBox);
        y += S(32);

        Label colorLbl = new Label();
        colorLbl.Text = Lang.T("新建便签默认颜色", "Default Note Color");
        colorLbl.ForeColor = Color.FromArgb(62, 58, 52);
        colorLbl.TextAlign = ContentAlignment.MiddleLeft;
        colorLbl.Bounds = new Rectangle(pad + S(4), y, lblW, S(26));
        Controls.Add(colorLbl);

        defaultColorBox = new ComboBox();
        defaultColorBox.DropDownStyle = ComboBoxStyle.DropDownList;
        string[] colorNames = DesktopNotes.GetLocalizedColorNames();
        for (int i = 0; i < colorNames.Length; i++)
        {
            defaultColorBox.Items.Add(colorNames[i]);
        }
        int colorIdx = Array.IndexOf(DesktopNotes.Colors, cur.defaultColor);
        defaultColorBox.SelectedIndex = colorIdx >= 0 ? colorIdx : 0;
        defaultColorBox.Bounds = new Rectangle(ctrlX, y, S(124), S(26));
        Controls.Add(defaultColorBox);
        y += S(32);

        Label fontLbl = new Label();
        fontLbl.Text = Lang.T("新建便签默认字体", "Default Note Font");
        fontLbl.ForeColor = Color.FromArgb(62, 58, 52);
        fontLbl.TextAlign = ContentAlignment.MiddleLeft;
        fontLbl.Bounds = new Rectangle(pad + S(4), y, lblW, S(26));
        Controls.Add(fontLbl);

        defaultFontBox = new ComboBox();
        defaultFontBox.DropDownStyle = ComboBoxStyle.DropDownList;
        PopulateFontOptions(cur.defaultFontFamily);
        defaultFontBox.Bounds = new Rectangle(ctrlX, y, S(186), S(26));
        Controls.Add(defaultFontBox);
        y += S(38);

        // Divider 1
        Controls.Add(CreateDivider(pad, y, innerW));
        y += S(12);

        // Section 2: Hotkeys
        Label secHotkey = new Label();
        secHotkey.Text = Lang.T("全局快捷键", "Global Hotkeys");
        secHotkey.Font = sectionFont;
        secHotkey.ForeColor = Color.FromArgb(44, 40, 36);
        secHotkey.Bounds = new Rectangle(pad, y, innerW, S(20));
        Controls.Add(secHotkey);
        y += S(24);

        hotkeyEnabledCheck = new CheckBox();
        hotkeyEnabledCheck.Text = Lang.T("启用透明穿透快捷键（一键切换全部便签穿透/编辑）", "Enable transparent hotkey (toggle click-through on all notes)");
        hotkeyEnabledCheck.Checked = !cur.hotkeyDisabled;
        hotkeyEnabledCheck.ForeColor = Color.FromArgb(52, 48, 44);
        hotkeyEnabledCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(hotkeyEnabledCheck);
        y += S(26);

        int hkLblW = Lang.IsEnglish ? S(96) : S(78);
        int hkBoxX = pad + hkLblW + S(6);
        int hkBoxW = Lang.IsEnglish ? S(140) : S(156);
        int hkResetX = hkBoxX + hkBoxW + S(8);
        int hkResetW = Lang.IsEnglish ? S(96) : S(78);

        Label hkPrompt = new Label();
        hkPrompt.Text = Lang.T("透明穿透", "Transparent");
        hkPrompt.ForeColor = Color.FromArgb(62, 58, 52);
        hkPrompt.TextAlign = ContentAlignment.MiddleLeft;
        hkPrompt.Bounds = new Rectangle(pad + S(4), y, hkLblW, S(26));
        Controls.Add(hkPrompt);

        hotkeyBox = new TextBox();
        hotkeyBox.ReadOnly = true;
        hotkeyBox.BackColor = Color.White;
        hotkeyBox.TextAlign = HorizontalAlignment.Center;
        hotkeyBox.Text = GlobalHotkeyWindow.FormatHotkey(pendingModifiers, pendingKey);
        hotkeyBox.Bounds = new Rectangle(hkBoxX, y, hkBoxW, S(26));
        hotkeyBox.KeyDown += delegate(object s, KeyEventArgs e)
        {
            HandleHotkeyKeyDown(e, hotkeyBox, hotkeyStatusLabel, ref pendingModifiers, ref pendingKey);
        };
        Controls.Add(hotkeyBox);

        hotkeyResetBtn = CreateFlatButton(Lang.T("恢复默认", "Reset Default"), hkResetX, y, hkResetW, S(26));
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
        hotkeyStatusLabel.Bounds = new Rectangle(hotkeyResetBtn.Right + S(8), y, width - pad - (hotkeyResetBtn.Right + S(8)), S(26));
        Controls.Add(hotkeyStatusLabel);
        hotkeyEnabledCheck.CheckedChanged += delegate { RefreshHotkeyUiState(); };
        y += S(32);

        qcHotkeyEnabledCheck = new CheckBox();
        qcHotkeyEnabledCheck.Text = Lang.T("启用极速速记快捷键（随时呼出单行速记条并自动设闹钟）", "Enable Quick Capture hotkey (pop spotlight bar anywhere)");
        qcHotkeyEnabledCheck.Checked = !cur.quickCaptureDisabled;
        qcHotkeyEnabledCheck.ForeColor = Color.FromArgb(52, 48, 44);
        qcHotkeyEnabledCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(qcHotkeyEnabledCheck);
        y += S(26);

        Label qcPrompt = new Label();
        qcPrompt.Text = Lang.T("极速速记", "Quick Capture");
        qcPrompt.ForeColor = Color.FromArgb(62, 58, 52);
        qcPrompt.TextAlign = ContentAlignment.MiddleLeft;
        qcPrompt.Bounds = new Rectangle(pad + S(4), y, hkLblW, S(26));
        Controls.Add(qcPrompt);

        qcHotkeyBox = new TextBox();
        qcHotkeyBox.ReadOnly = true;
        qcHotkeyBox.BackColor = Color.White;
        qcHotkeyBox.TextAlign = HorizontalAlignment.Center;
        qcHotkeyBox.Text = GlobalHotkeyWindow.FormatHotkey(pendingQcModifiers, pendingQcKey);
        qcHotkeyBox.Bounds = new Rectangle(hkBoxX, y, hkBoxW, S(26));
        qcHotkeyBox.KeyDown += delegate(object s, KeyEventArgs e)
        {
            HandleHotkeyKeyDown(e, qcHotkeyBox, qcHotkeyStatusLabel, ref pendingQcModifiers, ref pendingQcKey);
        };
        Controls.Add(qcHotkeyBox);

        qcHotkeyResetBtn = CreateFlatButton(Lang.T("恢复默认", "Reset Default"), hkResetX, y, hkResetW, S(26));
        qcHotkeyResetBtn.Click += delegate
        {
            pendingQcModifiers = GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_ALT;
            pendingQcKey = Keys.N;
            qcHotkeyEnabledCheck.Checked = true;
            qcHotkeyBox.Text = GlobalHotkeyWindow.FormatHotkey(pendingQcModifiers, pendingQcKey);
            RefreshHotkeyUiState();
        };
        Controls.Add(qcHotkeyResetBtn);

        qcHotkeyStatusLabel = new Label();
        qcHotkeyStatusLabel.Font = hintFont;
        qcHotkeyStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        qcHotkeyStatusLabel.Bounds = new Rectangle(qcHotkeyResetBtn.Right + S(8), y, width - pad - (qcHotkeyResetBtn.Right + S(8)), S(26));
        Controls.Add(qcHotkeyStatusLabel);
        qcHotkeyEnabledCheck.CheckedChanged += delegate { RefreshHotkeyUiState(); };
        y += S(32);

        pinHotkeyEnabledCheck = new CheckBox();
        pinHotkeyEnabledCheck.UseMnemonic = false;
        pinHotkeyEnabledCheck.Text = Lang.T("启用剪贴板贴图快捷键（将截图钉在桌面，支持穿透与滚轮缩放）", "Enable Pin Image hotkey (pin clipboard image with zoom & overlay)");
        pinHotkeyEnabledCheck.Checked = !cur.pinImageDisabled;
        pinHotkeyEnabledCheck.ForeColor = Color.FromArgb(52, 48, 44);
        pinHotkeyEnabledCheck.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(24));
        Controls.Add(pinHotkeyEnabledCheck);
        y += S(26);

        Label pinPrompt = new Label();
        pinPrompt.Text = Lang.T("剪贴板贴图", "Pin Image");
        pinPrompt.ForeColor = Color.FromArgb(62, 58, 52);
        pinPrompt.TextAlign = ContentAlignment.MiddleLeft;
        pinPrompt.Bounds = new Rectangle(pad + S(4), y, hkLblW, S(26));
        Controls.Add(pinPrompt);

        pinHotkeyBox = new TextBox();
        pinHotkeyBox.ReadOnly = true;
        pinHotkeyBox.BackColor = Color.White;
        pinHotkeyBox.TextAlign = HorizontalAlignment.Center;
        pinHotkeyBox.Text = GlobalHotkeyWindow.FormatHotkey(pendingPinModifiers, pendingPinKey);
        pinHotkeyBox.Bounds = new Rectangle(hkBoxX, y, hkBoxW, S(26));
        pinHotkeyBox.KeyDown += delegate(object s, KeyEventArgs e)
        {
            HandleHotkeyKeyDown(e, pinHotkeyBox, pinHotkeyStatusLabel, ref pendingPinModifiers, ref pendingPinKey);
        };
        Controls.Add(pinHotkeyBox);

        pinHotkeyResetBtn = CreateFlatButton(Lang.T("恢复默认", "Reset Default"), hkResetX, y, hkResetW, S(26));
        pinHotkeyResetBtn.Click += delegate
        {
            pendingPinModifiers = GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_ALT;
            pendingPinKey = Keys.V;
            pinHotkeyEnabledCheck.Checked = true;
            pinHotkeyBox.Text = GlobalHotkeyWindow.FormatHotkey(pendingPinModifiers, pendingPinKey);
            RefreshHotkeyUiState();
        };
        Controls.Add(pinHotkeyResetBtn);

        pinHotkeyStatusLabel = new Label();
        pinHotkeyStatusLabel.Font = hintFont;
        pinHotkeyStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        pinHotkeyStatusLabel.Bounds = new Rectangle(pinHotkeyResetBtn.Right + S(8), y, width - pad - (pinHotkeyResetBtn.Right + S(8)), S(26));
        Controls.Add(pinHotkeyStatusLabel);
        pinHotkeyEnabledCheck.CheckedChanged += delegate { RefreshHotkeyUiState(); };

        RefreshHotkeyUiState();
        y += S(30);

        Label hkHint = new Label();
        hkHint.Text = Lang.T("点击输入框后直接按下新的组合键（需包含 Ctrl / Alt / Shift 之一）。", "Click the box above and press a new key combination (must include Ctrl, Alt, or Shift).");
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
        secStorage.UseMnemonic = false;
        secStorage.Text = Lang.T("数据存储与网盘同步目录", "Data Storage & Cloud Sync Folder");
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

        int dirBtn1W = Lang.IsEnglish ? S(114) : S(94);
        int dirBtn2W = Lang.IsEnglish ? S(104) : S(102);
        int dirBtn3W = S(104);
        browseDirBtn = CreateFlatButton(Lang.T("选择目录...", "Choose Folder..."), pad + S(4), y, dirBtn1W, S(26));
        browseDirBtn.Click += delegate { BrowseCustomDataDir(); };
        Controls.Add(browseDirBtn);

        resetDirBtn = CreateFlatButton(Lang.T("恢复默认路径", "Default Path"), browseDirBtn.Right + S(6), y, dirBtn2W, S(26));
        resetDirBtn.Click += delegate
        {
            pendingCustomDir = null;
            dataDirBox.Text = GetEffectiveDirPreview();
        };
        Controls.Add(resetDirBtn);

        openDirBtn = CreateFlatButton(Lang.T("打开当前目录", "Open Folder"), resetDirBtn.Right + S(6), y, dirBtn3W, S(26));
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
                MessageBox.Show(this, ex.Message, Lang.T("无法打开目录", "Could not open folder"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        Controls.Add(openDirBtn);
        y += S(30);

        Label dirHint = new Label();
        dirHint.Text = Lang.T("提示：将目录设为 OneDrive / 坚果云同步文件夹即可实现多电脑同步（修改后重启生效）。", "Tip: Point this folder to OneDrive / Dropbox to sync notes across PCs (restart to take effect).");
        dirHint.Font = hintFont;
        dirHint.ForeColor = Color.FromArgb(124, 118, 110);
        dirHint.Bounds = new Rectangle(pad + S(4), y, innerW - S(4), S(34));
        Controls.Add(dirHint);
        y += S(40);

        // Footer
        Controls.Add(CreateDivider(pad, y, innerW));
        y += S(12);

        Label versionLbl = new Label();
        versionLbl.Text = Lang.T("浮笺 · AirSlip v3.0", "AirSlip v3.0");
        versionLbl.Font = hintFont;
        versionLbl.ForeColor = Color.FromArgb(124, 118, 110);
        versionLbl.TextAlign = ContentAlignment.MiddleLeft;
        versionLbl.Bounds = new Rectangle(pad + S(4), y, Lang.IsEnglish ? S(172) : S(124), S(28));
        Controls.Add(versionLbl);

        int logBtnW = Lang.IsEnglish ? S(88) : S(78);
        logDirBtn = CreateFlatButton(Lang.T("崩溃日志", "Crash Logs"), versionLbl.Right + S(4), y, logBtnW, S(28));
        logDirBtn.Click += delegate { app.OpenLogDirectory(); };
        Controls.Add(logDirBtn);

        int saveBtnW = Lang.IsEnglish ? S(98) : S(84);
        RoundedButton primarySave = new RoundedButton();
        primarySave.Text = Lang.T("保存设置", "Save Settings");
        primarySave.CornerRadius96 = 6f;
        primarySave.DpiScale = dpiScale;
        primarySave.FillColor = Color.FromArgb(62, 108, 176);
        primarySave.HoverColor = Color.FromArgb(50, 92, 156);
        primarySave.PressedColor = Color.FromArgb(40, 76, 132);
        primarySave.TextColor = Color.White;
        primarySave.DrawBorder = false;
        primarySave.Bounds = new Rectangle(width - pad - saveBtnW, y, saveBtnW, S(28));
        primarySave.Click += delegate { OnSaveClicked(); };
        saveBtn = primarySave;
        Controls.Add(saveBtn);

        cancelBtn = CreateFlatButton(Lang.T("取消", "Cancel"), saveBtn.Left - S(8) - S(72), y, S(72), S(28));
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

    private void HandleHotkeyKeyDown(
        KeyEventArgs e,
        TextBox targetBox,
        Label statusLbl,
        ref uint targetMods,
        ref Keys targetKey)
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
            statusLbl.ForeColor = Color.FromArgb(182, 46, 42);
            statusLbl.Text = Lang.T("需包含修饰键", "Need Ctrl/Alt/Shift");
            return;
        }

        targetMods = mods;
        targetKey = key;
        targetBox.Text = GlobalHotkeyWindow.FormatHotkey(mods, key);
        RefreshHotkeyUiState();
    }

    private void RefreshHotkeyUiState()
    {
        UpdateSingleHotkeyStatus(hotkeyEnabledCheck, hotkeyBox, hotkeyStatusLabel, app.HotkeyWindow, pendingModifiers, pendingKey);
        UpdateSingleHotkeyStatus(qcHotkeyEnabledCheck, qcHotkeyBox, qcHotkeyStatusLabel, app.QuickCaptureHotkeyWindow, pendingQcModifiers, pendingQcKey);
        UpdateSingleHotkeyStatus(pinHotkeyEnabledCheck, pinHotkeyBox, pinHotkeyStatusLabel, app.PinImageHotkeyWindow, pendingPinModifiers, pendingPinKey);
    }

    private static void UpdateSingleHotkeyStatus(
        CheckBox enabledCheck,
        TextBox box,
        Label statusLbl,
        GlobalHotkeyWindow liveWindow,
        uint mods,
        Keys key)
    {
        bool enabled = enabledCheck.Checked;
        box.Enabled = enabled;
        if (!enabled)
        {
            statusLbl.ForeColor = Color.FromArgb(124, 118, 110);
            statusLbl.Text = Lang.T("已关闭", "Disabled");
            return;
        }

        if (liveWindow == null)
        {
            statusLbl.ForeColor = Color.FromArgb(90, 86, 80);
            statusLbl.Text = Lang.T("待生效", "Pending");
            return;
        }

        bool sameAsLive = liveWindow.IsEnabled &&
            liveWindow.CurrentModifiers == mods &&
            liveWindow.CurrentKey == key;

        if (sameAsLive)
        {
            if (liveWindow.IsRegistered)
            {
                statusLbl.ForeColor = Color.FromArgb(46, 125, 79);
                statusLbl.Text = Lang.T("已注册", "Active");
            }
            else
            {
                statusLbl.ForeColor = Color.FromArgb(182, 46, 42);
                statusLbl.Text = Lang.T("已被占用", "In Use");
            }
        }
        else
        {
            statusLbl.ForeColor = Color.FromArgb(62, 108, 176);
            statusLbl.Text = Lang.T("保存后生效", "Save to Apply");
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
            dlg.Description = Lang.T(
                "选择浮笺（AirSlip）数据保存目录（可指向 OneDrive / 坚果云等同步目录）",
                "Choose data folder for AirSlip (e.g., OneDrive or Dropbox folder)");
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
                            Lang.T(
                                "目标目录尚无 notes.json，是否将当前便签数据复制到新目录？",
                                "notes.json does not exist in the selected folder yet. Copy your current notes there?"),
                            Lang.T("迁移当前便签", "Migrate Notes"),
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
                MessageBox.Show(
                    this,
                    Lang.T("无法使用该目录：", "Cannot use this folder: ") + ex.Message,
                    Lang.T("目录无效", "Invalid Folder"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }
        }

        if (!testingMode && startupCheck.Checked != initialStartupEnabled)
        {
            string startupErr;
            if (!StartupManager.SetEnabled(startupCheck.Checked, Application.ExecutablePath, out startupErr))
            {
                MessageBox.Show(
                    this,
                    Lang.T("更新开机自启失败：", "Failed to update startup setting: ") + startupErr,
                    Lang.T("设置提示", "Notice"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
        }

        bool sameOverlayQc = hotkeyEnabledCheck.Checked && qcHotkeyEnabledCheck.Checked &&
            pendingModifiers == pendingQcModifiers && pendingKey == pendingQcKey;
        bool sameOverlayPin = hotkeyEnabledCheck.Checked && pinHotkeyEnabledCheck.Checked &&
            pendingModifiers == pendingPinModifiers && pendingKey == pendingPinKey;
        bool sameQcPin = qcHotkeyEnabledCheck.Checked && pinHotkeyEnabledCheck.Checked &&
            pendingQcModifiers == pendingPinModifiers && pendingQcKey == pendingPinKey;
        if (sameOverlayQc || sameOverlayPin || sameQcPin)
        {
            MessageBox.Show(
                this,
                Lang.T("启用的全局快捷键之间不能重复，请修改其中一组。", "Enabled global hotkeys cannot share the same shortcut."),
                Lang.T("快捷键冲突", "Hotkey Conflict"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        string chosenColor = DesktopNotes.Colors[Math.Max(0, Math.Min(DesktopNotes.Colors.Length - 1, defaultColorBox.SelectedIndex))];
        string chosenFont = fontFamilies.Count > 0 && defaultFontBox.SelectedIndex >= 0
            ? fontFamilies[defaultFontBox.SelectedIndex]
            : Lang.UiFontName;
        string chosenLang = languageBox.SelectedIndex == 1
            ? Lang.ModeZh
            : (languageBox.SelectedIndex == 2 ? Lang.ModeEn : Lang.ModeAuto);

        bool hotkeyRegistered;
        bool qcHotkeyRegistered;
        bool pinHotkeyRegistered;
        app.ApplySettings(
            muteCheck.Checked,
            hoverFadeCheck.Checked,
            exitTransparentOnReopenCheck.Checked,
            chosenLang,
            chosenColor,
            chosenFont,
            hotkeyEnabledCheck.Checked,
            (int)pendingModifiers,
            (int)pendingKey,
            qcHotkeyEnabledCheck.Checked,
            (int)pendingQcModifiers,
            (int)pendingQcKey,
            pinHotkeyEnabledCheck.Checked,
            (int)pendingPinModifiers,
            (int)pendingPinKey,
            string.IsNullOrWhiteSpace(newDir) ? null : newDir,
            out hotkeyRegistered,
            out qcHotkeyRegistered,
            out pinHotkeyRegistered);

        bool overlayConflict = !testingMode && hotkeyEnabledCheck.Checked && !hotkeyRegistered && app.HotkeyWindow != null;
        bool qcConflict = !testingMode && qcHotkeyEnabledCheck.Checked && !qcHotkeyRegistered && app.QuickCaptureHotkeyWindow != null;
        bool pinConflict = !testingMode && pinHotkeyEnabledCheck.Checked && !pinHotkeyRegistered && app.PinImageHotkeyWindow != null;
        if (overlayConflict || qcConflict || pinConflict)
        {
            string badCombo = overlayConflict
                ? GlobalHotkeyWindow.FormatHotkey(pendingModifiers, pendingKey)
                : (qcConflict
                    ? GlobalHotkeyWindow.FormatHotkey(pendingQcModifiers, pendingQcKey)
                    : GlobalHotkeyWindow.FormatHotkey(pendingPinModifiers, pendingPinKey));
            MessageBox.Show(
                this,
                string.Format(
                    Lang.T(
                        "快捷键 {0} 已被其他软件占用，其他设置已保存，你可以稍后换一组按键。",
                        "Hotkey {0} is already used by another app. Other settings were saved."),
                    badCombo),
                Lang.T("快捷键冲突", "Hotkey Conflict"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        else if (!testingMode && dirChanged)
        {
            MessageBox.Show(
                this,
                Lang.T("数据目录已保存，将在下次重启浮笺后生效。", "Data folder saved. Restart AirSlip to apply."),
                Lang.T("数据目录已更新", "Data Folder Updated"),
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
