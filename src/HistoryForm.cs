using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

public enum RestoreConflictAction
{
    Cancel = 0,
    RestoreAsNew = 1,
    OverwriteExisting = 2
}

public class HistoryForm : Form
{
    private readonly DesktopNotes app;
    private readonly Panel topBar;
    private readonly Label searchLabel;
    private readonly TextBox searchBox;
    private readonly Button clearSearchButton;
    private readonly Label statusLabel;

    private readonly Panel bottomBar;
    private readonly Button archiveNowButton;
    private readonly Button openFolderButton;
    private readonly Button refreshButton;
    private readonly Button closeButton;

    private readonly TabControl tabs;
    private readonly TabPage closedTab;
    private readonly TabPage snapshotsTab;
    private readonly FlowLayoutPanel closedListPanel;
    private readonly SplitContainer snapshotSplit;
    private readonly ListBox snapshotList;
    private readonly FlowLayoutPanel snapshotCardsPanel;

    private readonly Dictionary<string, List<Note>> snapshotCache;
    private readonly Dictionary<string, string> snapshotErrors;
    private List<Note> cachedClosedNotes;
    private List<ArchiveSnapshotInfo> cachedSnapshots;
    private List<ArchiveSnapshotInfo> filteredSnapshots;

    private float dpiScale = 1f;
    private Font uiFont;
    private Font boldFont;
    private Font smallFont;
    private Font strikeFont;
    private bool allowRealClose;
    private bool refreshing;
    private bool updatingLayout;

    public HistoryForm(DesktopNotes app)
    {
        this.app = app;
        this.snapshotCache = new Dictionary<string, List<Note>>(StringComparer.OrdinalIgnoreCase);
        this.snapshotErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        this.cachedClosedNotes = new List<Note>();
        this.cachedSnapshots = new List<ArchiveSnapshotInfo>();
        this.filteredSnapshots = new List<ArchiveSnapshotInfo>();

        AutoScaleMode = AutoScaleMode.None;
        Text = Lang.T("历史便签", "History & Snapshots");
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(245, 246, 248);
        if (app != null && app.AppIcon != null)
        {
            Icon = app.AppIcon;
        }

        dpiScale = DpiHelper.GetScaleForControl(this);
        RebuildFonts();

        topBar = new Panel();
        topBar.Dock = DockStyle.Top;
        topBar.BackColor = Color.White;

        searchLabel = new Label();
        searchLabel.Text = Lang.T("搜索：", "Search:");
        searchLabel.TextAlign = ContentAlignment.MiddleLeft;
        searchLabel.ForeColor = Color.FromArgb(55, 58, 64);

        searchBox = new TextBox();
        searchBox.BorderStyle = BorderStyle.FixedSingle;
        searchBox.AccessibleName = Lang.T("搜索历史便签", "Search note history");
        searchBox.TextChanged += delegate { ApplyFiltersAndRender(); };

        clearSearchButton = CreateActionButton(Lang.T("清空", "Clear"), false);
        clearSearchButton.Click += delegate
        {
            if (searchBox.TextLength > 0)
            {
                searchBox.Text = string.Empty;
            }
            searchBox.Focus();
        };

        statusLabel = new Label();
        statusLabel.TextAlign = ContentAlignment.MiddleRight;
        statusLabel.ForeColor = Color.FromArgb(108, 114, 124);

        topBar.Controls.AddRange(new Control[] { searchLabel, searchBox, clearSearchButton, statusLabel });

        bottomBar = new Panel();
        bottomBar.Dock = DockStyle.Bottom;
        bottomBar.BackColor = Color.White;

        archiveNowButton = CreateActionButton(Lang.T("立即归档", "Archive Now"), false);
        archiveNowButton.Click += delegate
        {
            app.ArchiveNow();
            RefreshData();
        };

        openFolderButton = CreateActionButton(Lang.T("打开归档目录", "Open Folder"), false);
        openFolderButton.Click += delegate { app.OpenArchiveDirectory(); };

        refreshButton = CreateActionButton(Lang.T("刷新", "Refresh"), false);
        refreshButton.Click += delegate { RefreshData(); };

        closeButton = CreateActionButton(Lang.T("关闭", "Close"), false);
        closeButton.Click += delegate { Hide(); };

        bottomBar.Controls.AddRange(new Control[] { archiveNowButton, openFolderButton, refreshButton, closeButton });

        tabs = new TabControl();
        tabs.Dock = DockStyle.Fill;
        tabs.SelectedIndexChanged += delegate
        {
            if (tabs.SelectedIndex == 1)
            {
                EnsureSnapshotSplitter();
                UpdateCardsWidth(snapshotCardsPanel);
            }
            UpdateStatusText();
        };

        closedTab = new TabPage(Lang.T("已关闭便签", "Closed Notes"));
        closedTab.BackColor = Color.FromArgb(245, 246, 248);
        closedListPanel = new FlowLayoutPanel();
        closedListPanel.Dock = DockStyle.Fill;
        closedListPanel.AutoScroll = true;
        closedListPanel.FlowDirection = FlowDirection.TopDown;
        closedListPanel.WrapContents = false;
        closedListPanel.BackColor = Color.FromArgb(245, 246, 248);
        closedListPanel.SizeChanged += delegate { UpdateCardsWidth(closedListPanel); };
        closedTab.Controls.Add(closedListPanel);

        snapshotsTab = new TabPage(Lang.T("历史快照", "Snapshots"));
        snapshotsTab.BackColor = Color.FromArgb(245, 246, 248);

        snapshotSplit = new SplitContainer();
        snapshotSplit.Dock = DockStyle.Fill;
        snapshotSplit.FixedPanel = FixedPanel.Panel1;
        snapshotSplit.BackColor = Color.FromArgb(228, 231, 237);

        snapshotList = new ListBox();
        snapshotList.Dock = DockStyle.Fill;
        snapshotList.BorderStyle = BorderStyle.None;
        snapshotList.IntegralHeight = false;
        snapshotList.DrawMode = DrawMode.OwnerDrawFixed;
        snapshotList.BackColor = Color.White;
        snapshotList.DrawItem += OnDrawSnapshotItem;
        snapshotList.SelectedIndexChanged += delegate { RenderSelectedSnapshotCards(); };
        snapshotSplit.Panel1.Controls.Add(snapshotList);

        snapshotCardsPanel = new FlowLayoutPanel();
        snapshotCardsPanel.Dock = DockStyle.Fill;
        snapshotCardsPanel.AutoScroll = true;
        snapshotCardsPanel.FlowDirection = FlowDirection.TopDown;
        snapshotCardsPanel.WrapContents = false;
        snapshotCardsPanel.BackColor = Color.FromArgb(245, 246, 248);
        snapshotCardsPanel.SizeChanged += delegate { UpdateCardsWidth(snapshotCardsPanel); };
        snapshotSplit.Panel2.Controls.Add(snapshotCardsPanel);
        snapshotSplit.SplitterMoved += delegate { UpdateCardsWidth(snapshotCardsPanel); };

        snapshotsTab.Controls.Add(snapshotSplit);
        tabs.TabPages.Add(closedTab);
        tabs.TabPages.Add(snapshotsTab);

        Controls.Add(tabs);
        Controls.Add(topBar);
        Controls.Add(bottomBar);

        Size = new Size(S(840), S(560));
        MinimumSize = new Size(S(640), S(420));

        Resize += delegate { LayoutChrome(); };
        FormClosing += delegate(object sender, FormClosingEventArgs e)
        {
            if (!allowRealClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        };

        ApplyDpiLayout();
    }

    public bool IsRefreshing
    {
        get { return refreshing; }
    }

    public void AllowRealClose()
    {
        allowRealClose = true;
    }

    public void SelectTab(int index)
    {
        if (index >= 0 && index < tabs.TabPages.Count)
        {
            tabs.SelectedIndex = index;
        }
    }

    public void SetSearchQuery(string keyword)
    {
        searchBox.Text = keyword ?? string.Empty;
    }

    public int VisibleClosedCardCount
    {
        get { return CountCardPanels(closedListPanel); }
    }

    public int VisibleSnapshotCount
    {
        get { return filteredSnapshots.Count; }
    }

    private static int CountCardPanels(FlowLayoutPanel host)
    {
        int count = 0;
        foreach (Control c in host.Controls)
        {
            if (c is Panel)
            {
                count++;
            }
        }
        return count;
    }

    private int S(int px96)
    {
        return DpiHelper.Scale(px96, dpiScale);
    }

    private void RebuildFonts()
    {
        Font prevUi = uiFont;
        Font prevBold = boldFont;
        Font prevSmall = smallFont;
        Font prevStrike = strikeFont;

        float bodyPt = 9.5f;
        float smallPt = 8.5f;
        string fontFam = Lang.UiFontName;
        try
        {
            uiFont = new Font(fontFam, bodyPt, FontStyle.Regular);
            boldFont = new Font(fontFam, bodyPt, FontStyle.Bold);
            smallFont = new Font(fontFam, smallPt, FontStyle.Regular);
        }
        catch
        {
            uiFont = new Font(FontFamily.GenericSansSerif, bodyPt, FontStyle.Regular);
            boldFont = new Font(FontFamily.GenericSansSerif, bodyPt, FontStyle.Bold);
            smallFont = new Font(FontFamily.GenericSansSerif, smallPt, FontStyle.Regular);
        }
        strikeFont = new Font(uiFont, FontStyle.Strikeout);

        UpdateRoundedButtonScale(clearSearchButton);
        UpdateRoundedButtonScale(archiveNowButton);
        UpdateRoundedButtonScale(openFolderButton);
        UpdateRoundedButtonScale(refreshButton);
        UpdateRoundedButtonScale(closeButton);

        if (prevStrike != null) prevStrike.Dispose();
        if (prevSmall != null) prevSmall.Dispose();
        if (prevBold != null) prevBold.Dispose();
        if (prevUi != null) prevUi.Dispose();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        float newScale = DpiHelper.GetScaleForControl(this);
        if (Math.Abs(newScale - dpiScale) > 0.01f)
        {
            dpiScale = newScale;
            ApplyDpiLayout();
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == DpiHelper.WM_DPICHANGED)
        {
            base.WndProc(ref m);
            float newScale = DpiHelper.ExtractNewDpiFromMessage(m) / 96f;
            if (newScale >= 0.5f && Math.Abs(newScale - dpiScale) > 0.01f)
            {
                dpiScale = newScale;
                ApplyDpiLayout();
                ApplyFiltersAndRender();
            }
            return;
        }
        base.WndProc(ref m);
    }

    private void ApplyDpiLayout()
    {
        updatingLayout = true;
        try
        {
            Font = uiFont;
            tabs.Font = uiFont;
            searchLabel.Font = uiFont;
            searchBox.Font = uiFont;
            clearSearchButton.Font = smallFont;
            statusLabel.Font = smallFont;

            archiveNowButton.Font = smallFont;
            openFolderButton.Font = smallFont;
            refreshButton.Font = smallFont;
            closeButton.Font = smallFont;

            snapshotList.Font = smallFont;
            snapshotList.ItemHeight = S(36);
            snapshotSplit.SplitterWidth = S(4);
            snapshotSplit.Panel1MinSize = S(160);
            int targetSplit = S(245);
            if (snapshotSplit.Width > snapshotSplit.Panel1MinSize + S(120))
            {
                snapshotSplit.SplitterDistance = targetSplit;
            }

            MinimumSize = new Size(S(640), S(420));
            LayoutChrome();
            EnsureSnapshotSplitter();
        }
        finally
        {
            updatingLayout = false;
        }
    }

    private void EnsureSnapshotSplitter()
    {
        int targetSplit = S(245);
        int min1 = S(160);
        if (snapshotSplit.Width > min1 + S(120))
        {
            if (snapshotSplit.Panel1MinSize != min1)
            {
                snapshotSplit.Panel1MinSize = min1;
            }
            if (Math.Abs(snapshotSplit.SplitterDistance - targetSplit) > 2)
            {
                snapshotSplit.SplitterDistance = targetSplit;
            }
        }
    }

    private void LayoutChrome()
    {
        int pad = S(12);
        topBar.Height = S(44);
        bottomBar.Height = S(46);

        int topCenterY = (topBar.Height - S(26)) / 2;
        searchLabel.Bounds = new Rectangle(pad, topCenterY, Lang.IsEnglish ? S(54) : S(46), S(26));
        int searchW = Math.Max(S(150), Math.Min(S(240), topBar.ClientSize.Width / 3));
        searchBox.Bounds = new Rectangle(searchLabel.Right, topCenterY + S(2), searchW, S(23));
        clearSearchButton.Bounds = new Rectangle(searchBox.Right + S(6), topCenterY, Lang.IsEnglish ? S(58) : S(54), S(26));

        int statusLeft = clearSearchButton.Right + S(10);
        int statusW = Math.Max(S(60), topBar.ClientSize.Width - statusLeft - pad);
        statusLabel.Bounds = new Rectangle(statusLeft, topCenterY, statusW, S(26));

        int btnY = (bottomBar.Height - S(28)) / 2;
        archiveNowButton.Bounds = new Rectangle(pad, btnY, Lang.IsEnglish ? S(102) : S(86), S(28));
        openFolderButton.Bounds = new Rectangle(archiveNowButton.Right + S(8), btnY, Lang.IsEnglish ? S(104) : S(108), S(28));
        refreshButton.Bounds = new Rectangle(openFolderButton.Right + S(8), btnY, Lang.IsEnglish ? S(76) : S(68), S(28));
        closeButton.Bounds = new Rectangle(bottomBar.ClientSize.Width - pad - S(74), btnY, S(74), S(28));
    }

    private void UpdateRoundedButtonScale(Button btn)
    {
        RoundedButton rb = btn as RoundedButton;
        if (rb != null)
        {
            rb.DpiScale = dpiScale;
        }
    }

    private Button CreateActionButton(string text, bool primary)
    {
        RoundedButton btn = new RoundedButton();
        btn.Text = text;
        btn.Font = smallFont;
        btn.CornerRadius96 = 6f;
        btn.DpiScale = dpiScale;
        if (primary)
        {
            btn.FillColor = Color.FromArgb(52, 92, 168);
            btn.HoverColor = Color.FromArgb(42, 76, 146);
            btn.PressedColor = Color.FromArgb(34, 62, 122);
            btn.TextColor = Color.White;
            btn.DrawBorder = false;
        }
        else
        {
            btn.FillColor = Color.White;
            btn.HoverColor = Color.FromArgb(244, 246, 248);
            btn.PressedColor = Color.FromArgb(232, 236, 242);
            btn.TextColor = Color.FromArgb(46, 50, 56);
            btn.BorderColor = Color.FromArgb(208, 213, 221);
            btn.DrawBorder = true;
        }
        return btn;
    }

    public void RefreshData()
    {
        if (refreshing)
        {
            return;
        }
        refreshing = true;
        try
        {
            snapshotCache.Clear();
            snapshotErrors.Clear();
            cachedClosedNotes = app.GetClosedNotes();
            cachedSnapshots = app.Store.ListSnapshots();
            ApplyFiltersAndRender();
        }
        finally
        {
            refreshing = false;
        }
    }

    private void ApplyFiltersAndRender()
    {
        string query = (searchBox.Text ?? string.Empty).Trim();
        RenderClosedTab(query);
        FilterAndRenderSnapshots(query);
        UpdateStatusText();
    }

    private void UpdateStatusText()
    {
        if (tabs.SelectedIndex == 0)
        {
            statusLabel.Text = string.Format(
                Lang.T("已关闭 {0} 张（显示 {1} 张） · 历史快照 {2} 份", "Closed: {0} (shown: {1}) · Snapshots: {2}"),
                cachedClosedNotes.Count,
                VisibleClosedCardCount,
                cachedSnapshots.Count);
        }
        else
        {
            statusLabel.Text = string.Format(
                Lang.T("历史快照 {0} 份（匹配 {1} 份） · 已关闭 {2} 张", "Snapshots: {0} (matched: {1}) · Closed: {2}"),
                cachedSnapshots.Count,
                filteredSnapshots.Count,
                cachedClosedNotes.Count);
        }
    }

    private bool MatchesQuery(Note note, string query)
    {
        if (string.IsNullOrEmpty(query))
        {
            return true;
        }
        if (!string.IsNullOrEmpty(note.title) &&
            note.title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }
        string colorName = DesktopNotes.GetColorDisplayName(note.color);
        if (colorName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }
        if (note.IsImageNote())
        {
            if ("贴图图片imagepin".IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                "贴图便签".IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                "pinned image".IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        if (note.tasks != null)
        {
            for (int i = 0; i < note.tasks.Count; i++)
            {
                TaskItem t = note.tasks[i];
                if (t != null && !string.IsNullOrEmpty(t.text) &&
                    t.text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private List<Note> LoadSnapshotNotesCached(ArchiveSnapshotInfo info)
    {
        List<Note> parsed;
        if (snapshotCache.TryGetValue(info.FilePath, out parsed))
        {
            return parsed;
        }
        try
        {
            parsed = app.Store.ReadSnapshot(info.FilePath);
            snapshotCache[info.FilePath] = parsed;
            info.Notes = parsed;
            return parsed;
        }
        catch (Exception ex)
        {
            snapshotErrors[info.FilePath] = ex.Message;
            info.ParseError = ex.Message;
            return null;
        }
    }

    private void RenderClosedTab(string query)
    {
        closedListPanel.SuspendLayout();
        try
        {
            ClearHostControls(closedListPanel);
            int cardWidth = GetCardWidth(closedListPanel);
            int matched = 0;

            for (int i = cachedClosedNotes.Count - 1; i >= 0; i--)
            {
                Note note = cachedClosedNotes[i];
                if (!MatchesQuery(note, query))
                {
                    continue;
                }
                Panel card = BuildNoteCard(note, cardWidth, false);
                closedListPanel.Controls.Add(card);
                matched++;
            }

            if (matched == 0)
            {
                string msg = string.IsNullOrEmpty(query)
                    ? Lang.T("暂无已关闭的便签。\n关闭便签纸右上角「×」后，会保存在这里，随时可单张放回桌面。", "No closed notes yet.\nNotes closed with \"×\" are saved here and can be restored anytime.")
                    : Lang.T("没有找到匹配的已关闭便签。", "No matching closed notes found.");
                closedListPanel.Controls.Add(BuildEmptyHint(msg, cardWidth));
            }
        }
        finally
        {
            closedListPanel.ResumeLayout(true);
        }
    }

    private void FilterAndRenderSnapshots(string query)
    {
        string previousSelectedPath = null;
        if (snapshotList.SelectedIndex >= 0 && snapshotList.SelectedIndex < filteredSnapshots.Count)
        {
            previousSelectedPath = filteredSnapshots[snapshotList.SelectedIndex].FilePath;
        }

        filteredSnapshots.Clear();
        for (int i = 0; i < cachedSnapshots.Count; i++)
        {
            ArchiveSnapshotInfo info = cachedSnapshots[i];
            if (string.IsNullOrEmpty(query))
            {
                filteredSnapshots.Add(info);
                continue;
            }
            List<Note> snapNotes = LoadSnapshotNotesCached(info);
            if (snapNotes == null)
            {
                continue;
            }
            for (int j = 0; j < snapNotes.Count; j++)
            {
                if (MatchesQuery(snapNotes[j], query))
                {
                    filteredSnapshots.Add(info);
                    break;
                }
            }
        }

        snapshotList.BeginUpdate();
        try
        {
            snapshotList.Items.Clear();
            for (int i = 0; i < filteredSnapshots.Count; i++)
            {
                snapshotList.Items.Add(filteredSnapshots[i]);
            }

            int restoreIndex = -1;
            if (!string.IsNullOrEmpty(previousSelectedPath))
            {
                for (int i = 0; i < filteredSnapshots.Count; i++)
                {
                    if (string.Equals(filteredSnapshots[i].FilePath, previousSelectedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        restoreIndex = i;
                        break;
                    }
                }
            }
            if (restoreIndex < 0 && filteredSnapshots.Count > 0)
            {
                restoreIndex = 0;
            }
            if (restoreIndex >= 0)
            {
                snapshotList.SelectedIndex = restoreIndex;
            }
        }
        finally
        {
            snapshotList.EndUpdate();
        }

        RenderSelectedSnapshotCards();
    }

    private void RenderSelectedSnapshotCards()
    {
        snapshotCardsPanel.SuspendLayout();
        try
        {
            ClearHostControls(snapshotCardsPanel);
            int cardWidth = GetCardWidth(snapshotCardsPanel);

            if (snapshotList.SelectedIndex < 0 || snapshotList.SelectedIndex >= filteredSnapshots.Count)
            {
                string emptyMsg = cachedSnapshots.Count == 0
                    ? Lang.T("暂无历史归档快照。\n停止编辑 3 秒后或点击左下角「立即归档」，会在此生成时间点快照。", "No archive snapshots yet.\nSnapshots are saved automatically 3 seconds after edits, or click \"Archive Now\".")
                    : Lang.T("没有匹配搜索关键词的历史快照。", "No snapshots match your search.");
                snapshotCardsPanel.Controls.Add(BuildEmptyHint(emptyMsg, cardWidth));
                return;
            }

            ArchiveSnapshotInfo selected = filteredSnapshots[snapshotList.SelectedIndex];
            List<Note> snapNotes = LoadSnapshotNotesCached(selected);
            if (snapNotes == null)
            {
                string err;
                snapshotErrors.TryGetValue(selected.FilePath, out err);
                snapshotCardsPanel.Controls.Add(BuildEmptyHint(Lang.T("该快照文件无法解析：\n", "Failed to read snapshot file:\n") + (err ?? Lang.T("未知格式错误", "Unknown format error")), cardWidth));
                return;
            }

            string query = (searchBox.Text ?? string.Empty).Trim();
            int shown = 0;
            for (int i = 0; i < snapNotes.Count; i++)
            {
                Note n = snapNotes[i];
                if (!MatchesQuery(n, query))
                {
                    continue;
                }
                Panel card = BuildNoteCard(n, cardWidth, true);
                snapshotCardsPanel.Controls.Add(card);
                shown++;
            }

            if (shown == 0)
            {
                snapshotCardsPanel.Controls.Add(BuildEmptyHint(Lang.T("该快照中无匹配当前关键词的便签。", "No notes in this snapshot match the search keyword."), cardWidth));
            }
        }
        finally
        {
            snapshotCardsPanel.ResumeLayout(true);
        }
    }

    private void OnDrawSnapshotItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= filteredSnapshots.Count)
        {
            return;
        }
        ArchiveSnapshotInfo info = filteredSnapshots[e.Index];
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        Color bg = selected ? Color.FromArgb(228, 238, 252) : Color.White;
        Color titleFg = selected ? Color.FromArgb(24, 58, 122) : Color.FromArgb(40, 44, 52);
        Color subFg = selected ? Color.FromArgb(62, 92, 150) : Color.FromArgb(120, 126, 136);

        using (SolidBrush bgBrush = new SolidBrush(bg))
        {
            e.Graphics.FillRectangle(bgBrush, e.Bounds);
        }
        using (Pen sep = new Pen(Color.FromArgb(240, 242, 246)))
        {
            e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }

        string countHint = string.Empty;
        List<Note> cached;
        if (snapshotCache.TryGetValue(info.FilePath, out cached) && cached != null)
        {
            countHint = string.Format(Lang.T(" ({0}张)", " ({0})"), cached.Count);
        }

        Rectangle topRect = new Rectangle(e.Bounds.Left + S(10), e.Bounds.Top + S(4), e.Bounds.Width - S(16), e.Bounds.Height / 2);
        Rectangle botRect = new Rectangle(e.Bounds.Left + S(10), e.Bounds.Top + e.Bounds.Height / 2, e.Bounds.Width - S(16), e.Bounds.Height / 2 - S(2));

        string datePart = info.Timestamp != DateTime.MinValue
            ? info.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : info.DisplayLabel;
        TextRenderer.DrawText(e.Graphics, datePart + countHint, smallFont, topRect, titleFg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        string subText = Lang.T("快照", "Snapshot");
        if (info.Timestamp != DateTime.MinValue)
        {
            DateTime today = DateTime.Today;
            if (info.Timestamp.Date == today)
            {
                subText = Lang.T("今天 · ", "Today · ") + info.Timestamp.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
            else if (info.Timestamp.Date == today.AddDays(-1))
            {
                subText = Lang.T("昨天 · ", "Yesterday · ") + info.Timestamp.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
            else
            {
                subText = Lang.IsEnglish
                    ? info.Timestamp.ToString("MMM dd HH:mm", CultureInfo.InvariantCulture)
                    : info.Timestamp.ToString("MM月dd日 HH:mm", CultureInfo.InvariantCulture);
            }
        }
        TextRenderer.DrawText(e.Graphics, subText, smallFont, botRect, subFg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private int GetCardWidth(FlowLayoutPanel host)
    {
        int w = host.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - S(32);
        return Math.Max(S(260), w);
    }

    private void UpdateCardsWidth(FlowLayoutPanel host)
    {
        if (updatingLayout)
        {
            return;
        }
        int cardWidth = GetCardWidth(host);
        host.SuspendLayout();
        try
        {
            foreach (Control c in host.Controls)
            {
                Panel card = c as Panel;
                if (card != null && Math.Abs(card.Width - cardWidth) > 2)
                {
                    card.Width = cardWidth;
                    LayoutCardChildren(card);
                }
            }
        }
        finally
        {
            host.ResumeLayout(true);
        }
    }

    private void LayoutCardChildren(Panel card)
    {
        int pad = S(12);
        int innerWidth = Math.Max(S(160), card.Width - pad * 2);
        int y = pad;

        foreach (Control child in card.Controls)
        {
            string tag = child.Tag as string;
            if (tag == "header")
            {
                child.Bounds = new Rectangle(pad, y, innerWidth, S(22));
                y = child.Bottom + S(6);
            }
            else if (tag == "task")
            {
                Size measured = TextRenderer.MeasureText(
                    child.Text,
                    child.Font,
                    new Size(innerWidth, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                int h = Math.Max(S(20), measured.Height + S(4));
                child.Bounds = new Rectangle(pad, y, innerWidth, h);
                y = child.Bottom + S(3);
            }
            else if (tag == "thumb")
            {
                int thumbH = S(104);
                child.Bounds = new Rectangle(pad, y, innerWidth, thumbH);
                y = child.Bottom + S(6);
            }
            else if (tag == "footer")
            {
                y += S(6);
                child.Bounds = new Rectangle(pad, y, innerWidth, S(30));
                y = child.Bottom + pad;
            }
        }
        card.Height = Math.Max(S(96), y);
    }

    private static void ClearHostControls(FlowLayoutPanel host)
    {
        List<Control> items = new List<Control>();
        foreach (Control c in host.Controls)
        {
            items.Add(c);
        }
        host.Controls.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            items[i].Dispose();
        }
    }

    private Label BuildEmptyHint(string message, int width)
    {
        Label lbl = new Label();
        lbl.Text = message;
        lbl.Font = uiFont;
        lbl.ForeColor = Color.FromArgb(118, 124, 134);
        lbl.TextAlign = ContentAlignment.MiddleCenter;
        lbl.Size = new Size(width, S(120));
        lbl.Margin = new Padding(S(8), S(20), S(8), S(8));
        return lbl;
    }

    private Panel BuildNoteCard(Note note, int cardWidth, bool fromSnapshot)
    {
        Color paperColor;
        try
        {
            paperColor = ColorTranslator.FromHtml(note.color);
        }
        catch
        {
            paperColor = ColorTranslator.FromHtml(DesktopNotes.Colors[0]);
        }

        Color borderColor = UiTheme.GetNoteBorderColor(paperColor);

        RoundedCardPanel card = new RoundedCardPanel();
        card.BackColor = paperColor;
        card.CardFillColor = paperColor;
        card.CardBorderColor = borderColor;
        card.CornerRadius96 = 10f;
        card.DpiScale = dpiScale;
        card.Width = cardWidth;
        card.Margin = new Padding(S(8), S(8), S(8), S(2));

        int total = note.tasks != null ? note.tasks.Count : 0;
        int done = 0;
        if (note.tasks != null)
        {
            for (int i = 0; i < note.tasks.Count; i++)
            {
                if (note.tasks[i] != null && note.tasks[i].done)
                {
                    done++;
                }
            }
        }

        string badge = string.Empty;
        if (fromSnapshot)
        {
            if (note.closed)
            {
                badge += Lang.T(" · [已关闭]", " · [Closed]");
            }
            if (app.HasNoteWithId(note.id))
            {
                badge += Lang.T(" · [当前存在同 ID]", " · [Active ID]");
            }
        }
        else if (!string.IsNullOrWhiteSpace(note.createdAt))
        {
            DateTime createdUtc;
            if (DateTime.TryParse(note.createdAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out createdUtc))
            {
                badge += Lang.T(" · 创建于 ", " · Created ") + createdUtc.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
            }
        }

        string titlePrefix = !string.IsNullOrWhiteSpace(note.title) ? (note.title.Trim() + " · ") : string.Empty;
        Label header = new Label();
        header.Tag = "header";
        header.Font = boldFont;
        header.ForeColor = Color.FromArgb(62, 56, 49);
        if (note.IsImageNote())
        {
            header.Text = string.Format(
                Lang.T("贴图便签 · {0}×{1}{2}", "Pinned Image · {0}×{1}{2}"),
                note.imageWidth,
                note.imageHeight,
                badge);
        }
        else
        {
            header.Text = string.Format(
                Lang.T("{0}{1} · {2} 项待办（已完成 {3}）{4}", "{0}{1} · {2} tasks ({3} done){4}"),
                titlePrefix,
                DesktopNotes.GetColorDisplayName(note.color),
                total,
                done,
                badge);
        }
        header.TextAlign = ContentAlignment.MiddleLeft;
        card.Controls.Add(header);

        if (note.IsImageNote())
        {
            Bitmap thumb = app.Store.LoadPinImage(note.imagePath);
            if (thumb != null)
            {
                PictureBox pic = new PictureBox();
                pic.Tag = "thumb";
                pic.SizeMode = PictureBoxSizeMode.Zoom;
                pic.BackColor = Color.Transparent;
                pic.Image = thumb;
                pic.Disposed += delegate
                {
                    if (pic.Image != null)
                    {
                        pic.Image.Dispose();
                        pic.Image = null;
                    }
                };
                card.Controls.Add(pic);
            }
            else
            {
                Label missingLbl = new Label();
                missingLbl.Tag = "task";
                missingLbl.Font = uiFont;
                missingLbl.ForeColor = Color.FromArgb(140, 120, 110);
                missingLbl.Text = Lang.T("(贴图文件未找到)", "(Pinned image file missing)");
                card.Controls.Add(missingLbl);
            }
        }
        else if (total == 0)
        {
            Label emptyTask = new Label();
            emptyTask.Tag = "task";
            emptyTask.Font = uiFont;
            emptyTask.ForeColor = Color.FromArgb(118, 112, 105);
            emptyTask.Text = Lang.T("(空白便签)", "(Empty note)");
            card.Controls.Add(emptyTask);
        }
        else
        {
            int limit = Math.Min(total, 12);
            for (int i = 0; i < limit; i++)
            {
                TaskItem t = note.tasks[i];
                if (t == null)
                {
                    continue;
                }
                Label taskLbl = new Label();
                taskLbl.Tag = "task";
                taskLbl.Font = t.done ? strikeFont : uiFont;
                taskLbl.ForeColor = t.done ? Color.DimGray : Color.FromArgb(44, 40, 36);
                taskLbl.Text = (t.done ? "✓  " : "•  ") + (t.text ?? string.Empty);
                card.Controls.Add(taskLbl);
            }
            if (total > limit)
            {
                Label moreLbl = new Label();
                moreLbl.Tag = "task";
                moreLbl.Font = smallFont;
                moreLbl.ForeColor = Color.FromArgb(100, 96, 90);
                moreLbl.Text = string.Format(Lang.T("…… 其余 {0} 项待办请恢复后查看", "... {0} more items (restore to view all)"), total - limit);
                card.Controls.Add(moreLbl);
            }
        }

        Panel footer = new Panel();
        footer.Tag = "footer";
        footer.BackColor = paperColor;

        int btnW = S(96);
        int btnH = S(26);
        int x = 0;

        if (!fromSnapshot)
        {
            RoundedButton reopenBtn = (RoundedButton)CreateActionButton(Lang.T("放回桌面", "Put Back"), true);
            reopenBtn.ClearColor = paperColor;
            reopenBtn.Bounds = new Rectangle(x, S(2), btnW, btnH);
            reopenBtn.Click += delegate
            {
                app.ReopenAnyNote(note);
                RefreshData();
            };
            footer.Controls.Add(reopenBtn);
            x += btnW + S(8);

            RoundedButton copyBtn = (RoundedButton)CreateActionButton(Lang.T("复制文本", "Copy Text"), false);
            copyBtn.ClearColor = paperColor;
            int copyW = Lang.IsEnglish ? S(88) : S(82);
            copyBtn.Bounds = new Rectangle(x, S(2), copyW, btnH);
            AttachCopyAction(copyBtn, note);
            footer.Controls.Add(copyBtn);
            x += copyW + S(8);

            RoundedButton deleteBtn = (RoundedButton)CreateActionButton(Lang.T("彻底删除", "Delete"), false);
            deleteBtn.ClearColor = paperColor;
            deleteBtn.TextColor = Color.FromArgb(170, 48, 44);
            deleteBtn.BorderColor = Color.FromArgb(224, 178, 174);
            deleteBtn.HoverColor = Color.FromArgb(254, 242, 242);
            deleteBtn.Bounds = new Rectangle(x, S(2), S(82), btnH);
            deleteBtn.Click += delegate
            {
                if (MessageBox.Show(
                        this,
                        Lang.T("确定彻底删除这张已关闭的便签？\n删除前会自动归档当前全部便签。", "Permanently delete this closed note?\nAll active notes will be archived before deletion."),
                        Lang.T("彻底删除便签", "Delete Note Permanently"),
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    return;
                }
                app.DeleteNotePermanently(note);
                RefreshData();
            };
            footer.Controls.Add(deleteBtn);
        }
        else
        {
            RoundedButton restoreBtn = (RoundedButton)CreateActionButton(Lang.T("恢复到桌面", "Restore"), true);
            restoreBtn.ClearColor = paperColor;
            restoreBtn.Bounds = new Rectangle(x, S(2), S(98), btnH);
            restoreBtn.Click += delegate { HandleSnapshotRestore(note); };
            footer.Controls.Add(restoreBtn);
            x += S(98) + S(8);

            RoundedButton copyBtn = (RoundedButton)CreateActionButton(Lang.T("复制文本", "Copy Text"), false);
            copyBtn.ClearColor = paperColor;
            int copyW = Lang.IsEnglish ? S(88) : S(82);
            copyBtn.Bounds = new Rectangle(x, S(2), copyW, btnH);
            AttachCopyAction(copyBtn, note);
            footer.Controls.Add(copyBtn);
        }

        card.Controls.Add(footer);
        LayoutCardChildren(card);
        return card;
    }

    private void AttachCopyAction(Button button, Note note)
    {
        button.Click += delegate
        {
            try
            {
                Clipboard.SetText(NotesStore.FormatPlainText(note));
                button.Text = Lang.T("已复制", "Copied");
                Timer resetTimer = new Timer();
                resetTimer.Interval = 1400;
                resetTimer.Tick += delegate
                {
                    resetTimer.Stop();
                    resetTimer.Dispose();
                    if (!button.IsDisposed)
                    {
                        button.Text = Lang.T("复制文本", "Copy Text");
                    }
                };
                resetTimer.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    Lang.T("无法写入剪贴板：", "Could not copy to clipboard: ") + ex.Message,
                    Lang.T("复制失败", "Copy Failed"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        };
    }

    private void HandleSnapshotRestore(Note snapshotNote)
    {
        bool conflict = app.HasNoteWithId(snapshotNote.id);
        if (!conflict)
        {
            app.RestoreAnyNoteFromSnapshot(snapshotNote, false);
            RefreshData();
            return;
        }

        RestoreConflictAction choice = PromptOverwriteChoice(this);
        if (choice == RestoreConflictAction.RestoreAsNew)
        {
            app.RestoreAnyNoteFromSnapshot(snapshotNote, false);
            RefreshData();
        }
        else if (choice == RestoreConflictAction.OverwriteExisting)
        {
            app.RestoreAnyNoteFromSnapshot(snapshotNote, true);
            RefreshData();
        }
    }

    public static RestoreConflictAction PromptOverwriteChoice(IWin32Window owner)
    {
        float scale = 1f;
        Control ownerCtrl = owner as Control;
        if (ownerCtrl != null)
        {
            scale = DpiHelper.GetScaleForControl(ownerCtrl);
        }
        int w = DpiHelper.Scale(Lang.IsEnglish ? 468 : 430, scale);
        int h = DpiHelper.Scale(175, scale);
        int pad = DpiHelper.Scale(18, scale);

        RestoreConflictAction result = RestoreConflictAction.Cancel;
        using (Form dlg = new Form())
        {
            dlg.Text = Lang.T("发现相同 ID 便签", "Duplicate Note ID Found");
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MinimizeBox = false;
            dlg.MaximizeBox = false;
            dlg.ShowInTaskbar = false;
            dlg.AutoScaleMode = AutoScaleMode.None;
            dlg.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            dlg.ClientSize = new Size(w, h);
            dlg.BackColor = Color.White;

            using (Font msgFont = new Font(Lang.UiFontName, 9.5f))
            {
                Label msg = new Label();
                msg.Font = msgFont;
                msg.ForeColor = Color.FromArgb(40, 44, 52);
                msg.Text = Lang.T(
                    "当前便签列表中已存在同一张便签（同 ID）。\n请选择恢复方式：\n• 作为新便签恢复：保留当前便签，额外生成一份副本；\n• 覆盖当前便签：覆盖前会自动归档一份当前快照。",
                    "A note with the same ID already exists.\nChoose how to restore it:\n• Restore as New Copy: Keep your current note and add a copy.\n• Overwrite Current: Archive current notes, then replace it.");
                msg.Bounds = new Rectangle(pad, pad, w - pad * 2, DpiHelper.Scale(92, scale));

                int btnH = DpiHelper.Scale(30, scale);
                int btnY = h - pad - btnH;

                RoundedButton asNewBtn = new RoundedButton();
                asNewBtn.Font = msgFont;
                asNewBtn.Text = Lang.T("作为新便签恢复", "Restore as New Copy");
                asNewBtn.CornerRadius96 = 6f;
                asNewBtn.DpiScale = scale;
                asNewBtn.FillColor = Color.FromArgb(52, 92, 168);
                asNewBtn.HoverColor = Color.FromArgb(42, 76, 146);
                asNewBtn.PressedColor = Color.FromArgb(34, 62, 122);
                asNewBtn.TextColor = Color.White;
                asNewBtn.DrawBorder = false;
                asNewBtn.Bounds = new Rectangle(pad, btnY, DpiHelper.Scale(Lang.IsEnglish ? 142 : 128, scale), btnH);
                asNewBtn.Click += delegate
                {
                    result = RestoreConflictAction.RestoreAsNew;
                    dlg.DialogResult = DialogResult.OK;
                    dlg.Close();
                };

                RoundedButton overwriteBtn = new RoundedButton();
                overwriteBtn.Font = msgFont;
                overwriteBtn.Text = Lang.T("覆盖当前便签", "Overwrite Current");
                overwriteBtn.CornerRadius96 = 6f;
                overwriteBtn.DpiScale = scale;
                overwriteBtn.FillColor = Color.White;
                overwriteBtn.HoverColor = Color.FromArgb(254, 242, 242);
                overwriteBtn.PressedColor = Color.FromArgb(248, 228, 228);
                overwriteBtn.TextColor = Color.FromArgb(165, 58, 42);
                overwriteBtn.BorderColor = Color.FromArgb(224, 178, 174);
                overwriteBtn.Bounds = new Rectangle(asNewBtn.Right + DpiHelper.Scale(8, scale), btnY, DpiHelper.Scale(Lang.IsEnglish ? 130 : 116, scale), btnH);
                overwriteBtn.Click += delegate
                {
                    result = RestoreConflictAction.OverwriteExisting;
                    dlg.DialogResult = DialogResult.OK;
                    dlg.Close();
                };

                RoundedButton cancelBtn = new RoundedButton();
                cancelBtn.Font = msgFont;
                cancelBtn.Text = Lang.T("取消", "Cancel");
                cancelBtn.CornerRadius96 = 6f;
                cancelBtn.DpiScale = scale;
                cancelBtn.FillColor = Color.White;
                cancelBtn.HoverColor = Color.FromArgb(244, 246, 248);
                cancelBtn.PressedColor = Color.FromArgb(232, 236, 242);
                cancelBtn.TextColor = Color.FromArgb(72, 76, 84);
                cancelBtn.BorderColor = Color.FromArgb(208, 213, 221);
                cancelBtn.Bounds = new Rectangle(w - pad - DpiHelper.Scale(72, scale), btnY, DpiHelper.Scale(72, scale), btnH);
                cancelBtn.Click += delegate
                {
                    result = RestoreConflictAction.Cancel;
                    dlg.DialogResult = DialogResult.Cancel;
                    dlg.Close();
                };

                dlg.AcceptButton = asNewBtn;
                dlg.CancelButton = cancelBtn;
                dlg.Controls.AddRange(new Control[] { msg, asNewBtn, overwriteBtn, cancelBtn });
                dlg.ShowDialog(owner);
            }
        }
        return result;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (strikeFont != null) strikeFont.Dispose();
            if (smallFont != null) smallFont.Dispose();
            if (boldFont != null) boldFont.Dispose();
            if (uiFont != null) uiFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
