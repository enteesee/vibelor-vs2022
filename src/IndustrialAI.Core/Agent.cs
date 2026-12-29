using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace IndustrialAI.Core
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
        public UsageInfo TotalUsage = new UsageInfo();

        public Agent(AiSettings settings, IHostServices host, IApprovalHandler approval)
        {
            _s = settings; _host = host;
            _api = new ApiClient(settings);
            Tools = new ToolExecutor(settings, host, approval);
        }

        public void Reset() { History.Clear(); TotalUsage = new UsageInfo(); }

        public async Task RunAsync(string userTask, Action<AgentEvent> onEvent, CancellationToken ct)
        {
            // @file mentions: nạp nội dung file được nhắc để model khỏi tốn lượt đọc
            string enriched = ExpandMentions(userTask);
            if (History.Count == 0)
                History.Add(new ChatMessage("system", PromptBuilder.SystemPrompt(_s, _host, userTask)));
            History.Add(new ChatMessage("user", enriched));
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
                        name == "git_status" || name == "get_diagnostics")
                        toolDefs.Add(t);
                }
            }

            for (int step = 0; step < _s.MaxAgentSteps; step++)
            {
                ct.ThrowIfCancellationRequested();
                onEvent(new AgentEvent { Kind = "step", Text = "Bước " + (step + 1) });
                var text = new StringBuilder();
                List<ToolCall> calls = null;
                string finish = null;
                await _api.StreamChatAsync(History, _s.NativeToolCalling ? toolDefs : null,
                    _s.MaxOutputTokens, chunk =>
                    {
                        if (!string.IsNullOrEmpty(chunk.Reasoning))
                            onEvent(new AgentEvent { Kind = "reasoning", Text = chunk.Reasoning });
                        if (!string.IsNullOrEmpty(chunk.Text))
                        {
                            text.Append(chunk.Text);
                            onEvent(new AgentEvent { Kind = "text", Text = chunk.Text });
                        }
                        if (chunk.ToolCalls != null && chunk.ToolCalls.Count > 0) calls = chunk.ToolCalls;
                        if (chunk.Usage != null)
                        {
                            TotalUsage.PromptTokens += chunk.Usage.PromptTokens;
                            TotalUsage.CompletionTokens += chunk.Usage.CompletionTokens;
                            TotalUsage.TotalTokens += chunk.Usage.TotalTokens;
                            onEvent(new AgentEvent { Kind = "usage", Usage = chunk.Usage });
                        }
                        if (chunk.FinishReason != null) finish = chunk.FinishReason;
                    }, ct).ConfigureAwait(false);

                // Fallback JSON tool-call cho model/gateway không hỗ trợ native tools
                if ((calls == null || calls.Count == 0) && toolDefs != null)
                {
                    var parsed = ParseJsonToolCall(text.ToString());
                    if (parsed != null) calls = new List<ToolCall> { parsed };
                }

                var assistant = new ChatMessage("assistant", text.Length > 0 ? text.ToString() : null);
                if (calls != null && calls.Count > 0)
                {
                    int i = 0;
                    foreach (var c in calls)
                    {
                        if (string.IsNullOrEmpty(c.Id)) c.Id = "call_" + step + "_" + (i++);
                        if (string.IsNullOrWhiteSpace(c.ArgumentsJson)) c.ArgumentsJson = "{}";
                    }
                    assistant.ToolCalls = calls;
                }
                History.Add(assistant);

                if (calls == null || calls.Count == 0)
                {
                    if (finish == "length")
                        onEvent(new AgentEvent { Kind = "error", Text = "Model chạm giới hạn token đầu ra. Tăng Max output tokens trong Cài đặt rồi nhắn 'tiếp tục'." });
                    onEvent(new AgentEvent { Kind = "done" });
                    return;
                }

                foreach (var call in calls)
                {
                    ct.ThrowIfCancellationRequested();
                    onEvent(new AgentEvent { Kind = "tool_start", Call = call, Text = Describe(call) });
                    var result = Tools.Execute(call);
                    onEvent(new AgentEvent { Kind = "tool_result", Call = call, Result = result });
                    History.Add(new ChatMessage("tool", result.Output) { ToolCallId = call.Id });
                }
                TrimHistory();
            }
            onEvent(new AgentEvent { Kind = "error", Text = "Chạm giới hạn " + _s.MaxAgentSteps + " bước. Nhắn 'tiếp tục' để làm tiếp." });
            onEvent(new AgentEvent { Kind = "done" });
        }

        private string ExpandMentions(string task)
        {
            var matches = Regex.Matches(task, @"@([\w\.\-/\\]+)");
            if (matches.Count == 0) return task;
            var sb = new StringBuilder(task);
            int added = 0;
            foreach (Match m in matches)
            {
                if (added >= 5) break;
                try
                {
                    string full = Tools.ResolvePath(m.Groups[1].Value);
                    if (System.IO.File.Exists(full))
                    {
                        string content = System.IO.File.ReadAllText(full);
                        sb.AppendLine().AppendLine("--- Nội dung @" + m.Groups[1].Value + " ---");
                        sb.AppendLine(ToolExecutor.Truncate(content, 20000));
                        added++;
                    }
                }
                catch { /* mention không phải file thì bỏ qua */ }
            }
            return sb.ToString();
        }

        private void TrimHistory()
        {
            // Giữ system + các tin gần nhất trong ~60% context window (ước lượng)
            int budget = (int)(_s.ContextWindow * 0.6);
            int total = 0;
            foreach (var m in History) total += PromptBuilder.EstimateTokens(m.Content);
            while (total > budget && History.Count > 4)
            {
                // Xóa cặp cũ nhất sau system, giữ cấu trúc tool-call hợp lệ tương đối
                var removed = History[1];
                total -= PromptBuilder.EstimateTokens(removed.Content);
                History.RemoveAt(1);
                if (removed.ToolCalls != null)
                    while (History.Count > 2 && History[1].Role == "tool")
                    {
                        total -= PromptBuilder.EstimateTokens(History[1].Content);
                        History.RemoveAt(1);
                    }
            }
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
                new ChatMessage("user", "Code trước con trỏ:\n" + ToolExecutor.Truncate(prefix, 6000) +
                    "\n<CURSOR>\nCode sau con trỏ:\n" + ToolExecutor.Truncate(suffix, 2000))
            };
            var sb = new StringBuilder();
            await _api.StreamChatAsync(msgs, null, 512, chunk => { if (chunk.Text != null) sb.Append(chunk.Text); }, ct).ConfigureAwait(false);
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
