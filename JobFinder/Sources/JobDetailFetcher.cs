using System.Text.RegularExpressions;
using JobFinder.Models;

namespace JobFinder.Sources;

/// <summary>
/// Arama sonucunda ilan metni gelmeyen kaynaklar (LinkedIn, Kariyer.net) için metni ilanın
/// kendi sayfasından çeker. Sadece ek kategorilerdeki YENİ ilanlar için çağrılır.
/// Alınamazsa boş döner; ilan elenmez, "kontrol edilemedi" notuyla gönderilir.
/// </summary>
public sealed class JobDetailFetcher
{
    private readonly HttpClient _http;

    public JobDetailFetcher(HttpClient http) => _http = http;

    private static readonly Regex LinkedInIdRx = new(@"^linkedin:(\d+)$", RegexOptions.Compiled);
    private static readonly Regex LinkedInBodyRx = new(
        @"show-more-less-html__markup[^>]*>(?<d>.*?)</div>",
        RegexOptions.Singleline | RegexOptions.Compiled);
    // schema.org/JobPosting içindeki "description" alanı.
    private static readonly Regex JsonLdDescriptionRx = new(
        @"""description""\s*:\s*""(?<d>(\\.|[^""\\]){100,})""",
        RegexOptions.Compiled);

    public async Task<string> FetchDescriptionAsync(JobPosting job, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(job.Description)) return job.Description;
        try
        {
            var id = LinkedInIdRx.Match(job.DedupKey);
            if (id.Success)
            {
                var html = await GetAsync(
                    $"https://www.linkedin.com/jobs-guest/jobs/api/jobPosting/{id.Groups[1].Value}", ct);
                var body = LinkedInBodyRx.Match(html);
                return body.Success ? TechcareerSource.HtmlToText(body.Groups["d"].Value) : "";
            }

            if (job.Source == "Kariyer.net")
            {
                var html = await GetAsync(job.Url, ct);
                var m = JsonLdDescriptionRx.Match(html);
                return m.Success
                    ? TechcareerSource.HtmlToText(Regex.Unescape(m.Groups["d"].Value))
                    : "";
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[detay] {job.Url}: {ex.Message}");
        }
        return "";
    }

    private async Task<string> GetAsync(string url, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var resp = await _http.GetAsync(url, ct);
            // Hız sınırı: kaynakları yormamak için her istekten sonra bekle.
            await Task.Delay(TimeSpan.FromMilliseconds(1500), ct);
            if (resp.IsSuccessStatusCode) return await resp.Content.ReadAsStringAsync(ct);
            if ((int)resp.StatusCode != 429 || attempt == 2)
                throw new HttpRequestException($"HTTP {(int)resp.StatusCode}");
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
        }
    }
}
