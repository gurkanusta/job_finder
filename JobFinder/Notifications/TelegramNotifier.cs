using System.Net.Http.Json;
using JobFinder.Models;

namespace JobFinder.Notifications;

/// <summary>
/// Telegram Bot API üzerinden bildirim gönderir. Token ve chat id environment
/// variable'dan okunur (TELEGRAM_BOT_TOKEN, TELEGRAM_CHAT_ID) — asla config'e gömülmez.
/// </summary>
public sealed class TelegramNotifier
{
    private readonly HttpClient _http;
    private readonly string? _token;
    private readonly string? _chatId;
    private readonly bool _dryRun;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_token) && !string.IsNullOrWhiteSpace(_chatId);

    public TelegramNotifier(HttpClient http, bool dryRun)
    {
        _http = http;
        _token = Environment.GetEnvironmentVariable("TELEGRAM_BOT_TOKEN");
        _chatId = Environment.GetEnvironmentVariable("TELEGRAM_CHAT_ID");
        _dryRun = dryRun;
    }

    public async Task<bool> SendJobAsync(JobPosting job, CancellationToken ct)
    {
        // Format: [Kaynak] Şirket — Pozisyon, Konum + link
        var header = string.IsNullOrWhiteSpace(job.Company)
            ? $"[{job.Source}] {job.Title}"
            : $"[{job.Source}] {job.Company} — {job.Title}";
        if (!string.IsNullOrWhiteSpace(job.Location))
            header += $", {job.Location}";

        if (job.Category is not null) header = $"🔹 {job.Category}\n{header}";

        var text = $"{header}\n{job.Url}";
        if (job.Note is not null) text += $"\n{job.Note}";

        if (_dryRun || !IsConfigured)
        {
            Console.WriteLine($"[DRY-RUN telegram] {text.Replace("\n", " | ")}");
            return true;
        }

        var sent = await SendRawAsync(text, ct);
        // Telegram aynı sohbete saniyede ~1 mesaj kabul ediyor.
        await Task.Delay(TimeSpan.FromMilliseconds(1100), ct);
        return sent;
    }

    public async Task<bool> SendRawAsync(string text, CancellationToken ct)
    {
        var url = $"https://api.telegram.org/bot{_token}/sendMessage";
        var payload = new
        {
            chat_id = _chatId,
            text,
            disable_web_page_preview = false,
        };
        for (var attempt = 1; ; attempt++)
        {
            using var resp = await _http.PostAsJsonAsync(url, payload, ct);
            if (resp.IsSuccessStatusCode) return true;

            if ((int)resp.StatusCode == 429 && attempt < 3)
            {
                var wait = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(35);
                await Task.Delay(wait, ct);
                continue;
            }
            var body = await resp.Content.ReadAsStringAsync(ct);
            Console.Error.WriteLine($"[Telegram] Gönderim başarısız ({(int)resp.StatusCode}): {body}");
            return false;
        }
    }
}
