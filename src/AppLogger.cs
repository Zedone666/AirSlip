using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

public static class AppLogger
{
    public const int MaxLogFiles = 30;
    public const int MaxLogDays = 14;

    public static string DefaultLogDirectory
    {
        get
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DesktopStickyNotes",
                "logs");
        }
    }

    public static string LogException(string context, Exception ex, string logDirectory)
    {
        string dir = string.IsNullOrWhiteSpace(logDirectory) ? DefaultLogDirectory : logDirectory;
        try
        {
            Directory.CreateDirectory(dir);
            DateTime now = DateTime.Now;
            string file = Path.Combine(
                dir,
                "error-" + now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("============================================================");
            sb.Append("Time: ").AppendLine(now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture));
            sb.Append("Version: ").AppendLine(GetAppVersion());
            sb.Append("OS: ").AppendLine(Environment.OSVersion.ToString());
            sb.Append("Context: ").AppendLine(string.IsNullOrEmpty(context) ? "(unknown)" : context);
            if (ex != null)
            {
                sb.AppendLine(ex.ToString());
            }
            else
            {
                sb.AppendLine("(no exception object)");
            }
            sb.AppendLine();

            File.AppendAllText(file, sb.ToString(), new UTF8Encoding(false));
            PruneOldLogs(dir);
            return file;
        }
        catch
        {
            return null;
        }
    }

    public static void PruneOldLogs(string logDirectory)
    {
        try
        {
            if (!Directory.Exists(logDirectory))
            {
                return;
            }
            string[] files = Directory.GetFiles(logDirectory, "*.log", SearchOption.TopDirectoryOnly);
            if (files.Length == 0)
            {
                return;
            }
            Array.Sort(files, StringComparer.Ordinal);
            DateTime cutoff = DateTime.Now.AddDays(-MaxLogDays);
            int remaining = files.Length;

            for (int i = 0; i < files.Length; i++)
            {
                bool overCount = remaining > MaxLogFiles;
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
                        remaining--;
                    }
                    catch
                    {
                    }
                }
            }
        }
        catch
        {
        }
    }

    private static string GetAppVersion()
    {
        try
        {
            return Assembly.GetExecutingAssembly().GetName().Version.ToString();
        }
        catch
        {
            return "2.11.0.0";
        }
    }
}
