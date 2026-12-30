using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace VibeLor.Core
{
    /// <summary>Một file luật dự án tìm thấy trong workspace (AGENTS.md /
    /// .vibelor/rules...). Key là đường dẫn tương đối dùng để bật/tắt từng
    /// file trong Cài đặt (AiSettings.DisabledWorkspaceRules).</summary>
    public class WorkspaceRuleFile
    {
        public string Key;   // vd "AGENTS.md", ".vibelor/rules/style.md"
        public string Path;  // đường dẫn tuyệt đối
    }

    /// <summary>Luật dự án do người dùng viết, nạp vào system prompt mỗi phiên (kiểu AGENTS.md /
    /// .muserules): AGENTS.md ở root + AGENTS.md các thư mục cha của file đang mở (gần file
    /// thắng khi mâu thuẫn — ghi rõ thứ tự cho model), .vibelor/rules (file) hoặc
    /// .vibelor/rules/*.md. File nào bị tắt trong Cài đặt thì không nạp.
    /// Cắt trần ký tự để không ăn hết context của model yếu.</summary>
    public static class WorkspaceRules
    {
        public const int MaxTotalChars = 12000;
        private const int MaxFileChars = 6000;

        /// <summary>Liệt kê file luật dự án theo đúng thứ tự nạp (root trước,
        /// gần file đang mở sau), không trùng lặp. UI Cài đặt dùng list này
        /// để hiện tick bật/tắt từng file.</summary>
        public static List<WorkspaceRuleFile> Discover(string workspaceRoot, string activeFilePath)
        {
            var result = new List<WorkspaceRuleFile>();
            if (string.IsNullOrEmpty(workspaceRoot) || !Directory.Exists(workspaceRoot)) return result;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string rootFull = Path.GetFullPath(workspaceRoot).TrimEnd(Path.DirectorySeparatorChar);

            // AGENTS.md từ root xuống thư mục của file đang mở
            var dirs = new List<string> { workspaceRoot };
            if (!string.IsNullOrEmpty(activeFilePath))
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(activeFilePath));
                var chain = new List<string>();
                while (!string.IsNullOrEmpty(dir) &&
                       dir.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                       !string.Equals(dir, rootFull, StringComparison.OrdinalIgnoreCase))
                {
                    chain.Add(dir);
                    dir = Path.GetDirectoryName(dir);
                }
                chain.Reverse();
                dirs.AddRange(chain);
            }
            foreach (var d in dirs) AddCandidate(result, seen, Path.Combine(d, "AGENTS.md"), rootFull);

            // .vibelor/rules: file đơn, hoặc thư mục chứa *.md
            string rulesPath = Path.Combine(workspaceRoot, ".vibelor", "rules");
            if (File.Exists(rulesPath)) AddCandidate(result, seen, rulesPath, rootFull);
            else if (Directory.Exists(rulesPath))
            {
                var files = new List<string>(Directory.GetFiles(rulesPath, "*.md"));
                files.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (var f in files) AddCandidate(result, seen, f, rootFull);
            }
            AddCandidate(result, seen, Path.Combine(workspaceRoot, ".vibelor", "rules.md"), rootFull);
            return result;
        }

        private static void AddCandidate(List<WorkspaceRuleFile> result, HashSet<string> seen,
            string path, string rootFull)
        {
            try
            {
                string full = Path.GetFullPath(path);
                if (!File.Exists(full) || !seen.Add(full)) return;
                string key = full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
                    ? full.Substring(rootFull.Length).TrimStart(Path.DirectorySeparatorChar, '/')
                    : Path.GetFileName(full);
                result.Add(new WorkspaceRuleFile { Key = key.Replace('\\', '/'), Path = full });
            }
            catch { /* 1 file luật hỏng không làm sập phiên */ }
        }

        public static string Load(string workspaceRoot, string activeFilePath)
        {
            return Load(workspaceRoot, activeFilePath, null);
        }

        /// <summary>Nạp luật dự án, bỏ qua file có Key nằm trong disabledKeys
        /// (user tắt trong Cài đặt) — file tắt không xuất hiện trong prompt.</summary>
        public static string Load(string workspaceRoot, string activeFilePath,
            ICollection<string> disabledKeys)
        {
            var disabled = disabledKeys == null
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(disabledKeys, StringComparer.OrdinalIgnoreCase);
            var sections = new List<KeyValuePair<string, string>>(); // nhãn -> nội dung
            foreach (var file in Discover(workspaceRoot, activeFilePath))
            {
                if (disabled.Contains(file.Key)) continue;
                try
                {
                    string content = File.ReadAllText(file.Path);
                    if (string.IsNullOrWhiteSpace(content)) continue;
                    if (content.Length > MaxFileChars)
                        content = content.Substring(0, MaxFileChars) + "\n…(cắt bớt)";
                    sections.Add(new KeyValuePair<string, string>(file.Key, content));
                }
                catch { /* 1 file luật hỏng không làm sập phiên */ }
            }

            if (sections.Count == 0) return "";
            var sb = new StringBuilder();
            sb.AppendLine("LUẬT DỰ ÁN (người dùng viết trong repo — tuân thủ, mục sau gần file hơn nên thắng khi mâu thuẫn):");
            int budget = MaxTotalChars;
            foreach (var s in sections)
            {
                if (budget <= 0) { sb.AppendLine("…(luật dự án đã cắt bớt cho vừa context)"); break; }
                string body = s.Value.Length > budget ? s.Value.Substring(0, budget) + "\n…(cắt bớt)" : s.Value;
                budget -= body.Length;
                sb.AppendLine("--- " + s.Key + " ---");
                sb.AppendLine(body.Trim());
            }
            return sb.ToString().TrimEnd();
        }
    }
}
