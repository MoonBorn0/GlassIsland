using System.Globalization;

namespace GlassIsland.Core;

/// <summary>Arayüz dili. Metinler kodda Türkçe yazılır, İngilizcesi tablodan bulunur.</summary>
public static partial class Lang
{
    static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR"), British = CultureInfo.GetCultureInfo("en-GB");

    public static readonly IReadOnlyDictionary<string, string> EnglishTexts =
        Shell.Concat(Pages).Concat(Texts).Concat(SideProjects).Concat(SideFiles).Concat(SideToday).DistinctBy(p => p.Key).ToDictionary(p => p.Key, p => p.Value);

    public static bool English { get; private set; }

    /// <summary>Tarih ve sayı biçimi; İngilizcede de 24 saat ve gün önce.</summary>
    public static CultureInfo Culture => English ? British : Turkish;

    public static event Action? Changed;

    /// <param name="code">"en" İngilizce, başka her şey Türkçe.</param>
    public static void Use(string code)
    {
        bool english = code == "en";
        if (english == English) return;
        English = english;
        Changed?.Invoke();
    }

    public static string T(string turkish) => English && EnglishTexts.TryGetValue(turkish, out var text) ? text : turkish;

    /// <summary>Metindeki {0}, {1}… yerlerini doldurur.</summary>
    public static string F(string turkish, params object?[] args) => string.Format(Culture, T(turkish), args);

    /// <summary>%80 ya da 80%.</summary>
    public static string Percent(double whole) => English ? $"{Math.Round(whole)}%" : $"%{Math.Round(whole)}";
}
