using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace VibeLor.Core
{
    /// <summary>Vòng lặp agent kiểu Cline/Continue: model gọi tool, hệ thống thực thi
    /// (qua duyệt), trả kết quả, lặp tới khi xong. Hỗ trợ native tool-calling và
    /// fallback JSON cho model yếu/gateway không hỗ trợ tools.</summary>
    public class Agent
    {
        private readonly AiSettings _s;
        private readonly IHostServices _host;
        private readonly ApiClient _api;
        public readonly ToolExecutor Tools;
        public readonly List<ChatMessage> History = new List<ChatMessage>();
        /// <summary>Tổng token cộng dồn cả phiên (mọi bước/lượt gọi) — chỉ để
        /// biết đã đốt bao nhiêu token, KHÔNG dùng tính % context.</summary>
        public UsageInfo TotalUsage = new UsageInfo();
        /// <summary>Usage của lượt gọi API gần nhất — đây mới là mức chiếm
        /// context window hiện tại để hiện % context trên UI.</summary>
        public UsageInfo LastUsage = new UsageInfo();
        /// <summary>Số lượt gọi API trong phiên gateway có trả usage
        /// (thống kê: trung bình token/lượt).</summary>
        public long RequestsWithUsage;
        // Snapshot usage của request đang chạy đã tính vào TotalUsage: gateway
        // gửi usage nhiều chunk trong cùng một stream (số tích lũy của request
        // đó) thì chỉ tính phần chênh, không cộng trùng từng chunk.
        private UsageInfo _currentRequestUsage;

        public Agent(AiSettings settings, IHostServices host, IApprovalHandler approval,
            IChoiceHandler choice = null)
        {
            _s = settings; _host = host;
            _api = new ApiClient(settings);
            Tools = new ToolExecutor(settings, host, approval, choice);
        }

        public void Reset()
        {
            History.Clear();
            TotalUsage = new UsageInfo();
            LastUsage = new UsageInfo();
            RequestsWithUsage = 0;
            _currentRequestUsage = null;
        }

        /// <summary>Bắt đầu một lượt gọi API mới: usage chunk đầu tiên của lượt
        /// này cộng thẳng vào tổng phiên, các chunk usage sau trong cùng lượt
        /// (gateway gửi snapshot tích lũy) chỉ cộng phần chênh.</summary>
        public void BeginUsageRequest() { _currentRequestUsage = null; }

        /// <summary>Ghi usage một chunk: cập nhật LastUsage (lượt gần nhất, để
        /// tính % context) và cộng vào TotalUsage (tổng phiên) đúng một lần
        /// cho mỗi request dù gateway gửi usage lặp nhiều chunk.</summary>
        /// <returns>Delta usage mới được cộng vào tổng phiên (để lưu thống
        /// kê bền vững mà không cộng trùng); null nếu không có gì mới.</returns>
        public UsageInfo RecordUsage(UsageInfo usage)
        {
            if (usage == null) return null;
            var snapshot = usage.Clone();
            snapshot.PromptTokens = Math.Max(0, snapshot.PromptTokens);
            snapshot.CompletionTokens = Math.Max(0, snapshot.CompletionTokens);
            snapshot.CachedTokens = Math.Max(0, Math.Min(snapshot.CachedTokens, snapshot.PromptTokens));
            snapshot.TotalTokens = snapshot.EffectiveTotalTokens;
            var prev = _currentRequestUsage;
            if (prev == null) RequestsWithUsage++;
            // Chỉ cộng phần TĂNG so với snapshot trước trong cùng request.
            // Snapshot giảm (gateway gửi số không tích lũy / reset giữa
            // stream) tuyệt đối không trừ ngược vào tổng phiên/thống kê —
            // token đã tiêu không thể âm đi.
            var delta = new UsageInfo
            {
                PromptTokens = Math.Max(0, snapshot.PromptTokens - (prev != null ? prev.PromptTokens : 0)),
                CompletionTokens = Math.Max(0, snapshot.CompletionTokens - (prev != null ? prev.CompletionTokens : 0)),
                TotalTokens = Math.Max(0, snapshot.TotalTokens - (prev != null ? prev.TotalTokens : 0)),
                CachedTokens = Math.Max(0, snapshot.CachedTokens - (prev != null ? prev.CachedTokens : 0))
            };
            // Total của delta phải nhất quán vào+ra khi gateway chỉ tăng một phía.
            delta.TotalTokens = delta.EffectiveTotalTokens;
            TotalUsage.PromptTokens += delta.PromptTokens;
            TotalUsage.CompletionTokens += delta.CompletionTokens;
            TotalUsage.TotalTokens += delta.TotalTokens;
            TotalUsage.CachedTokens += delta.CachedTokens;
            _currentRequestUsage = snapshot;
            LastUsage = snapshot.Clone();
            return delta;
        }

        public async Task RunAsync(string userTask, Action<AgentEvent> onEvent, CancellationToken ct,
            List<ChatAttachment> attachments = null)
        {
            // Chỉ đính kèm mà không gõ chữ: dùng câu mặc định để model biết
            // phải xem tệp và phản hồi, thay vì gửi tin user rỗng.
            var clonedAttachments = AttachmentRules.CloneList(attachments);
            string effectiveTask = userTask ?? "";
            if (string.IsNullOrWhiteSpace(effectiveTask) && clonedAttachments.Count > 0)
                effectiveTask = "Xem tệp đính kèm và cho biết bạn thấy gì / cần làm gì tiếp.";
            // Checkpoint trước lượt sửa: khôi phục được toàn bộ file lượt này đụng vào
            if (_s.Mode == AgentMode.Agent) Tools.Checkpoints.Begin(effectiveTask);
            // @file/@folder mentions: nạp nội dung được nhắc để model khỏi tốn lượt đọc
            string enriched = ExpandMentions(effectiveTask);
            // Dựng lại system prompt mỗi lượt: mode/skill/rules/file đang mở đổi là ăn ngay,
            // không đóng băng ở tin nhắn đầu tiên của phiên.
            string systemPrompt = PromptBuilder.SystemPrompt(_s, _host, effectiveTask);
            if (History.Count == 0 || History[0].Role != "system")
                History.Insert(0, new ChatMessage("system", systemPrompt));
            else
                History[0].Content = systemPrompt;
            // Clone đính kèm vào History: draft UI sửa/xóa sau khi gửi
            // không đụng bản đang nằm trong lịch sử/session.
            History.Add(new ChatMessage("user", enriched)
            {
                Attachments = clonedAttachments.Count > 0 ? clonedAttachments : null
            });
            TrimHistory();

            var toolDefs = _s.Mode == AgentMode.Chat ? null : ToolExecutor.ToolDefinitions();
            if (_s.Mode == AgentMode.Plan)
            {
                // Plan: chỉ tool đọc
                toolDefs = new JArray();
                foreach (var t in ToolExecutor.ToolDefinitions())
                {
                    string name = (string)t["function"]["name"];
                    if (name == "read_file" || name == "list_files" || name == "search_text" ||
                        name == "git_status" || name == "git_diff" || name == "git_log" ||
                        name == "git_branch" || name == "git_remote" || name == "git_tag" ||
                        name == "git_stash" || name == "git_clean" ||
                        name == "get_diagnostics" || name == "ask_user_options")
                        toolDefs.Add(t);
                }
            }

            int continuations = 0; // tự nối tiếp khi chạm token đầu ra / trả lời rỗng
            bool warnedContext = false; // cảnh báo >85% context 1 lần/lượt user, không spam mỗi bước/chunk
            for (int step = 0; step < _s.MaxAgentSteps; step++)
            {
                ct.ThrowIfCancellationRequested();
                onEvent(new AgentEvent { Kind = "step", Text = "Bước " + (step + 1) });
                var text = new StringBuilder();
                List<ToolCall> calls = null;
                string finish = null;
                BeginUsageRequest();
                try
                {
                await _api.StreamChatAsync(History, _s.NativeToolCalling ? toolDefs : null,
                    _s.EffectiveMaxOutputTokens, chunk =>
                    {
                        if (!string.IsNullOrEmpty(chunk.Notice))
                            onEvent(new AgentEvent { Kind = "system", Text = chunk.Notice });
                        if (!string.IsNullOrEmpty(chunk.Reasoning))
                            onEvent(new AgentEvent { Kind = "reasoning", Text = chunk.Reasoning });
                        if (!string.IsNullOrEmpty(chunk.Text))
                        {
                            // Trần đầu ra mỗi bước: model xả vô hạn thì cắt + báo, không phình RAM/lịch sử
                            if (text.Length < 200000)
                            {
                                text.Append(chunk.Text);
                                onEvent(new AgentEvent { Kind = "text", Text = chunk.Text });
                            }
                        }
                        if (chunk.ToolCalls != null && chunk.ToolCalls.Count > 0) calls = chunk.ToolCalls;
                        if (chunk.Usage != null)
                        {
                            bool newRequest = _currentRequestUsage == null;
                            var delta = RecordUsage(chunk.Usage);
                            onEvent(new AgentEvent { Kind = "usage", Usage = chunk.Usage,
                                UsageDelta = delta, UsageIsNewRequest = newRequest });
                            // Cảnh báo theo lượt gọi gần nhất (mức chiếm context
                            // thật), không theo tổng cộng dồn cả phiên; chỉ 1
                            // lần cho mỗi lượt user dù nhiều bước/chunk usage.
                            if (!warnedContext && _s.ContextWindow > 0 &&
                                LastUsage.ContextPercent(_s.ContextWindow) > 85)
                            {
                                warnedContext = true;
                                onEvent(new AgentEvent { Kind = "system", Text =
                                    "Ngữ cảnh lượt gần nhất đã dùng " + LastUsage.EffectiveTotalTokens.ToString("N0") +
                                    "/" + _s.ContextWindow.ToString("N0") +
                                    " token (~" + LastUsage.ContextPercent(_s.ContextWindow).ToString("0") +
                                    "% context). Lịch sử cũ sẽ tự nén/cắt; nếu model bắt đầu quên, bấm Chat mới." });
                            }
                        }
                        if (chunk.FinishReason != null) finish = chunk.FinishReason;
                    }, ct).ConfigureAwait(false);
                }
                catch
                {
                    // Hủy/lỗi giữa stream: phần đã nhận vào History (model thấy
                    // khi user nhắn tiếp tục), không để tin user mồ côi nhân đôi.
                    if (text.Length > 0)
                        History.Add(new ChatMessage("assistant",
                            text.ToString() + "\n[Câu trả lời bị cắt giữa chừng]"));
                    throw;
                }

                // Fallback JSON tool-call cho model/gateway không hỗ trợ native tools
                if ((calls == null || calls.Count == 0) && toolDefs != null)
                {
                    var parsed = ParseJsonToolCall(text.ToString());
                    if (parsed != null) calls = new List<ToolCall> { parsed };
                }

                var assistant = new ChatMessage("assistant", text.Length > 0 ? text.ToString() : null);
                if (calls != null && calls.Count > 0)
                {
                    var seenIds = new System.Collections.Generic.HashSet<string>();
                    int i = 0;
                    foreach (var c in calls)
                    {
                        // Gateway yếu hay cấp Id trùng (call_0 lặp): cấp Id mới
                        // cho call trùng/rỗng, tránh provider 400 duplicate id.
                        if (string.IsNullOrEmpty(c.Id) || !seenIds.Add(c.Id))
                        {
                            do { c.Id = "call_" + step + "_" + (i++); } while (!seenIds.Add(c.Id));
                        }
                        if (string.IsNullOrWhiteSpace(c.ArgumentsJson)) c.ArgumentsJson = "{}";
                    }
                    assistant.ToolCalls = calls;
                }
                History.Add(assistant);

                if (calls == null || calls.Count == 0)
                {
                    if (finish == "length" && continuations < 2)
                    {
                        // Chạm token đầu ra: tự nối tiếp tối đa 2 lần, không chết giữa câu
                        continuations++;
                        onEvent(new AgentEvent { Kind = "system", Text =
                            "Model chạm giới hạn token đầu ra (" + _s.EffectiveMaxOutputTokens +
                            "). Đang tự nối tiếp lần " + continuations + "/2 từ đúng chỗ bị cắt…" });
                        History.Add(new ChatMessage("user",
                            "Câu trả lời trên bị cắt vì chạm giới hạn token đầu ra. Tiếp tục đúng chỗ bị cắt, " +
                            "không lặp lại phần đã viết, viết gọn hơn."));
                        continue;
                    }
                    if (finish == "length")
                        onEvent(new AgentEvent { Kind = "error", Text = "Model chạm giới hạn token đầu ra sau 2 lần tự nối tiếp. Tăng Max output tokens trong Cài đặt rồi nhắn 'tiếp tục'." });
                    else if (text.Length == 0 && continuations < 1)
                    {
                        continuations++;
                        onEvent(new AgentEvent { Kind = "system", Text = "Model trả lời rỗng. Đang tự hỏi lại 1 lần…" });
                        History.Add(new ChatMessage("user", "Lượt trước bạn trả lời rỗng. Hãy trả lời yêu cầu gốc ngay bây giờ."));
                        continue;
                    }
                    else if (text.Length == 0)
                        onEvent(new AgentEvent { Kind = "error", Text = "Model trả lời rỗng 2 lần liên tiếp. Kiểm tra model/gateway trong Cài đặt, hoặc đổi model khác." });
                    onEvent(new AgentEvent { Kind = "done" });
                    return;
                }

                // Tool-call bị cắt arguments (finish=length / JSON hỏng): không chạy tool nửa vời,
                // trả lỗi rõ cho model để nó gọi lại gọn hơn / chia nhỏ file.
                bool truncated = false;
                foreach (var c in calls)
                {
                    try { if (!string.IsNullOrWhiteSpace(c.ArgumentsJson)) JObject.Parse(c.ArgumentsJson); }
                    catch { truncated = true; }
                }
                if (truncated)
                {
                    onEvent(new AgentEvent { Kind = "system", Text =
                        "Tool-call bị cắt dở (arguments không trọn JSON" +
                        (finish == "length" ? ", chạm token đầu ra" : "") +
                        "). Không chạy tool nửa vời — đang yêu cầu model gọi lại gọn hơn/chia nhỏ." });
                    foreach (var c in calls)
                        History.Add(new ChatMessage("tool",
                            "LỖI: arguments của tool-call bị cắt dở, không chạy. Gọi lại với nội dung ngắn hơn: " +
                            "sửa file theo từng đoạn nhỏ (edit_file) thay vì ghi cả file dài một lần.")
                            { ToolCallId = c.Id });
                    TrimHistory();
                    continue;
                }

                Tools.Cancellation = ct;
                var pending = new List<ToolCall>(calls);
                try
                {
                    foreach (var call in calls)
                    {
                        ct.ThrowIfCancellationRequested();
                        onEvent(new AgentEvent { Kind = "tool_start", Call = call, Text = Describe(call) });
                        var result = Tools.Execute(call);
                        pending.Remove(call);
                        onEvent(new AgentEvent { Kind = "tool_result", Call = call, Result = result });
                        History.Add(new ChatMessage("tool", result.Output) { ToolCallId = call.Id });
                    }
                }
                catch
                {
                    // Hủy/lỗi giữa vòng tool: chèn tool-result giả cho call chưa chạy để
                    // History không hỏng (provider 400 tool_calls thiếu tool message).
                    foreach (var call in pending)
                        History.Add(new ChatMessage("tool", "Đã hủy trước khi chạy tool này.") { ToolCallId = call.Id });
                    throw;
                }
                finally { Tools.Cancellation = CancellationToken.None; }
                TrimHistory();
            }
            onEvent(new AgentEvent { Kind = "error", Text = "Chạm giới hạn " + _s.MaxAgentSteps + " bước. Nhắn 'tiếp tục' để làm tiếp." });
            onEvent(new AgentEvent { Kind = "done" });
        }

        /// <summary>@file nạp nội dung file; @folder nạp cây thư mục + nội dung file text
        /// (trần ký tự/file, bỏ bin/obj/.git và file nhị phân) làm ngữ cảnh.</summary>
        public string ExpandMentions(string task)
        {
            var matches = Regex.Matches(task, @"@([\w\.\-/\\]+)");
            if (matches.Count == 0) return task;
            var sb = new StringBuilder(task);
            int added = 0;
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in matches)
            {
                if (added >= 5) break;
                string mention = m.Groups[1].Value.TrimEnd('.', '/', '\\');
                if (mention.Length == 0 || !seen.Add(mention)) continue;
                try
                {
                    string full = Tools.ResolvePath(mention);
                    if (System.IO.File.Exists(full))
                    {
                        if (ToolExecutor.IsSensitiveFile(full) || new System.IO.FileInfo(full).Length > 512 * 1024)
                        {
                            sb.AppendLine().AppendLine("--- @" + mention + ": bỏ qua (file nhạy cảm/quá lớn, không gửi lên gateway) ---");
                            added++;
                            continue;
                        }
                        string content = System.IO.File.ReadAllText(full);
                        if (content.IndexOf('\0') >= 0) continue;
                        sb.AppendLine().AppendLine("--- Nội dung @" + mention + " ---");
                        sb.AppendLine(ToolExecutor.Truncate(content, 20000));
                        added++;
                    }
                    else if (System.IO.Directory.Exists(full))
                    {
                        sb.AppendLine().AppendLine("--- Thư mục @" + mention + " ---");
                        sb.Append(ExpandFolder(full, mention));
                        added++;
                    }
                }
                catch { /* mention không phải file/thư mục trong workspace thì bỏ qua */ }
            }
            return sb.ToString();
        }

        private static readonly string[] FolderSkipDirs = { ".git", ".vs", "bin", "obj", "node_modules", "packages", ".vibelor" };
        private static readonly string[] BinaryExts = { ".dll", ".exe", ".png", ".jpg", ".jpeg", ".gif", ".ico", ".zip", ".pdf", ".bin", ".pdb", ".cache" };

        private string ExpandFolder(string dir, string mention)
        {
            var sb = new StringBuilder();
            int budget = 30000, files = 0;
            ExpandFolderWalk(dir, mention, sb, ref budget, ref files, 0);
            if (files == 0) sb.AppendLine("(thư mục trống hoặc toàn file nhị phân/thư mục build)");
            return sb.ToString();
        }

        private void ExpandFolderWalk(string dir, string rel, StringBuilder sb, ref int budget, ref int files, int depth)
        {
            if (depth > 6 || budget <= 0 || files >= 20) return;
            string[] subDirs, fileList;
            try { subDirs = System.IO.Directory.GetDirectories(dir); fileList = System.IO.Directory.GetFiles(dir); }
            catch { return; }
            Array.Sort(fileList, StringComparer.OrdinalIgnoreCase);
            foreach (var f in fileList)
            {
                if (budget <= 0 || files >= 20) return;
                // @folder không được nạp file nhạy cảm (.env/key/secret) hay
                // symlink trỏ ra ngoài workspace lên gateway.
                if (ToolExecutor.IsSensitiveFile(f)) continue;
                try { if ((System.IO.File.GetAttributes(f) & System.IO.FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                string ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
                if (Array.IndexOf(BinaryExts, ext) >= 0) continue;
                var info = new System.IO.FileInfo(f);
                if (info.Length > 200 * 1024) { sb.AppendLine(rel + "/" + info.Name + " (bỏ qua: file lớn)"); continue; }
                string content;
                try { content = System.IO.File.ReadAllText(f); } catch { continue; }
                if (content.IndexOf('\0') >= 0) continue; // nhị phân đội lốt text
                string take = ToolExecutor.Truncate(content, Math.Min(6000, budget));
                budget -= take.Length;
                files++;
                sb.AppendLine("--- " + rel + "/" + info.Name + " ---");
                sb.AppendLine(take);
            }
            Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);
            foreach (var d in subDirs)
            {
                if (Array.IndexOf(FolderSkipDirs, System.IO.Path.GetFileName(d)) >= 0) continue;
                try { if ((System.IO.File.GetAttributes(d) & System.IO.FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                ExpandFolderWalk(d, rel + "/" + System.IO.Path.GetFileName(d), sb, ref budget, ref files, depth + 1);
            }
        }

        private void TrimHistory()
        {
            StripOldImageData();
            // Tiết kiệm token: kết quả tool cũ (trừ 8 tin gần nhất) nén còn đầu+cuối,
            // model vẫn nhớ đã làm gì mà không phải gửi lại hàng chục nghìn ký tự mỗi bước.
            for (int i = 1; i < History.Count - 8; i++)
            {
                var m = History[i];
                if (m.Role == "tool" && m.Content != null && m.Content.Length > 4000)
                    m.Content = m.Content.Substring(0, 1500) +
                        "\n…(kết quả tool cũ đã nén để tiết kiệm token)…\n" +
                        m.Content.Substring(m.Content.Length - 1000);
            }
            // Ngân sách lịch sử xem AiSettings.HistoryBudgetTokens (context
            // 250.000 -> 150.000; phần còn lại dự trữ output + định nghĩa
            // tool). Ước lượng ký tự/3.2 chỉ là xấp xỉ — số thật gateway
            // trả trong usage mới là chuẩn cho % context/thống kê.
            int budget = _s.HistoryBudgetTokens;
            int total = 0;
            foreach (var m in History) total += EstimateMessage(m);
            // Còn vượt ngân sách mà không xóa thêm được (tin gần nhất quá
            // dài): nén kết quả tool kể cả tin mới, giữ đầu+cuối, thay vì
            // gửi nguyên khối vượt context lên gateway.
            for (int i = 1; total > budget && i < History.Count; i++)
            {
                var m = History[i];
                if (m.Role == "tool" && m.Content != null && m.Content.Length > 1200)
                {
                    total -= EstimateMessage(m);
                    m.Content = m.Content.Substring(0, 600) +
                        "\n…(kết quả tool đã nén để vừa ngân sách context)…\n" +
                        m.Content.Substring(m.Content.Length - 400);
                    total += EstimateMessage(m);
                }
            }
            while (total > budget && History.Count > 4)
            {
                // Xóa cặp cũ nhất sau system, giữ cấu trúc tool-call hợp lệ tương đối
                var removed = History[1];
                total -= EstimateMessage(removed);
                History.RemoveAt(1);
                if (removed.ToolCalls != null)
                    while (History.Count > 2 && History[1].Role == "tool")
                    {
                        total -= EstimateMessage(History[1]);
                        History.RemoveAt(1);
                    }
            }
        }

        /// <summary>Gỡ dữ liệu ảnh (DataBase64) ở các tin user có ảnh cũ
        /// hơn 2 tin user-có-ảnh gần nhất: model đã thấy ảnh ở lượt đó rồi,
        /// gửi lại base64 mỗi bước chỉ đốt token + phình file session.
        /// Giữ Name/Kind/SizeBytes để UI hiện placeholder và ApiClient gửi
        /// dòng "[Ảnh đính kèm: ...]" thay thế. File text/code đính kèm
        /// giữ nguyên (nhỏ, model có thể cần đọc lại).</summary>
        private void StripOldImageData()
        {
            int imageMessagesSeen = 0;
            for (int i = History.Count - 1; i >= 0; i--)
            {
                var m = History[i];
                if (m.Role != "user" || m.Attachments == null) continue;
                bool hasImage = false;
                foreach (var att in m.Attachments)
                    if (att != null && att.IsImage) { hasImage = true; break; }
                if (!hasImage) continue;
                imageMessagesSeen++;
                if (imageMessagesSeen <= 2) continue;
                foreach (var att in m.Attachments)
                    if (att != null && att.IsImage) att.DataBase64 = null;
            }
        }

        private static int EstimateMessage(ChatMessage m)
        {
            int n = PromptBuilder.EstimateTokens(m.Content);
            if (m.ToolCalls != null)
                foreach (var c in m.ToolCalls) n += PromptBuilder.EstimateTokens(c.ArgumentsJson) + 20;
            if (m.Attachments != null)
                foreach (var att in m.Attachments)
                {
                    if (att == null) continue;
                    if (att.IsImage && !string.IsNullOrEmpty(att.DataBase64))
                        n += 1200; // ước lượng token một ảnh vision cỡ vừa
                    else
                        // Text đính kèm gửi nguyên nội dung; ảnh đã gỡ/tắt
                        // chỉ còn placeholder ngắn.
                        n += PromptBuilder.EstimateTokens(
                            AttachmentRules.TextBlockForModel(att)) + 10;
                }
            return n;
        }

        public static ToolCall ParseJsonToolCall(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var m = Regex.Match(text, @"```(?:json)?\s*(\{.*?\})\s*```", RegexOptions.Singleline);
            string json = m.Success ? m.Groups[1].Value : null;
            if (json == null)
            {
                int start = text.IndexOf("{\"tool\"");
                if (start >= 0) json = text.Substring(start);
            }
            if (json == null) return null;
            try
            {
                var o = JObject.Parse(json);
                string name = (string)o["tool"];
                if (string.IsNullOrEmpty(name)) return null;
                var args = o["args"] as JObject ?? new JObject();
                return new ToolCall { Name = name, ArgumentsJson = args.ToString(Newtonsoft.Json.Formatting.None) };
            }
            catch { return null; }
        }

        public static string Describe(ToolCall call)
        {
            try
            {
                var a = JObject.Parse(string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson);
                switch (call.Name)
                {
                    case "read_file": return "Đọc " + a["path"];
                    case "list_files": return "Liệt kê " + (a["path"] ?? "workspace");
                    case "search_text": return "Tìm \"" + a["query"] + "\"";
                    case "write_file": return "Ghi " + a["path"];
                    case "create_file": return "Tạo " + a["path"];
                    case "edit_file": return "Sửa " + a["path"];
                    case "delete_file": return "Xóa " + a["path"];
                    case "run_terminal": return "Chạy: " + ToolExecutor.Truncate((string)a["command"], 120);
                    case "build_solution": return "Build " + (a["target"] ?? "solution");
                    case "run_tests": return "Chạy test " + (a["target"] ?? "");
                    case "ask_user_options": return "Hỏi chọn phương án: " + ToolExecutor.Truncate((string)a["question"], 120);
                    default: return call.Name;
                }
            }
            catch { return call.Name; }
        }

        /// <summary>Hoàn thành code inline (Copilot-like): trả đoạn code tiếp nối, không giải thích.</summary>
        public async Task<string> CompleteInlineAsync(string prefix, string suffix, string language, CancellationToken ct)
        {
            var msgs = new List<ChatMessage>
            {
                new ChatMessage("system", "Bạn là engine hoàn thành code " + language +
                    ". Chỉ trả đoạn code chèn vào vị trí con trỏ, không markdown, không giải thích, tối đa ~12 dòng."),
                new ChatMessage("user", "Code trước con trỏ:\n" +
                    (prefix != null && prefix.Length > 6000 ? prefix.Substring(prefix.Length - 6000) : prefix) +
                    "\n<CURSOR>\nCode sau con trỏ:\n" + ToolExecutor.Truncate(suffix, 2000))
            };
            var sb = new StringBuilder();
            BeginUsageRequest();
            await _api.StreamChatAsync(msgs, null, 512, chunk =>
            {
                if (chunk.Text != null) sb.Append(chunk.Text);
                // Inline cũng đốt token thật: ghi usage để thống kê không thiếu.
                if (chunk.Usage != null) RecordUsage(chunk.Usage);
            }, ct).ConfigureAwait(false);
            string result = sb.ToString().Trim('\r', '\n');
            if (result.StartsWith("```"))
            {
                int first = result.IndexOf('\n');
                int last = result.LastIndexOf("```");
                if (first >= 0 && last > first) result = result.Substring(first + 1, last - first - 1);
            }
            return result;
        }
    }
}
