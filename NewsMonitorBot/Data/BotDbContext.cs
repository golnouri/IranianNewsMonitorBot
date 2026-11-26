
using Microsoft.EntityFrameworkCore;
using NewsMonitorBot.Models;

namespace NewsMonitorBot.Data;

public class BotDbContext : DbContext
{
    public BotDbContext(DbContextOptions<BotDbContext> options)
        : base(options)
    {
    }

    public DbSet<MonitoringKeyword> MonitoringKeywords => Set<MonitoringKeyword>();

    public DbSet<SentNews> SentNews => Set<SentNews>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<MonitoringKeyword>(entity =>
        {
            entity.HasIndex(x => new { x.ChatId, x.Keyword })
                .IsUnique();

            entity.Property(x => x.Keyword)
                .HasMaxLength(200)
                .IsRequired();
        });

        modelBuilder.Entity<SentNews>(entity =>
        {
            entity.HasIndex(x => new { x.ChatId, x.ContentHash })
                .IsUnique();

            entity.Property(x => x.ContentHash)
                .HasMaxLength(64)
                .IsRequired();
        });
    }
}
