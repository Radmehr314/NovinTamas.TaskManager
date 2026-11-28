using NovinTamas.Framework.Application;

namespace NovinTamas.TaskManager.Application.Contracts.Query.Report
{
    public class GetAdminActivityReportQuery : IQuery
    {
        public DateTime FromUtc { get; set; }
        public DateTime ToUtc { get; set; }
        public List<string>? AdminIds { get; set; }
    }
}
