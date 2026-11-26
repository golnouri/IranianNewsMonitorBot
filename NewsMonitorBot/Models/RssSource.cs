using System;
using System.Collections.Generic;
using System.Text;

namespace NewsMonitorBot.Models
{
    public class RssSource
    {
        public string Name { get; set; } = string.Empty;

        public string Url { get; set; } = string.Empty;

        public bool Enabled { get; set; } = true;
    }
}
