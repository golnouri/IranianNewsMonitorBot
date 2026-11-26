
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NewsMonitorBot.Data;
using NewsMonitorBot.Models;
using NewsMonitorBot.Services;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace NewsMonitorBot;

public class BotWorker : BackgroundService
{
    private readonly ITelegramBotClient _bot;
    private readonly RssReaderService _rssReader;
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly HashSet<long> _waitingForSearch = [];
    private readonly HashSet<long> _waitingForStop = [];

    private const int PageSize = 5;

    public BotWorker(
        ITelegramBotClient bot,
        RssReaderService rssReader,
        IServiceScopeFactory scopeFactory)
    {
        _bot = bot;
        _rssReader = rssReader;
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _bot.StartReceiving(
            updateHandler: HandleUpdateAsync,
            errorHandler: HandlePollingErrorAsync,
            cancellationToken: stoppingToken);

        await Task.Delay(
            Timeout.Infinite,
            stoppingToken);
    }

    private async Task HandleUpdateAsync(
        ITelegramBotClient bot,
        Update update,
        CancellationToken ct)
    {
        // مدیریت صفحه بندی اخبار
        if (update.CallbackQuery is { } callback)
        {
            if (callback.Data?.StartsWith("news:") == true)
            {
                await bot.AnswerCallbackQuery(
                    callback.Id,
                    cancellationToken: ct);

                if (callback.Message is not null &&
                    int.TryParse(callback.Data[5..], out int page))
                {
                    await ShowNewsAsync(
                        callback.Message.Chat.Id,
                        page,
                        ct);
                }
            }

            return;
        }

        if (update.Message?.Text is not string text)
            return;

        text = text.Trim();

        long chatId = update.Message.Chat.Id;

        // شروع بات
        if (text == "/start")
        {
            _waitingForSearch.Remove(chatId);
            _waitingForStop.Remove(chatId);

            var keyboard = new ReplyKeyboardMarkup(
                new[]
                {
                    new KeyboardButton[]
                    {
                        new("📰 مشاهده آخرین اخبار")
                    },
                    new KeyboardButton[]
                    {
                        new("🔎 رصد موضوع خاص"),
                        new("⏹ توقف رصد")
                    }
                })
            {
                ResizeKeyboard = true
            };

            await bot.SendMessage(
                chatId,
                "سلام! به ربات رصد اخبار خوش آمدید. 📰\n\n" +
                "چه کاری می خواهید انجام دهید؟\n\n" +
                "برای مشاهده موضوعات فعال دستور /topics را ارسال کنید.\n\n" +
                "توسعه دهنده: مجتبی گل نوری",
                replyMarkup: keyboard,
                cancellationToken: ct);

            return;
        }

        // مشاهده موضوعات فعال
        if (text == "/topics")
        {
            _waitingForSearch.Remove(chatId);
            _waitingForStop.Remove(chatId);

            await ShowTopicsAsync(chatId, ct);
            return;
        }

        // مشاهده آخرین اخبار
        if (text == "📰 مشاهده آخرین اخبار")
        {
            _waitingForSearch.Remove(chatId);
            _waitingForStop.Remove(chatId);

            await ShowNewsAsync(chatId, 0, ct);
            return;
        }

        // شروع ثبت موضوع
        if (text == "🔎 رصد موضوع خاص")
        {
            _waitingForStop.Remove(chatId);
            _waitingForSearch.Add(chatId);

            await bot.SendMessage(
                chatId,
                "عبارت مورد نظر برای رصد اخبار را وارد کنید.\n\n" +
                "مثال:\n" +
                "هوش مصنوعی\n" +
                "کنکور ۱۴۰۵\n" +
                "قیمت طلا\n\n" +
                "بات هر ۱۰ ثانیه اخبار مرتبط را بررسی می کند.",
                cancellationToken: ct);

            return;
        }

        // توقف رصد یک یا تمام موضوعات
        if (text == "⏹ توقف رصد")
        {
            _waitingForSearch.Remove(chatId);
            _waitingForStop.Add(chatId);

            await bot.SendMessage(
                chatId,
                "موضوعی را که می خواهید متوقف کنید وارد کنید.\n\n" +
                "برای توقف تمام موضوعات، عبارت «همه» را ارسال کنید.",
                cancellationToken: ct);

            return;
        }

        // ثبت موضوع جدید
        if (_waitingForSearch.Contains(chatId))
        {
            _waitingForSearch.Remove(chatId);

            await AddKeywordAsync(chatId, text, ct);
            return;
        }

        // توقف موضوع
        if (_waitingForStop.Contains(chatId))
        {
            _waitingForStop.Remove(chatId);

            await StopKeywordAsync(chatId, text, ct);
            return;
        }
    }

    // ثبت موضوع در دیتابیس
    private async Task AddKeywordAsync(
        long chatId,
        string keyword,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(keyword) ||
            keyword.Length > 200)
        {
            await _bot.SendMessage(
                chatId,
                "عبارت باید بین ۱ تا ۲۰۰ کاراکتر باشد.",
                cancellationToken: ct);

            return;
        }

        using var scope = _scopeFactory.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<BotDbContext>();

        var existingKeywords = await db.MonitoringKeywords
            .Where(x => x.ChatId == chatId)
            .ToListAsync(ct);

        string normalized = Normalize(keyword);

        var existing = existingKeywords.FirstOrDefault(
            x => Normalize(x.Keyword) == normalized);

        if (existing is not null)
        {
            if (existing.IsActive)
            {
                await _bot.SendMessage(
                    chatId,
                    $"موضوع «{existing.Keyword}» از قبل فعال است.",
                    cancellationToken: ct);

                return;
            }

            existing.IsActive = true;
            existing.Keyword = keyword;
        }
        else
        {
            db.MonitoringKeywords.Add(
                new MonitoringKeyword
                {
                    ChatId = chatId,
                    Keyword = keyword,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                });
        }

        await db.SaveChangesAsync(ct);

        await _bot.SendMessage(
            chatId,
            $"✅ موضوع «{keyword}» با موفقیت ثبت شد.\n\n" +
            "از این پس اخبار مرتبط هر ۱۰ ثانیه بررسی می شوند.\n\n" +
            "برای مشاهده موضوعات فعال /topics را ارسال کنید.",
            cancellationToken: ct);
    }

    // توقف موضوع یا تمام موضوعات
    private async Task StopKeywordAsync(
        long chatId,
        string keyword,
        CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<BotDbContext>();

        var activeKeywords = await db.MonitoringKeywords
            .Where(x => x.ChatId == chatId && x.IsActive)
            .ToListAsync(ct);

        if (keyword.Equals("همه", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var item in activeKeywords)
                item.IsActive = false;

            await db.SaveChangesAsync(ct);

            await _bot.SendMessage(
                chatId,
                "⏹ تمام موضوعات رصد متوقف شدند.",
                cancellationToken: ct);

            return;
        }

        string normalized = Normalize(keyword);

        var target = activeKeywords.FirstOrDefault(
            x => Normalize(x.Keyword) == normalized);

        if (target is null)
        {
            await _bot.SendMessage(
                chatId,
                "این موضوع در فهرست موضوعات فعال شما وجود ندارد.",
                cancellationToken: ct);

            return;
        }

        target.IsActive = false;

        await db.SaveChangesAsync(ct);

        await _bot.SendMessage(
            chatId,
            $"⏹ رصد موضوع «{target.Keyword}» متوقف شد.",
            cancellationToken: ct);
    }

    // نمایش موضوعات فعال
    private async Task ShowTopicsAsync(
        long chatId,
        CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<BotDbContext>();

        var keywords = await db.MonitoringKeywords
            .AsNoTracking()
            .Where(x => x.ChatId == chatId && x.IsActive)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(ct);

        if (keywords.Count == 0)
        {
            await _bot.SendMessage(
                chatId,
                "در حال حاضر هیچ موضوع فعالی برای رصد ندارید.",
                cancellationToken: ct);

            return;
        }

        var message = new StringBuilder();

        message.AppendLine("📌 <b>موضوعات فعال شما</b>");
        message.AppendLine();

        foreach (var item in keywords)
        {
            message.AppendLine(
                $"🔹 {WebUtility.HtmlEncode(item.Keyword)}");
        }

        message.AppendLine();
        message.AppendLine("برای توقف یک موضوع از دکمه توقف رصد استفاده کنید.");

        await _bot.SendMessage(
            chatId,
            message.ToString(),
            parseMode: ParseMode.Html,
            cancellationToken: ct);
    }

    // دریافت و نمایش اخبار
    private async Task ShowNewsAsync(
        long chatId,
        int page,
        CancellationToken ct)
    {
        try
        {
            var news = await _rssReader.GetLatestNewsAsync(ct);

            if (news.Count == 0)
            {
                await _bot.SendMessage(
                    chatId,
                    "در حال حاضر خبری از منابع RSS دریافت نشد.",
                    cancellationToken: ct);

                return;
            }

            int totalPages = (int)Math.Ceiling(
                news.Count / (double)PageSize);

            page = Math.Clamp(page, 0, totalPages - 1);

            var pageNews = news
                .Skip(page * PageSize)
                .Take(PageSize)
                .ToList();

            var message = new StringBuilder();

            message.AppendLine("📰 <b>آخرین اخبار</b>");
            message.AppendLine($"صفحه {page + 1} از {totalPages}");
            message.AppendLine();

            foreach (var item in pageNews)
            {
                string title = WebUtility.HtmlEncode(item.Title);
                string source = WebUtility.HtmlEncode(item.SourceName);

                message.AppendLine(
                    $"🔹 <a href=\"{WebUtility.HtmlEncode(item.Url)}\">{title}</a>");

                message.AppendLine($"🗞 منبع: {source}");
                message.AppendLine(
                    $"🕒 {item.PublishedAt:yyyy/MM/dd HH:mm}");

                message.AppendLine();
            }

            var buttons = new List<InlineKeyboardButton>();

            if (page > 0)
            {
                buttons.Add(
                    InlineKeyboardButton.WithCallbackData(
                        "⬅️ اخبار قبلی",
                        $"news:{page - 1}"));
            }

            if (page < totalPages - 1)
            {
                buttons.Add(
                    InlineKeyboardButton.WithCallbackData(
                        "اخبار بعدی ➡️",
                        $"news:{page + 1}"));
            }

            InlineKeyboardMarkup? keyboard = buttons.Count > 0
                ? new InlineKeyboardMarkup(
                    new[] { buttons.ToArray() })
                : null;

            await _bot.SendMessage(
                chatId,
                message.ToString(),
                parseMode: ParseMode.Html,
                replyMarkup: keyboard,
                cancellationToken: ct);
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            await _bot.SendMessage(
                chatId,
                "خطا در دریافت اخبار. لطفاً مجدداً تلاش کنید.",
                cancellationToken: ct);

            Console.WriteLine(ex.Message);
        }
    }

    private static string Normalize(string value)
    {
        return value
            .Replace('ي', 'ی')
            .Replace('ك', 'ک')
            .Replace("\u200c", "")
            .Replace("\u200d", "")
            .Replace("\u0640", "")
            .Trim()
            .ToLowerInvariant();
    }

    private Task HandlePollingErrorAsync(
        ITelegramBotClient bot,
        Exception exception,
        CancellationToken ct)
    {
        Console.WriteLine(exception.Message);

        return Task.CompletedTask;
    }
}
