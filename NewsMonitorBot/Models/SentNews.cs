
namespace NewsMonitorBot.Models;

public class SentNews
{
    public int Id { get; set; }

    public long ChatId { get; set; }

    public string ContentHash { get; set; } = string.Empty;

    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}
