namespace cs;

// 注册页那堆属性
public record UserDto(
    string name,
    string gender,
    string call,
    string apiKey
);

// 映射给AI用的
public record RoleContent(string role, string content);

public record UserChatDto(string userName, int? sessionId, string message, string type);

// AI返回的格式
public record AIChatDto(string aiName, int? sessionId, string message, string type, string wantReply);

// 发给 AI 的载荷，sessionId 要带回来
// codex 2026-12-18: 根级 messageAt 使用 yyyy-MM-dd HH:mm:ss 格式的可读字符串；没有消息时为 null。
public record AiPayload(
    string apiKey,
    int sessionId,
    AiInfo persona,
    Dictionary<string,
    List<RoleContent>> messages, string? messageAt
);

public record PrePersonDto(string userName, string aiName);

// userName: {...}
public record UserNamePayload(
    string aiName,
    List<RoleContent> session,
    List<string> tags,
    List<IdDescription> avatars,
    string gender,
    string callName
);

public record PrePersonPayload(string apiKey, Dictionary<string, UserNamePayload> sessionDict);

// AI 人设：键名必须和 pyai/Core/parse.py 里 persona.get("xxx") 严格一致, 拼错一个字母那边就是 None
public record AiInfo(string aiName, string description, string userCallName, string userGender, List<string> tags);

public record IdDescription(int id, string description);

// pyai返回的格式(预人设)
public record PrePersonReplyDto(string reply, SelectedDto selected);

public record SelectedDto(List<string> tags, int avatarId);

// 点击好友申请的dto
public record ApplyFriendDto(List<string> tags, string avatarUrl, string preReply, string userName, string aiName);

// 发文件的
// 字段全给可空，交给接口自己校验；不然模型校验先回 problem+json，前端拿不到 code。
public record FileDto(string? aiName, string? userName, IFormFile? file, int? sessionId);
