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

        public void SaveSettings(AiSettings s)
        {
            var o = JObject.FromObject(s);
            string key = (string)o["ApiKey"];
            o.Remove("ApiKey");
            if (!string.IsNullOrEmpty(key))
                o["ApiKeyProtected"] = _protect != null ? _protect(key) : key;
            File.WriteAllText(Path.Combine(AppDir, "settings.json"), o.ToString(Formatting.Indented));
        }

        public AiSettings LoadSettings()
        {
            string path = Path.Combine(AppDir, "settings.json");
            if (!File.Exists(path)) return new AiSettings { SkillsFolder = DefaultSkillsFolder };
            try
            {
                var o = JObject.Parse(File.ReadAllText(path));
                string protectedKey = (string)o["ApiKeyProtected"];
                o.Remove("ApiKeyProtected");
                bool hasGranular = o["AutoApproveEditFile"] != null;
                var s = o.ToObject<AiSettings>() ?? new AiSettings();
                // Settings cũ (chưa có tick từng loại): suy tick từ preset Ask/AutoEdit/FullAuto đã lưu.
                if (!hasGranular) s.ApplyApprovalPreset(s.Approval);
                if (!string.IsNullOrEmpty(protectedKey))
                    s.ApiKey = _unprotect != null ? _unprotect(protectedKey) : protectedKey;
                if (string.IsNullOrWhiteSpace(s.SkillsFolder)) s.SkillsFolder = DefaultSkillsFolder;
                return s;
            }
            catch { return new AiSettings { SkillsFolder = DefaultSkillsFolder }; }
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
            if (string.IsNullOrEmpty(id)) id = DateTime.Now.ToString("yyyyMMdd-HHmmss");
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
            File.WriteAllText(Path.Combine(AppDir, "sessions", id + ".json"), o.ToString(Formatting.None));
            return id;
        }

        public List<ChatMessage> LoadSession(string id)
        {
            string path = Path.Combine(AppDir, "sessions", id + ".json");
            if (!File.Exists(path)) return new List<ChatMessage>();
            var o = JObject.Parse(File.ReadAllText(path));
            return o["messages"].ToObject<List<ChatMessage>>() ?? new List<ChatMessage>();
        }

        public List<SessionInfo> ListSessions()
        {
            var list = new List<SessionInfo>();
            foreach (var f in Directory.GetFiles(Path.Combine(AppDir, "sessions"), "*.json"))
            {
                try
                {
                    var o = JObject.Parse(File.ReadAllText(f));
                    list.Add(new SessionInfo
                    {
                        Id = (string)o["id"],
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
            string path = Path.Combine(AppDir, "sessions", id + ".json");
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
