
using System.Security.Cryptography;
using System.ServiceModel.Syndication;
using System.Text;
using System.Xml;
using NewsMonitorBot.Models;

namespace NewsMonitorBot.Services;

public class RssReaderService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<RssReaderService> _logger;

    public RssReaderService(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<RssReaderService> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<List<NewsItem>> GetLatestNewsAsync(
        CancellationToken cancellationToken = default)
    {
        var sources = _configuration
            .GetSection("RssSources")
            .Get<List<RssSource>>() ?? [];

        var enabledSources = sources
            .Where(x => x.Enabled &&
                        Uri.TryCreate(x.Url, UriKind.Absolute, out var uri) &&
                        (uri.Scheme == Uri.UriSchemeHttps ||
                         uri.Scheme == Uri.UriSchemeHttp))
            .ToList();

        _logger.LogInformation(
            "Starting RSS reading. Sources: {Count}",
            enabledSources.Count);

        // دریافت هم زمان تمام منابع
        var tasks = enabledSources.Select(
            source => ReadSourceAsync(source, cancellationToken));

        var results = await Task.WhenAll(tasks);

        var allNews = results
            .SelectMany(x => x)
            .GroupBy(x => x.ContentHash)
            .Select(x => x.First())
            .OrderByDescending(x => x.PublishedAt)
            .ToList();

        _logger.LogInformation(
            "RSS reading completed. Total unique news: {Count}",
            allNews.Count);

        return allNews;
    }

    private async Task<List<NewsItem>> ReadSourceAsync(
        RssSource source,
        CancellationToken cancellationToken)
    {
        try
        {
            // برای هر خبرگزاری حداکثر ۸ ثانیه
            using var timeoutCts =
                CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken);

            timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));

            using var response = await _httpClient.GetAsync(
                source.Url,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutCts.Token);

            response.EnsureSuccessStatusCode();

            await using var stream =
                await response.Content.ReadAsStreamAsync(
                    timeoutCts.Token);

            using var reader = XmlReader.Create(
                stream,
                new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null
                });

            var feed = SyndicationFeed.Load(reader);

            if (feed == null)
                return [];

            var newsList = new List<NewsItem>();

            foreach (var item in feed.Items)
            {
                var url = item.Links
                    .FirstOrDefault(x =>
                        x.RelationshipType == "alternate")?.Uri?.ToString()
                    ?? item.Links.FirstOrDefault()?.Uri?.ToString()
                    ?? item.Id;

                if (string.IsNullOrWhiteSpace(url))
                    continue;

                var normalizedUrl = url.Trim().TrimEnd('/').ToLowerInvariant();

                var hash = Convert.ToHexString(
                    SHA256.HashData(
                        Encoding.UTF8.GetBytes(normalizedUrl)));

                newsList.Add(new NewsItem
                {
                    Title = item.Title?.Text ?? "بدون عنوان",

                    Description = item.Summary?.Text ?? string.Empty,

                    Url = url,

                    SourceName = source.Name,

                    PublishedAt =
                        item.PublishDate == DateTimeOffset.MinValue
                        ? DateTime.UtcNow
                        : item.PublishDate.UtcDateTime,

                    ContentHash = hash
                });
            }

            _logger.LogInformation(
                "RSS {Source}: {Count} news received",
                source.Name,
                newsList.Count);

            return newsList;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "RSS source {Source} failed. Skipping...",
                source.Name);

            // خرابی یک منبع، کل سیستم را متوقف نمی کند
            return [];
        }
    }
}
