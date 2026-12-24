using System.Text.RegularExpressions;
using JobFinder.Models;
using JobFinder.Sources;

namespace JobFinder.Matching;

/// <summary>
/// Yazılım geliştirme DIŞINDAKİ roller (IT destek, sistem, SAP, veri, test, presales...).
/// Yazılım eşleştirmesinden (JobMatcher) ayrıdır: kendi hariç tutma listesi vardır,
/// İstanbul şartı katıdır ve ilan metnindeki deneyim yılına bakılır.
/// </summary>
public sealed class ExtraMatcher
{
    private readonly ExtraConfig _cfg;
    private readonly List<(string Label, List<Regex> Patterns)> _categories;
    private readonly List<Regex> _excludes;

    public ExtraMatcher(ExtraConfig cfg)
    {
        _cfg = cfg;
        _categories = cfg.Categories
            .Select(c => (c.Label, c.TitleKeywords.Select(ToPattern).ToList()))
            .ToList();
        _excludes = cfg.ExcludeKeywords.Select(ToPattern).ToList();
    }

    /// <summary>Başlık bir ek kategoriye giriyorsa etiketi, girmiyorsa null.</summary>
    public string? Categorize(string title)
    {
        var folded = AtsLocationFilter.Fold(title);
        foreach (var (label, patterns) in _categories)
            if (patterns.Any(p => p.IsMatch(folded)))
                return label;
        return null;
    }

    public bool IsExcludedTitle(string title)
    {
        var folded = AtsLocationFilter.Fold(title);
        return _excludes.Any(p => p.IsMatch(folded));
    }

    /// <summary>Katı konum şartı: lokasyon boşsa ya da İstanbul değilse ilan alınmaz.</summary>
    public static bool IsInLocation(string location, IReadOnlyList<string> allow) =>
        !string.IsNullOrWhiteSpace(location) && AtsLocationFilter.IsAllowed(location, allow);

    public bool AsksTooMuchExperience(string description) =>
        RequiredYears(description) > _cfg.MaxRequiredYears;

    // Kelime başından eşleşir ("noc" → "technology" içinde eşleşmez). 4 harf ve altı
    // kelimeler tam kelime olmalı; uzunlar Türkçe ek alabilir ("uzman" → "uzmanı").
    private static Regex ToPattern(string keyword)
    {
        var k = AtsLocationFilter.Fold(keyword.Trim());
        var end = k.Length <= 4 ? @"(?![\p{L}\p{N}])" : "";
        return new Regex($@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(k)}{end}", RegexOptions.Compiled);
    }

    // Metin Fold'lanmış (ASCII küçük harf) olarak aranır: "yıl" → "yil", "tecrübe" → "tecrube".
    private const string Num = @"(?<n>\d{1,2})\s*(\+|(-|–|—|to|ila)\s*\d{1,2}\s*\+?)?\s*";
    private const string Unit = @"(yil|years?|sene)";

    private static readonly Regex[] ExperiencePatterns =
    {
        // "en az 3 yıl", "minimum 2 years"
        new($@"(en az|minimum|min\.|at least)\s*{Num}{Unit}", RegexOptions.Compiled),
        // "3+ yıl deneyim", "3-5 years of experience"
        new($@"(?<!\d){Num}{Unit}[^.;•]{{0,40}}?(deneyim|tecrube|experience)(?!imiz|miz)", RegexOptions.Compiled),
        // "deneyim: 3 yıl", "experience: 1-3 years"
        new($@"(deneyim|tecrube|experience)\s*:?\s*{Num}{Unit}", RegexOptions.Compiled),
    };

    // "En az 4 yıllık üniversitelerin ... mezunu" deneyim şartı DEĞİL.
    private static readonly Regex EducationContext = new(
        @"universite|fakulte|lisans|bolum|yuksekokul|egitim veren|degree|university",
        RegexOptions.Compiled);

    /// <summary>
    /// İlanın istediği asgari deneyim yılı; metinde bulunamazsa 0. Aralıkta alt sınır
    /// ("1-3 yıl" → 1), birden fazla şart varsa en büyüğü alınır. 15 üstü sayılar
    /// şirket tanıtımı sayılır ("34 years of expertise").
    /// </summary>
    public static int RequiredYears(string description)
    {
        if (string.IsNullOrWhiteSpace(description)) return 0;
        var text = AtsLocationFilter.Fold(description);
        var max = 0;
        foreach (var rx in ExperiencePatterns)
        {
            foreach (Match m in rx.Matches(text))
            {
                var after = text.Substring(m.Index, Math.Min(m.Length + 40, text.Length - m.Index));
                if (EducationContext.IsMatch(after)) continue;
                var n = int.Parse(m.Groups["n"].Value);
                if (n <= 15 && n > max) max = n;
            }
        }
        return max;
    }
}
