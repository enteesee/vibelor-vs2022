using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace VibeLor.Core
{
    /// <summary>Luật dự án do người dùng viết, nạp vào system prompt mỗi phiên (kiểu AGENTS.md /
    /// .muserules): AGENTS.md ở root + AGENTS.md các thư mục cha của file đang mở (gần file
    /// thắng khi mâu thuẫn — ghi rõ thứ tự cho model), .vibelor/rules (file) hoặc
    /// .vibelor/rules/*.md. Cắt trần ký tự để không ăn hết context của model yếu.</summary>
    public static class WorkspaceRules
    {
        public const int MaxTotalChars = 12000;
        private const int MaxFileChars = 6000;

        public static string Load(string workspaceRoot, string activeFilePath)
        {
            if (string.IsNullOrEmpty(workspaceRoot) || !Directory.Exists(workspaceRoot)) return "";
            var sections = new List<KeyValuePair<string, string>>(); // nhãn -> nội dung
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // AGENTS.md từ root xuống thư mục của file đang mở
            var dirs = new List<string> { workspaceRoot };
            if (!string.IsNullOrEmpty(activeFilePath))
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(activeFilePath));
                var chain = new List<string>();
                string rootFull = Path.GetFullPath(workspaceRoot).TrimEnd(Path.DirectorySeparatorChar);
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
            foreach (var d in dirs) AddFile(sections, seen, Path.Combine(d, "AGENTS.md"), workspaceRoot);

            // .vibelor/rules: file đơn, hoặc thư mục chứa *.md
            string rulesPath = Path.Combine(workspaceRoot, ".vibelor", "rules");
            if (File.Exists(rulesPath)) AddFile(sections, seen, rulesPath, workspaceRoot);
            else if (Directory.Exists(rulesPath))
            {
                var files = new List<string>(Directory.GetFiles(rulesPath, "*.md"));
                files.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (var f in files) AddFile(sections, seen, f, workspaceRoot);
            }
            string rulesMd = Path.Combine(workspaceRoot, ".vibelor", "rules.md");
            if (File.Exists(rulesMd)) AddFile(sections, seen, rulesMd, workspaceRoot);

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

        private static void AddFile(List<KeyValuePair<string, string>> sections, HashSet<string> seen,
            string path, string root)
        {
            try
            {
                string full = Path.GetFullPath(path);
                if (!seen.Add(full) || !File.Exists(full)) return;
                string content = File.ReadAllText(full);
                if (string.IsNullOrWhiteSpace(content)) return;
                if (content.Length > MaxFileChars) content = content.Substring(0, MaxFileChars) + "\n…(cắt bớt)";
                string label = full.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase)
                    ? full.Substring(Path.GetFullPath(root).Length).TrimStart(Path.DirectorySeparatorChar, '/')
                    : Path.GetFileName(full);
                sections.Add(new KeyValuePair<string, string>(label.Replace('\\', '/'), content));
            }
            catch { /* 1 file luật hỏng không làm sập phiên */ }
        }
    }
}
