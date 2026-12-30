using System;
using System.Collections.Generic;

namespace VibeLor.Core
{
    public enum ApprovalMode { Ask, AutoEdit, FullAuto, Custom }
    /// Loại thay đổi agent có thể làm; user tick auto-approve riêng từng loại (kiểu Cline).
    /// Loại nào KHÔNG tick thì agent phải hỏi confirm trước TỪNG thay đổi loại đó.
    public enum ChangeKind { EditFile, CreateFile, DeleteFile, Terminal, BuildTest }
    public enum AgentMode { Chat, Agent, Plan }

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
        public int ContextWindow = 250000;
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
                default: return false;
            }
        }
        public AgentMode Mode = AgentMode.Agent;
        public string ProxyMode = "system"; // system|manual|off
        public string ProxyUrl = "";
        public string ExtraHeadersJson = "";
        public string Language = "vi";
        public bool InlineCompletion = false;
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

        /// <summary>Bản sao độc lập (CachedModels sao chép riêng). Dùng khi sửa
        /// cài đặt trong lúc agent đang chạy: draft không đụng settings đang chạy,
        /// chỉ áp dụng khi lượt hiện tại kết thúc.</summary>
        public AiSettings Clone()
        {
            var copy = (AiSettings)MemberwiseClone();
            copy.CachedModels = CachedModels != null ? new List<string>(CachedModels) : new List<string>();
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
            Mode = other.Mode;
            ProxyMode = other.ProxyMode;
            ProxyUrl = other.ProxyUrl;
            ExtraHeadersJson = other.ExtraHeadersJson;
            Language = other.Language;
            InlineCompletion = other.InlineCompletion;
            ShowOnStartup = other.ShowOnStartup;
            InlineDebounceMs = other.InlineDebounceMs;
            TerminalTimeoutSeconds = other.TerminalTimeoutSeconds;
            MaxAgentSteps = other.MaxAgentSteps;
            SkillsFolder = other.SkillsFolder;
            NativeToolCalling = other.NativeToolCalling;
            CachedModels = other.CachedModels != null ? new List<string>(other.CachedModels) : new List<string>();
            CachedModelsBaseUrl = other.CachedModelsBaseUrl;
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

    public class UsageInfo
    {
        public int PromptTokens;
        public int CompletionTokens;
        public int TotalTokens;
    }

    public class AgentEvent
    {
        public string Kind; // text|reasoning|tool_start|tool_result|approval|error|done|usage|step
        public string Text;
        public ToolCall Call;
        public ToolResult Result;
        public UsageInfo Usage;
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
