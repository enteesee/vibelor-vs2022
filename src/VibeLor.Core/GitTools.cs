using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace VibeLor.Core
{
    /// <summary>Full git cho agent + panel Git: status/diff/log/branch/remote/
    /// add/commit/fetch/pull/merge/push/rebase/stash/restore/reset/tag/
    /// cherry-pick/revert/clean/init/clone.
    /// Luật duyệt: đọc tự do (Plan cũng được); mọi thao tác ghi qua hộp duyệt
    /// loại Git (tick auto-approve riêng trong Cài đặt); thao tác NGUY HIỂM
    /// (force push, reset --hard, clean thật, restore bỏ thay đổi, xóa branch
    /// ép, stash drop, rebase, commit --amend, xóa branch remote) LUÔN hỏi
    /// từng lần, tick auto cũng không tự duyệt, không kênh hỏi thì chặn.
    /// Mọi tham số model gửi đều validate + quote, không nối chuỗi shell.</summary>
    public partial class ToolExecutor
    {
        private struct GitResult { public int Exit; public string Output; }

        // ---------- hạ tầng ----------

        internal static string QuoteArg(string arg)
        {
            if (arg == null) arg = "";
            if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '"', '\\', '\t' }) < 0) return arg;
            var sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { backslashes++; continue; }
                if (c == '"') sb.Append('\\', backslashes * 2 + 1).Append('"');
                else sb.Append('\\', backslashes).Append(c);
                backslashes = 0;
            }
            sb.Append('\\', backslashes * 2).Append('"');
            return sb.ToString();
        }

        private GitResult RunGitRaw(int timeoutSeconds, params string[] args)
        {
            var parts = new List<string>();
            // Repo lạ có thể cấu hình core.fsmonitor/diff.external chạy code
            // ngay cả ở git status/diff (Plan chỉ đọc): tắt cả hai.
            parts.Add("-c"); parts.Add("core.fsmonitor=false");
            parts.Add("-c"); parts.Add("diff.external=");
            foreach (var a in args) parts.Add(QuoteArg(a));
            string raw = RunProcess("git", string.Join(" ", parts.ToArray()), Root, timeoutSeconds,
                new Dictionary<string, string>
                {
                    { "GIT_TERMINAL_PROMPT", "0" },   // không treo chờ nhập mật khẩu ở terminal ẩn
                    { "GIT_EDITOR", "true" },          // merge/rebase không mở editor chờ người
                    { "GIT_SEQUENCE_EDITOR", "true" }
                });
            int nl = raw.IndexOf('\n');
            int exit = 0;
            string first = nl >= 0 ? raw.Substring(0, nl) : raw;
            if (first.StartsWith("exit=")) int.TryParse(first.Substring(5), out exit);
            string output = nl >= 0 ? raw.Substring(nl + 1) : "";
            if (output.Trim() == "(không có output)") output = "";
            return new GitResult { Exit = exit, Output = output.TrimEnd() };
        }

        private string GitOk(string what, int timeoutSeconds, params string[] args)
        {
            var r = RunGitRaw(timeoutSeconds, args);
            if (r.Exit != 0) throw new Exception(GitError(what, r));
            return r.Output.Length == 0 ? "OK: " + what : "OK: " + what + "\n" + r.Output;
        }

        private string GitError(string what, GitResult r)
        {
            var sb = new StringBuilder();
            sb.Append("git ").Append(what).Append(" thất bại (exit=").Append(r.Exit).Append(")");
            if (r.Output.Length > 0) sb.Append(":\n").Append(Truncate(r.Output, 4000));
            string conflicts = ConflictFiles();
            if (conflicts.Length > 0)
                sb.Append("\nFile đang conflict:\n").Append(conflicts)
                  .Append("\nXử lý: sửa từng file cho hết dấu <<<<<<<, git_add các file đó rồi " +
                          "git_merge/git_rebase/git_cherry_pick với action=continue; hoặc action=abort để hủy, " +
                          "quay về trạng thái trước. KHÔNG tự đoán nội dung conflict.");
            return sb.ToString();
        }

        private string ConflictFiles()
        {
            try
            {
                var r = RunGitRaw(30, "diff", "--name-only", "--diff-filter=U");
                return r.Exit == 0 ? r.Output : "";
            }
            catch { return ""; }
        }

        private void EnsureRepo()
        {
            var r = RunGitRaw(30, "rev-parse", "--is-inside-work-tree");
            if (r.Exit != 0 || r.Output.Trim() != "true")
                throw new Exception("Workspace chưa phải git repository. Dùng git_init để tạo repo tại workspace, " +
                    "hoặc git_clone để tải repo về thư mục con, hoặc mở đúng thư mục repo trong Visual Studio.");
        }

        /// Tóm tắt trạng thái cho hộp duyệt: branch, upstream ahead/behind, số file bẩn/conflict.
        public string GitStatusSummary()
        {
            try
            {
                var r = RunGitRaw(30, "status", "--porcelain=v1", "--branch");
                if (r.Exit != 0) return "(chưa phải git repo)";
                var lines = r.Output.Split('\n');
                string head = lines.Length > 0 ? lines[0].Trim() : "";
                int dirty = 0, conflict = 0;
                for (int i = 1; i < lines.Length; i++)
                {
                    if (lines[i].Trim().Length == 0) continue;
                    dirty++;
                    string xy = lines[i].Length >= 2 ? lines[i].Substring(0, 2) : "";
                    if (xy.Contains("U") || xy == "AA" || xy == "DD") conflict++;
                }
                string s = head.StartsWith("## ") ? head.Substring(3) : head;
                s += " | " + (dirty == 0 ? "working tree sạch" : dirty + " file thay đổi chưa commit");
                if (conflict > 0) s += " | " + conflict + " file CONFLICT";
                return s;
            }
            catch { return "(không đọc được trạng thái git)"; }
        }

        private bool NeedGitApproval(string tool, string action, bool dangerous)
        {
            string desc = (dangerous ? "NGUY HIỂM: " : "") + action +
                          "\nTrạng thái: " + GitStatusSummary();
            if (dangerous)
            {
                // Nguy hiểm luôn hỏi từng lần, tick auto-approve Git cũng không
                // tự duyệt; không có kênh hỏi thì chặn (fail-closed).
                if (_approval == null) return false;
                return _approval.Approve(tool, desc, null, ChangeKind.Git);
            }
            return NeedApproval(tool, desc, null, ChangeKind.Git);
        }

        private void RequireGitApproval(string tool, string action, bool dangerous)
        {
            if (!NeedGitApproval(tool, action, dangerous))
                throw new Exception("Người dùng từ chối thao tác git: " + action);
        }

        // ---------- validate ----------

        internal static string ValidateRef(string name, string what)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) throw new Exception("Thiếu " + what + ".");
            if (name.Length > 200 || name.StartsWith("-") || name.Contains("..") ||
                name.Contains("//") || name.EndsWith("/") || name.EndsWith(".lock") ||
                !Regex.IsMatch(name, @"^[A-Za-z0-9][A-Za-z0-9._\-/]*$"))
                throw new Exception(what + " không hợp lệ: " + name +
                    " (chỉ chữ/số/._-/ , không bắt đầu bằng -, không chứa ..).");
            return name;
        }

        /// Rev cho reset/cherry-pick/revert/log: ref kèm hậu tố ~n/^n, hoặc hash.
        internal static string ValidateRev(string rev, string what)
        {
            rev = (rev ?? "").Trim();
            if (rev.Length == 0) throw new Exception("Thiếu " + what + ".");
            if (rev.Length > 220 || rev.StartsWith("-") || rev.Contains("..") ||
                !Regex.IsMatch(rev, @"^[A-Za-z0-9][A-Za-z0-9._\-/]*([~^][0-9]*)?$"))
                throw new Exception(what + " không hợp lệ: " + rev);
            return rev;
        }

        internal static string ValidateRemoteUrl(string url)
        {
            url = (url ?? "").Trim();
            if (url.Length == 0) throw new Exception("Thiếu URL remote.");
            if (url.Length > 500 || url.StartsWith("-") ||
                url.IndexOfAny(new[] { ' ', '\t', '\r', '\n', '"', '\'' }) >= 0 ||
                url.StartsWith("ext::", StringComparison.OrdinalIgnoreCase))
                throw new Exception("URL remote không hợp lệ: " + url);
            if (Regex.IsMatch(url, @"^[a-zA-Z][a-zA-Z0-9+.-]*://[^/@]+:[^/@]+@"))
                throw new Exception("URL remote chứa mật khẩu/token nhúng — không nhận để tránh rò secret. " +
                    "Dùng URL sạch, xác thực bằng Git Credential Manager/SSH key của máy.");
            return url;
        }

        internal static string RedactRemoteUrls(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            return Regex.Replace(text, @"([a-zA-Z][a-zA-Z0-9+.-]*://)[^/@\s]+@", "$1***@");
        }

        private List<string> GitPaths(JObject args, string key)
        {
            var paths = new List<string>();
            var arr = args[key] as JArray;
            if (arr != null)
                foreach (var item in arr)
                {
                    string p = ((string)item ?? "").Trim();
                    if (p.Length > 0) paths.Add(ResolvePath(p));
                }
            string single = ((string)args["path"] ?? "").Trim();
            if (single.Length > 0) paths.Add(ResolvePath(single));
            return paths;
        }

        private static string ArgStr(JObject args, string key)
        {
            return ((string)args[key] ?? "").Trim();
        }

        private static bool ArgBool(JObject args, string key)
        {
            return (bool?)args[key] ?? false;
        }

        // ---------- đọc (Plan được phép) ----------

        private string GitStatus(JObject args)
        {
            EnsureRepo();
            var list = new List<string> { "status", "--short", "--branch" };
            var paths = GitPaths(args, "paths");
            if (paths.Count > 0) { list.Add("--"); list.AddRange(paths); }
            var r = RunGitRaw(60, list.ToArray());
            if (r.Exit != 0) throw new Exception(GitError("status", r));
            return (r.Output.Length == 0 ? "(sạch)" : r.Output) + "\n" + GitStatusSummary();
        }

        /// <summary>Che nội dung diff của file nhạy cảm (.env/key/secret):
        /// diff nguyên văn gửi lên gateway là rò secret, vòng qua chặn của
        /// read_file. Giữ header diff --git + dòng thống kê, bỏ thân hunk.</summary>
        public static string RedactSensitiveDiff(string diff)
        {
            if (string.IsNullOrEmpty(diff)) return diff;
            var sb = new StringBuilder();
            bool redacting = false;
            foreach (var rawLine in diff.Replace("\r\n", "\n").Split('\n'))
            {
                string line = rawLine;
                if (line.StartsWith("diff --git "))
                {
                    // diff --git a/<path> b/<path>
                    string rest = line.Substring("diff --git ".Length);
                    string path = rest;
                    int sep = rest.IndexOf(" b/");
                    if (sep >= 0) path = rest.Substring(sep + 3);
                    else if (rest.StartsWith("a/")) path = rest.Substring(2);
                    redacting = IsSensitiveFile(path.Trim().Trim('"'));
                    sb.AppendLine(line);
                    if (redacting)
                        sb.AppendLine("(nội dung diff file nhạy cảm đã che — không gửi secret lên gateway)");
                    continue;
                }
                if (redacting)
                {
                    // Giữ dòng chỉ mục/stat, bỏ mọi dòng nội dung (+/-/@@/---/+++)
                    if (line.StartsWith("index ") || line.StartsWith("new file") ||
                        line.StartsWith("deleted file") || line.StartsWith("similarity") ||
                        line.StartsWith("rename "))
                        sb.AppendLine(line);
                    continue;
                }
                sb.AppendLine(line);
            }
            return sb.ToString().TrimEnd();
        }

        private string GitDiff(JObject args)
        {
            EnsureRepo();
            var list = new List<string> { "diff", "--no-ext-diff", "--no-textconv" };
            if (ArgBool(args, "staged")) list.Add("--cached");
            string rev = ArgStr(args, "ref");
            if (rev.Length > 0) list.Add(ValidateRev(rev, "ref"));
            var paths = GitPaths(args, "paths");
            var stat = new List<string>(list); stat.Insert(1, "--stat");
            if (paths.Count > 0) { list.Add("--"); list.AddRange(paths); stat.Add("--"); stat.AddRange(paths); }
            var r1 = RunGitRaw(60, stat.ToArray());
            var r2 = RunGitRaw(60, list.ToArray());
            if (r2.Exit != 0) throw new Exception(GitError("diff", r2));
            string body = RedactSensitiveDiff((r1.Output + "\n" + r2.Output).Trim());
            return body.Length == 0 ? "(không có diff)" : Truncate(body, MaxOutputChars);
        }

        private string GitLog(JObject args)
        {
            EnsureRepo();
            int n = (int?)args["max_count"] ?? 20;
            n = Math.Max(1, Math.Min(100, n));
            var list = new List<string> { "log", "--oneline", "--decorate", "-n", n.ToString() };
            string rev = ArgStr(args, "ref");
            if (rev.Length > 0) list.Add(ValidateRev(rev, "ref"));
            var paths = GitPaths(args, "paths");
            if (paths.Count > 0) { list.Add("--"); list.AddRange(paths); }
            var r = RunGitRaw(60, list.ToArray());
            if (r.Exit != 0) throw new Exception(GitError("log", r));
            return r.Output.Length == 0 ? "(chưa có commit)" : r.Output;
        }

        // ---------- branch / remote / tag / stash (list = đọc) ----------

        private string GitBranch(JObject args)
        {
            EnsureRepo();
            string action = ArgStr(args, "action").ToLowerInvariant();
            if (action.Length == 0 || action == "list")
            {
                var r = RunGitRaw(60, "branch", "-a", "-vv");
                if (r.Exit != 0) throw new Exception(GitError("branch", r));
                return r.Output.Length == 0 ? "(chưa có branch)" : r.Output;
            }
            if (action == "create")
            {
                string name = ValidateRef(ArgStr(args, "name"), "tên branch");
                string from = ArgStr(args, "from_ref");
                bool sw = ArgBool(args, "switch");
                RequireGitApproval("git_branch",
                    "Tạo branch '" + name + "'" + (from.Length > 0 ? " từ " + from : "") +
                    (sw ? " và chuyển sang branch đó" : ""), false);
                var list = new List<string> { sw ? "switch" : "branch" };
                if (sw) list.Add("-c");
                list.Add(name);
                if (from.Length > 0) list.Add(ValidateRev(from, "from_ref"));
                return GitOk("tạo branch " + name, 60, list.ToArray());
            }
            if (action == "switch" || action == "checkout")
            {
                string name = ValidateRef(ArgStr(args, "name"), "tên branch");
                RequireGitApproval("git_branch",
                    "Chuyển sang branch '" + name + "' (thay đổi chưa commit có thể bị git chặn nếu xung đột)", false);
                return GitOk("chuyển sang branch " + name, 120, "switch", name);
            }
            if (action == "rename")
            {
                string name = ValidateRef(ArgStr(args, "name"), "tên branch cũ");
                string newName = ValidateRef(ArgStr(args, "new_name"), "tên branch mới");
                RequireGitApproval("git_branch", "Đổi tên branch '" + name + "' -> '" + newName + "'", false);
                return GitOk("đổi tên branch " + name + " -> " + newName, 60, "branch", "-m", name, newName);
            }
            if (action == "delete")
            {
                string name = ValidateRef(ArgStr(args, "name"), "tên branch");
                bool force = ArgBool(args, "force");
                RequireGitApproval("git_branch",
                    "XÓA branch '" + name + "'" + (force ? " ÉP BUỘC (-D, kể cả chưa merge — commit chưa merge có thể mất)" : " (chỉ khi đã merge)"),
                    force);
                return GitOk("xóa branch " + name, 60, "branch", force ? "-D" : "-d", name);
            }
            throw new Exception("git_branch action không hợp lệ: " + action + " (list|create|switch|rename|delete).");
        }

        private string GitRemote(JObject args)
        {
            EnsureRepo();
            string action = ArgStr(args, "action").ToLowerInvariant();
            if (action.Length == 0 || action == "list")
            {
                var r = RunGitRaw(60, "remote", "-v");
                if (r.Exit != 0) throw new Exception(GitError("remote", r));
                return r.Output.Length == 0 ? "(chưa có remote)" : RedactRemoteUrls(r.Output);
            }
            string name = ValidateRef(ArgStr(args, "name"), "tên remote");
            if (name.Contains("/")) throw new Exception("Tên remote không được chứa /: " + name);
            if (action == "add")
            {
                string url = ValidateRemoteUrl(ArgStr(args, "url"));
                RequireGitApproval("git_remote", "Thêm remote '" + name + "' -> " + url + " (đích push/pull mới — luôn hỏi)", true);
                return GitOk("thêm remote " + name, 60, "remote", "add", name, url);
            }
            if (action == "set_url")
            {
                string url = ValidateRemoteUrl(ArgStr(args, "url"));
                RequireGitApproval("git_remote", "Đổi URL remote '" + name + "' -> " + url + " (đổi đích push/pull — luôn hỏi)", true);
                return GitOk("đổi URL remote " + name, 60, "remote", "set-url", name, url);
            }
            if (action == "remove")
            {
                RequireGitApproval("git_remote", "Xóa remote '" + name + "' (chỉ gỡ cấu hình local, không xóa repo trên server)", false);
                return GitOk("xóa remote " + name, 60, "remote", "remove", name);
            }
            throw new Exception("git_remote action không hợp lệ: " + action + " (list|add|set_url|remove).");
        }

        private string GitTag(JObject args)
        {
            EnsureRepo();
            string action = ArgStr(args, "action").ToLowerInvariant();
            if (action.Length == 0 || action == "list")
            {
                var r = RunGitRaw(60, "tag", "-n", "--sort=-creatordate");
                if (r.Exit != 0) throw new Exception(GitError("tag", r));
                return r.Output.Length == 0 ? "(chưa có tag)" : Truncate(r.Output, 6000);
            }
            string name = ValidateRef(ArgStr(args, "name"), "tên tag");
            if (action == "create")
            {
                string message = ArgStr(args, "message");
                string rev = ArgStr(args, "ref");
                RequireGitApproval("git_tag", "Tạo tag '" + name + "'" +
                    (rev.Length > 0 ? " tại " + rev : "") +
                    (message.Length > 0 ? " (annotated: " + Truncate(message, 120) + ")" : ""), false);
                var list = new List<string> { "tag" };
                if (message.Length > 0) { list.Add("-a"); list.Add(name); list.Add("-m"); list.Add(message); }
                else list.Add(name);
                if (rev.Length > 0) list.Add(ValidateRev(rev, "ref"));
                return GitOk("tạo tag " + name, 60, list.ToArray());
            }
            if (action == "delete")
            {
                RequireGitApproval("git_tag", "Xóa tag local '" + name + "' (tag trên remote không bị xóa)", false);
                return GitOk("xóa tag " + name, 60, "tag", "-d", name);
            }
            throw new Exception("git_tag action không hợp lệ: " + action + " (list|create|delete). Push tag: git_push tags=true.");
        }

        private string GitStash(JObject args)
        {
            EnsureRepo();
            string action = ArgStr(args, "action").ToLowerInvariant();
            if (action.Length == 0 || action == "list")
            {
                var r = RunGitRaw(60, "stash", "list");
                if (r.Exit != 0) throw new Exception(GitError("stash list", r));
                return r.Output.Length == 0 ? "(không có stash)" : r.Output;
            }
            if (action == "show")
            {
                string refName = ValidateStashRef(ArgStr(args, "ref"));
                var r = RunGitRaw(60, "stash", "show", "-p", "--no-ext-diff", "--no-textconv", refName);
                if (r.Exit != 0) throw new Exception(GitError("stash show", r));
                return Truncate(RedactSensitiveDiff(r.Output), MaxOutputChars);
            }
            if (action == "push")
            {
                string message = ArgStr(args, "message");
                bool untracked = ArgBool(args, "include_untracked");
                RequireGitApproval("git_stash",
                    "Cất thay đổi chưa commit vào stash" + (untracked ? " (kèm file untracked)" : "") +
                    (message.Length > 0 ? ": " + Truncate(message, 120) : "") +
                    " — working tree sẽ sạch sau khi cất", false);
                var list = new List<string> { "stash", "push" };
                if (untracked) list.Add("-u");
                if (message.Length > 0) { list.Add("-m"); list.Add(message); }
                return GitOk("stash push", 120, list.ToArray());
            }
            if (action == "pop" || action == "apply")
            {
                string refName = ArgStr(args, "ref");
                var list = new List<string> { "stash", action };
                if (refName.Length > 0) list.Add(ValidateStashRef(refName));
                RequireGitApproval("git_stash",
                    (action == "pop" ? "Lấy stash ra và xóa khỏi danh sách (pop)" : "Áp stash vào working tree (apply, giữ stash)") +
                    (refName.Length > 0 ? " " + refName : " (stash mới nhất)"), false);
                return GitOk("stash " + action, 120, list.ToArray());
            }
            if (action == "drop")
            {
                string refName = ArgStr(args, "ref");
                var list = new List<string> { "stash", "drop" };
                if (refName.Length > 0) list.Add(ValidateStashRef(refName));
                RequireGitApproval("git_stash",
                    "XÓA stash" + (refName.Length > 0 ? " " + refName : " mới nhất") +
                    " — thay đổi trong stash sẽ mất, không khôi phục dễ", true);
                return GitOk("stash drop", 60, list.ToArray());
            }
            throw new Exception("git_stash action không hợp lệ: " + action + " (list|show|push|pop|apply|drop).");
        }

        internal static string ValidateStashRef(string refName)
        {
            refName = (refName ?? "").Trim();
            if (refName.Length == 0) return "stash@{0}";
            if (!Regex.IsMatch(refName, @"^stash@\{[0-9]{1,4}\}$"))
                throw new Exception("ref stash không hợp lệ: " + refName + " (dạng stash@{0}).");
            return refName;
        }

        // ---------- add / commit ----------

        private string GitAdd(JObject args)
        {
            EnsureRepo();
            bool all = ArgBool(args, "all");
            var paths = GitPaths(args, "paths");
            if (!all && paths.Count == 0)
                throw new Exception("git_add cần paths (danh sách file) hoặc all=true.");
            bool sensitive = false;
            foreach (var p in paths) if (IsSensitiveFile(p)) sensitive = true;
            bool dirPath = false;
            foreach (var p in paths) if (Directory.Exists(p)) dirPath = true;
            if (all || dirPath)
            {
                // add -A / add thư mục stage cả .env/key chưa track: quét
                // status để cảnh báo + bắt duyệt nguy hiểm, không stage im lặng.
                var st = RunGitRaw(60, "status", "--porcelain", "--untracked-files=all");
                if (st.Exit == 0)
                    foreach (var line in st.Output.Split('\n'))
                    {
                        if (line.Length < 4) continue;
                        string p = line.Substring(3).Trim().Trim('"');
                        int arrow = p.IndexOf(" -> ");
                        if (arrow >= 0) p = p.Substring(arrow + 4);
                        if (IsSensitiveFile(p)) sensitive = true;
                    }
            }
            string what = all ? "git add -A (mọi thay đổi, kể cả file mới/xóa)"
                              : "git add " + string.Join(", ", paths.ConvertAll(p => Rel(p)).ToArray());
            RequireGitApproval("git_add",
                "Stage: " + what + (sensitive ? "\nCẢNH BÁO: có file nhạy cảm (.env/key/secret) — stage là sẽ commit/push được, kiểm tra kỹ!" : ""),
                sensitive);
            var list = new List<string> { "add" };
            if (all) list.Add("-A");
            else { list.Add("--"); list.AddRange(paths); }
            string ok = GitOk("stage", 120, list.ToArray());
            var staged = RunGitRaw(60, "diff", "--cached", "--stat");
            return ok + (staged.Output.Length > 0 ? "\nĐã stage:\n" + Truncate(staged.Output, 3000) : "\n(chưa có gì được stage)");
        }

        private string GitCommit(JObject args)
        {
            EnsureRepo();
            string message = ((string)args["message"] ?? "").Trim();
            if (message.Length == 0) throw new Exception("git_commit cần message.");
            if (message.Length > 2000) message = message.Substring(0, 2000);
            bool all = ArgBool(args, "all");
            bool amend = ArgBool(args, "amend");
            var staged = RunGitRaw(60, "diff", "--cached", "--stat");
            bool sensitive = false;
            var stagedNames = RunGitRaw(60, "diff", "--cached", "--name-only");
            foreach (var line in stagedNames.Output.Split('\n'))
                if (IsSensitiveFile(line.Trim())) sensitive = true;
            if (all)
            {
                var modified = RunGitRaw(60, "diff", "--name-only");
                foreach (var line in modified.Output.Split('\n'))
                    if (IsSensitiveFile(line.Trim())) sensitive = true;
            }
            string desc = (amend ? "Sửa commit gần nhất (amend, viết lại lịch sử local)" : "Commit") +
                (all ? " kèm mọi file đã tracked thay đổi (-a)" : "") + ": \"" + Truncate(message, 160) + "\"" +
                (staged.Output.Length > 0 ? "\nĐã stage:\n" + Truncate(staged.Output, 1500)
                                           : all ? "" : "\nCẢNH BÁO: chưa có file nào được stage — commit sẽ lỗi/rỗng. git_add trước.") +
                (sensitive ? "\nCẢNH BÁO: commit chứa file nhạy cảm (.env/key/secret) — push là lộ secret!" : "");
            RequireGitApproval("git_commit", desc, amend || sensitive);
            var list = new List<string> { "commit" };
            if (amend) list.Add("--amend");
            if (all) list.Add("-a");
            list.Add("-m"); list.Add(message);
            string ok = GitOk("commit", 120, list.ToArray());
            var log = RunGitRaw(60, "log", "-1", "--oneline", "--decorate");
            return ok + (log.Output.Length > 0 ? "\n" + log.Output : "");
        }

        // ---------- fetch / pull / push / merge / rebase ----------

        private string RemoteBranchArgs(JObject args, List<string> list, out string label)
        {
            string remote = ArgStr(args, "remote");
            string branch = ArgStr(args, "branch");
            label = "";
            if (remote.Length > 0)
            {
                ValidateRef(remote, "tên remote");
                if (remote.Contains("/")) throw new Exception("Tên remote không được chứa /: " + remote);
                list.Add(remote);
                label = remote;
                if (branch.Length > 0)
                {
                    list.Add(ValidateRef(branch, "tên branch"));
                    label += "/" + branch;
                }
            }
            else if (branch.Length > 0)
                throw new Exception("Có branch thì phải có remote (vd remote=origin, branch=main).");
            return label;
        }

        private string GitFetch(JObject args)
        {
            EnsureRepo();
            var list = new List<string> { "fetch" };
            if (ArgBool(args, "prune")) list.Add("--prune");
            string label; RemoteBranchArgs(args, list, out label);
            RequireGitApproval("git_fetch",
                "Fetch code mới nhất từ remote" + (label.Length > 0 ? " " + label : " (upstream mặc định)") +
                " — chỉ tải về, chưa merge vào branch hiện tại", false);
            string ok = GitOk("fetch", 300, list.ToArray());
            return ok + "\nSau fetch: " + GitStatusSummary();
        }

        private string GitPull(JObject args)
        {
            EnsureRepo();
            string mode = ArgStr(args, "mode").ToLowerInvariant();
            if (mode.Length == 0) mode = "ff_only";
            if (mode != "ff_only" && mode != "merge" && mode != "rebase")
                throw new Exception("git_pull mode không hợp lệ: " + mode + " (ff_only|merge|rebase).");
            var list = new List<string> { "pull" };
            list.Add(mode == "ff_only" ? "--ff-only" : mode == "merge" ? "--no-rebase" : "--rebase");
            string label; RemoteBranchArgs(args, list, out label);
            RequireGitApproval("git_pull",
                "Pull code mới nhất" + (label.Length > 0 ? " từ " + label : " từ upstream") +
                " (mode=" + mode + (mode == "ff_only" ? ", an toàn: chỉ fast-forward, lệch lịch sử thì dừng báo lỗi" : "") + ")",
                mode == "rebase");
            string ok = GitOk("pull", 300, list.ToArray());
            return ok + "\nSau pull: " + GitStatusSummary();
        }

        private string GitPush(JObject args)
        {
            EnsureRepo();
            bool force = ArgBool(args, "force");
            bool setUpstream = ArgBool(args, "set_upstream");
            bool tags = ArgBool(args, "tags");
            string deleteBranch = ArgStr(args, "delete_branch");
            var list = new List<string> { "push" };
            string label; RemoteBranchArgs(args, list, out label);
            string action;
            bool dangerous = force;
            if (deleteBranch.Length > 0)
            {
                // git push origin main --delete old xóa CẢ main lẫn old:
                // --delete áp lên mọi refspec. Chỉ cho xóa một branch đích danh.
                if (ArgStr(args, "branch").Length > 0)
                    throw new Exception("git_push delete_branch không đi kèm branch (git sẽ xóa cả hai branch trên remote). Chỉ gửi remote + delete_branch.");
                ValidateRef(deleteBranch, "tên branch remote");
                if (label.Length == 0) throw new Exception("Xóa branch remote cần remote (vd remote=origin).");
                list.Add("--delete"); list.Add(deleteBranch);
                action = "XÓA branch '" + deleteBranch + "' trên remote " + label;
                dangerous = true;
            }
            else
            {
                if (setUpstream) list.Insert(1, "-u");
                if (force) list.Add("--force-with-lease");
                if (tags) list.Add("--tags");
                action = "Push" + (label.Length > 0 ? " lên " + label : " lên upstream") +
                    (setUpstream ? " và đặt upstream (-u)" : "") +
                    (tags ? " kèm mọi tag" : "") +
                    (force ? " ÉP BUỘC (--force-with-lease, viết lại lịch sử remote — người khác đã pull sẽ lệch)" : "");
            }
            RequireGitApproval("git_push", action, dangerous);
            string ok = GitOk("push", 300, list.ToArray());
            return ok + "\nSau push: " + GitStatusSummary();
        }

        private string GitMerge(JObject args)
        {
            EnsureRepo();
            string action = ArgStr(args, "action").ToLowerInvariant();
            if (action == "abort")
            {
                RequireGitApproval("git_merge", "Hủy merge đang dở (merge --abort), quay về trước khi merge — sửa conflict đang dở sẽ mất", true);
                return GitOk("merge --abort", 120, "merge", "--abort");
            }
            if (action == "continue")
            {
                RequireGitApproval("git_merge", "Tiếp tục merge sau khi đã sửa conflict + git_add (merge --continue)", false);
                return GitOk("merge --continue", 120, "merge", "--continue");
            }
            string rev = ValidateRev(ArgStr(args, "ref"), "branch/ref cần merge");
            var list = new List<string> { "merge" };
            if (ArgBool(args, "no_ff")) list.Add("--no-ff");
            if (ArgBool(args, "squash")) list.Add("--squash");
            list.Add(rev);
            RequireGitApproval("git_merge",
                "Merge '" + rev + "' vào branch hiện tại" +
                (ArgBool(args, "squash") ? " (squash, chưa tạo commit)" : "") +
                " — conflict thì dừng, liệt kê file conflict, không tự đoán", false);
            string ok = GitOk("merge " + rev, 180, list.ToArray());
            return ok + "\nSau merge: " + GitStatusSummary();
        }

        private string GitRebase(JObject args)
        {
            EnsureRepo();
            string action = ArgStr(args, "action").ToLowerInvariant();
            if (action == "abort")
            {
                RequireGitApproval("git_rebase", "Hủy rebase đang dở (rebase --abort) — sửa conflict đang dở sẽ mất", true);
                return GitOk("rebase --abort", 120, "rebase", "--abort");
            }
            if (action == "continue" || action == "skip")
            {
                RequireGitApproval("git_rebase", "Rebase --" + action + (action == "skip" ? " — BỎ commit đang rebase" : " sau khi sửa conflict + git_add"), action == "skip");
                return GitOk("rebase --" + action, 180, "rebase", "--" + action);
            }
            string onto = ValidateRev(ArgStr(args, "onto"), "branch/ref đích (onto)");
            RequireGitApproval("git_rebase",
                "Rebase branch hiện tại lên '" + onto + "' — viết lại lịch sử commit local, " +
                "branch đã push thì sau đó phải force push mới khớp remote", true);
            string ok = GitOk("rebase lên " + onto, 180, "rebase", onto);
            return ok + "\nSau rebase: " + GitStatusSummary();
        }

        private string GitCherryPickOrRevert(JObject args, bool revert)
        {
            EnsureRepo();
            string tool = revert ? "git_revert" : "git_cherry_pick";
            string verb = revert ? "revert" : "cherry-pick";
            string action = ArgStr(args, "action").ToLowerInvariant();
            if (action == "abort" || action == "continue")
            {
                RequireGitApproval(tool, verb + " --" + action + (action == "abort" ? " — sửa conflict đang dở sẽ mất" : ""), action == "abort");
                return GitOk(verb + " --" + action, 120, verb, "--" + action);
            }
            string rev = ValidateRev(ArgStr(args, "ref"), "commit/ref");
            RequireGitApproval(tool,
                (revert ? "Revert commit " + rev + " (tạo commit đảo ngược, không xóa lịch sử)"
                        : "Cherry-pick commit " + rev + " vào branch hiện tại"), false);
            return GitOk(verb + " " + rev, 180, verb, rev);
        }

        // ---------- restore / reset / clean ----------

        private string GitRestore(JObject args)
        {
            EnsureRepo();
            var paths = GitPaths(args, "paths");
            if (paths.Count == 0) throw new Exception("git_restore cần paths (file cần khôi phục/bỏ stage).");
            bool staged = ArgBool(args, "staged");
            string source = ArgStr(args, "source");
            var list = new List<string> { "restore" };
            if (staged) list.Add("--staged");
            if (source.Length > 0) { list.Add("--source"); list.Add(ValidateRev(source, "source")); }
            list.Add("--"); list.AddRange(paths);
            string names = string.Join(", ", paths.ConvertAll(p => Rel(p)).ToArray());
            RequireGitApproval("git_restore",
                staged ? "Bỏ stage (unstage) " + names + " — nội dung file giữ nguyên"
                       : "BỎ thay đổi chưa commit của " + names + " — khôi phục về bản đã commit, thay đổi hiện tại MẤT",
                !staged);
            return GitOk("restore " + names, 120, list.ToArray());
        }

        private string GitReset(JObject args)
        {
            EnsureRepo();
            string mode = ArgStr(args, "mode").ToLowerInvariant();
            if (mode.Length == 0) mode = "mixed";
            if (mode != "soft" && mode != "mixed" && mode != "hard")
                throw new Exception("git_reset mode không hợp lệ: " + mode + " (soft|mixed|hard).");
            string rev = ArgStr(args, "ref");
            if (rev.Length == 0) rev = "HEAD";
            ValidateRev(rev, "ref");
            RequireGitApproval("git_reset",
                "Reset --" + mode + " về " + rev +
                (mode == "hard" ? " — MẤT mọi thay đổi chưa commit trong working tree + index"
                 : mode == "soft" ? " — giữ nguyên thay đổi, chỉ lùi commit"
                 : " — giữ nội dung file, bỏ stage"),
                mode == "hard");
            return GitOk("reset --" + mode + " " + rev, 120, "reset", "--" + mode, rev);
        }

        private string GitClean(JObject args)
        {
            EnsureRepo();
            bool dryRun = (bool?)args["dry_run"] ?? true;
            bool directories = ArgBool(args, "directories");
            var paths = GitPaths(args, "paths");
            var list = new List<string> { "clean", dryRun ? "-n" : "-f" };
            if (directories) list.Add("-d");
            if (paths.Count > 0) { list.Add("--"); list.AddRange(paths); }
            if (dryRun)
            {
                var r = RunGitRaw(60, list.ToArray());
                if (r.Exit != 0) throw new Exception(GitError("clean -n", r));
                return "Chạy thử (chưa xóa gì). File untracked sẽ bị xóa nếu clean thật:\n" +
                       (r.Output.Length == 0 ? "(không có file untracked nào)" : r.Output) +
                       "\nMuốn xóa thật: git_clean dry_run=false (luôn qua hộp duyệt nguy hiểm).";
            }
            if (!ArgBool(args, "force"))
                throw new Exception("git_clean thật cần force=true và nên chạy dry_run=true trước để xem danh sách file sẽ mất.");
            RequireGitApproval("git_clean",
                "XÓA VĨNH VIỄN file untracked" + (directories ? " kèm thư mục untracked" : "") +
                (paths.Count > 0 ? " trong: " + string.Join(", ", paths.ConvertAll(p => Rel(p)).ToArray()) : " trong toàn repo") +
                " — không qua thùng rác, không khôi phục được", true);
            return GitOk("clean", 120, list.ToArray());
        }

        // ---------- init / clone ----------

        private string GitInit(JObject args)
        {
            var check = RunGitRaw(30, "rev-parse", "--is-inside-work-tree");
            if (check.Exit == 0 && check.Output.Trim() == "true")
                return "Workspace đã là git repository rồi:\n" + GitStatusSummary();
            string branch = ArgStr(args, "branch");
            var list = new List<string> { "init" };
            if (branch.Length > 0) { list.Add("-b"); list.Add(ValidateRef(branch, "tên branch đầu")); }
            RequireGitApproval("git_init", "Tạo git repository mới tại workspace (" + Root + ")", false);
            return GitOk("git init", 60, list.ToArray());
        }

        private string GitClone(JObject args)
        {
            string url = ValidateRemoteUrl(ArgStr(args, "url"));
            string dir = ArgStr(args, "directory");
            if (dir.Length == 0) throw new Exception("git_clone cần directory (thư mục con trong workspace để clone vào).");
            string full = ResolvePath(dir);
            if (Directory.Exists(full) && Directory.GetFileSystemEntries(full).Length > 0)
                throw new Exception("Thư mục đích đã tồn tại và không trống: " + dir);
            string branch = ArgStr(args, "branch");
            bool localSource = url.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ||
                !Regex.IsMatch(url, @"^(https?|ssh|git)://", RegexOptions.IgnoreCase) &&
                !Regex.IsMatch(url, @"^[^/@:]+@[^/:]+:");
            var list = new List<string> { "clone" };
            if (localSource) list.Add("--no-hardlinks");
            if (branch.Length > 0) { list.Add("-b"); list.Add(ValidateRef(branch, "tên branch")); }
            list.Add("--"); list.Add(url); list.Add(full);
            RequireGitApproval("git_clone",
                "Clone " + RedactRemoteUrls(url) + " vào " + dir + " trong workspace" +
                (localSource ? " (nguồn local/file:// ngoài workspace — luôn hỏi)" : ""), localSource);
            return GitOk("clone vào " + dir, 600, list.ToArray());
        }

        // ---------- điều phối ----------

        internal static bool IsGitTool(string name)
        {
            return name != null && name.StartsWith("git_", StringComparison.Ordinal);
        }

        /// Plan chỉ đọc: status/diff/log + list/show + clean chạy thử.
        internal static bool IsPlanAllowedGit(string name, JObject args)
        {
            string action = args == null ? "" : ArgStr(args, "action").ToLowerInvariant();
            switch (name)
            {
                case "git_status":
                case "git_diff":
                case "git_log":
                    return true;
                case "git_branch":
                case "git_remote":
                case "git_tag":
                    return action.Length == 0 || action == "list";
                case "git_stash":
                    return action.Length == 0 || action == "list" || action == "show";
                case "git_clean":
                    return (bool?)args["dry_run"] ?? true;
                default:
                    return false;
            }
        }

        private string ExecuteGit(string name, JObject args)
        {
            switch (name)
            {
                case "git_status": return GitStatus(args);
                case "git_diff": return GitDiff(args);
                case "git_log": return GitLog(args);
                case "git_branch": return GitBranch(args);
                case "git_remote": return GitRemote(args);
                case "git_tag": return GitTag(args);
                case "git_stash": return GitStash(args);
                case "git_add": return GitAdd(args);
                case "git_commit": return GitCommit(args);
                case "git_fetch": return GitFetch(args);
                case "git_pull": return GitPull(args);
                case "git_push": return GitPush(args);
                case "git_merge": return GitMerge(args);
                case "git_rebase": return GitRebase(args);
                case "git_cherry_pick": return GitCherryPickOrRevert(args, false);
                case "git_revert": return GitCherryPickOrRevert(args, true);
                case "git_restore": return GitRestore(args);
                case "git_reset": return GitReset(args);
                case "git_clean": return GitClean(args);
                case "git_init": return GitInit(args);
                case "git_clone": return GitClone(args);
                default: throw new Exception("Tool git không tồn tại: " + name);
            }
        }
    }
}
