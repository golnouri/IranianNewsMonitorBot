
# IranianNewsMonitorBot

A Telegram bot built with **.NET 10 Worker Service** that monitors Iranian news RSS feeds and notifies users about news matching their specified keywords.

## Features

- **RSS Monitoring:** Fetches the latest news from multiple Iranian news agencies.
- **Keyword-Based Monitoring:** Tracks news based on user-defined keywords.
- **Multiple Keywords:** Supports searching for multiple keywords simultaneously.
- **Real-Time Notifications:** Sends matching news directly to Telegram users.
- **Start Monitoring:** Allows users to start monitoring their selected keywords.
- **Stop Monitoring:** Users can stop the monitoring process whenever they want.
- **News Details:** Provides news headlines and links to the original articles.
- **Background Service:** Runs continuously using .NET Worker Service.

## Technologies

- C#
- .NET 10
- Worker Service
- Telegram Bot API
- RSS Feeds
- HttpClient
- Dependency Injection
- User Secrets for secure token management

## Prerequisites

- .NET 10 SDK
- A Telegram Bot Token (obtainable from [@BotFather](https://t.me/BotFather))

## Configuration

The Telegram Bot Token is managed using .NET User Secrets during development.

Initialize User Secrets:

```bash
dotnet user-secrets init
```

Set your Telegram Bot Token:

```bash
dotnet user-secrets set "Bot:Token" "YOUR_TELEGRAM_BOT_TOKEN"
```

For production environments, configure the token using an environment variable:

```text
Bot__Token=YOUR_TELEGRAM_BOT_TOKEN
```

## Getting Started

Clone the repository:

```bash
git clone https://github.com/golnouri/IranianNewsMonitorBot.git
```

Navigate to the project directory:

```bash
cd IranianNewsMonitorBot
```

Restore dependencies:

```bash
dotnet restore
```

Build the project:

```bash
dotnet build
```

Run the bot:

```bash
dotnet run
```

## Usage

1. Open the bot in Telegram.
2. Start the bot using `/start`.
3. Enter the keywords you want to monitor.
4. The bot searches the configured RSS feeds for matching news.
5. Receive Telegram notifications whenever matching news is found.
6. Use the stop monitoring command to stop receiving notifications.

## Project Structure

The project is developed using the .NET Worker Service architecture, allowing news monitoring to run as a background process.

## License

© Mojtaba Golnouri\
&#x20;GitHub: [https://github.com/golnouri](https://github.com/golnouri)
