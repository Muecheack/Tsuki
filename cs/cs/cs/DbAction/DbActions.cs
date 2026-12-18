using cs.Repo;
using Microsoft.EntityFrameworkCore;

namespace cs.DbAction;

public class DbActions
{
    private readonly KeKeContext _db;

    public DbActions(KeKeContext db)
    {
        _db = db;
    }

    /// 把前端传入的名字，性别，称呼，key扔数据库里
    public async Task<User> AddInDbAsync(string name, string gender, string callName, string apiKey, int? avatarUrlId = null)
    {
        var user = new User { Name = name, Gender = gender, CallName = callName, ApiKey = apiKey, AvatarUrlId = avatarUrlId };
        await _db.Users.AddAsync(user);
        await _db.SaveChangesAsync();
        return user;
    }


    // 添加AI(光加个名)
    public async Task<int> AddAIInDbAsync(string aiName)
    {
        var ai = new User { Name = aiName };
        await _db.Users.AddAsync(ai);
        await _db.SaveChangesAsync();
        return ai.Id;
    }

    /// 拿UserId, 无逻辑
    public async Task<int?> GetUserId(string userName)
    {
        var userId = await _db.Users.FirstOrDefaultAsync(x => x.Name == userName);
        return userId?.Id;
    }

    /// 按名字找 AI，有头像的优先，顺手排掉真人自己。
    /// 老数据有同名空壳，直接 FirstOrDefault 可能抓错。
    public async Task<int?> GetAiIdByNameAsync(string aiName, int excludeUserId)
    {
        return await _db.Users
            .Where(x => x.Name == aiName && x.Id != excludeUserId)
            .OrderByDescending(x => x.AvatarUrlId ?? 0) // 头像 id 都从 1 开始, null 排最后
            .ThenBy(x => x.Id)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync();
    }

    // 拿key, 再写一遍是图方便, 否则要拆迁
    public async Task<string> GetApiKeyAsync(string userName)
    {
        var user = await _db.Users.FirstOrDefaultAsync(x => x.Name == userName);
        return user.ApiKey;
    }

    /// 首次会话创建
    public async Task<int> CreateSessionAsync(int memberId)
    {
        var session = new Session();
        await _db.Sessions.AddAsync(session);
        await _db.SaveChangesAsync();
        await _db.SessionParticipants.AddRangeAsync(
            new SessionParticipant { SessionId = session.Id, UserId = memberId, JoinedAt = DateTime.Now }
        );
        await _db.SaveChangesAsync();
        return session.Id;
    }


    /// 添加成员在同一会话
    public async Task AddUserInSessionParticipantAsync(int memberId, int sessionId)
    {
        var s = new SessionParticipant() { UserId = memberId, SessionId = sessionId };
        await _db.SessionParticipants.AddAsync(s);
        await _db.SaveChangesAsync();
    }

    /// 找会话里的 AI，有头像的优先，再按 Id 稳定排序。
    /// 不用 pyai 回来的名字定身份，那是会话 key，拿它建用户会造同名空壳。
    private async Task<User?> GetAiOfSessionAsync(int sessionId, int userId)
    {
        var aiIds = await _db.SessionParticipants
            .Where(x => x.SessionId == sessionId && x.UserId != userId)
            .Select(x => x.UserId)
            .Distinct()
            .ToListAsync();
        if (aiIds.Count == 0) return null;

        var ais = await _db.Users
            .Include(x => x.AvatarUrl)
            .Where(x => aiIds.Contains(x.Id))
            .ToListAsync();

        return ais.FirstOrDefault(x => x.AvatarUrlId is not null) ?? ais.OrderBy(x => x.Id).FirstOrDefault();
    }

    /// 这个会话里那位 AI 的 id(没有 AI 参与者就返回 null)
    public async Task<int?> GetAiIdInSessionAsync(int sessionId, int userId)
    {
        var ai = await GetAiOfSessionAsync(sessionId, userId);
        return ai?.Id;
    }


    /// 保存会话
    public async Task SaveChatInMessageAsync(int sessionId, int memberId, string memberContent, string? type = "text")
    {
        // codex: 空 AI 消息会污染后续 OpenAI 历史，禁止落库。
        if (string.IsNullOrWhiteSpace(memberContent)) return;

        // 新增消息而非修改
        var messags = new Messages
        {
            SessionId = sessionId,
            UserId = memberId,
            Content = memberContent,
            Type = type,
            SendAt = DateTime.Now
        };
        await _db.Messages.AddAsync(messags);
        await _db.SaveChangesAsync();
    }

    /// 判断用户名是否存在
    public async Task<bool> UserExitAsync(string name)
    {
        return await _db.Users.AnyAsync(x => x.Name == name);
    }

    /// 装饰器, 用户存在就返回Id, 不存在就返回
    public Func<Func<string, Task<int?>>, Func<string, Task<int?>>> WithExistenceCheck(Func<string, Task<bool>> isExist)
    {
        return getId => async name => await isExist(name) ? await getId(name) : (int?)null;
    }

    /// 把当前session_id的所有会话拿出来
    public async Task<List<Messages>> GetChatHistoryAsync(int currentSessionId)
    {
        var fi = await _db.Messages.Where(x => x.SessionId == currentSessionId).ToListAsync();
        return fi;
    }

    // codex 2026-12-18: 单独新增查询，读取当前会话最后一条消息的 SendAt；同一时间按 Id 取最后保存的消息。
    public async Task<DateTime?> GetLatestMessageAtAsync(int sessionId)
    {
        return await _db.Messages
            .Where(x => x.SessionId == sessionId)
            .OrderByDescending(x => x.SendAt)
            .ThenByDescending(x => x.Id)
            .Select(x => (DateTime?)x.SendAt)
            .FirstOrDefaultAsync();
    }

    // 跟据sessionId把当前AI的name, tags, avatar描述拿出来
    private async Task<AiInfo> GetInfoOfCurrAi(int sessionId, int userId)
    {
        var user = await _db.Users.FirstOrDefaultAsync(x => x.Id == userId);
        var ai = await GetAiOfSessionAsync(sessionId, userId);

        if (ai is null)
        {
            // 没有 AI 就给空人设，pyai 那边拿 null 会崩。
            return new AiInfo(
                string.Empty, string.Empty,
                user?.CallName ?? string.Empty, user?.Gender ?? string.Empty,
                new List<string>());
        }

        var tags = await _db.TagsUser
            .Where(x => x.UserId == ai.Id)
            .Select(x => x.Tags.TagName)
            .ToListAsync();

        return new AiInfo(
            ai.Name ?? string.Empty,
            ai.AvatarUrl?.Description ?? string.Empty, // 以前直接拿 .Description，没头像会空引用
            user?.CallName ?? string.Empty,
            user?.Gender ?? string.Empty,
            tags);
    }

    /// 转换成pyai要的格式
    public async Task<AiPayload> MapRoleContent(
        int sessionId,
        int userId,
        string userName,
        List<Messages> messages,
        string apiKey
        )
    {
        // codex: 过滤历史空消息并按时间/Id稳定排序，避免空 assistant 导致 OpenAI 400。
        var result = messages
            .Where(x => !string.IsNullOrWhiteSpace(x.Content))
            .OrderBy(x => x.SendAt)
            .ThenBy(x => x.Id)
            .Select(x => new RoleContent
            (
                x.UserId == userId ? "user" : "assistant",
                x.Content!
            ))
            .ToList();
        var end = new Dictionary<string, List<RoleContent>>
        {
            [userName] = result
        };
        var aiInfo = await GetInfoOfCurrAi(sessionId, userId);
        // codex 2026-12-18: 根部 messageAt 直接调用新增的数据库查询；会话没有消息时查询结果为 null。
        var messageAt = await GetLatestMessageAtAsync(sessionId);
        // codex 2026-12-18: 固化为 Python 可直接接收的日期字符串，并使用固定区域格式避免随系统区域变化。
        var messageAtText = messageAt?.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        // codex 2026-12-18: 将格式化后的 messageAt 字符串作为 AiPayload 根部字段返回。
        return new AiPayload(apiKey, sessionId, aiInfo, end, messageAtText);
    }
}
