using System.Text.Json;
using MongoDB.Bson;
using MongoDB.Driver;
using NovinTamas.TaskManager.Domain.Models.OutboxMessages;
using NovinTamas.TaskManager.Domain.Common;
using NovinTamas.TaskManager.Domain.Models.Notifications;
using NovinTamas.TaskManager.Infrastructure.Persistance.MongoDocuments.NotificationMongo;

namespace NovinTamas.TaskManager.Infrastructure.Persistance.Repositories
{
    public class TaskNotificationRepository : ITaskNotificationRepository
    {
        private readonly IMongoCollection<NotificationDocument> _collection;

        private static readonly FilterDefinitionBuilder<NotificationDocument> F = Builders<NotificationDocument>.Filter;

        private readonly IOutboxMessageRepository _outbox;

        public TaskNotificationRepository(IMongoDatabase mongoDatabase, IOutboxMessageRepository outbox)
        {
            _outbox = outbox;
            _collection = mongoDatabase.GetCollection<NotificationDocument>("TaskNotifications");
            _ = CreateIndexesAsync();
        }

        private async Task CreateIndexesAsync()
        {
            try
            {
                await _collection.Indexes.CreateOneAsync(new CreateIndexModel<NotificationDocument>(
                    Builders<NotificationDocument>.IndexKeys
                        .Ascending(x => x.CompanyId)
                        .Ascending(x => x.ReceiverUserId)
                        .Ascending(x => x.IsRead)
                        .Descending(x => x.CreatedAt),
                    new CreateIndexOptions { Name = "idx_tasknotifications_receiver" }));
            }
            catch { }
        }

        public async Task<string> AddAsync(TaskNotification notification)
        {
            var doc = NotificationMapper.ToDocument(notification);
            await _collection.InsertOneAsync(doc);
            return doc.Id.ToString();
        }

        public async Task AddManyAsync(IEnumerable<TaskNotification> notifications)
        {
            var added = notifications.ToList();
            var docs = added.Select(NotificationMapper.ToDocument).ToList();

            if (docs.Count == 0) return;

            await _collection.InsertManyAsync(docs);
            await PublishAppNoticesAsync(added);
        }

        /// <summary>The same news for the phones; without it the list in the panel still has everything.</summary>
        private async Task PublishAppNoticesAsync(List<TaskNotification> notifications)
        {
            foreach (var group in notifications.GroupBy(x => new { x.CompanyId, EntityId = EntityOf(x), Title = TitleOf(x), x.Message }))
            {
                try
                {
                    await _outbox.AddAsync(new OutboxMessage
                    {
                        EventType = "app.notice",
                        RoutingKey = "app.notice",
                        Body = JsonSerializer.Serialize(new
                        {
                            companyId = group.Key.CompanyId,
                            userIds = group.Select(x => x.ReceiverUserId).ToList(),
                            type = "task",
                            entityId = group.Key.EntityId,
                            title = group.Key.Title,
                            body = group.Key.Message,
                            createdAt = DateTime.UtcNow
                        }),
                        CreatedAt = DateTime.UtcNow
                    });
                }
                catch (MongoException) { }
            }
        }

        private static string EntityOf(TaskNotification notification) => notification.TaskId;

        private static string TitleOf(TaskNotification notification) => notification.TaskTitle;

        public async Task<PagedResult<TaskNotification>> GetByUserPagedAsync(string companyId, string userId, QueryOptions options, bool onlyUnread)
        {
            var filter = F.And(F.Eq(x => x.CompanyId, companyId), F.Eq(x => x.ReceiverUserId, userId));

            if (onlyUnread)
                filter = F.And(filter, F.Eq(x => x.IsRead, false));

            var totalCount = await _collection.CountDocumentsAsync(filter);
            var limit = options.Limit <= 0 ? 20 : options.Limit;

            var docs = await _collection
                .Find(filter)
                .Sort(Builders<NotificationDocument>.Sort.Descending(x => x.CreatedAt))
                .Skip(Math.Max(options.Skip, 0))
                .Limit(limit)
                .ToListAsync();

            return new PagedResult<TaskNotification>
            {
                Items = docs.Select(NotificationMapper.ToDomain).ToList(),
                TotalCount = totalCount,
                Skip = options.Skip,
                Limit = limit
            };
        }

        public async Task<long> GetUnreadCountAsync(string companyId, string userId)
        {
            var filter = F.And(
                F.Eq(x => x.CompanyId, companyId),
                F.Eq(x => x.ReceiverUserId, userId),
                F.Eq(x => x.IsRead, false));

            return await _collection.CountDocumentsAsync(filter);
        }

        public async Task MarkAsReadAsync(string companyId, string userId, List<string> ids)
        {
            var objectIds = ids
                .Where(id => ObjectId.TryParse(id, out _))
                .Select(ObjectId.Parse)
                .ToList();

            if (objectIds.Count == 0) return;

            var filter = F.And(
                F.Eq(x => x.CompanyId, companyId),
                F.Eq(x => x.ReceiverUserId, userId),
                F.In(x => x.Id, objectIds));

            await _collection.UpdateManyAsync(filter, BuildReadUpdate());
        }

        public async Task MarkAllAsReadAsync(string companyId, string userId)
        {
            var filter = F.And(
                F.Eq(x => x.CompanyId, companyId),
                F.Eq(x => x.ReceiverUserId, userId),
                F.Eq(x => x.IsRead, false));

            await _collection.UpdateManyAsync(filter, BuildReadUpdate());
        }

        public async Task DeleteByTaskIdAsync(string companyId, string taskId)
        {
            await _collection.DeleteManyAsync(F.And(F.Eq(x => x.CompanyId, companyId), F.Eq(x => x.TaskId, taskId)));
        }

        private static UpdateDefinition<NotificationDocument> BuildReadUpdate() =>
            Builders<NotificationDocument>.Update
                .Set(x => x.IsRead, true)
                .Set(x => x.ReadAt, DateTime.UtcNow);
    }
}
