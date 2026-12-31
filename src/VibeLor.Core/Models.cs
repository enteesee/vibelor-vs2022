using System;
using System.Collections.Generic;

namespace VibeLor.Core
{
    public enum ApprovalMode { Ask, AutoEdit, FullAuto, Custom }
    /// Loại thay đổi agent có thể làm; user tick auto-approve riêng từng loại (kiểu Cline).
    /// Loại nào KHÔNG tick thì agent phải hỏi confirm trước TỪNG thay đổi loại đó.
    public enum ChangeKind { EditFile, CreateFile, DeleteFile, Terminal, BuildTest, Git }
    public enum AgentMode { Chat, Agent, Plan }

    /// <summary>Một luật người dùng tự thêm trong Cài đặt > Luật của tôi.
    /// Enabled=false thì rule KHÔNG được nạp vào system prompt — AI không
    /// thấy và không áp dụng; bật lại là áp dụng từ lượt tiếp theo.</summary>
    public class UserRule
    {
        public string Id = "";
        public string Title = "";
        public string Content = "";
        public bool Enabled = true;

        public UserRule Clone()
        {
            return new UserRule { Id = Id, Title = Title, Content = Content, Enabled = Enabled };
        }
    }

    /// <summary>Chuẩn hóa + dựng đoạn luật người dùng đã bật cho system prompt.</summary>
    public static class UserRules
    {
        public const int MaxTotalChars = 8000;
        public const int MaxRuleChars = 2000;

        /// <summary>Bỏ rule rỗng, cắt khoảng trắng, cấp Id duy nhất, thiếu
        /// tiêu đề thì lấy dòng đầu nội dung. Không sửa list gốc.</summary>
        public static List<UserRule> Normalize(List<UserRule> rules)
        {
            var result = new List<UserRule>();
            if (rules == null) return result;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rules)
            {
                if (r == null) continue;
                string title = (r.Title ?? "").Trim();
                string content = (r.Content ?? "").Trim();
                if (title.Length == 0 && content.Length == 0) continue;
                string id = (r.Id ?? "").Trim();
                if (id.Length == 0 || !seen.Add(id))
                {
                    id = Guid.NewGuid().ToString("N").Substring(0, 12);
                    seen.Add(id);
                }
                if (title.Length == 0)
                {
                    title = content.Split('\n')[0].Trim();
                    if (title.Length > 48) title = title.Substring(0, 48) + "…";
                }
                result.Add(new UserRule { Id = id, Title = title, Content = content, Enabled = r.Enabled });
            }
            return result;
        }

        public static int EnabledCount(List<UserRule> rules)
        {
            int n = 0;
            if (rules != null)
                foreach (var r in rules)
                    if (r != null && r.Enabled && !string.IsNullOrWhiteSpace(r.Content)) n++;
            return n;
        }

        /// <summary>Chỉ rule ĐANG BẬT mới xuất hiện ở đây. Rule tắt không
        /// để lại dấu vết nào trong prompt (kể cả tiêu đề).</summary>
        public static string FormatEnabled(List<UserRule> rules)
        {
            var enabled = new List<UserRule>();
            foreach (var r in Normalize(rules))
                if (r.Enabled && r.Content.Length > 0) enabled.Add(r);
            if (enabled.Count == 0) return "";
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("LUẬT NGƯỜI DÙNG ĐÃ BẬT (tuân thủ trong mọi lượt, mọi solution; " +
                "luật dự án trong repo ở dưới gần việc hơn nên thắng khi mâu thuẫn):");
            int budget = MaxTotalChars;
            foreach (var r in enabled)
            {
                if (budget <= 0) { sb.AppendLine("…(luật người dùng đã cắt bớt cho vừa context)"); break; }
                string body = r.Content.Length > MaxRuleChars
                    ? r.Content.Substring(0, MaxRuleChars) + "\n…(cắt bớt)" : r.Content;
                if (body.Length > budget) body = body.Substring(0, budget) + "\n…(cắt bớt)";
                budget -= body.Length;
                sb.AppendLine("- [" + r.Title + "] " + body.Replace("\n", "\n  "));
            }
            return sb.ToString().TrimEnd();
        }
    }

    public class AiSettings
    {
        public string BaseUrl = "";
        // Endpoint thật đã gọi thành công (vd BaseUrl thiếu /v1 -> .../v1). ApiClient tự ghi,
        // lần sau thử đầu tiên; đổi BaseUrl sang origin khác thì tự bỏ qua. Không chứa key.
        public string ResolvedBaseUrl = "";
        public string ApiKey = "";
        public string Model = "qwen3.8-flash";
        public string ReasoningEffort = "medium"; // low|medium|high|"" (không gửi)
        public int MaxOutputTokens = 16384;
        // Context window của MỘT lượt gọi API (prompt + output của lượt đó),
        // KHÔNG phải trần tổng token cả phiên: agent nhiều bước gửi lại lịch
        // sử mỗi bước nên tổng phiên vượt số này nhiều lần là bình thường.
        public int ContextWindow = 250000;

        /// <summary>Max output hiệu dụng: không bao giờ chiếm quá nửa context
        /// window. Cài đặt tay MaxOutput >= ContextWindow (vd context 8.000,
        /// output 65.536) trước đây gửi thẳng lên gateway -> prompt+output
        /// chắc chắn tràn context, gateway lỗi/cắt cụt khó hiểu.</summary>
        public int EffectiveMaxOutputTokens
        {
            get
            {
                int cw = Math.Max(8000, ContextWindow);
                return Math.Max(256, Math.Min(MaxOutputTokens, cw / 2));
            }
        }

        /// <summary>Ngân sách token lịch sử gửi mỗi lượt (ước lượng): trần 60%
        /// context để tiết kiệm token (mỗi bước gửi lại toàn bộ lịch sử),
        /// đồng thời chừa dự trữ output hiệu dụng + 8.000 cho định nghĩa tool
        /// (không nằm trong History nên không được ước lượng ở TrimHistory).
        /// Context 250.000 + output 16.384 -> ngân sách lịch sử 150.000,
        /// không phải 250.000: phần còn lại là dự trữ, không phải bị mất.</summary>
        public int HistoryBudgetTokens
        {
            get
            {
                int cw = Math.Max(8000, ContextWindow);
                int reserve = cw - EffectiveMaxOutputTokens - 8000;
                return Math.Max(2000, Math.Min((int)(cw * 0.6), reserve));
            }
        }
        // Chống AI chết đột ngột: chờ header quá lâu / stream im lặng quá lâu thì báo rõ
        // giai đoạn + đã nhận được gì, thay vì treo tới timeout tổng rồi tắt không lời.
        public int FirstByteTimeoutSeconds = 120;
        public int StreamIdleTimeoutSeconds = 120;
        public double Temperature = 0.2;
        public ApprovalMode Approval = ApprovalMode.Ask;
        // Auto-approve từng loại thay đổi (tick trong Cài đặt > Quyền agent).
        // Mặc định tắt hết = Ask: hỏi confirm trước mỗi thay đổi.
        public bool AutoApproveEditFile = false;
        public bool AutoApproveCreateFile = false;
        public bool AutoApproveDeleteFile = false;
        public bool AutoApproveTerminal = false;
        public bool AutoApproveBuildTest = false;
        // Thao tác git ghi (add/commit/pull/merge/push...). Thao tác nguy hiểm
        // (force push/reset --hard/clean...) LUÔN hỏi kể cả khi tick này bật.
        public bool AutoApproveGit = false;

        /// Áp preset: Ask = không tự duyệt gì; AutoEdit = tự sửa+tạo file (xóa/lệnh/build vẫn hỏi);
        /// FullAuto = tự duyệt mọi loại. Custom = giữ nguyên tick user chọn.
        public void ApplyApprovalPreset(ApprovalMode mode)
        {
            Approval = mode;
            if (mode == ApprovalMode.Custom) return;
            AutoApproveEditFile = mode != ApprovalMode.Ask;
            AutoApproveCreateFile = mode != ApprovalMode.Ask;
            AutoApproveDeleteFile = mode == ApprovalMode.FullAuto;
            AutoApproveTerminal = mode == ApprovalMode.FullAuto;
            AutoApproveBuildTest = mode == ApprovalMode.FullAuto;
            AutoApproveGit = mode == ApprovalMode.FullAuto;
        }

        public bool IsAutoApproved(ChangeKind kind)
        {
            switch (kind)
            {
                case ChangeKind.EditFile: return AutoApproveEditFile;
                case ChangeKind.CreateFile: return AutoApproveCreateFile;
                case ChangeKind.DeleteFile: return AutoApproveDeleteFile;
                case ChangeKind.Terminal: return AutoApproveTerminal;
                case ChangeKind.BuildTest: return AutoApproveBuildTest;
                case ChangeKind.Git: return AutoApproveGit;
                default: return false;
            }
        }
        public AgentMode Mode = AgentMode.Agent;
        public string ProxyMode = "system"; // system|manual|off
        public string ProxyUrl = "";
        public string ExtraHeadersJson = "";
        public string Language = "vi";
        public bool InlineCompletion = false;
        // Gửi ảnh đính kèm cho model dạng image_url (model vision). Tắt khi
        // model/gateway không hỗ trợ ảnh: ảnh chỉ còn placeholder text,
        // file text/code đính kèm vẫn gửi bình thường. Settings cũ thiếu
        // field vẫn mặc định true nhờ initializer khi deserialize. Gateway
        // từ chối ảnh (400) thì ApiClient tự gửi lại không kèm ảnh dù
        // công tắc này đang bật.
        public bool SendImagesToModel = true;
        // Hiện tab VibeLor mặc định ngay khi mở Visual Studio (user 30/12/2026:
        // cài xong không thấy tool đâu cả). Không cần thì đóng tab; bỏ tick trong
        // Cài đặt nếu không muốn tự hiện ở lần mở VS sau. Settings cũ thiếu field
        // này vẫn mặc định true nhờ initializer khi deserialize.
        public bool ShowOnStartup = true;
        public int InlineDebounceMs = 900;
        public int TerminalTimeoutSeconds = 180;
        public int MaxAgentSteps = 40;
        public string SkillsFolder = "";
        public bool NativeToolCalling = true;
        // Cache danh sách model của gateway lần tải gần nhất (gợi ý Gemini Neon
        // 30/12/2026): mở VS/Cài đặt là có list chọn ngay, không chờ mạng;
        // tải lại khi mở dropdown hoặc đổi Base URL/key. Chỉ tên model + Base URL,
        // không chứa key. Settings cũ thiếu field vẫn mặc định rỗng.
        public List<string> CachedModels = new List<string>();
        public string CachedModelsBaseUrl = "";
        // Luật người dùng tự thêm (Cài đặt > Luật của tôi), bật/tắt từng rule:
        // chỉ rule Enabled mới nạp vào system prompt mỗi lượt. Settings cũ
        // thiếu field vẫn mặc định rỗng nhờ initializer khi deserialize.
        public List<UserRule> Rules = new List<UserRule>();
        // File luật dự án (AGENTS.md / .vibelor/rules...) bị tắt trong Cài đặt,
        // theo đường dẫn tương đối workspace (vd "AGENTS.md",
        // ".vibelor/rules/style.md"). Không có trong list = đang bật.
        public List<string> DisabledWorkspaceRules = new List<string>();

        /// <summary>Bản sao độc lập (CachedModels sao chép riêng). Dùng khi sửa
        /// cài đặt trong lúc agent đang chạy: draft không đụng settings đang chạy,
        /// chỉ áp dụng khi lượt hiện tại kết thúc.</summary>
        public AiSettings Clone()
        {
            var copy = (AiSettings)MemberwiseClone();
            copy.CachedModels = CachedModels != null ? new List<string>(CachedModels) : new List<string>();
            copy.Rules = new List<UserRule>();
            if (Rules != null) foreach (var r in Rules) if (r != null) copy.Rules.Add(r.Clone());
            copy.DisabledWorkspaceRules = DisabledWorkspaceRules != null
                ? new List<string>(DisabledWorkspaceRules) : new List<string>();
            return copy;
        }

        /// <summary>Áp toàn bộ giá trị từ bản draft vào settings đang chạy
        /// (giữ nguyên object vì Agent/ApiClient/approval handler cùng tham chiếu).</summary>
        public void CopyFrom(AiSettings other)
        {
            if (other == null) return;
            BaseUrl = other.BaseUrl;
            ResolvedBaseUrl = other.ResolvedBaseUrl;
            ApiKey = other.ApiKey;
            Model = other.Model;
            ReasoningEffort = other.ReasoningEffort;
            MaxOutputTokens = other.MaxOutputTokens;
            ContextWindow = other.ContextWindow;
            FirstByteTimeoutSeconds = other.FirstByteTimeoutSeconds;
            StreamIdleTimeoutSeconds = other.StreamIdleTimeoutSeconds;
            Temperature = other.Temperature;
            Approval = other.Approval;
            AutoApproveEditFile = other.AutoApproveEditFile;
            AutoApproveCreateFile = other.AutoApproveCreateFile;
            AutoApproveDeleteFile = other.AutoApproveDeleteFile;
            AutoApproveTerminal = other.AutoApproveTerminal;
            AutoApproveBuildTest = other.AutoApproveBuildTest;
            AutoApproveGit = other.AutoApproveGit;
            Mode = other.Mode;
            ProxyMode = other.ProxyMode;
            ProxyUrl = other.ProxyUrl;
            ExtraHeadersJson = other.ExtraHeadersJson;
            Language = other.Language;
            InlineCompletion = other.InlineCompletion;
            SendImagesToModel = other.SendImagesToModel;
            ShowOnStartup = other.ShowOnStartup;
            InlineDebounceMs = other.InlineDebounceMs;
            TerminalTimeoutSeconds = other.TerminalTimeoutSeconds;
            MaxAgentSteps = other.MaxAgentSteps;
            SkillsFolder = other.SkillsFolder;
            NativeToolCalling = other.NativeToolCalling;
            CachedModels = other.CachedModels != null ? new List<string>(other.CachedModels) : new List<string>();
            CachedModelsBaseUrl = other.CachedModelsBaseUrl;
            Rules = new List<UserRule>();
            if (other.Rules != null) foreach (var r in other.Rules) if (r != null) Rules.Add(r.Clone());
            DisabledWorkspaceRules = other.DisabledWorkspaceRules != null
                ? new List<string>(other.DisabledWorkspaceRules) : new List<string>();
        }
    }

    /// <summary>Lệnh tắt gõ trong ô chat kiểu Cline: /fix, /test, /review,
    /// /explain, /comment (+ phần mô tả phía sau). Không khớp lệnh nào thì
    /// trả nguyên văn.</summary>
    public static class PromptShortcuts
    {
        private static readonly Dictionary<string, string> Map = new Dictionary<string, string>
        {
            { "/fix", "Tìm và sửa lỗi: đọc ngữ cảnh trước, sửa tối thiểu, build/test kiểm chứng." },
            { "/test", "Viết unit test theo framework sẵn có của solution, chạy test kiểm chứng." },
            { "/review", "Review code: chỉ ra lỗi, rủi ro và điểm cần sửa, xếp theo mức nghiêm trọng." },
            { "/explain", "Giải thích ngắn gọn vai trò, luồng chạy và điểm cần chú ý." },
            { "/comment", "Viết chú thích (comment/doc comment) bằng tiếng Việt: giải thích ý định/lý do, không lặp lại code, không đổi logic, áp dụng trực tiếp vào file và build kiểm chứng." },
        };

        public static string Expand(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text;
            string trimmed = text.TrimStart();
            int sp = trimmed.IndexOfAny(new[] { ' ', '\t', '\n', '\r' });
            string head = (sp < 0 ? trimmed : trimmed.Substring(0, sp)).ToLowerInvariant();
            string instruction;
            if (!Map.TryGetValue(head, out instruction)) return text;
            string rest = sp < 0 ? "" : trimmed.Substring(sp + 1).Trim();
            return rest.Length == 0 ? instruction : instruction + "\n" + rest;
        }
    }

    public class ChatMessage
    {
        public string Role; // system|user|assistant|tool
        public string Content;
        public string ToolCallId;
        public List<ToolCall> ToolCalls;
        // Tệp đính kèm của tin user (ảnh/text-code); null = không đính kèm.
        // Lưu cùng session; ảnh cũ bị TrimHistory gỡ DataBase64 (giữ
        // Name/Kind) để file session không phình.
        public List<ChatAttachment> Attachments;
        public ChatMessage() { }
        public ChatMessage(string role, string content) { Role = role; Content = content; }
    }

    public class ToolCall
    {
        public string Id;
        public string Name;
        public string ArgumentsJson;
    }

    public class ToolResult
    {
        public string ToolCallId;
        public string Name;
        public string Output;
        public bool IsError;
        public FileChange Change; // nếu tool sửa file
    }

    public class FileChange
    {
        public string Path;
        public string OldContent; // null = file mới
        public byte[] OldBytes; // byte gốc (giữ BOM/encoding khi undo/checkpoint)
        public string NewContent;
        public bool Deleted;
        public bool Applied;
        public string Diff;
    }

    /// <summary>Usage của MỘT lượt gọi API (hoặc tổng cộng dồn nhiều lượt khi
    /// nằm trong Agent.TotalUsage). Phân biệt rõ hai khái niệm này: % context
    /// chỉ được tính từ usage của lượt gọi gần nhất — lấy tổng cộng dồn cả
    /// phiên chia cho context window là ra 306% context (lỗi user báo
    /// 30/12/2026: agent chạy nhiều bước, mỗi bước gửi lại lịch sử nên tổng
    /// token phiên vượt context window nhiều lần là bình thường).</summary>
    public class UsageInfo
    {
        public int PromptTokens;
        public int CompletionTokens;
        public int TotalTokens;
        /// <summary>Token prompt ăn cache của gateway (tập con của
        /// PromptTokens, không cộng thêm vào tổng) — thống kê chi phí.</summary>
        public int CachedTokens;

        /// <summary>Tổng token hiệu dụng: gateway thiếu total_tokens (0) thì
        /// cộng vào+ra; total nhỏ hơn vào+ra (số liệu lệch) thì lấy vào+ra.</summary>
        public int EffectiveTotalTokens
        {
            get
            {
                int sum = Math.Max(0, PromptTokens) + Math.Max(0, CompletionTokens);
                return Math.Max(Math.Max(0, TotalTokens), sum);
            }
        }

        /// <summary>% context window mà usage này chiếm. Chỉ có nghĩa khi
        /// usage là của một lượt gọi duy nhất (lượt gần nhất), không phải
        /// tổng cộng dồn phiên. Không kẹp trần 100%: vượt 100% nghĩa là
        /// Context window trong Cài đặt đang nhỏ hơn context thật của model.</summary>
        public double ContextPercent(int contextWindow)
        {
            if (contextWindow <= 0) return 0;
            return 100.0 * EffectiveTotalTokens / contextWindow;
        }

        public UsageInfo Clone()
        {
            return new UsageInfo
            {
                PromptTokens = PromptTokens,
                CompletionTokens = CompletionTokens,
                TotalTokens = TotalTokens,
                CachedTokens = CachedTokens
            };
        }
    }

    /// <summary>Một ô thống kê token đã tiêu (tổng / theo ngày / theo model).
    /// Dùng long: tổng mọi thời gian vượt int sau vài nghìn lượt agent.</summary>
    public class TokenUsageBucket
    {
        public long PromptTokens;
        public long CompletionTokens;
        public long TotalTokens;
        public long CachedTokens;
        public long Requests; // số lượt gọi API gateway có trả usage

        public void Add(UsageInfo delta, bool newRequest)
        {
            if (delta == null) return;
            PromptTokens += Math.Max(0, delta.PromptTokens);
            CompletionTokens += Math.Max(0, delta.CompletionTokens);
            TotalTokens += Math.Max(0, delta.EffectiveTotalTokens);
            CachedTokens += Math.Max(0, delta.CachedTokens);
            if (newRequest) Requests++;
        }

        public TokenUsageBucket Clone()
        {
            return new TokenUsageBucket
            {
                PromptTokens = PromptTokens, CompletionTokens = CompletionTokens,
                TotalTokens = TotalTokens, CachedTokens = CachedTokens,
                Requests = Requests
            };
        }
    }

    /// <summary>Thống kê token đã tiêu tốn, lưu bền local (Storage ghi
    /// token-stats.json): tổng mọi thời gian + theo ngày (giữ 90 ngày gần
    /// nhất) + theo model. Chỉ cộng DELTA usage gateway trả về (Agent đã
    /// khử trùng chunk snapshot), nên không cộng trùng. Lượt gateway không
    /// trả usage / lỗi trước khi có usage thì không đếm được — thống kê là
    /// số gateway xác nhận, không phải ước lượng.</summary>
    public class TokenStats
    {
        public string Since = ""; // ngày bắt đầu thống kê yyyy-MM-dd
        public TokenUsageBucket Total = new TokenUsageBucket();
        public Dictionary<string, TokenUsageBucket> ByDay = new Dictionary<string, TokenUsageBucket>();
        public Dictionary<string, TokenUsageBucket> ByModel = new Dictionary<string, TokenUsageBucket>();

        public void Add(string model, UsageInfo delta, bool newRequest, DateTime now)
        {
            if (delta == null) return;
            if (Total == null) Total = new TokenUsageBucket();
            if (ByDay == null) ByDay = new Dictionary<string, TokenUsageBucket>();
            if (ByModel == null) ByModel = new Dictionary<string, TokenUsageBucket>();
            string day = now.ToString("yyyy-MM-dd");
            if (string.IsNullOrEmpty(Since)) Since = day;
            Total.Add(delta, newRequest);
            TokenUsageBucket b;
            if (!ByDay.TryGetValue(day, out b) || b == null) { b = new TokenUsageBucket(); ByDay[day] = b; }
            b.Add(delta, newRequest);
            string key = string.IsNullOrWhiteSpace(model) ? "(không rõ model)" : model.Trim();
            if (!ByModel.TryGetValue(key, out b) || b == null) { b = new TokenUsageBucket(); ByModel[key] = b; }
            b.Add(delta, newRequest);
            // Giữ 90 ngày gần nhất cho file gọn; tổng mọi thời gian không đổi.
            string cutoff = now.Date.AddDays(-90).ToString("yyyy-MM-dd");
            var old = new List<string>();
            foreach (var k in ByDay.Keys) if (string.CompareOrdinal(k, cutoff) < 0) old.Add(k);
            foreach (var k in old) ByDay.Remove(k);
        }

        public TokenUsageBucket Day(DateTime day)
        {
            TokenUsageBucket b;
            if (ByDay != null && ByDay.TryGetValue(day.ToString("yyyy-MM-dd"), out b) && b != null)
                return b;
            return new TokenUsageBucket();
        }

        /// <summary>Tổng N ngày gần nhất tính cả hôm nay (theo ByDay còn giữ).</summary>
        public TokenUsageBucket LastDays(int days, DateTime now)
        {
            var sum = new TokenUsageBucket();
            for (int i = 0; i < days; i++)
            {
                var b = Day(now.Date.AddDays(-i));
                sum.PromptTokens += b.PromptTokens;
                sum.CompletionTokens += b.CompletionTokens;
                sum.TotalTokens += b.TotalTokens;
                sum.CachedTokens += b.CachedTokens;
                sum.Requests += b.Requests;
            }
            return sum;
        }
    }

    public class AgentEvent
    {
        public string Kind; // text|reasoning|tool_start|tool_result|approval|error|done|usage|step
        public string Text;
        public ToolCall Call;
        public ToolResult Result;
        public UsageInfo Usage;
        /// <summary>Phần usage MỚI của chunk này (đã khử trùng snapshot tích
        /// lũy trong cùng request) — nơi lưu thống kê chỉ cộng delta này.</summary>
        public UsageInfo UsageDelta;
        public bool UsageIsNewRequest;
    }

    public interface IApprovalHandler
    {
        // Trả true nếu được phép thực thi. change != null khi sửa file (kèm diff).
        bool Approve(string toolName, string description, FileChange change, ChangeKind kind);
    }

    /// Một phương án AI gợi ý để người dùng chọn (kiểu ask_followup_question của Cline).
    public class ChoiceOption
    {
        public string Label;
        public string Description; // hệ quả/đánh đổi của phương án, có thể trống
    }

    public interface IChoiceHandler
    {
        // Hiện list phương án cho người dùng chọn, chặn tới khi chọn/hủy.
        // Trả phương án đã chọn, hoặc null nếu người dùng hủy/bỏ qua.
        ChoiceOption Choose(string question, List<ChoiceOption> options);
    }

    public interface IHostServices
    {
        string WorkspaceRoot { get; }
        string ActiveFilePath { get; }
        string SelectedText { get; }
        string SolutionName { get; }
        void OpenFile(string path, int line);
        string GetDiagnostics(); // lỗi build/Error List nếu host lấy được
    }
}
