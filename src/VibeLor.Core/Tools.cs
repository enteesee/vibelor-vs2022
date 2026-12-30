using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace VibeLor.Core
{
    /// <summary>Bộ tool của agent. Mọi đường dẫn bị kẹp trong workspace.
    /// Sửa/xóa/chạy lệnh phải qua IApprovalHandler theo ApprovalMode.</summary>
    public partial class ToolExecutor
    {
        private readonly AiSettings _s;
        private readonly IHostServices _host;
        private readonly IApprovalHandler _approval;
        private readonly IChoiceHandler _choice;
        public readonly List<FileChange> Changes = new List<FileChange>();
        public readonly CheckpointManager Checkpoints;
        private static readonly string[] SkipDirs = { ".git", ".vs", "bin", "obj", "node_modules", "packages", ".idea", "__pycache__", ".vibelor" };
        private const int MaxReadChars = 60000;
        private const int MaxOutputChars = 16000; // đủ ngữ cảnh, tiết kiệm token mỗi bước

        public ToolExecutor(AiSettings settings, IHostServices host, IApprovalHandler approval,
            IChoiceHandler choice = null)
        {
            _s = settings; _host = host; _approval = approval; _choice = choice;
            Checkpoints = new CheckpointManager(() => Root, ResolvePath);
        }

        public string Root { get { string r = _host != null ? _host.WorkspaceRoot : null; if (string.IsNullOrEmpty(r)) throw new Exception("Chưa mở solution hoặc file nào trong Visual Studio — mở solution trước để agent biết workspace, tránh sửa nhầm thư mục."); return r; } }

        public string ResolvePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new Exception("Thiếu đường dẫn.");
            string full = Path.IsPathRooted(path) ? Path.GetFullPath(path) : Path.GetFullPath(Path.Combine(Root, path));
            string root = Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
                !full.Equals(root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Đường dẫn ngoài workspace bị chặn: " + path);
            // Chặn symlink/junction trong workspace trỏ ra ngoài: kiểm tra reparse point
            // từng đoạn dưới root (root tự nó có thể là junction hợp lệ nên bỏ qua).
            string rel = full.Length > root.Length ? full.Substring(root.Length) : "";
            foreach (var seg in rel.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                         StringSplitOptions.RemoveEmptyEntries))
            {
                // NTFS alternate data stream (file.txt:stream, .env::$DATA)
                // vòng qua kiểm tra tên file nhạy cảm + giấu nội dung khỏi git diff.
                if (seg.Contains(":") || seg.EndsWith(".") || seg.EndsWith(" "))
                    throw new Exception("Đường dẫn chứa ký tự không hợp lệ (ADS/dấu chấm cuối): " + path);
            }
            string cur = root.TrimEnd(Path.DirectorySeparatorChar);
            foreach (var seg in rel.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                         StringSplitOptions.RemoveEmptyEntries))
            {
                cur = Path.Combine(cur, seg);
                try
                {
                    if ((File.Exists(cur) || Directory.Exists(cur)) &&
                        (File.GetAttributes(cur) & FileAttributes.ReparsePoint) != 0)
                        throw new Exception("Đường dẫn chứa symlink/junction bị chặn để không thoát workspace: " + path);
                }
                catch (Exception ex) { if (ex.Message.Contains("symlink")) throw; }
            }
            return full;
        }

        private string Rel(string full)
        {
            string root = Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full.Substring(root.Length) : full;
        }

        /// Loại thay đổi được tick auto-approve thì làm luôn; không tick thì BẮT BUỘC
        /// hỏi confirm người dùng trước từng thay đổi. Không có kênh hỏi (handler null)
        /// thì chặn (fail-closed), tuyệt đối không tự duyệt ngầm.
        private bool NeedApproval(string tool, string desc, FileChange change, ChangeKind kind)
        {
            if (_s.IsAutoApproved(kind)) return true;
            if (_approval == null) return false;
            return _approval.Approve(tool, desc, change, kind);
        }

        /// Token hủy của lượt agent hiện tại (Agent gán trước vòng tool). Dừng phải
        /// dừng được cả terminal/build đang chạy, không chỉ stream.
        public CancellationToken Cancellation { get; set; }

        // Plan vẫn được hỏi chọn phương án: đó chính là lúc cần user chốt hướng
        // trước khi sang Agent thực thi (kiểu Cline plan mode).
        private static readonly string[] PlanTools =
            { "read_file", "list_files", "search_text", "git_status", "git_diff", "git_log",
              "get_diagnostics", "ask_user_options" };

        public ToolResult Execute(ToolCall call)
        {
            var result = new ToolResult { ToolCallId = call.Id, Name = call.Name };
            // Allowlist cứng theo mode ở tầng thực thi (không chỉ lọc danh sách quảng bá):
            // Plan/Chat model bịa tool ghi/xóa/lệnh (native hay JSON fallback) đều bị chặn.
            if (_s.Mode == AgentMode.Chat)
            {
                result.IsError = true;
                result.Output = "LỖI: Chế độ Chat không chạy tool. Chuyển sang Agent nếu muốn sửa file/chạy lệnh.";
                return result;
            }
            try
            {
                JObject args;
                try { args = string.IsNullOrWhiteSpace(call.ArgumentsJson) ? new JObject() : JObject.Parse(call.ArgumentsJson); }
                catch { throw new Exception("Arguments không phải JSON hợp lệ: " + Truncate(call.ArgumentsJson, 300)); }
                // Plan chỉ đọc: tool git ghi (kể cả action ghi trong git_branch/
                // git_stash...) bị chặn ở tầng thực thi, không chỉ lọc quảng bá.
                if (_s.Mode == AgentMode.Plan &&
                    Array.IndexOf(PlanTools, call.Name) < 0 &&
                    !(IsGitTool(call.Name) && IsPlanAllowedGit(call.Name, args)))
                {
                    result.IsError = true;
                    result.Output = "LỖI: Chế độ Plan chỉ được đọc (read_file/list_files/search_text/git đọc/diagnostics), không chạy '" + call.Name + "'. Chuyển sang Agent nếu muốn thao tác git ghi (vẫn qua hộp duyệt).";
                    return result;
                }
                switch (call.Name)
                {
                    case "read_file": result.Output = ReadFile(args); break;
                    case "list_files": result.Output = ListFiles(args); break;
                    case "search_text": result.Output = SearchText(args); break;
                    case "write_file": result.Output = WriteFile(args, result, false); break;
                    case "create_file": result.Output = WriteFile(args, result, true); break;
                    case "edit_file": result.Output = EditFile(args, result); break;
                    case "delete_file": result.Output = DeleteFile(args, result); break;
                    case "run_terminal": result.Output = RunTerminal(args); break;
                    case "build_solution": result.Output = BuildOrTest(args, false); break;
                    case "run_tests": result.Output = BuildOrTest(args, true); break;
                    case "get_diagnostics":
                        result.Output = _host != null ? (_host.GetDiagnostics() ?? "(không có diagnostics)") : "(host không hỗ trợ)";
                        break;
                    case "ask_user_options": result.Output = AskUserOptions(args); break;
                    case "open_file":
                        string p = ResolvePath((string)args["path"]);
                        if (_host != null) _host.OpenFile(p, (int?)args["line"] ?? 1);
                        result.Output = "Đã mở " + Rel(p);
                        break;
                    default:
                        if (IsGitTool(call.Name)) { result.Output = ExecuteGit(call.Name, args); break; }
                        throw new Exception("Tool không tồn tại: " + call.Name);
                }
            }
            catch (Exception ex)
            {
                result.IsError = true;
                result.Output = "LỖI: " + ex.Message;
            }
            if (result.Output != null && result.Output.Length > MaxOutputChars)
                result.Output = TruncateMiddle(result.Output, MaxOutputChars);
            return result;
        }

        /// AI gợi ý list phương án, người dùng chọn một, agent thực thi theo lựa chọn
        /// đó (kiểu ask_followup_question của Cline). Chặn đồng bộ như hộp duyệt:
        /// vòng tool chờ user chọn xong mới đi tiếp, kết quả lựa chọn trả về model.
        private string AskUserOptions(JObject args)
        {
            string question = ((string)args["question"] ?? "").Trim();
            if (question.Length == 0) throw new Exception("Thiếu question cho ask_user_options.");
            var options = ParseChoiceOptions(args["options"] as JArray);
            if (options.Count < 2)
                throw new Exception("ask_user_options cần ít nhất 2 phương án khác nhau trong options " +
                    "(mỗi phương án {label, description}); nhận được " + options.Count + ".");
            if (_choice == null)
                return "Không có kênh hỏi người dùng trong phiên này. Tự chọn phương án tốt nhất " +
                    "trong các phương án đã nêu, nêu rõ giả định đó trong câu trả lời rồi làm tiếp, " +
                    "không hỏi lại bằng tool này.";
            var chosen = _choice.Choose(Truncate(question, 1000), options);
            Cancellation.ThrowIfCancellationRequested();
            if (chosen == null)
                return "Người dùng đã hủy/bỏ qua lựa chọn. DỪNG LẠI: không tự thực thi phương án nào, " +
                    "không sửa file/chạy lệnh theo hướng chưa được chọn. Báo ngắn gọn là đang chờ " +
                    "người dùng chốt hướng rồi kết thúc lượt.";
            return "Người dùng đã chọn phương án: \"" + chosen.Label + "\"" +
                (string.IsNullOrEmpty(chosen.Description) ? "" : " (" + chosen.Description + ")") +
                ". Thực thi ĐÚNG phương án này ngay bằng các tool tiếp theo, không làm phương án còn lại, " +
                "không hỏi lại trừ khi phát sinh lựa chọn mới thật sự cần chốt.";
        }

        /// Chuẩn hóa options model gửi: nhận cả chuỗi lẫn {label, description}
        /// (model yếu hay gửi chuỗi), trim, bỏ trùng, tối đa 6 phương án.
        public static List<ChoiceOption> ParseChoiceOptions(JArray raw)
        {
            var list = new List<ChoiceOption>();
            if (raw == null) return list;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in raw)
            {
                if (list.Count >= 6) break;
                string label = null, desc = null;
                if (item.Type == JTokenType.String) label = (string)item;
                else if (item.Type == JTokenType.Object)
                {
                    label = (string)item["label"] ?? (string)item["title"] ?? (string)item["text"];
                    desc = (string)item["description"] ?? (string)item["detail"];
                }
                label = (label ?? "").Trim();
                desc = (desc ?? "").Trim();
                if (label.Length == 0 || !seen.Add(label)) continue;
                list.Add(new ChoiceOption
                {
                    Label = Truncate(label, 200),
                    Description = desc.Length == 0 ? null : Truncate(desc, 400)
                });
            }
            return list;
        }

        private string ReadFile(JObject args)
        {
            string full = ResolvePath((string)args["path"]);
            if (!File.Exists(full)) throw new Exception("Không thấy file: " + Rel(full));
            if (IsProtectedPath(full))
                throw new Exception("Đường dẫn nội bộ không đọc tự động: " + Rel(full));
            if (IsSensitiveFile(full))
                throw new Exception("File nhạy cảm (" + Path.GetFileName(full) + ") không đọc tự động để tránh rò secret lên gateway. Người dùng tự mở kiểm tra nếu cần.");
            if (new FileInfo(full).Length > 2 * 1024 * 1024)
                throw new Exception("File quá lớn (>2MB): " + Rel(full) + ". Đọc theo khoảng dòng bằng file nhỏ hơn hoặc search_text.");
            var lines = File.ReadAllLines(full);
            int start = Math.Max(1, (int?)args["start_line"] ?? 1);
            int end = Math.Min(lines.Length, (int?)args["end_line"] ?? lines.Length);
            var sb = new StringBuilder();
            sb.AppendLine(Rel(full) + " (" + lines.Length + " dòng)");
            for (int i = start; i <= end; i++)
            {
                sb.Append(i).Append(": ").AppendLine(lines[i - 1]);
                if (sb.Length > MaxReadChars) { sb.AppendLine("…(cắt bớt, đọc theo khoảng dòng)"); break; }
            }
            return sb.ToString();
        }

        internal static bool IsSensitiveFile(string full)
        {
            string name = Path.GetFileName(full ?? "").ToLowerInvariant();
            string dir = (Path.GetDirectoryName(full ?? "") ?? "").Replace('\\', '/').ToLowerInvariant();
            if (dir.Contains("/.aws") || dir.Contains("/.ssh") || dir.Contains("/.azure") ||
                dir.Contains("/.kube") || dir.Contains("/.gnupg")) return true;
            return name == ".env" || name.StartsWith(".env.") || name.EndsWith(".key") ||
                   name.EndsWith(".pem") || name.EndsWith(".pfx") || name.EndsWith(".ppk") ||
                   name == "credentials.json" || name == "credentials" ||
                   name == "id_rsa" || name == "id_ed25519" || name == "id_ecdsa" || name == "id_dsa" ||
                   name == ".npmrc" || name == ".pypirc" || name == ".netrc" || name == "_netrc" ||
                   name.Contains("service-account") && name.EndsWith(".json") ||
                   name.Contains("secret") && (name.EndsWith(".json") || name.EndsWith(".txt") || name.EndsWith(".xml"));
        }

        /// <summary>Đường dẫn nội bộ không cho agent đọc/ghi như file thường:
        /// .git (config/hooks chứa credential + code chạy khi git), .vs,
        /// .vibelor/checkpoints (blob + manifest restore). Ghi .git/hooks
        /// bằng tick sửa file rồi commit là chạy code không qua duyệt terminal.</summary>
        internal bool IsProtectedPath(string full)
        {
            string rel = Rel(full).Replace('\\', '/').ToLowerInvariant();
            return rel == ".git" || rel.StartsWith(".git/") ||
                   rel == ".vs" || rel.StartsWith(".vs/") ||
                   rel.StartsWith(".vibelor/checkpoints/") || rel == ".vibelor/checkpoints";
        }

        /// <summary>File luật dự án: sửa được nhưng luôn hỏi duyệt đích danh,
        /// tick auto-approve sửa file thường không bao gồm (prompt injection bền).</summary>
        internal bool IsRulesPath(string full)
        {
            string rel = Rel(full).Replace('\\', '/').ToLowerInvariant();
            return rel == "agents.md" || rel.StartsWith(".vibelor/rules/");
        }

        private bool NeedApprovalForPath(string tool, string desc, FileChange change, ChangeKind kind, string full)
        {
            if (IsRulesPath(full))
            {
                if (_approval == null) return false;
                return _approval.Approve(tool, desc + " (file luật dự án — luôn hỏi, không tự duyệt)", change, kind);
            }
            return NeedApproval(tool, desc, change, kind);
        }

        private void GuardProtectedWrite(string full)
        {
            if (IsProtectedPath(full))
                throw new Exception("Đường dẫn nội bộ bị chặn ghi/xóa: " + Rel(full) +
                    " (.git/.vs/checkpoint không sửa bằng tool file).");
        }

        private string ListFiles(JObject args)
        {
            string dir = string.IsNullOrWhiteSpace((string)args["path"]) ? Root : ResolvePath((string)args["path"]);
            bool recursive = (bool?)args["recursive"] ?? true;
            var sb = new StringBuilder();
            int count = 0;
            Walk(dir, recursive, 0, sb, ref count);
            if (count == 0) sb.AppendLine("(trống)");
            return sb.ToString();
        }

        private void Walk(string dir, bool recursive, int depth, StringBuilder sb, ref int count)
        {
            if (depth > 8 || count > 800) return;
            string[] subDirs, files;
            try { subDirs = Directory.GetDirectories(dir); files = Directory.GetFiles(dir); }
            catch { return; }
            foreach (var d in subDirs)
            {
                string name = Path.GetFileName(d);
                if (Array.IndexOf(SkipDirs, name) >= 0) continue;
                try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                sb.AppendLine(Rel(d) + "/"); count++;
                if (recursive) Walk(d, true, depth + 1, sb, ref count);
            }
            foreach (var f in files)
            {
                sb.AppendLine(Rel(f)); count++;
                if (count > 800) { sb.AppendLine("…(cắt bớt)"); return; }
            }
        }

        private string SearchText(JObject args)
        {
            string query = (string)args["query"];
            if (string.IsNullOrEmpty(query)) throw new Exception("Thiếu query.");
            bool regex = (bool?)args["regex"] ?? false;
            string pattern = (string)args["file_pattern"];
            var sb = new StringBuilder();
            int hits = 0;
            SearchDir(Root, query, regex, pattern, sb, ref hits);
            if (hits == 0) sb.AppendLine("Không tìm thấy: " + query);
            return sb.ToString();
        }

        private void SearchDir(string dir, string query, bool regex, string pattern, StringBuilder sb, ref int hits, int depth = 0)
        {
            if (hits > 200 || depth > 12) return;
            string[] subDirs, files;
            try { subDirs = Directory.GetDirectories(dir); files = Directory.GetFiles(dir); }
            catch { return; } // thư mục không quyền đọc: bỏ qua, không hỏng cả tool
            foreach (var d in subDirs)
            {
                if (Array.IndexOf(SkipDirs, Path.GetFileName(d)) >= 0) continue;
                try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                SearchDir(d, query, regex, pattern, sb, ref hits, depth + 1);
            }
            foreach (var f in files)
            {
                if (hits > 200) return;
                // File nhạy cảm (.env/key/secret) không search: dòng khớp sẽ
                // gửi nguyên văn lên gateway, vòng qua chặn của read_file.
                if (IsSensitiveFile(f)) continue;
                try { if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                if (!string.IsNullOrEmpty(pattern) && !WildcardMatch(Path.GetFileName(f), pattern)) continue;
                var info = new FileInfo(f);
                if (info.Length > 2 * 1024 * 1024) continue;
                string[] lines;
                try { lines = File.ReadAllLines(f); } catch { continue; }
                for (int i = 0; i < lines.Length; i++)
                {
                    bool match = regex ? Regex.IsMatch(lines[i], query, RegexOptions.None, TimeSpan.FromSeconds(2)) :
                        lines[i].IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (match)
                    {
                        sb.Append(Rel(f)).Append(":").Append(i + 1).Append(": ").AppendLine(lines[i].Trim());
                        if (++hits > 200) { sb.AppendLine("…(cắt bớt 200 kết quả)"); return; }
                    }
                }
            }
        }

        private static bool WildcardMatch(string name, string pattern)
        {
            string rx = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return Regex.IsMatch(name, rx, RegexOptions.IgnoreCase);
        }

        // Đọc/ghi giữ nguyên encoding + BOM của file gốc (UTF-8/UTF-16 BOM, còn lại UTF-8).
        internal static Encoding DetectEncoding(byte[] bytes, out int bomLength)
        {
            bomLength = 0;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            { bomLength = 3; return new UTF8Encoding(true); }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            { bomLength = 2; return Encoding.Unicode; }
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            { bomLength = 2; return Encoding.BigEndianUnicode; }
            return new UTF8Encoding(false);
        }

        internal static string DecodeBytes(byte[] bytes)
        {
            int bom; var enc = DetectEncoding(bytes, out bom);
            return enc.GetString(bytes, bom, bytes.Length - bom);
        }

        private static byte[] EncodeLike(byte[] original, string content)
        {
            if (original == null) return new UTF8Encoding(false).GetBytes(content);
            int bom; var enc = DetectEncoding(original, out bom);
            var preamble = enc.GetPreamble();
            var body = enc.GetBytes(content);
            var all = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, all, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, all, preamble.Length, body.Length);
            return all;
        }

        private string WriteFile(JObject args, ToolResult result, bool createOnly)
        {
            string full = ResolvePath((string)args["path"]);
            GuardProtectedWrite(full);
            string content = (string)args["content"] ?? "";
            bool exists = File.Exists(full);
            if (createOnly && exists) throw new Exception("File đã tồn tại: " + Rel(full) + " (dùng edit_file/write_file).");
            byte[] oldBytes = exists ? File.ReadAllBytes(full) : null;
            string old = oldBytes == null ? null : DecodeBytes(oldBytes);
            var change = new FileChange { Path = Rel(full), OldContent = old, OldBytes = oldBytes, NewContent = content };
            change.Diff = UnifiedDiff.Create(change.Path, old ?? "", content);
            if (!NeedApprovalForPath(createOnly ? "create_file" : "write_file",
                    (exists ? "Ghi đè " : "Tạo ") + change.Path, change,
                    exists ? ChangeKind.EditFile : ChangeKind.CreateFile, full))
                throw new Exception("Người dùng từ chối thay đổi " + change.Path);
            Checkpoints.RecordBeforeChangeBytes(change.Path, oldBytes);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllBytes(full, EncodeLike(oldBytes, content));
            change.Applied = true;
            Changes.Add(change); result.Change = change;
            return "Đã " + (exists ? "ghi" : "tạo") + " " + change.Path + " (" + content.Length + " ký tự).";
        }

        private string EditFile(JObject args, ToolResult result)
        {
            string full = ResolvePath((string)args["path"]);
            GuardProtectedWrite(full);
            if (!File.Exists(full)) throw new Exception("Không thấy file: " + Rel(full));
            string oldText = (string)args["old_text"];
            string newText = (string)args["new_text"] ?? "";
            if (string.IsNullOrEmpty(oldText)) throw new Exception("Thiếu old_text.");
            byte[] oldBytes = File.ReadAllBytes(full);
            string content = DecodeBytes(oldBytes);
            int idx = content.IndexOf(oldText, StringComparison.Ordinal);
            if (idx < 0)
            {
                // Khớp theo kiểu xuống dòng của FILE (CRLF/LF), không đổi newline toàn file:
                // chuyển old/new sang newline của file rồi tìm lại.
                bool crlf = content.Contains("\r\n");
                string convOld = crlf ? oldText.Replace("\r\n", "\n").Replace("\n", "\r\n")
                                      : oldText.Replace("\r\n", "\n");
                string convNew = crlf ? newText.Replace("\r\n", "\n").Replace("\n", "\r\n")
                                      : newText.Replace("\r\n", "\n");
                idx = content.IndexOf(convOld, StringComparison.Ordinal);
                if (idx < 0) throw new Exception("Không tìm thấy old_text trong " + Rel(full) + ". Đọc lại file rồi sửa đúng nguyên văn.");
                oldText = convOld; newText = convNew;
            }
            int second = content.IndexOf(oldText, idx + oldText.Length, StringComparison.Ordinal);
            if (second >= 0 && !((bool?)args["replace_all"] ?? false))
                throw new Exception("old_text xuất hiện nhiều lần trong " + Rel(full) + ". Thêm ngữ cảnh cho duy nhất hoặc đặt replace_all=true.");
            string updated = ((bool?)args["replace_all"] ?? false)
                ? content.Replace(oldText, newText)
                : content.Substring(0, idx) + newText + content.Substring(idx + oldText.Length);
            var change = new FileChange { Path = Rel(full), OldContent = content, OldBytes = oldBytes, NewContent = updated };
            change.Diff = UnifiedDiff.Create(change.Path, content, updated);
            if (!NeedApprovalForPath("edit_file", "Sửa " + change.Path, change, ChangeKind.EditFile, full))
                throw new Exception("Người dùng từ chối thay đổi " + change.Path);
            Checkpoints.RecordBeforeChangeBytes(change.Path, oldBytes);
            File.WriteAllBytes(full, EncodeLike(oldBytes, updated));
            change.Applied = true;
            Changes.Add(change); result.Change = change;
            return "Đã sửa " + change.Path + ".";
        }

        private string DeleteFile(JObject args, ToolResult result)
        {
            string full = ResolvePath((string)args["path"]);
            GuardProtectedWrite(full);
            if (!File.Exists(full)) throw new Exception("Không thấy file: " + Rel(full));
            byte[] oldBytes = File.ReadAllBytes(full);
            string old = DecodeBytes(oldBytes);
            var change = new FileChange { Path = Rel(full), OldContent = old, OldBytes = oldBytes, NewContent = "", Deleted = true };
            change.Diff = UnifiedDiff.Create(change.Path, old, "");
            // Xóa chỉ tự duyệt khi user tick riêng AutoApproveDeleteFile (hoặc FullAuto)
            if (!NeedApprovalForPath("delete_file", "XÓA " + change.Path, change, ChangeKind.DeleteFile, full))
                throw new Exception("Người dùng từ chối xóa " + change.Path);
            Checkpoints.RecordBeforeChangeBytes(change.Path, oldBytes);
            File.Delete(full);
            change.Applied = true;
            Changes.Add(change); result.Change = change;
            return "Đã xóa " + change.Path + " (hoàn tác được bằng nút Undo).";
        }

        public void UndoLastChange()
        {
            if (Changes.Count == 0) throw new Exception("Chưa có thay đổi nào để hoàn tác.");
            var c = Changes[Changes.Count - 1];
            string full = ResolvePath(c.Path);
            // Không ghi đè sửa tay của user sau lượt agent: nội dung hiện tại phải khớp
            // đúng trạng thái agent để lại, lệch thì báo rõ thay vì nuốt mất sửa tay.
            if (c.Deleted)
            {
                if (File.Exists(full))
                    throw new Exception("File " + c.Path + " đã được tạo lại sau khi agent xóa — không hoàn tác để tránh ghi đè.");
            }
            else if (!File.Exists(full) || DecodeBytes(File.ReadAllBytes(full)) != (c.NewContent ?? ""))
                throw new Exception("File " + c.Path + " đã thay đổi sau lượt agent — không hoàn tác để tránh mất sửa tay. Dùng Checkpoint nếu vẫn muốn khôi phục.");
            if (c.OldContent == null) { if (File.Exists(full)) File.Delete(full); }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                if (c.OldBytes != null) File.WriteAllBytes(full, c.OldBytes);
                else File.WriteAllText(full, c.OldContent, new UTF8Encoding(false));
            }
            Changes.RemoveAt(Changes.Count - 1);
        }

        private string RunTerminal(JObject args)
        {
            string command = (string)args["command"];
            if (string.IsNullOrWhiteSpace(command)) throw new Exception("Thiếu command.");
            if (!NeedApproval("run_terminal", "Chạy lệnh: " + command, null, ChangeKind.Terminal))
                throw new Exception("Người dùng từ chối chạy lệnh.");
            bool isWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;
            return RunProcess(isWindows ? "cmd.exe" : "/bin/bash",
                isWindows ? "/c chcp 65001>nul & " + command : "-c \"" + command.Replace("\"", "\\\"") + "\"",
                Root, _s.TerminalTimeoutSeconds);
        }

        // Tìm MSBuild của VS2022 (17.x) — msbuild thường KHÔNG có trên PATH của tiến trình VS,
        // và dotnet build không build được project classic/net48/VSIX.
        internal static string FindVs2022MsBuild()
        {
            bool win = Environment.OSVersion.Platform == PlatformID.Win32NT;
            if (!win) return null;
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            foreach (var baseDir in new[] { pf, pf86 })
            {
                if (string.IsNullOrEmpty(baseDir)) continue;
                foreach (var edition in new[] { "Professional", "Enterprise", "Community", "BuildTools" })
                {
                    string candidate = Path.Combine(baseDir, "Microsoft Visual Studio", "2022", edition,
                        "MSBuild", "Current", "Bin", "MSBuild.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            return null;
        }

        private string BuildOrTest(JObject args, bool test)
        {
            string target = (string)args["target"];
            string config = (string)args["configuration"] ?? "Debug";
            // Whitelist configuration: nối thẳng vào lệnh shell là command injection
            // né qua tick BuildTest (không qua duyệt Terminal).
            if (!Regex.IsMatch(config, @"^[A-Za-z0-9 _\.\-]{1,40}$"))
                throw new Exception("configuration không hợp lệ: " + config + " (chỉ chữ/số/dấu cách/gạch).");
            if (!NeedApproval(test ? "run_tests" : "build_solution",
                    (test ? "Chạy test " : "Build ") + (target ?? "solution"), null, ChangeKind.BuildTest))
                throw new Exception("Người dùng từ chối.");
            string full = null;
            if (!string.IsNullOrWhiteSpace(target)) full = ResolvePath(target);
            else
            {
                foreach (var f in Directory.GetFiles(Root, "*.sln")) { full = f; break; }
            }
            bool win = Environment.OSVersion.Platform == PlatformID.Win32NT;
            string msbuild = FindVs2022MsBuild();
            bool classic = full != null && full.EndsWith(".sln", StringComparison.OrdinalIgnoreCase);
            if (!test && win && msbuild != null && full != null)
                return RunProcess(msbuild, "\"" + full + "\" /p:Configuration=\"" + config + "\" /m /v:m /restore", Root, 600);
            if (test)
                return RunProcess("dotnet", "test" + (full != null ? " \"" + full + "\"" : "") + " -c \"" + config + "\"", Root, 600);
            if (win && classic && msbuild == null)
                throw new Exception("Không tìm thấy MSBuild của Visual Studio 2022 để build .sln (dotnet build không build được project classic/net48). Kiểm tra VS2022 đã cài workload phát triển extension/.NET desktop chưa.");
            return RunProcess("dotnet", "build" + (full != null ? " \"" + full + "\"" : "") + " -c \"" + config + "\"", Root, 600);
        }

        public string RunProcess(string fileName, string arguments, string workDir, int timeoutSeconds)
        {
            return RunProcess(fileName, arguments, workDir, timeoutSeconds, null);
        }

        public string RunProcess(string fileName, string arguments, string workDir, int timeoutSeconds,
            Dictionary<string, string> environment)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workDir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            if (environment != null)
                foreach (var kv in environment) psi.EnvironmentVariables[kv.Key] = kv.Value;
            using (var p = new Process { StartInfo = psi })
            {
                var sb = new StringBuilder();
                Action<string> append = line =>
                {
                    if (line == null) return;
                    lock (sb) { if (sb.Length < 200000) sb.AppendLine(line); }
                };
                p.OutputDataReceived += (s, e) => append(e.Data);
                p.ErrorDataReceived += (s, e) => append(e.Data);
                p.Start();
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
                while (!p.WaitForExit(200))
                {
                    if (Cancellation.IsCancellationRequested)
                    {
                        KillTree(p);
                        throw new OperationCanceledException(Cancellation);
                    }
                    if (DateTime.UtcNow > deadline)
                    {
                        KillTree(p);
                        string partial; lock (sb) partial = sb.ToString();
                        throw new Exception("Lệnh quá " + timeoutSeconds + "s, đã dừng cả cây tiến trình. Output:\n" + Truncate(partial, 8000));
                    }
                }
                p.WaitForExit();
                string output; lock (sb) output = sb.ToString();
                return "exit=" + p.ExitCode + "\n" + (output.Length == 0 ? "(không có output)" : output);
            }
        }

        private static void KillTree(Process p)
        {
            try
            {
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    // Kill() chỉ giết cmd cha; msbuild/dotnet/node con vẫn sống khóa file.
                    var killer = Process.Start(new ProcessStartInfo
                    {
                        FileName = "taskkill",
                        Arguments = "/PID " + p.Id + " /T /F",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                    if (killer != null) killer.WaitForExit(5000);
                }
            }
            catch { }
            try { if (!p.HasExited) p.Kill(); } catch { }
        }

        /// Cắt giữa, giữ đầu + cuối (lỗi build/test thường nằm ở cuối output).
        public static string TruncateMiddle(string s, int max)
        {
            if (s == null || s.Length <= max) return s;
            int head = max * 2 / 3, tail = max - head;
            return s.Substring(0, head) + "\n…(đã cắt " + (s.Length - max) +
                   " ký tự ở giữa để tiết kiệm token)…\n" + s.Substring(s.Length - tail);
        }

        public static string Truncate(string s, int max)
        {
            if (s == null) return "";
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }

        public static JArray ToolDefinitions()
        {
            Func<string, string, JObject, string[], JObject> tool = (name, desc, props, required) =>
                new JObject
                {
                    ["type"] = "function",
                    ["function"] = new JObject
                    {
                        ["name"] = name,
                        ["description"] = desc,
                        ["parameters"] = new JObject
                        {
                            ["type"] = "object",
                            ["properties"] = props,
                            ["required"] = new JArray(required)
                        }
                    }
                };
            Func<string, JObject> str = d => new JObject { ["type"] = "string", ["description"] = d };
            Func<string, JObject> num = d => new JObject { ["type"] = "integer", ["description"] = d };
            Func<string, JObject> boolean = d => new JObject { ["type"] = "boolean", ["description"] = d };
            return new JArray
            {
                tool("read_file", "Đọc file kèm số dòng. Đọc khoảng dòng khi file dài.",
                    new JObject { ["path"] = str("Đường dẫn tương đối workspace"), ["start_line"] = num("Dòng bắt đầu"), ["end_line"] = num("Dòng kết thúc") },
                    new[] { "path" }),
                tool("list_files", "Liệt kê cây file trong workspace/thư mục.",
                    new JObject { ["path"] = str("Thư mục (trống = root)"), ["recursive"] = boolean("Đệ quy") }, new string[0]),
                tool("search_text", "Tìm text/regex trong workspace, trả file:dòng.",
                    new JObject { ["query"] = str("Chuỗi cần tìm"), ["regex"] = boolean("Là regex"), ["file_pattern"] = str("Ví dụ *.cs") },
                    new[] { "query" }),
                tool("write_file", "Ghi toàn bộ file (tạo mới hoặc ghi đè). Chỉ dùng khi sửa lớn/file mới.",
                    new JObject { ["path"] = str("Đường dẫn"), ["content"] = str("Nội dung đầy đủ") }, new[] { "path", "content" }),
                tool("create_file", "Tạo file mới, lỗi nếu đã tồn tại.",
                    new JObject { ["path"] = str("Đường dẫn"), ["content"] = str("Nội dung") }, new[] { "path", "content" }),
                tool("edit_file", "Sửa một đoạn: thay old_text (nguyên văn, duy nhất) bằng new_text. Ưu tiên tool này.",
                    new JObject { ["path"] = str("Đường dẫn"), ["old_text"] = str("Đoạn cũ nguyên văn"), ["new_text"] = str("Đoạn mới"), ["replace_all"] = boolean("Thay mọi chỗ khớp") },
                    new[] { "path", "old_text", "new_text" }),
                tool("delete_file", "Xóa file (luôn hỏi người dùng, hoàn tác được).",
                    new JObject { ["path"] = str("Đường dẫn") }, new[] { "path" }),
                tool("run_terminal", "Chạy lệnh terminal trong workspace (cmd trên Windows). Cần duyệt theo chế độ.",
                    new JObject { ["command"] = str("Lệnh") }, new[] { "command" }),
                tool("build_solution", "Build solution/project (msbuild VS2022 trên Windows, fallback dotnet).",
                    new JObject { ["target"] = str(".sln/.csproj (trống = tự tìm)"), ["configuration"] = str("Debug/Release") }, new string[0]),
                tool("run_tests", "Chạy dotnet test.",
                    new JObject { ["target"] = str(".sln/.csproj test"), ["configuration"] = str("Debug/Release") }, new string[0]),
                tool("git_status", "Trạng thái git: branch, upstream ahead/behind, file thay đổi. Đọc, không cần duyệt.",
                    new JObject { ["path"] = str("Giới hạn 1 file/thư mục") }, new string[0]),
                tool("git_diff", "Diff git (stat + nội dung). staged=true xem phần đã stage.",
                    new JObject { ["staged"] = boolean("Diff phần đã stage"), ["ref"] = str("So với ref này"), ["path"] = str("Giới hạn 1 file") }, new string[0]),
                tool("git_log", "Lịch sử commit (oneline, decorate).",
                    new JObject { ["max_count"] = num("Số commit, mặc định 20"), ["ref"] = str("Branch/ref"), ["path"] = str("Chỉ commit đụng file này") }, new string[0]),
                tool("git_branch", "Branch: action=list|create|switch|rename|delete. Ghi qua hộp duyệt; delete force=true luôn hỏi.",
                    new JObject { ["action"] = str("list|create|switch|rename|delete"), ["name"] = str("Tên branch"), ["new_name"] = str("Tên mới khi rename"), ["from_ref"] = str("Tạo từ ref"), ["switch"] = boolean("Tạo xong chuyển sang"), ["force"] = boolean("Xóa ép -D (nguy hiểm)") }, new string[0]),
                tool("git_remote", "Remote: action=list|add|set_url|remove. URL không chứa mật khẩu/token.",
                    new JObject { ["action"] = str("list|add|set_url|remove"), ["name"] = str("Tên remote, vd origin"), ["url"] = str("URL remote") }, new string[0]),
                tool("git_add", "Stage file để commit (qua duyệt). all=true stage mọi thay đổi.",
                    new JObject { ["paths"] = new JObject { ["type"] = "array", ["description"] = "Danh sách file tương đối workspace", ["items"] = new JObject { ["type"] = "string" } }, ["all"] = boolean("Stage tất cả -A") }, new string[0]),
                tool("git_commit", "Commit phần đã stage (qua duyệt). all=true kèm file tracked thay đổi; amend nguy hiểm luôn hỏi.",
                    new JObject { ["message"] = str("Nội dung commit"), ["all"] = boolean("commit -a"), ["amend"] = boolean("Sửa commit gần nhất") }, new[] { "message" }),
                tool("git_fetch", "Tải code mới nhất từ remote, chưa merge (qua duyệt).",
                    new JObject { ["remote"] = str("vd origin"), ["branch"] = str("Branch"), ["prune"] = boolean("Dọn branch remote đã xóa") }, new string[0]),
                tool("git_pull", "Pull code mới nhất về branch hiện tại (qua duyệt). mode=ff_only (mặc định, an toàn)|merge|rebase.",
                    new JObject { ["remote"] = str("vd origin"), ["branch"] = str("Branch"), ["mode"] = str("ff_only|merge|rebase") }, new string[0]),
                tool("git_push", "Push lên remote (qua duyệt). set_upstream cho branch mới; force=force-with-lease nguy hiểm luôn hỏi; delete_branch xóa branch remote.",
                    new JObject { ["remote"] = str("vd origin"), ["branch"] = str("Branch"), ["set_upstream"] = boolean("push -u"), ["force"] = boolean("Ép push (nguy hiểm)"), ["tags"] = boolean("Push kèm tag"), ["delete_branch"] = str("Xóa branch này trên remote") }, new string[0]),
                tool("git_merge", "Merge branch/ref vào branch hiện tại (qua duyệt). action=abort|continue khi conflict.",
                    new JObject { ["ref"] = str("Branch/ref cần merge"), ["action"] = str("abort|continue"), ["no_ff"] = boolean("Luôn tạo merge commit"), ["squash"] = boolean("Gộp thành 1 thay đổi chưa commit") }, new string[0]),
                tool("git_rebase", "Rebase lên onto (nguy hiểm, luôn hỏi) hoặc action=abort|continue|skip.",
                    new JObject { ["onto"] = str("Branch/ref đích"), ["action"] = str("abort|continue|skip") }, new string[0]),
                tool("git_stash", "Stash: action=list|show|push|pop|apply|drop. drop nguy hiểm luôn hỏi.",
                    new JObject { ["action"] = str("list|show|push|pop|apply|drop"), ["message"] = str("Ghi chú khi push"), ["include_untracked"] = boolean("Kèm file untracked"), ["ref"] = str("stash@{0}") }, new string[0]),
                tool("git_restore", "staged=true bỏ stage (giữ nội dung); mặc định bỏ thay đổi chưa commit (nguy hiểm, luôn hỏi).",
                    new JObject { ["paths"] = new JObject { ["type"] = "array", ["description"] = "Danh sách file tương đối workspace", ["items"] = new JObject { ["type"] = "string" } }, ["staged"] = boolean("Chỉ bỏ stage"), ["source"] = str("Khôi phục từ ref này") }, new string[0]),
                tool("git_reset", "Reset soft|mixed|hard về ref (mặc định HEAD). hard mất thay đổi chưa commit, luôn hỏi.",
                    new JObject { ["mode"] = str("soft|mixed|hard"), ["ref"] = str("Mặc định HEAD") }, new string[0]),
                tool("git_tag", "Tag: action=list|create|delete. Push tag bằng git_push tags=true.",
                    new JObject { ["action"] = str("list|create|delete"), ["name"] = str("Tên tag"), ["ref"] = str("Gắn tại ref"), ["message"] = str("Annotated tag") }, new string[0]),
                tool("git_cherry_pick", "Cherry-pick commit vào branch hiện tại, hoặc action=abort|continue.",
                    new JObject { ["ref"] = str("Commit/ref"), ["action"] = str("abort|continue") }, new string[0]),
                tool("git_revert", "Revert commit (tạo commit đảo ngược), hoặc action=abort|continue.",
                    new JObject { ["ref"] = str("Commit/ref"), ["action"] = str("abort|continue") }, new string[0]),
                tool("git_clean", "Xóa file untracked. Mặc định dry_run=true chỉ liệt kê; xóa thật cần dry_run=false+force=true, luôn hỏi.",
                    new JObject { ["dry_run"] = boolean("Mặc định true: chỉ xem"), ["force"] = boolean("Bắt buộc khi xóa thật"), ["directories"] = boolean("Kèm thư mục"), ["paths"] = new JObject { ["type"] = "array", ["description"] = "Danh sách file tương đối workspace", ["items"] = new JObject { ["type"] = "string" } } }, new string[0]),
                tool("git_init", "Tạo git repo tại workspace (qua duyệt).",
                    new JObject { ["branch"] = str("Tên branch đầu, vd main") }, new string[0]),
                tool("git_clone", "Clone repo vào thư mục con trong workspace (qua duyệt). URL không chứa mật khẩu/token.",
                    new JObject { ["url"] = str("URL repo"), ["directory"] = str("Thư mục con đích"), ["branch"] = str("Branch cần clone") }, new[] { "url", "directory" }),
                tool("get_diagnostics", "Lấy lỗi/cảnh báo Error List của Visual Studio", new JObject(), new string[0]),
                tool("ask_user_options",
                    "Hỏi người dùng chọn MỘT phương án trong list gợi ý (kiểu Cline). Dùng khi có từ 2 hướng sửa/làm hợp lý trở lên, yêu cầu mơ hồ, hoặc phương án có đánh đổi/rủi ro khác nhau cần người dùng chốt. Đặt phương án khuyến nghị đầu tiên, ghi '(khuyến nghị)' trong label, description nêu hệ quả/đánh đổi ngắn. Người dùng chọn xong hệ thống trả lựa chọn — thực thi đúng phương án đó. Không dùng cho việc hiển nhiên/chỉ có một cách đúng.",
                    new JObject
                    {
                        ["question"] = str("Câu hỏi ngắn cần người dùng chốt"),
                        ["options"] = new JObject
                        {
                            ["type"] = "array",
                            ["description"] = "2-4 phương án (tối đa 6)",
                            ["items"] = new JObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JObject
                                {
                                    ["label"] = str("Tên phương án ngắn, rõ sẽ làm gì"),
                                    ["description"] = str("Hệ quả/đánh đổi của phương án")
                                },
                                ["required"] = new JArray("label")
                            }
                        }
                    },
                    new[] { "question", "options" }),
                tool("open_file", "Mở file trong editor tại dòng",
                    new JObject { ["path"] = str("Đường dẫn"), ["line"] = num("Dòng") }, new[] { "path" })
            };
        }
    }
}
