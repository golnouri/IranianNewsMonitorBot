
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using NewsMonitorBot;
using NewsMonitorBot.Data;
using NewsMonitorBot.Services;
using Telegram.Bot;

var builder = Host.CreateApplicationBuilder(args);

// تنظیم اجرای برنامه به عنوان Windows Service
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "NewsMonitorBot";
});

var token = builder.Configuration["Bot:Token"]
    ?? throw new InvalidOperationException(
        "Telegram Bot Token is missing.");

builder.Services.AddSingleton<ITelegramBotClient>(
    new TelegramBotClient(token));

// تنظیم دیتابیس SQLite
var connectionString =
    builder.Configuration.GetConnectionString("BotDatabase")
    ?? "Data Source=newsmonitor.db";

builder.Services.AddDbContext<BotDbContext>(options =>
    options.UseSqlite(connectionString));

// تنظیم HTTP Client
builder.Services.AddHttpClient<RssReaderService>(client =>
{
    client.Timeout = Timeout.InfiniteTimeSpan;

    client.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mozilla/5.0 (compatible; NewsMonitorBot/1.0)");
});

builder.Services.AddHostedService<BotWorker>();
builder.Services.AddHostedService<NewsMonitorService>();

var host = builder.Build();

// ایجاد دیتابیس در صورت نبودن
using (var scope = host.Services.CreateScope())
{
    var db = scope.ServiceProvider
        .GetRequiredService<BotDbContext>();

    await db.Database.EnsureCreatedAsync();
}

host.Run();
