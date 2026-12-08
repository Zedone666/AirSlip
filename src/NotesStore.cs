using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public class NotesStore
{
    public const int DefaultArchiveMaxFiles = 200;
    public const int DefaultArchiveMaxDays = 30;
    public const int MinArchiveKeepFiles = 30;

    private readonly string path;
    private readonly string settingsPath;
    private string lastArchived;
    private bool archiveLoaded;
    private readonly JavaScriptSerializer json;

    public NotesStore(string path)
        : this(path, null)
    {
    }

    public NotesStore(string path, string settingsFilePath)
    {
        this.json = new JavaScriptSerializer();
        this.json.MaxJsonLength = 16777216;
        this.path = Path.GetFullPath(path);
        this.settingsPath = string.IsNullOrWhiteSpace(settingsFilePath)
            ? Path.Combine(Path.GetDirectoryName(this.path), "settings.json")
            : Path.GetFullPath(settingsFilePath);
    }

    public string FilePath
    {
        get { return path; }
    }

    public string ArchiveDirectory
    {
        get { return Path.Combine(Path.GetDirectoryName(path), "history"); }
    }

    public string ImagesDirectory
    {
        get { return Path.Combine(Path.GetDirectoryName(path), "images"); }
    }

    public string SettingsFilePath
    {
        get { return settingsPath; }
    }

    public static void NormalizeSettings(AppSettings s)
    {
        if (s == null)
        {
            return;
        }
        if (Array.IndexOf(DesktopNotes.Colors, s.defaultColor) < 0)
        {
            s.defaultColor = DesktopNotes.Colors[0];
        }
        if (string.IsNullOrWhiteSpace(s.defaultFontFamily))
        {
            s.defaultFontFamily = "Microsoft YaHei UI";
        }
        if (s.hotkeyModifiers <= 0 || (s.hotkeyModifiers & 0x07) == 0)
        {
            s.hotkeyModifiers = (int)(GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_ALT);
        }
        else
        {
            s.hotkeyModifiers = s.hotkeyModifiers & 0x07;
        }
        if (s.hotkeyKey <= 0 || s.hotkeyKey > 255)
        {
            s.hotkeyKey = (int)System.Windows.Forms.Keys.P;
        }
        if (string.IsNullOrWhiteSpace(s.customDataDir))
        {
            s.customDataDir = null;
        }
        else
        {
            s.customDataDir = s.customDataDir.Trim();
        }
        s.language = Lang.NormalizePreference(s.language);
        if (s.quickCaptureModifiers <= 0 || (s.quickCaptureModifiers & 0x07) == 0)
        {
            s.quickCaptureModifiers = (int)(GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_ALT);
        }
        else
        {
            s.quickCaptureModifiers = s.quickCaptureModifiers & 0x07;
        }
        if (s.quickCaptureKey <= 0 || s.quickCaptureKey > 255)
        {
            s.quickCaptureKey = (int)System.Windows.Forms.Keys.N;
        }
        if (string.IsNullOrWhiteSpace(s.lastQuickCaptureNoteId))
        {
            s.lastQuickCaptureNoteId = null;
        }
        else
        {
            s.lastQuickCaptureNoteId = s.lastQuickCaptureNoteId.Trim();
        }
        if (s.pinImageModifiers <= 0 || (s.pinImageModifiers & 0x07) == 0)
        {
            s.pinImageModifiers = (int)(GlobalHotkeyWindow.MOD_CONTROL | GlobalHotkeyWindow.MOD_ALT);
        }
        else
        {
            s.pinImageModifiers = s.pinImageModifiers & 0x07;
        }
        if (s.pinImageKey <= 0 || s.pinImageKey > 255)
        {
            s.pinImageKey = (int)System.Windows.Forms.Keys.V;
        }
    }

    public AppSettings ReadSettings()
    {
        AppSettings result = null;
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                result = json.Deserialize<AppSettings>(File.ReadAllText(SettingsFilePath));
            }
        }
        catch
        {
            result = null;
        }
        if (result == null)
        {
            result = new AppSettings();
        }
        NormalizeSettings(result);
        return result;
    }

    public void SaveSettings(AppSettings settings)
    {
        AppSettings safe = settings ?? new AppSettings();
        NormalizeSettings(safe);
        string targetPath = SettingsFilePath;
        string dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        string tmp = targetPath + ".tmp";
        File.WriteAllText(tmp, json.Serialize(safe), new UTF8Encoding(false));
        if (File.Exists(targetPath))
        {
            File.Replace(tmp, targetPath, null);
        }
        else
        {
            File.Move(tmp, targetPath);
        }
    }

    public List<Note> Read()
    {
        if (!File.Exists(path))
        {
            return new List<Note>();
        }
        return Parse(File.ReadAllText(path));
    }

    public List<Note> Parse(string data)
    {
        List<Note> list = json.Deserialize<List<Note>>(data);
        if (list == null)
        {
            throw new InvalidDataException(Lang.T("需要便签数组。", "Expected a JSON array of notes."));
        }

        foreach (Note note in list)
        {
            if (note == null ||
                note.tasks == null ||
                Array.IndexOf(DesktopNotes.Colors, note.color) < 0 ||
                double.IsNaN(note.x) ||
                double.IsNaN(note.y) ||
                double.IsInfinity(note.x) ||
                double.IsInfinity(note.y))
            {
                throw new InvalidDataException(Lang.T("便签数据格式不正确。", "Invalid note data format."));
            }

            foreach (TaskItem task in note.tasks)
            {
                if (task == null || task.text == null)
                {
                    throw new InvalidDataException(Lang.T("待办数据格式不正确。", "Invalid task item format."));
                }
            }

            NormalizeOptionalFields(note);
        }

        return list;
    }

    public static void NormalizeOptionalFields(Note note)
    {
        if (note == null)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(note.closedAt))
        {
            note.closedAt = null;
        }
        else
        {
            note.closedAt = note.closedAt.Trim();
        }
        if (string.IsNullOrWhiteSpace(note.title))
        {
            note.title = null;
        }
        else
        {
            string trimmedTitle = note.title.Trim();
            note.title = trimmedTitle.Length > 80 ? trimmedTitle.Substring(0, 80) : trimmedTitle;
        }
        if (note.width != 0 && (note.width < 200 || note.width > 640))
        {
            note.width = 0;
        }
        if (note.overlayOpacity != 0 && (note.overlayOpacity < 0.15 || note.overlayOpacity > 0.95))
        {
            note.overlayOpacity = 0;
        }
        if (note.overlayContrast != "light" && note.overlayContrast != "force-dark" && note.overlayContrast != "auto")
        {
            note.overlayContrast = "auto";
        }
        if (note.timerMode != "countdown" && note.timerMode != "stopwatch" && note.timerMode != "pomodoro")
        {
            note.timerMode = "countdown";
        }
        if (note.timerMinutes <= 0 || note.timerMinutes > 1440)
        {
            note.timerMinutes = 25;
        }
        if (note.pomodoroFocusMinutes <= 0 || note.pomodoroFocusMinutes > 180)
        {
            note.pomodoroFocusMinutes = 25;
        }
        if (note.pomodoroBreakMinutes <= 0 || note.pomodoroBreakMinutes > 60)
        {
            note.pomodoroBreakMinutes = 5;
        }
        if (note.tasks != null)
        {
            for (int i = 0; i < note.tasks.Count; i++)
            {
                TaskItem t = note.tasks[i];
                if (t == null)
                {
                    continue;
                }
                if (string.IsNullOrWhiteSpace(t.remindAt))
                {
                    t.remindAt = null;
                    t.lastRemindedAt = null;
                }
                if (t.remindRepeat != "daily" && t.remindRepeat != "weekdays" && t.remindRepeat != "weekly")
                {
                    t.remindRepeat = "none";
                }
            }
        }
        if (note.IsImageNote())
        {
            note.imagePath = note.imagePath.Trim();
            if (note.imageScale <= 0.0 || note.imageScale < 0.25 || note.imageScale > 3.0)
            {
                note.imageScale = 1.0;
            }
        }
        else
        {
            note.imagePath = null;
        }
    }

    public static void EnsureMetadata(Note note)
    {
        if (note == null)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(note.id))
        {
            note.id = Guid.NewGuid().ToString("N");
        }
        if (string.IsNullOrWhiteSpace(note.createdAt))
        {
            note.createdAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        }
        NormalizeOptionalFields(note);
    }

    public static string ComputeContentSignature(Note note)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append(note.title ?? string.Empty);
        sb.Append('|');
        sb.Append(note.color ?? string.Empty);
        sb.Append('|');
        sb.Append(note.fontFamily ?? string.Empty);
        if (note.IsImageNote())
        {
            sb.Append("|IMG:");
            sb.Append(note.imagePath ?? string.Empty);
        }
        if (note.tasks != null)
        {
            for (int i = 0; i < note.tasks.Count; i++)
            {
                TaskItem t = note.tasks[i];
                sb.Append('|');
                sb.Append(t.done ? '1' : '0');
                sb.Append(':');
                sb.Append(t.text ?? string.Empty);
            }
        }
        return sb.ToString();
    }

    public static Note CloneNote(Note source, bool assignNewId)
    {
        if (source == null)
        {
            return null;
        }
        Note copy = new Note();
        copy.id = assignNewId ? Guid.NewGuid().ToString("N") : source.id;
        copy.createdAt = assignNewId
            ? DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
            : source.createdAt;
        copy.title = source.title;
        copy.color = source.color;
        copy.fontFamily = source.fontFamily;
        copy.x = source.x;
        copy.y = source.y;
        copy.width = source.width;
        copy.pinned = source.pinned;
        copy.closed = source.closed;
        copy.closedAt = source.closedAt;
        copy.collapsed = source.collapsed;
        copy.overlayOpacity = source.overlayOpacity;
        copy.overlayContrast = source.overlayContrast;
        copy.timerVisible = source.timerVisible;
        copy.timerMode = source.timerMode;
        copy.timerMinutes = source.timerMinutes;
        copy.pomodoroFocusMinutes = source.pomodoroFocusMinutes;
        copy.pomodoroBreakMinutes = source.pomodoroBreakMinutes;
        copy.imagePath = source.imagePath;
        copy.imageWidth = source.imageWidth;
        copy.imageHeight = source.imageHeight;
        copy.imageScale = source.imageScale;
        copy.tasks = new List<TaskItem>();
        if (source.tasks != null)
        {
            for (int i = 0; i < source.tasks.Count; i++)
            {
                TaskItem t = source.tasks[i];
                if (t == null)
                {
                    continue;
                }
                TaskItem item = new TaskItem();
                item.text = t.text ?? string.Empty;
                item.done = t.done;
                item.remindAt = t.remindAt;
                item.remindRepeat = t.remindRepeat;
                item.lastRemindedAt = t.lastRemindedAt;
                copy.tasks.Add(item);
            }
        }
        EnsureMetadata(copy);
        return copy;
    }

    public string SavePinImage(string noteId, Image source, out int naturalW, out int naturalH)
    {
        if (source == null)
        {
            throw new ArgumentNullException("source");
        }
        string safeId = string.IsNullOrWhiteSpace(noteId) ? Guid.NewGuid().ToString("N") : noteId.Trim();
        naturalW = Math.Max(1, source.Width);
        naturalH = Math.Max(1, source.Height);

        Directory.CreateDirectory(ImagesDirectory);
        string fileName = safeId + ".png";
        string fullPath = Path.Combine(ImagesDirectory, fileName);
        string tmpPath = fullPath + ".tmp";
        using (Bitmap normalized = new Bitmap(naturalW, naturalH, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(normalized))
        {
            g.DrawImage(source, 0, 0, naturalW, naturalH);
            normalized.Save(tmpPath, ImageFormat.Png);
        }
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
        File.Move(tmpPath, fullPath);
        return "images/" + fileName;
    }

    public string ResolveImageFullPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }
        string normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Trim();
        if (Path.IsPathRooted(normalized))
        {
            return null;
        }
        string rawDir = Path.GetDirectoryName(path);
        string baseDir = Path.GetFullPath(string.IsNullOrEmpty(rawDir) ? "." : rawDir);
        if (!baseDir.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
        {
            baseDir += Path.DirectorySeparatorChar;
        }
        string candidate = Path.GetFullPath(Path.Combine(baseDir, normalized));
        if (!candidate.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return candidate;
    }

    public Bitmap LoadPinImage(string relativePath)
    {
        string fullPath = ResolveImageFullPath(relativePath);
        if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
        {
            return null;
        }
        try
        {
            byte[] bytes = File.ReadAllBytes(fullPath);
            using (MemoryStream ms = new MemoryStream(bytes))
            using (Image img = Image.FromStream(ms))
            {
                Bitmap copy = new Bitmap(Math.Max(1, img.Width), Math.Max(1, img.Height), PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(copy))
                {
                    g.DrawImage(img, 0, 0, copy.Width, copy.Height);
                }
                return copy;
            }
        }
        catch
        {
            return null;
        }
    }

    public static string FormatPlainText(Note note)
    {
        if (note != null && note.IsImageNote())
        {
            return Lang.T("[贴图便签] ", "[Pinned Image] ") + note.imageWidth + "x" + note.imageHeight;
        }
        if (note == null || note.tasks == null || note.tasks.Count == 0)
        {
            return Lang.T("(空白便签)", "(Empty note)");
        }
        StringBuilder sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(note.title))
        {
            sb.Append("# ");
            sb.Append(note.title.Trim());
        }
        int added = 0;
        for (int i = 0; i < note.tasks.Count; i++)
        {
            TaskItem t = note.tasks[i];
            if (t == null)
            {
                continue;
            }
            if (sb.Length > 0)
            {
                sb.AppendLine();
            }
            sb.Append(t.done ? "- [x] " : "- [ ] ");
            sb.Append(t.text ?? string.Empty);
            added++;
        }
        return added > 0 || sb.Length > 0 ? sb.ToString() : Lang.T("(空白便签)", "(Empty note)");
    }

    public List<ArchiveSnapshotInfo> ListSnapshots()
    {
        List<ArchiveSnapshotInfo> result = new List<ArchiveSnapshotInfo>();
        if (!Directory.Exists(ArchiveDirectory))
        {
            return result;
        }

        string[] files = Directory.GetFiles(ArchiveDirectory, "*.json", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);

        for (int i = files.Length - 1; i >= 0; i--)
        {
            string file = files[i];
            DateTime ts;
            string baseName = Path.GetFileNameWithoutExtension(file);
            if (baseName.Length < 19 ||
                !DateTime.TryParseExact(
                    baseName.Substring(0, 19),
                    "yyyy-MM-dd_HH-mm-ss",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out ts))
            {
                try
                {
                    ts = File.GetLastWriteTime(file);
                }
                catch
                {
                    ts = DateTime.MinValue;
                }
            }

            ArchiveSnapshotInfo info = new ArchiveSnapshotInfo();
            info.FilePath = file;
            info.Timestamp = ts;
            info.DisplayLabel = ts != DateTime.MinValue
                ? ts.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                : baseName;
            result.Add(info);
        }

        return result;
    }

    public List<Note> ReadSnapshot(string filePath)
    {
        return Parse(File.ReadAllText(filePath));
    }

    public void Save(List<Note> notes)
    {
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, json.Serialize(notes), new UTF8Encoding(false));
        if (File.Exists(path))
        {
            File.Replace(tmp, path, null);
        }
        else
        {
            File.Move(tmp, path);
        }
    }

    public string ArchiveLatest()
    {
        if (!File.Exists(path))
        {
            return null;
        }

        string latest = File.ReadAllText(path);
        Parse(latest);

        if (!archiveLoaded)
        {
            string[] existing = Directory.Exists(ArchiveDirectory)
                ? Directory.GetFiles(ArchiveDirectory, "*.json", SearchOption.AllDirectories)
                : new string[0];
            Array.Sort(existing, StringComparer.Ordinal);
            if (existing.Length > 0)
            {
                lastArchived = File.ReadAllText(existing[existing.Length - 1]);
            }
            archiveLoaded = true;
        }

        if (latest == lastArchived)
        {
            return null;
        }

        DateTime now = DateTime.Now;
        string dayDir = Path.Combine(ArchiveDirectory, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(dayDir);

        string fileName = now.ToString("yyyy-MM-dd_HH-mm-ss-fffffff", CultureInfo.InvariantCulture)
            + "_"
            + Guid.NewGuid().ToString("N")
            + ".json";
        string dest = Path.Combine(dayDir, fileName);
        string tmp = dest + ".tmp";

        File.WriteAllText(tmp, latest, new UTF8Encoding(false));
        File.Move(tmp, dest);
        lastArchived = latest;

        PruneArchives(DefaultArchiveMaxFiles, DefaultArchiveMaxDays);
        return dest;
    }

    public int PruneArchives(int maxFiles, int maxDays)
    {
        int deleted = 0;
        try
        {
            if (!Directory.Exists(ArchiveDirectory))
            {
                return 0;
            }

            string[] files = Directory.GetFiles(ArchiveDirectory, "*.json", SearchOption.AllDirectories);
            if (files.Length == 0)
            {
                return 0;
            }

            Array.Sort(files, StringComparer.Ordinal);

            int minKeep = Math.Min(MinArchiveKeepFiles, Math.Max(1, maxFiles));
            DateTime cutoff = DateTime.Now.AddDays(-Math.Max(1, maxDays));
            int remaining = files.Length;

            for (int i = 0; i < files.Length; i++)
            {
                if (remaining <= minKeep)
                {
                    break;
                }

                bool overCount = remaining > maxFiles;
                bool expired = false;
                if (!overCount)
                {
                    try
                    {
                        expired = File.GetLastWriteTime(files[i]) < cutoff;
                    }
                    catch
                    {
                        expired = false;
                    }
                }

                if (overCount || expired)
                {
                    try
                    {
                        File.Delete(files[i]);
                        deleted++;
                        remaining--;
                    }
                    catch
                    {
                    }
                }
            }

            string[] subDirs = Directory.GetDirectories(ArchiveDirectory);
            for (int i = 0; i < subDirs.Length; i++)
            {
                try
                {
                    if (Directory.GetFileSystemEntries(subDirs[i]).Length == 0)
                    {
                        Directory.Delete(subDirs[i], false);
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
        return deleted;
    }
}
