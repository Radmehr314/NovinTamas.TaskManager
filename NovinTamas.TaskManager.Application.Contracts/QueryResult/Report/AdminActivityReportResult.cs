namespace NovinTamas.TaskManager.Application.Contracts.QueryResult.Report
{
    public class AdminActivityReportResult
    {
        public DateTime FromUtc { get; set; }
        public DateTime ToUtc { get; set; }
        public bool Truncated { get; set; }
        public List<AdminActivitySummary> Admins { get; set; } = new();
        public List<AdminActivityItem> Timeline { get; set; } = new();
    }

    public class AdminActivitySummary
    {
        public string AdminId { get; set; } = string.Empty;
        public string? AdminName { get; set; }
        public int TotalActions { get; set; }
        public int ItemsTouched { get; set; }
        public Dictionary<string, int> ByAction { get; set; } = new();
        public DateTime? FirstActivityAt { get; set; }
        public DateTime? LastActivityAt { get; set; }
    }

    public class AdminActivityItem
    {
        public string AdminId { get; set; } = string.Empty;
        public string? AdminName { get; set; }
        public string Action { get; set; } = string.Empty;
        public string ItemId { get; set; } = string.Empty;
        public string? ItemCode { get; set; }
        public string? ItemTitle { get; set; }
        public string? Note { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
