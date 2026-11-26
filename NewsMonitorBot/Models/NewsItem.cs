using System;
using System.Collections.Generic;
using System.Text;

namespace NewsMonitorBot.Models
{
    public class NewsItem
    {
        public int Id { get; set; }

        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public string Url { get; set; } = string.Empty;

        public string SourceName { get; set; } = string.Empty;

        public DateTime PublishedAt { get; set; }

        public string ContentHash { get; set; } = string.Empty;
    }
}
