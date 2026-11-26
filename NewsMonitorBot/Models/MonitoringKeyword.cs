
namespace NewsMonitorBot.Models;

public class MonitoringKeyword
{
    public int Id { get; set; }

    public long ChatId { get; set; }

    public string Keyword { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
