using System;
using System.Globalization;

public static class Lang
{
    public const string ModeAuto = "auto";
    public const string ModeZh = "zh";
    public const string ModeEn = "en";

    private static string currentPref = ModeAuto;
    private static bool isEnglish = DetectSystemEnglish();

    public static string CurrentPreference
    {
        get { return currentPref; }
    }

    public static bool IsEnglish
    {
        get { return isEnglish; }
    }

    public static string UiFontName
    {
        get { return isEnglish ? "Segoe UI" : "Microsoft YaHei UI"; }
    }

    public static string NormalizePreference(string pref)
    {
        if (string.Equals(pref, ModeZh, StringComparison.OrdinalIgnoreCase))
        {
            return ModeZh;
        }
        if (string.Equals(pref, ModeEn, StringComparison.OrdinalIgnoreCase))
        {
            return ModeEn;
        }
        return ModeAuto;
    }

    public static bool DetectSystemEnglish()
    {
        try
        {
            string twoLetter = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return !string.Equals(twoLetter, "zh", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static void SetPreference(string pref)
    {
        string norm = NormalizePreference(pref);
        currentPref = norm;
        if (norm == ModeEn)
        {
            isEnglish = true;
        }
        else if (norm == ModeZh)
        {
            isEnglish = false;
        }
        else
        {
            isEnglish = DetectSystemEnglish();
        }
    }

    public static string T(string zh, string en)
    {
        return isEnglish ? en : zh;
    }
}
