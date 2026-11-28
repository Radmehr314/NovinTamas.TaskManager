using NovinTamas.Framework.Application;
using NovinTamas.Framework.Application.Exceptions;
using NovinTamas.TaskManager.Application.Contracts.Contracts;
using NovinTamas.TaskManager.Application.Contracts.Query.Report;
using NovinTamas.TaskManager.Application.Contracts.QueryResult.Report;
using NovinTamas.TaskManager.Domain;
using NovinTamas.TaskManager.Domain.Enums;
using NovinTamas.TaskManager.Domain.Models.Histories;

namespace NovinTamas.TaskManager.Application.QueryHandlers
{
    public class AdminActivityQueryHandler : IQueryHandler<GetAdminActivityReportQuery, AdminActivityReportResult>
    {
        private const int ScanLimit = 20000;
        private const int TimelineLimit = 500;
        private const int NoteMaxLength = 200;
        private static readonly TimeSpan MaxRange = TimeSpan.FromDays(366);

        private readonly IUnitOfWork _unitOfWork;
        private readonly IUserInfoService _userInfoService;

        public AdminActivityQueryHandler(IUnitOfWork unitOfWork, IUserInfoService userInfoService)
        {
            _unitOfWork = unitOfWork;
            _userInfoService = userInfoService;
        }

        public async Task<AdminActivityReportResult> Handle(GetAdminActivityReportQuery query)
        {
            var user = _userInfoService.GetCurrentUser();
            if (user.Role != "admin")
                throw new UserAccessException("این گزارش فقط برای ادمین‌ها در دسترس است.");

            var fromUtc = DateTime.SpecifyKind(query.FromUtc, DateTimeKind.Utc);
            var toUtc = DateTime.SpecifyKind(query.ToUtc, DateTimeKind.Utc);
            if (toUtc <= fromUtc || toUtc - fromUtc > MaxRange)
                throw new ArgumentException("بازه زمانی گزارش معتبر نیست.");

            var adminIds = query.AdminIds?.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
            if (adminIds is { Count: 0 })
                adminIds = null;

            var entries = await _unitOfWork.HistoryRepository.GetActivitiesAsync(user.CompanyId, fromUtc, toUtc, adminIds, ScanLimit);
            var tasks = (await _unitOfWork.TaskRepository.GetByIdsAsync(user.CompanyId, entries.Take(TimelineLimit).Select(e => e.TaskId)))
                .Where(t => t.Id != null)
                .ToDictionary(t => t.Id!);

            return new AdminActivityReportResult
            {
                FromUtc = fromUtc,
                ToUtc = toUtc,
                Truncated = entries.Count >= ScanLimit,
                Admins = entries
                    .Where(e => !string.IsNullOrWhiteSpace(e.UserId))
                    .GroupBy(e => e.UserId)
                    .Select(g => new AdminActivitySummary
                    {
                        AdminId = g.Key,
                        AdminName = g.Select(e => e.UserName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)),
                        TotalActions = g.Count(),
                        ItemsTouched = g.Select(e => e.TaskId).Distinct().Count(),
                        ByAction = g.GroupBy(e => ActionKey(e.Action)).ToDictionary(a => a.Key, a => a.Count()),
                        FirstActivityAt = g.Min(e => e.CreatedAt),
                        LastActivityAt = g.Max(e => e.CreatedAt),
                    })
                    .OrderByDescending(s => s.TotalActions)
                    .ToList(),
                Timeline = entries.Take(TimelineLimit).Select(e =>
                {
                    tasks.TryGetValue(e.TaskId, out var task);
                    return new AdminActivityItem
                    {
                        AdminId = e.UserId,
                        AdminName = e.UserName,
                        Action = ActionKey(e.Action),
                        ItemId = e.TaskId,
                        ItemCode = task?.Code,
                        ItemTitle = task?.Title,
                        Note = NoteOf(e),
                        CreatedAt = e.CreatedAt,
                    };
                }).ToList(),
            };
        }

        private static string ActionKey(HistoryAction action) => action switch
        {
            HistoryAction.Created => "created",
            HistoryAction.Updated => "updated",
            HistoryAction.StatusChanged => "status-changed",
            HistoryAction.Assigned => "assigned",
            HistoryAction.CommentAdded => "comment",
            HistoryAction.PriorityChanged => "priority-changed",
            HistoryAction.DueDateChanged => "due-date-changed",
            HistoryAction.ChecklistChanged => "checklist-changed",
            HistoryAction.ProgressChanged => "progress-changed",
            HistoryAction.Archived => "archived",
            HistoryAction.Restored => "restored",
            HistoryAction.Deleted => "deleted",
            HistoryAction.AttachmentAdded => "attachment",
            _ => "other",
        };

        private static string? NoteOf(TaskHistory e)
        {
            var change = e.Changes.Values.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.NewValue))
                         ?? e.Changes.Values.FirstOrDefault();
            if (change == null)
                return null;

            var text = !string.IsNullOrWhiteSpace(change.OldValue) && !string.IsNullOrWhiteSpace(change.NewValue)
                ? $"{change.FieldName}: {change.OldValue} ← {change.NewValue}"
                : string.IsNullOrWhiteSpace(change.NewValue) ? change.OldValue : change.NewValue;
            if (string.IsNullOrWhiteSpace(text))
                return null;
            return text.Length > NoteMaxLength ? text[..NoteMaxLength] + "…" : text;
        }
    }
}
