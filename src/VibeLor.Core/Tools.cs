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
    public class ToolExecutor
    {
        private readonly AiSettings _s;
        private readonly IHostServices _host;
        private readonly IApprovalHandler _approval;
        public readonly List<FileChange> Changes = new List<FileChange>();
        public readonly CheckpointManager Checkpoints;
        private static readonly string[] SkipDirs = { ".git", ".vs", "bin", "obj", "node_modules", "packages", ".idea", "__pycache__" };
        private const int MaxReadChars = 60000;
        private const int MaxOutputChars = 30000;

        public ToolExecutor(AiSettings settings, IHostServices host, IApprovalHandler approval)
        {
            _s = settings; _host = host; _approval = approval;
            Checkpoints = new CheckpointManager(Root, ResolvePath);
        }

        public string Root { get { return _host != null && !string.IsNullOrEmpty(_host.WorkspaceRoot) ? _host.WorkspaceRoot : Directory.GetCurrentDirectory(); } }

        public string ResolvePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new Exception("Thiếu đường dẫn.");
            string full = Path.IsPathRooted(path) ? Path.GetFullPath(path) : Path.GetFullPath(Path.Combine(Root, path));
            string root = Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
                !full.Equals(root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Đường dẫn ngoài workspace bị chặn: " + path);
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
            return _approval.Approve(tool, desc, change);
        }

        public ToolResult Execute(ToolCall call)
        {
            var result = new ToolResult { ToolCallId = call.Id, Name = call.Name };
            try
            {
                JObject args;
                try { args = string.IsNullOrWhiteSpace(call.ArgumentsJson) ? new JObject() : JObject.Parse(call.ArgumentsJson); }
                catch { throw new Exception("Arguments không phải JSON hợp lệ: " + Truncate(call.ArgumentsJson, 300)); }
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
                    case "git_status": result.Output = RunProcess("git", "status --short --branch", Root, 60); break;
                    case "git_diff": result.Output = Truncate(RunProcess("git", "diff --stat && git diff", Root, 60), MaxOutputChars); break;
                    case "get_diagnostics":
                        result.Output = _host != null ? (_host.GetDiagnostics() ?? "(không có diagnostics)") : "(host không hỗ trợ)";
                        break;
                    case "open_file":
                        string p = ResolvePath((string)args["path"]);
                        if (_host != null) _host.OpenFile(p, (int?)args["line"] ?? 1);
                        result.Output = "Đã mở " + Rel(p);
                        break;
                    default: throw new Exception("Tool không tồn tại: " + call.Name);
                }
            }
            catch (Exception ex)
            {
                result.IsError = true;
                result.Output = "LỖI: " + ex.Message;
            }
            if (result.Output != null && result.Output.Length > MaxOutputChars)
                result.Output = result.Output.Substring(0, MaxOutputChars) + "\n…(đã cắt bớt output)";
            return result;
        }

        private string ReadFile(JObject args)
        {
            string full = ResolvePath((string)args["path"]);
            if (!File.Exists(full)) throw new Exception("Không thấy file: " + Rel(full));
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
            foreach (var d in Directory.GetDirectories(dir))
            {
                string name = Path.GetFileName(d);
                if (Array.IndexOf(SkipDirs, name) >= 0) continue;
                sb.AppendLine(Rel(d) + "/"); count++;
                if (recursive) Walk(d, true, depth + 1, sb, ref count);
            }
            foreach (var f in Directory.GetFiles(dir))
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

        private void SearchDir(string dir, string query, bool regex, string pattern, StringBuilder sb, ref int hits)
        {
            if (hits > 200) return;
            foreach (var d in Directory.GetDirectories(dir))
            {
                if (Array.IndexOf(SkipDirs, Path.GetFileName(d)) >= 0) continue;
                SearchDir(d, query, regex, pattern, sb, ref hits);
            }
            foreach (var f in Directory.GetFiles(dir))
            {
                if (hits > 200) return;
                if (!string.IsNullOrEmpty(pattern) && !WildcardMatch(Path.GetFileName(f), pattern)) continue;
                var info = new FileInfo(f);
                if (info.Length > 2 * 1024 * 1024) continue;
                string[] lines;
                try { lines = File.ReadAllLines(f); } catch { continue; }
                for (int i = 0; i < lines.Length; i++)
                {
                    bool match = regex ? Regex.IsMatch(lines[i], query) :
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

        private string WriteFile(JObject args, ToolResult result, bool createOnly)
        {
            string full = ResolvePath((string)args["path"]);
            string content = (string)args["content"] ?? "";
            bool exists = File.Exists(full);
            if (createOnly && exists) throw new Exception("File đã tồn tại: " + Rel(full) + " (dùng edit_file/write_file).");
            string old = exists ? File.ReadAllText(full) : null;
            var change = new FileChange { Path = Rel(full), OldContent = old, NewContent = content };
            change.Diff = UnifiedDiff.Create(change.Path, old ?? "", content);
            if (!NeedApproval(createOnly ? "create_file" : "write_file",
                    (exists ? "Ghi đè " : "Tạo ") + change.Path, change,
                    exists ? ChangeKind.EditFile : ChangeKind.CreateFile))
                throw new Exception("Người dùng từ chối thay đổi " + change.Path);
            Checkpoints.RecordBeforeChange(change.Path, old);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, content, new UTF8Encoding(false));
            change.Applied = true;
            Changes.Add(change); result.Change = change;
            return "Đã " + (exists ? "ghi" : "tạo") + " " + change.Path + " (" + content.Length + " ký tự).";
        }

        private string EditFile(JObject args, ToolResult result)
        {
            string full = ResolvePath((string)args["path"]);
            if (!File.Exists(full)) throw new Exception("Không thấy file: " + Rel(full));
            string oldText = (string)args["old_text"];
            string newText = (string)args["new_text"] ?? "";
            if (string.IsNullOrEmpty(oldText)) throw new Exception("Thiếu old_text.");
            string content = File.ReadAllText(full);
            int idx = content.IndexOf(oldText, StringComparison.Ordinal);
            if (idx < 0)
            {
                // Thử khớp sau khi chuẩn hóa xuống dòng
                string norm = content.Replace("\r\n", "\n");
                string normOld = oldText.Replace("\r\n", "\n");
                idx = norm.IndexOf(normOld, StringComparison.Ordinal);
                if (idx < 0) throw new Exception("Không tìm thấy old_text trong " + Rel(full) + ". Đọc lại file rồi sửa đúng nguyên văn.");
                content = norm; oldText = normOld;
            }
            int second = content.IndexOf(oldText, idx + oldText.Length, StringComparison.Ordinal);
            if (second >= 0 && !((bool?)args["replace_all"] ?? false))
                throw new Exception("old_text xuất hiện nhiều lần trong " + Rel(full) + ". Thêm ngữ cảnh cho duy nhất hoặc đặt replace_all=true.");
            string updated = ((bool?)args["replace_all"] ?? false)
                ? content.Replace(oldText, newText)
                : content.Substring(0, idx) + newText + content.Substring(idx + oldText.Length);
            var change = new FileChange { Path = Rel(full), OldContent = content, NewContent = updated };
            change.Diff = UnifiedDiff.Create(change.Path, content, updated);
            if (!NeedApproval("edit_file", "Sửa " + change.Path, change, ChangeKind.EditFile))
                throw new Exception("Người dùng từ chối thay đổi " + change.Path);
            Checkpoints.RecordBeforeChange(change.Path, content);
            File.WriteAllText(full, updated, new UTF8Encoding(false));
            change.Applied = true;
            Changes.Add(change); result.Change = change;
            return "Đã sửa " + change.Path + ".";
        }

        private string DeleteFile(JObject args, ToolResult result)
        {
            string full = ResolvePath((string)args["path"]);
            if (!File.Exists(full)) throw new Exception("Không thấy file: " + Rel(full));
            string old = File.ReadAllText(full);
            var change = new FileChange { Path = Rel(full), OldContent = old, NewContent = "", Deleted = true };
            change.Diff = UnifiedDiff.Create(change.Path, old, "");
            // Xóa chỉ tự duyệt khi user tick riêng AutoApproveDeleteFile (hoặc FullAuto)
            if (!NeedApproval("delete_file", "XÓA " + change.Path, change, ChangeKind.DeleteFile))
                throw new Exception("Người dùng từ chối xóa " + change.Path);
            Checkpoints.RecordBeforeChange(change.Path, old);
            File.Delete(full);
            change.Applied = true;
            Changes.Add(change); result.Change = change;
            return "Đã xóa " + change.Path + " (hoàn tác được bằng nút Undo).";
        }

        public void UndoLastChange()
        {
            if (Changes.Count == 0) throw new Exception("Chưa có thay đổi nào để hoàn tác.");
            var c = Changes[Changes.Count - 1];
            Changes.RemoveAt(Changes.Count - 1);
            string full = ResolvePath(c.Path);
            if (c.OldContent == null) { if (File.Exists(full)) File.Delete(full); }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllText(full, c.OldContent, new UTF8Encoding(false));
            }
        }

        private string RunTerminal(JObject args)
        {
            string command = (string)args["command"];
            if (string.IsNullOrWhiteSpace(command)) throw new Exception("Thiếu command.");
            if (!NeedApproval("run_terminal", "Chạy lệnh: " + command, null, ChangeKind.Terminal))
                throw new Exception("Người dùng từ chối chạy lệnh.");
            bool isWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;
            return RunProcess(isWindows ? "cmd.exe" : "/bin/bash",
                isWindows ? "/c " + command : "-c \"" + command.Replace("\"", "\\\"") + "\"",
                Root, _s.TerminalTimeoutSeconds);
        }

        private string BuildOrTest(JObject args, bool test)
        {
            string target = (string)args["target"];
            string config = (string)args["configuration"] ?? "Debug";
            if (!NeedApproval(test ? "run_tests" : "build_solution",
                    (test ? "Chạy test " : "Build ") + (target ?? "solution"), null, ChangeKind.BuildTest))
                throw new Exception("Người dùng từ chối.");
            string cmd;
            if (!string.IsNullOrWhiteSpace(target))
            {
                string full = ResolvePath(target);
                cmd = test ? "dotnet test \"" + full + "\" -c " + config
                           : "dotnet build \"" + full + "\" -c " + config;
            }
            else
            {
                // Tìm .sln trong root, ưu tiên msbuild trên Windows (VS2022), fallback dotnet
                string sln = null;
                foreach (var f in Directory.GetFiles(Root, "*.sln")) { sln = f; break; }
                bool isWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;
                if (test) cmd = "dotnet test" + (sln != null ? " \"" + sln + "\"" : "") + " -c " + config;
                else if (isWindows && sln != null)
                    cmd = "msbuild \"" + sln + "\" /p:Configuration=" + config + " /m /v:m";
                else cmd = "dotnet build" + (sln != null ? " \"" + sln + "\"" : "") + " -c " + config;
            }
            bool win = Environment.OSVersion.Platform == PlatformID.Win32NT;
            return RunProcess(win ? "cmd.exe" : "/bin/bash",
                win ? "/c " + cmd : "-c \"" + cmd.Replace("\"", "\\\"") + "\"", Root, 600);
        }

        public string RunProcess(string fileName, string arguments, string workDir, int timeoutSeconds)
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
            using (var p = new Process { StartInfo = psi })
            {
                var sb = new StringBuilder();
                p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutSeconds * 1000))
                {
                    try { p.Kill(); } catch { }
                    throw new Exception("Lệnh quá " + timeoutSeconds + "s, đã dừng. Output:\n" + Truncate(sb.ToString(), 8000));
                }
                p.WaitForExit();
                string output = sb.ToString();
                return "exit=" + p.ExitCode + "\n" + (output.Length == 0 ? "(không có output)" : output);
            }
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
                tool("git_status", "git status --short --branch", new JObject(), new string[0]),
                tool("git_diff", "git diff hiện tại", new JObject(), new string[0]),
                tool("get_diagnostics", "Lấy lỗi/cảnh báo Error List của Visual Studio", new JObject(), new string[0]),
                tool("open_file", "Mở file trong editor tại dòng",
                    new JObject { ["path"] = str("Đường dẫn"), ["line"] = num("Dòng") }, new[] { "path" })
            };
        }
    }
}
