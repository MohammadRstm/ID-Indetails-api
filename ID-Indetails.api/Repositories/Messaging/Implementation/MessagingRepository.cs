using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Files.Abstraction;
using ID_Indetails.api.Repositories.Messaging.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Messaging.Implementation;

public sealed class MessagingRepository(IdIndetailsDbContext db) : IMessagingRepository
{
    public async Task<IReadOnlyList<ChatPerson>> PeopleAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
    {
        var list = ids.ToList();
        return await People(db.Users.Where(u => list.Contains(u.Id)), cancellationToken);
    }

    public Task<IReadOnlyList<ChatPerson>> ActivePeopleAsync(CancellationToken cancellationToken = default)
        => People(db.Users.Where(u => u.Status == UserStatus.Active && u.RoleCode != RoleCodes.Staff), cancellationToken);

    public async Task<IReadOnlyList<ChatTeam>> TeamsAsync(CancellationToken cancellationToken = default)
        => await db.Teams.AsNoTracking()
            .OrderBy(t => t.DomainCode).ThenBy(t => t.Name)
            .Select(t => new ChatTeam(t.Id, t.Name, t.DomainCode))
            .ToListAsync(cancellationToken);

    public Task<Conversation?> ConversationAsync(long id, CancellationToken cancellationToken = default)
        => db.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Conversation?> TeamConversationAsync(long teamId, CancellationToken cancellationToken = default)
        => db.Conversations.SingleOrDefaultAsync(c => c.TeamId == teamId, cancellationToken);

    public Task<Conversation?> AnnouncementsAsync(CancellationToken cancellationToken = default)
        => db.Conversations.OrderBy(c => c.Id).FirstOrDefaultAsync(c => c.Type == ConversationType.Announcements, cancellationToken);

    public Task<Conversation?> DirectConversationAsync(long userA, long userB, CancellationToken cancellationToken = default)
    {
        var (low, high) = userA < userB ? (userA, userB) : (userB, userA);
        return db.Conversations.SingleOrDefaultAsync(c => c.DmUserLowId == low && c.DmUserHighId == high, cancellationToken);
    }

    public async Task<Conversation?> TeamConversationForUpdateAsync(long teamId, CancellationToken cancellationToken = default)
    {
        await db.Database.ExecuteSqlAsync($"SELECT `id` FROM `teams` WHERE `id` = {teamId} FOR UPDATE", cancellationToken);
        return (await db.Conversations
                .FromSql($"SELECT * FROM `conversations` WHERE `team_id` = {teamId} FOR UPDATE")
                .ToListAsync(cancellationToken))
            .SingleOrDefault();
    }

    public async Task<Conversation?> DirectConversationForUpdateAsync(long userA, long userB, CancellationToken cancellationToken = default)
    {
        var (low, high) = userA < userB ? (userA, userB) : (userB, userA);
        await db.Database.ExecuteSqlAsync($"SELECT `id` FROM `users` WHERE `id` = {low} FOR UPDATE", cancellationToken);
        return (await db.Conversations
                .FromSql($"SELECT * FROM `conversations` WHERE `dm_user_low_id` = {low} AND `dm_user_high_id` = {high} FOR UPDATE")
                .ToListAsync(cancellationToken))
            .SingleOrDefault();
    }

    public void Add(Conversation conversation) => db.Conversations.Add(conversation);

    public void Add(Message message) => db.Messages.Add(message);

    public Task<IReadOnlyList<ChatGroup>> GroupsAsync(CancellationToken cancellationToken = default)
        => Groups(db.Conversations.Where(c => c.Type == ConversationType.CustomGroup), cancellationToken);

    public Task<IReadOnlyList<ChatGroup>> GroupsOfAsync(long userId, CancellationToken cancellationToken = default)
        => Groups(db.Conversations.Where(c => c.Type == ConversationType.CustomGroup && c.Members.Any(m => m.UserId == userId)), cancellationToken);

    public async Task<ChatGroup?> GroupAsync(long id, CancellationToken cancellationToken = default)
        => (await Groups(db.Conversations.Where(c => c.Id == id && c.Type == ConversationType.CustomGroup), cancellationToken)).SingleOrDefault();

    public async Task<Conversation?> GroupForUpdateAsync(long id, CancellationToken cancellationToken = default)
    {
        var group = (await db.Conversations
                .FromSql($"SELECT * FROM `conversations` WHERE `id` = {id} AND `type` = 'custom_group' FOR UPDATE")
                .ToListAsync(cancellationToken))
            .SingleOrDefault();
        if (group is not null)
        {
            await db.Entry(group).Collection(g => g.Members).LoadAsync(cancellationToken);
        }

        return group;
    }

    public async Task<IReadOnlyList<StoredFile>> GroupFilesAsync(long conversationId, CancellationToken cancellationToken = default)
    {
        var attached = await db.MessageAttachments
            .Where(a => a.Message.ConversationId == conversationId)
            .Select(a => a.File)
            .ToListAsync(cancellationToken);
        var photo = await db.Files
            .Where(f => db.Conversations.Any(c => c.Id == conversationId && c.PhotoFileId == f.Id))
            .ToListAsync(cancellationToken);
        return [.. attached, .. photo];
    }

    public async Task RemoveGroupAsync(Conversation group, CancellationToken cancellationToken = default)
    {
        await db.ConversationReads.Where(r => r.ConversationId == group.Id).ExecuteDeleteAsync(cancellationToken);
        await db.MessageReads.Where(r => db.Messages.Any(m => m.Id == r.MessageId && m.ConversationId == group.Id)).ExecuteDeleteAsync(cancellationToken);
        // their mentions and attachments go with them (cascade)
        await db.Messages.Where(m => m.ConversationId == group.Id).ExecuteDeleteAsync(cancellationToken);
        db.Conversations.Remove(group);
    }

    public Task<Message?> MessageForDeleteAsync(long id, CancellationToken cancellationToken = default)
        => db.Messages.Include(m => m.Attachments).ThenInclude(a => a.File).SingleOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task RemoveAsync(Message message, CancellationToken cancellationToken = default)
    {
        var previous = await db.Messages
            .Where(m => m.ConversationId == message.ConversationId && m.Id < message.Id)
            .MaxAsync(m => (long?)m.Id, cancellationToken);
        await db.ConversationReads
            .Where(r => r.ConversationId == message.ConversationId && r.LastReadMessageId == message.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.LastReadMessageId, previous), cancellationToken);
        await db.ConversationReads
            .Where(r => r.ConversationId == message.ConversationId && r.LastDeliveredMessageId == message.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.LastDeliveredMessageId, previous), cancellationToken);
        await db.MessageReads.Where(r => r.MessageId == message.Id).ExecuteDeleteAsync(cancellationToken);
        db.Messages.Remove(message);
    }

    public Task<IReadOnlyList<MessageView>> MessagesAsync(long conversationId, long? beforeId, int limit, CancellationToken cancellationToken = default)
    {
        var query = db.Messages.Where(m => m.ConversationId == conversationId);
        if (beforeId is { } before)
        {
            query = query.Where(m => m.Id < before);
        }

        return Views(query.OrderByDescending(m => m.Id).Take(limit), cancellationToken);
    }

    public Task<IReadOnlyList<MessageView>> MessagesByIdAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
    {
        var list = ids.ToList();
        return Views(db.Messages.Where(m => list.Contains(m.Id)), cancellationToken);
    }

    public Task<long?> LastMessageIdAsync(long conversationId, CancellationToken cancellationToken = default)
        => db.Messages.Where(m => m.ConversationId == conversationId).MaxAsync(m => (long?)m.Id, cancellationToken);

    public Task MoveReadMarkerAsync(long userId, long conversationId, long messageId, DateTime now, CancellationToken cancellationToken = default)
        => db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO `conversation_reads` (`user_id`, `conversation_id`, `last_read_message_id`, `updated_at`)
            VALUES ({userId}, {conversationId}, {messageId}, {now}) AS new
            ON DUPLICATE KEY UPDATE
                `updated_at` = IF(new.`last_read_message_id` > COALESCE(`conversation_reads`.`last_read_message_id`, 0), new.`updated_at`, `conversation_reads`.`updated_at`),
                `last_read_message_id` = GREATEST(COALESCE(`conversation_reads`.`last_read_message_id`, 0), new.`last_read_message_id`)
            """,
            cancellationToken);

    public Task<long?> ReadUpToAsync(long userId, long conversationId, CancellationToken cancellationToken = default)
        => db.ConversationReads
            .Where(r => r.UserId == userId && r.ConversationId == conversationId)
            .Select(r => r.LastReadMessageId)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MarkerMove>> MoveDeliveredAsync(
        long userId,
        IReadOnlyCollection<long> conversationIds,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        var ids = conversationIds.ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var newest = await db.Messages.AsNoTracking()
            .Where(m => ids.Contains(m.ConversationId) && m.SenderId != userId)
            .GroupBy(m => m.ConversationId)
            .Select(g => new { ConversationId = g.Key, Last = g.Max(m => m.Id) })
            .ToListAsync(cancellationToken);
        var markers = await db.ConversationReads.AsNoTracking()
            .Where(r => r.UserId == userId && ids.Contains(r.ConversationId))
            .Select(r => new { r.ConversationId, r.LastReadMessageId, r.LastDeliveredMessageId })
            .ToDictionaryAsync(r => r.ConversationId, r => Math.Max(r.LastReadMessageId ?? 0, r.LastDeliveredMessageId ?? 0), cancellationToken);

        var moves = newest
            .Select(n => new MarkerMove(n.ConversationId, markers.GetValueOrDefault(n.ConversationId), n.Last))
            .Where(m => m.To > m.From)
            .ToList();
        foreach (var move in moves)
        {
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO `conversation_reads` (`user_id`, `conversation_id`, `last_delivered_message_id`, `updated_at`)
                VALUES ({userId}, {move.ConversationId}, {move.To}, {now}) AS new
                ON DUPLICATE KEY UPDATE
                    `last_delivered_message_id` = GREATEST(COALESCE(`conversation_reads`.`last_delivered_message_id`, 0), new.`last_delivered_message_id`)
                """,
                cancellationToken);
        }

        return moves;
    }

    public async Task<IReadOnlyList<ReadMarker>> MarkersAsync(IReadOnlyCollection<long> conversationIds, CancellationToken cancellationToken = default)
    {
        var ids = conversationIds.ToList();
        return await db.ConversationReads.AsNoTracking()
            .Where(r => ids.Contains(r.ConversationId))
            .Select(r => new ReadMarker(r.ConversationId, r.UserId, r.LastReadMessageId, r.LastDeliveredMessageId, r.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public Task RecordReadsAsync(
        long userId,
        long conversationId,
        long afterId,
        long upToId,
        DateTime joined,
        DateTime now,
        CancellationToken cancellationToken = default)
        => db.Database.ExecuteSqlAsync(
            $"""
            INSERT IGNORE INTO `message_reads` (`message_id`, `user_id`, `read_at`)
            SELECT `id`, {userId}, {now} FROM `messages`
            WHERE `conversation_id` = {conversationId} AND `id` > {afterId} AND `id` <= {upToId}
                AND `sender_id` <> {userId} AND `created_at` >= {joined}
            """,
            cancellationToken);

    public async Task<IReadOnlyDictionary<long, DateTime>> ReadTimesAsync(long messageId, CancellationToken cancellationToken = default)
        => await db.MessageReads.AsNoTracking()
            .Where(r => r.MessageId == messageId)
            .ToDictionaryAsync(r => r.UserId, r => r.ReadAt, cancellationToken);

    public async Task<IReadOnlyList<long>> SendersBetweenAsync(
        long conversationId,
        long afterId,
        long upToId,
        long exceptUserId,
        CancellationToken cancellationToken = default)
        => await db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.Id > afterId && m.Id <= upToId && m.SenderId != exceptUserId)
            .Select(m => m.SenderId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ConversationState>> StatesAsync(
        long userId,
        IReadOnlyCollection<long> teamIds,
        CancellationToken cancellationToken = default)
    {
        var conversations = await ChatsOf(userId, teamIds)
            .Select(c => new
            {
                c.Id,
                c.Type,
                c.TeamId,
                OtherUserId = c.DmUserLowId == userId ? c.DmUserHighId : c.DmUserLowId,
                LastMessageId = c.Messages.Max(m => (long?)m.Id),
            })
            .ToListAsync(cancellationToken);
        if (conversations.Count == 0)
        {
            return [];
        }

        var ids = conversations.Select(c => c.Id).ToList();
        var joined = await db.Users.Where(u => u.Id == userId).Select(u => u.CreatedAt).SingleAsync(cancellationToken);
        var unread = await (
                from m in Unread(userId, ids, joined)
                group m by m.ConversationId into g
                select new { ConversationId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ConversationId, x => x.Count, cancellationToken);
        var mentioned = (await (
                from m in Unread(userId, ids, joined)
                join x in db.MessageMentions on m.Id equals x.MessageId
                where x.UserId == userId
                select m.ConversationId)
            .Distinct()
            .ToListAsync(cancellationToken))
            .ToHashSet();

        return conversations
            .Select(c => new ConversationState(
                c.Id,
                c.Type,
                c.TeamId,
                c.Type == ConversationType.Dm ? c.OtherUserId : null,
                c.LastMessageId,
                unread.GetValueOrDefault(c.Id),
                mentioned.Contains(c.Id)))
            .ToList();
    }

    public async Task<IReadOnlyList<UnreadChat>> UnreadChatsAsync(
        long userId,
        IReadOnlyCollection<long> teamIds,
        CancellationToken cancellationToken = default)
    {
        var conversations = await ChatsOf(userId, teamIds)
            .Select(c => new { c.Id, c.Type, c.TeamId, OtherUserId = c.DmUserLowId == userId ? c.DmUserHighId : c.DmUserLowId })
            .ToListAsync(cancellationToken);
        if (conversations.Count == 0)
        {
            return [];
        }

        var ids = conversations.Select(c => c.Id).ToList();
        var joined = await db.Users.Where(u => u.Id == userId).Select(u => u.CreatedAt).SingleAsync(cancellationToken);
        var unread = await (
                from m in Unread(userId, ids, joined)
                group m by m.ConversationId into g
                select new { ConversationId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ConversationId, x => x.Count, cancellationToken);
        if (unread.Count == 0)
        {
            return [];
        }

        var unreadIds = unread.Keys.ToList();
        var mentioned = (await (
                from m in Unread(userId, unreadIds, joined)
                join x in db.MessageMentions on m.Id equals x.MessageId
                where x.UserId == userId
                select m.ConversationId)
            .Distinct()
            .ToListAsync(cancellationToken))
            .ToHashSet();

        return conversations
            .Where(c => unread.ContainsKey(c.Id))
            .Select(c => new UnreadChat(c.Id, c.Type, c.TeamId, c.Type == ConversationType.Dm ? c.OtherUserId : null, unread[c.Id], mentioned.Contains(c.Id)))
            .ToList();
    }

    /// <summary>Announcements, the group chats of <paramref name="teamIds"/>, the custom groups the user is in and their direct chats.</summary>
    private IQueryable<Conversation> ChatsOf(long userId, IReadOnlyCollection<long> teamIds)
    {
        var teams = teamIds.ToList();
        return db.Conversations.AsNoTracking()
            .Where(c => c.Type == ConversationType.Announcements
                || (c.TeamId != null && teams.Contains(c.TeamId.Value)) || c.DmUserLowId == userId || c.DmUserHighId == userId
                || (c.Type == ConversationType.CustomGroup && c.Members.Any(m => m.UserId == userId)));
    }

    private static async Task<IReadOnlyList<ChatGroup>> Groups(IQueryable<Conversation> conversations, CancellationToken cancellationToken)
        => (await conversations.AsNoTracking()
                .OrderBy(c => c.Name).ThenBy(c => c.Id)
                .Select(c => new { c.Id, c.Name, c.PhotoFileId, c.CreatedAt, MemberIds = c.Members.Select(m => m.UserId).ToList() })
                .ToListAsync(cancellationToken))
            .Select(c => new ChatGroup(c.Id, c.Name ?? string.Empty, c.PhotoFileId, c.MemberIds, c.CreatedAt))
            .ToList();

    /// <summary>
    /// Messages others sent in these conversations after the user's read marker. What was announced before the user
    /// joined isn't theirs to catch up on: they can read it, but it doesn't count. A custom group's grey lines never count.
    /// </summary>
    private IQueryable<Message> Unread(long userId, List<long> conversationIds, DateTime joined)
        => from m in db.Messages.AsNoTracking()
           join r in db.ConversationReads.Where(r => r.UserId == userId) on m.ConversationId equals r.ConversationId into reads
           from r in reads.DefaultIfEmpty()
           where conversationIds.Contains(m.ConversationId)
               && m.SenderId != userId
               && m.Kind != MessageKinds.GroupEvent
               && (r == null || r.LastReadMessageId == null || m.Id > r.LastReadMessageId)
               && (m.Conversation.Type != ConversationType.Announcements || m.CreatedAt >= joined)
           select m;

    private static async Task<IReadOnlyList<ChatPerson>> People(IQueryable<User> users, CancellationToken cancellationToken)
        => (await users.AsNoTracking()
                .Select(u => new
                {
                    u.Id,
                    u.FirstName,
                    u.LastName,
                    u.Email,
                    u.RoleCode,
                    u.DomainCode,
                    u.IsHybrid,
                    u.TeamId,
                    TeamName = u.Team != null ? u.Team.Name : null,
                    u.Position,
                    u.Status,
                    u.PhotoFileId,
                    u.CreatedAt,
                    u.LastSeenAt,
                })
                .ToListAsync(cancellationToken))
            .Select(u => new ChatPerson(
                u.Id, PersonName.Of(u.FirstName, u.LastName, u.Email), u.RoleCode, u.DomainCode, u.TeamId, u.TeamName, u.Position, u.Status, u.PhotoFileId,
                u.CreatedAt, u.LastSeenAt, u.IsHybrid))
            .OrderBy(p => p.Name)
            .ToList();

    private static async Task<IReadOnlyList<MessageView>> Views(IQueryable<Message> messages, CancellationToken cancellationToken)
        => (await messages.AsNoTracking()
                .Select(m => new
                {
                    m.Id,
                    m.ConversationId,
                    m.SenderId,
                    m.Sender.FirstName,
                    m.Sender.LastName,
                    m.Sender.Email,
                    SenderPhotoFileId = m.Sender.PhotoFileId,
                    m.Body,
                    m.Kind,
                    m.RefEntryId,
                    m.RefCommentId,
                    m.CreatedAt,
                    ViaProton = m.ProtonActionId != null,
                    Mentions = m.Mentions.Select(x => new { x.UserId, x.User.FirstName, x.User.LastName, x.User.Email }).ToList(),
                    Attachments = m.Attachments
                        .OrderBy(a => a.FileId)
                        .Select(a => new FileView(a.FileId, a.File.OriginalName, a.File.MimeType, a.File.SizeBytes, a.File.CreatedAt))
                        .ToList(),
                })
                .ToListAsync(cancellationToken))
            .Select(m => new MessageView(
                m.Id,
                m.ConversationId,
                new MessagePerson(m.SenderId, PersonName.Of(m.FirstName, m.LastName, m.Email), m.SenderPhotoFileId),
                m.Body,
                m.Kind,
                m.RefEntryId,
                m.RefCommentId,
                m.Mentions.Select(x => new MessagePerson(x.UserId, PersonName.Of(x.FirstName, x.LastName, x.Email))).OrderBy(x => x.Name).ToList(),
                m.Attachments,
                m.CreatedAt,
                m.ViaProton))
            .ToList();
}
