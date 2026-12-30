using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VibeLor.Core
{
    /// <summary>Lưu cài đặt + phiên chat local. API key do host mã hóa (DPAPI trên Windows)
    /// qua delegate protect/unprotect; core không bao giờ ghi key dạng rõ nếu host cấp hàm mã hóa.</summary>
    public class Storage
    {
        public string AppDir { get; private set; }
        private readonly Func<string, string> _protect;
        private readonly Func<string, string> _unprotect;

        public Storage(string appDir, Func<string, string> protect = null, Func<string, string> unprotect = null)
        {
            AppDir = appDir;
            _protect = protect; _unprotect = unprotect;
            Directory.CreateDirectory(AppDir);
            Directory.CreateDirectory(Path.Combine(AppDir, "sessions"));
            Directory.CreateDirectory(Path.Combine(AppDir, "skills"));
        }

        public string DefaultSkillsFolder { get { return Path.Combine(AppDir, "skills"); } }

        private string ProtectSecret(string value, string field)
        {
            if (string.IsNullOrEmpty(value)) return null;
            if (_protect == null)
                throw new Exception("Không lưu " + field + " dạng rõ: host chưa cấp hàm mã hóa (DPAPI).");
            return _protect(value);
        }

        private static void WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            File.WriteAllText(tmp, text);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        public void SaveSettings(AiSettings s)
        {
            var o = JObject.FromObject(s);
            // Mọi secret đều mã hóa: API key, mật khẩu trong ProxyUrl, token trong header phụ.
            foreach (var field in new[] { "ApiKey", "ProxyUrl", "ExtraHeadersJson" })
            {
                string value = (string)o[field];
                o.Remove(field);
                string prot = ProtectSecret(value, field);
                if (prot != null) o[field + "Protected"] = prot;
            }
            WriteAtomic(Path.Combine(AppDir, "settings.json"), o.ToString(Formatting.Indented));
        }

        public AiSettings LoadSettings()
        {
            string path = Path.Combine(AppDir, "settings.json");
            if (!File.Exists(path)) return new AiSettings { SkillsFolder = DefaultSkillsFolder };
            try
            {
                var o = JObject.Parse(File.ReadAllText(path));
                var protectedValues = new System.Collections.Generic.Dictionary<string, string>();
                foreach (var field in new[] { "ApiKey", "ProxyUrl", "ExtraHeadersJson" })
                {
                    protectedValues[field] = (string)o[field + "Protected"];
                    o.Remove(field + "Protected");
                }
                bool hasGranular = o["AutoApproveEditFile"] != null;
                var s = o.ToObject<AiSettings>() ?? new AiSettings();
                // Settings cũ (chưa có tick từng loại): suy tick từ preset Ask/AutoEdit/FullAuto đã lưu.
                if (!hasGranular) s.ApplyApprovalPreset(s.Approval);
                // Bản cũ lưu ProxyUrl/ExtraHeadersJson dạng rõ: đọc được, lần Save sau tự mã hóa.
                foreach (var field in new[] { "ApiKey", "ProxyUrl", "ExtraHeadersJson" })
                {
                    string prot = protectedValues[field];
                    if (string.IsNullOrEmpty(prot)) continue;
                    if (_unprotect == null) throw new Exception("Thiếu hàm giải mã secret " + field);
                    string plain = _unprotect(prot);
                    if (string.IsNullOrEmpty(plain))
                        throw new Exception("Không giải mã được " + field + " (DPAPI user khác/blob hỏng). File settings gốc được giữ nguyên, không ghi đè.");
                    if (field == "ApiKey") s.ApiKey = plain;
                    else if (field == "ProxyUrl") s.ProxyUrl = plain;
                    else s.ExtraHeadersJson = plain;
                }
                // Chuẩn hóa enum lạ từ JSON sửa tay để UI/agent không lệch nhau
                if (!Enum.IsDefined(typeof(ApprovalMode), s.Approval)) s.ApplyApprovalPreset(ApprovalMode.Ask);
                if (!Enum.IsDefined(typeof(AgentMode), s.Mode)) s.Mode = AgentMode.Agent;
                if (string.IsNullOrWhiteSpace(s.SkillsFolder)) s.SkillsFolder = DefaultSkillsFolder;
                // Rule người dùng: settings cũ thiếu field / JSON sửa tay có
                // null, trùng Id, rule rỗng đều chuẩn hóa về list sạch.
                s.Rules = UserRules.Normalize(s.Rules);
                if (s.DisabledWorkspaceRules == null)
                    s.DisabledWorkspaceRules = new System.Collections.Generic.List<string>();
                if (s.CachedModels == null)
                    s.CachedModels = new System.Collections.Generic.List<string>();
                s.CachedModels.RemoveAll(m => string.IsNullOrWhiteSpace(m));
                s.DisabledWorkspaceRules.RemoveAll(m => string.IsNullOrWhiteSpace(m));
                // Chuẩn hóa số từ settings sửa tay/bản cũ: ContextWindow=0 làm
                // TrimHistory xóa sạch lịch sử, MaxAgentSteps=0 chết ngay.
                if (s.ContextWindow < 8000) s.ContextWindow = 250000;
                if (s.ContextWindow > 2000000) s.ContextWindow = 2000000; // số sửa tay quá lớn làm tràn phép tính ngân sách
                if (s.MaxOutputTokens < 256 || s.MaxOutputTokens > 65536) s.MaxOutputTokens = 16384;
                if (s.MaxAgentSteps < 1 || s.MaxAgentSteps > 200) s.MaxAgentSteps = 40;
                if (s.Temperature < 0 || s.Temperature > 2 || double.IsNaN(s.Temperature)) s.Temperature = 0.2;
                if (s.FirstByteTimeoutSeconds < 15 || s.FirstByteTimeoutSeconds > 1800) s.FirstByteTimeoutSeconds = 120;
                if (s.StreamIdleTimeoutSeconds < 15 || s.StreamIdleTimeoutSeconds > 1800) s.StreamIdleTimeoutSeconds = 120;
                if (s.TerminalTimeoutSeconds < 10 || s.TerminalTimeoutSeconds > 3600) s.TerminalTimeoutSeconds = 180;
                if (s.InlineDebounceMs < 100 || s.InlineDebounceMs > 10000) s.InlineDebounceMs = 900;
                if (s.Approval != ApprovalMode.Custom) s.ApplyApprovalPreset(s.Approval);
                return s;
            }
            catch (Exception ex)
            {
                // Không reset im lặng rồi ghi đè mất key: sao lưu file hỏng + báo qua log cạnh settings.
                try
                {
                    string backup = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    // Move (không copy): lần Save sau ghi settings mới vào file
                    // chính, bản gốc còn cứu được nằm ở .corrupt-* không bị đè.
                    if (!File.Exists(backup)) File.Move(path, backup);
                    File.AppendAllText(Path.Combine(AppDir, "settings-load.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + ex.Message + " (backup: " + backup + ")" + Environment.NewLine);
                }
                catch { }
                return new AiSettings { SkillsFolder = DefaultSkillsFolder };
            }
        }

        // ---- Thống kê token đã tiêu (token-stats.json, không chứa secret) ----
        // Lock tĩnh: package + tool window orphan có thể có 2 Storage cùng
        // thư mục trong một tiến trình VS, ghi xen nhau không được mất số.
        private static readonly object TokenStatsLock = new object();
        private string TokenStatsPath { get { return Path.Combine(AppDir, "token-stats.json"); } }

        public TokenStats LoadTokenStats()
        {
            lock (TokenStatsLock) return LoadTokenStatsUnlocked();
        }

        private TokenStats LoadTokenStatsUnlocked()
        {
            try
            {
                if (!File.Exists(TokenStatsPath)) return new TokenStats();
                var stats = JObject.Parse(File.ReadAllText(TokenStatsPath)).ToObject<TokenStats>();
                if (stats == null) return new TokenStats();
                if (stats.Total == null) stats.Total = new TokenUsageBucket();
                if (stats.ByDay == null) stats.ByDay = new System.Collections.Generic.Dictionary<string, TokenUsageBucket>();
                if (stats.ByModel == null) stats.ByModel = new System.Collections.Generic.Dictionary<string, TokenUsageBucket>();
                return stats;
            }
            catch
            {
                // File hỏng: giữ bản gốc cạnh đó để cứu tay, thống kê mới bắt
                // đầu lại thay vì crash extension vì một file số liệu.
                try
                {
                    string backup = TokenStatsPath + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    if (File.Exists(TokenStatsPath) && !File.Exists(backup)) File.Move(TokenStatsPath, backup);
                }
                catch { }
                return new TokenStats();
            }
        }

        /// <summary>Cộng một delta usage vào thống kê bền vững và trả bản mới
        /// nhất. Đọc-lại-trong-lock mỗi lần để không ghi đè số instance khác
        /// vừa cộng. Delta rỗng + không phải lượt mới thì không ghi file.</summary>
        public TokenStats RecordTokenUsage(string model, UsageInfo delta, bool newRequest)
        {
            lock (TokenStatsLock)
            {
                var stats = LoadTokenStatsUnlocked();
                if (delta == null || (delta.EffectiveTotalTokens <= 0 && !newRequest)) return stats;
                stats.Add(model, delta, newRequest, DateTime.Now);
                WriteAtomic(TokenStatsPath, JObject.FromObject(stats).ToString(Formatting.Indented));
                return stats;
            }
        }

        public TokenStats ResetTokenStats()
        {
            lock (TokenStatsLock)
            {
                var stats = new TokenStats { Since = DateTime.Now.ToString("yyyy-MM-dd") };
                WriteAtomic(TokenStatsPath, JObject.FromObject(stats).ToString(Formatting.Indented));
                return stats;
            }
        }

        public class SessionInfo
        {
            public string Id;
            public string Title;
            public DateTime Updated;
            public int MessageCount;
        }

        public string SaveSession(string id, List<ChatMessage> history)
        {
            if (string.IsNullOrEmpty(id)) id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            ValidateSessionId(id);
            string title = "Phiên chat";
            foreach (var m in history)
                if (m.Role == "user" && !string.IsNullOrEmpty(m.Content))
                {
                    title = m.Content.Split('\n')[0];
                    if (title.Length > 60) title = title.Substring(0, 60) + "…";
                    break;
                }
            var o = new JObject
            {
                ["id"] = id,
                ["title"] = title,
                ["updated"] = DateTime.Now.ToString("o"),
                ["messages"] = JArray.FromObject(history)
            };
            WriteAtomic(Path.Combine(AppDir, "sessions", id + ".json"), o.ToString(Formatting.None));
            return id;
        }

        private static void ValidateSessionId(string id)
        {
            if (string.IsNullOrEmpty(id) || !System.Text.RegularExpressions.Regex.IsMatch(id, @"^[\w\-]+$"))
                throw new Exception("Session id không hợp lệ: " + id);
        }

        public List<ChatMessage> LoadSession(string id)
        {
            ValidateSessionId(id);
            string path = Path.Combine(AppDir, "sessions", id + ".json");
            if (!File.Exists(path)) return new List<ChatMessage>();
            var o = JObject.Parse(File.ReadAllText(path));
            var arr = o["messages"] as JArray;
            if (arr == null) return new List<ChatMessage>();
            var msgs = arr.ToObject<List<ChatMessage>>() ?? new List<ChatMessage>();
            msgs.RemoveAll(m => m == null || string.IsNullOrEmpty(m.Role));
            return msgs;
        }

        public List<SessionInfo> ListSessions()
        {
            var list = new List<SessionInfo>();
            foreach (var f in Directory.GetFiles(Path.Combine(AppDir, "sessions"), "*.json"))
            {
                try
                {
                    var o = JObject.Parse(File.ReadAllText(f));
                    string sid = (string)o["id"];
                    if (string.IsNullOrEmpty(sid) ||
                        !System.Text.RegularExpressions.Regex.IsMatch(sid, @"^[\w\-]+$")) continue;
                    list.Add(new SessionInfo
                    {
                        Id = sid,
                        Title = (string)o["title"],
                        Updated = DateTime.Parse((string)o["updated"]),
                        MessageCount = (o["messages"] as JArray)?.Count ?? 0
                    });
                }
                catch { }
            }
            list.Sort((a, b) => b.Updated.CompareTo(a.Updated));
            return list;
        }

        public void DeleteSession(string id)
        {
            ValidateSessionId(id);
            string path = Path.Combine(AppDir, "sessions", id + ".json");
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
