
using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NewsMonitorBot.Data;
using NewsMonitorBot.Models;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace NewsMonitorBot.Services;

public class NewsMonitorService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITelegramBotClient _bot;
    private readonly ILogger<NewsMonitorService> _logger;

    private static readonly TimeSpan CheckInterval =
        TimeSpan.FromSeconds(10);

    public NewsMonitorService(
        IServiceScopeFactory scopeFactory,
        ITelegramBotClient bot,
        ILogger<NewsMonitorService> logger)
    {
        _scopeFactory = scopeFactory;
        _bot = bot;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "News Monitor Service started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckNewsAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error while monitoring news.");
            }

            try
            {
                await Task.Delay(
                    CheckInterval,
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task CheckNewsAsync(
        CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<BotDbContext>();

        var rssReader = scope.ServiceProvider
            .GetRequiredService<RssReaderService>();

        var keywords = await db.MonitoringKeywords
            .AsNoTracking()
            .Where(x => x.IsActive)
            .ToListAsync(ct);

        if (keywords.Count == 0)
            return;

        var news = await rssReader.GetLatestNewsAsync(ct);

        if (news.Count == 0)
            return;

        int alertsSent = 0;

        foreach (var keyword in keywords)
        {
            foreach (var item in news)
            {
                ct.ThrowIfCancellationRequested();

                if (!IsRelevant(item, keyword.Keyword))
                    continue;

                bool alreadySent = await db.SentNews
                    .AnyAsync(
                        x => x.ChatId == keyword.ChatId &&
                             x.ContentHash == item.ContentHash,
                        ct);

                if (alreadySent)
                    continue;

                try
                {
                    await SendAlertAsync(
                        keyword.ChatId,
                        item,
                        ct);

                    db.SentNews.Add(new SentNews
                    {
                        ChatId = keyword.ChatId,
                        ContentHash = item.ContentHash,
                        SentAt = DateTime.UtcNow
                    });

                    await db.SaveChangesAsync(ct);

                    alertsSent++;

                    _logger.LogInformation(
                        "News alert sent. ChatId: {ChatId}, Keyword: {Keyword}",
                        keyword.ChatId,
                        keyword.Keyword);
                }
                catch (Exception ex)
                    when (ex is not OperationCanceledException)
                {
                    _logger.LogError(
                        ex,
                        "Failed to send news alert to {ChatId}",
                        keyword.ChatId);
                }
            }
        }

        if (alertsSent > 0)
        {
            _logger.LogInformation(
                "Monitoring completed. Alerts sent: {Count}",
                alertsSent);
        }
    }

    private static bool IsRelevant(
        NewsItem item,
        string keyword)
    {
        string normalizedKeyword = Normalize(keyword);

        if (string.IsNullOrWhiteSpace(normalizedKeyword))
            return false;

        string content = Normalize(
            $"{item.Title} {item.Description}");

        return content.Contains(
            normalizedKeyword,
            StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string value)
    {
        value = value
            .Replace('ي', 'ی')
            .Replace('ك', 'ک')
            .Replace("\u200c", "")
            .Replace("\u200d", "")
            .Replace("\u0640", "");

        var normalized = value.Normalize(
            NormalizationForm.FormD);

        var result = new string(
            normalized
                .Where(c =>
                    CharUnicodeInfo.GetUnicodeCategory(c)
                    != UnicodeCategory.NonSpacingMark)
                .ToArray());

        return result.Normalize(NormalizationForm.FormC)
            .Trim()
            .ToLowerInvariant();
    }

    private async Task SendAlertAsync(
        long chatId,
        NewsItem item,
        CancellationToken ct)
    {
        string title = WebUtility.HtmlEncode(item.Title);
        string source = WebUtility.HtmlEncode(item.SourceName);

        string message;

        if (Uri.TryCreate(
            item.Url,
            UriKind.Absolute,
            out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps ||
             uri.Scheme == Uri.UriSchemeHttp))
        {
            string url = WebUtility.HtmlEncode(item.Url);

            message =
                "🔔 <b>هشدار خبر مرتبط</b>\n\n" +
                $"📰 <a href=\"{url}\">{title}</a>\n\n" +
                $"🗞 منبع: {source}\n" +
                $"🕒 زمان انتشار: {item.PublishedAt:yyyy/MM/dd HH:mm}";
        }
        else
        {
            message =
                "🔔 <b>هشدار خبر مرتبط</b>\n\n" +
                $"📰 {title}\n\n" +
                $"🗞 منبع: {source}\n" +
                $"🕒 زمان انتشار: {item.PublishedAt:yyyy/MM/dd HH:mm}";
        }

        await _bot.SendMessage(
            chatId,
            message,
            parseMode: ParseMode.Html,
            cancellationToken: ct);
    }
}
