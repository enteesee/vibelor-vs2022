using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IndustrialAI.Core
{
    public class StreamChunk
    {
        public string Text;
        public string Reasoning;
        public List<ToolCall> ToolCalls;
        public UsageInfo Usage;
        public string FinishReason;
    }

    /// <summary>Client OpenAI-compatible: gateway nội bộ / DashScope / OpenRouter / OpenAI.
    /// Chỉ gọi Base URL người dùng nhập. Không telemetry. Key không ghi log.</summary>
    public class ApiClient
    {
        private readonly AiSettings _s;
        public ApiClient(AiSettings settings) { _s = settings; }

        public static string NormalizeBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return "";
            url = url.Trim();
            int q = url.IndexOfAny(new[] { '?', '#' });
            if (q >= 0) url = url.Substring(0, q);
            url = url.TrimEnd('/');
            foreach (var suffix in new[] { "/chat/completions", "/completions", "/models" })
                if (url.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    url = url.Substring(0, url.Length - suffix.Length).TrimEnd('/');
            return url;
        }

        private HttpClient CreateClient()
        {
            var handler = new HttpClientHandler();
            if (_s.ProxyMode == "off") handler.UseProxy = false;
            else if (_s.ProxyMode == "manual" && !string.IsNullOrWhiteSpace(_s.ProxyUrl))
                handler.Proxy = new WebProxy(_s.ProxyUrl);
            // "system": mặc định HttpClientHandler dùng proxy hệ thống (Windows registry / env)
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            if (!string.IsNullOrWhiteSpace(_s.ApiKey))
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _s.ApiKey.Trim());
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (!string.IsNullOrWhiteSpace(_s.ExtraHeadersJson))
            {
                try
                {
                    var extra = JObject.Parse(_s.ExtraHeadersJson);
                    foreach (var p in extra.Properties())
                    {
                        if (p.Name.Equals("Authorization", StringComparison.OrdinalIgnoreCase) ||
                            p.Name.Equals("Host", StringComparison.OrdinalIgnoreCase) ||
                            p.Name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) continue;
                        client.DefaultRequestHeaders.TryAddWithoutValidation(p.Name, p.Value.ToString());
                    }
                }
                catch { /* header phụ sai JSON thì bỏ qua, không chặn gọi API */ }
            }
            return client;
        }

        public async Task<List<string>> ListModelsAsync(CancellationToken ct)
        {
            string baseUrl = NormalizeBaseUrl(_s.BaseUrl);
            using (var client = CreateClient())
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(30));
                var resp = await client.GetAsync(baseUrl + "/models", cts.Token).ConfigureAwait(false);
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) throw new Exception(HttpError((int)resp.StatusCode, body));
                var json = JObject.Parse(body);
                var list = new List<string>();
                var data = json["data"] as JArray;
                if (data != null) foreach (var m in data) { var id = (string)m["id"]; if (id != null) list.Add(id); }
                return list;
            }
        }

        public async Task<string> TestConnectionAsync(CancellationToken ct)
        {
            try
            {
                var models = await ListModelsAsync(ct).ConfigureAwait(false);
                return "Kết nối OK. Gateway trả " + models.Count + " model" +
                       (models.Count > 0 ? ": " + string.Join(", ", models.GetRange(0, Math.Min(8, models.Count))) : "") + ".";
            }
            catch (Exception ex)
            {
                // Nhiều gateway nội bộ chặn GET /models nhưng POST chat vẫn chạy: ping chat nhỏ.
                try
                {
                    var msgs = new List<ChatMessage> { new ChatMessage("user", "ping") };
                    string reply = "";
                    await StreamChatAsync(msgs, null, 16, chunk => { if (chunk.Text != null) reply += chunk.Text; }, ct).ConfigureAwait(false);
                    return "GET /models lỗi (" + ex.Message + ") nhưng chat/completions chạy được. Model đang chọn dùng ngay được.";
                }
                catch (Exception ex2)
                {
                    throw new Exception(ex.Message + " | Chat ping cũng lỗi: " + ex2.Message);
                }
            }
        }

        /// <summary>Stream chat. onChunk được gọi theo từng mảnh text/reasoning/tool-call.</summary>
        public async Task StreamChatAsync(List<ChatMessage> messages, JArray tools, int maxTokens,
            Action<StreamChunk> onChunk, CancellationToken ct)
        {
            string baseUrl = NormalizeBaseUrl(_s.BaseUrl);
            if (baseUrl.Length == 0) throw new Exception("Chưa nhập Base URL trong Cài đặt.");
            if (string.IsNullOrWhiteSpace(_s.Model)) throw new Exception("Chưa chọn model trong Cài đặt.");

            var payload = BuildPayload(messages, tools, maxTokens, true);
            using (var client = CreateClient())
            using (var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/chat/completions"))
            {
                req.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cts.CancelAfter(TimeSpan.FromSeconds(600));
                    var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        // Provider từ chối reasoning_effort / tools: bỏ dần rồi thử lại 1 lần
                        if ((int)resp.StatusCode == 400 && (payload["reasoning_effort"] != null || payload["tools"] != null))
                        {
                            payload.Remove("reasoning_effort");
                            if (body.IndexOf("tool", StringComparison.OrdinalIgnoreCase) >= 0) payload.Remove("tools");
                            await StreamChatRawAsync(client, baseUrl, payload, onChunk, ct).ConfigureAwait(false);
                            return;
                        }
                        throw new Exception(HttpError((int)resp.StatusCode, body));
                    }
                    await ReadStreamAsync(resp, onChunk, cts.Token).ConfigureAwait(false);
                }
            }
        }

        private async Task StreamChatRawAsync(HttpClient client, string baseUrl, JObject payload,
            Action<StreamChunk> onChunk, CancellationToken ct)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/chat/completions"))
            {
                req.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cts.CancelAfter(TimeSpan.FromSeconds(600));
                    var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        throw new Exception(HttpError((int)resp.StatusCode, body));
                    }
                    await ReadStreamAsync(resp, onChunk, cts.Token).ConfigureAwait(false);
                }
            }
        }

        private JObject BuildPayload(List<ChatMessage> messages, JArray tools, int maxTokens, bool stream)
        {
            var arr = new JArray();
            foreach (var m in messages)
            {
                var o = new JObject { ["role"] = m.Role };
                if (m.Content != null) o["content"] = m.Content;
                if (m.ToolCallId != null) o["tool_call_id"] = m.ToolCallId;
                if (m.ToolCalls != null && m.ToolCalls.Count > 0)
                {
                    var tc = new JArray();
                    foreach (var c in m.ToolCalls)
                        tc.Add(new JObject
                        {
                            ["id"] = c.Id,
                            ["type"] = "function",
                            ["function"] = new JObject { ["name"] = c.Name, ["arguments"] = c.ArgumentsJson ?? "{}" }
                        });
                    o["tool_calls"] = tc;
                }
                arr.Add(o);
            }
            var payload = new JObject
            {
                ["model"] = _s.Model,
                ["messages"] = arr,
                ["stream"] = stream,
                ["temperature"] = _s.Temperature,
                ["max_tokens"] = Math.Max(16, maxTokens)
            };
            if (stream) payload["stream_options"] = new JObject { ["include_usage"] = true };
            if (!string.IsNullOrWhiteSpace(_s.ReasoningEffort)) payload["reasoning_effort"] = _s.ReasoningEffort;
            if (tools != null && tools.Count > 0) { payload["tools"] = tools; payload["tool_choice"] = "auto"; }
            return payload;
        }

        private async Task ReadStreamAsync(HttpResponseMessage resp, Action<StreamChunk> onChunk, CancellationToken ct)
        {
            string contentType = resp.Content.Headers.ContentType != null ? resp.Content.Headers.ContentType.MediaType : "";
            using (var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                if (contentType != null && contentType.IndexOf("text/event-stream", StringComparison.OrdinalIgnoreCase) < 0 &&
                    contentType.IndexOf("json", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // Gateway không stream: đọc cả cục JSON
                    string body = await reader.ReadToEndAsync().ConfigureAwait(false);
                    EmitJsonResponse(body, onChunk);
                    return;
                }
                var toolAcc = new Dictionary<int, ToolCall>();
                string line;
                while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!line.StartsWith("data:")) continue;
                    string data = line.Substring(5).Trim();
                    if (data == "[DONE]") break;
                    if (data.Length == 0) continue;
                    JObject json;
                    try { json = JObject.Parse(data); } catch { continue; }
                    EmitDelta(json, toolAcc, onChunk);
                }
                if (toolAcc.Count > 0)
                {
                    var calls = new List<ToolCall>();
                    var keys = new List<int>(toolAcc.Keys); keys.Sort();
                    foreach (var k in keys) calls.Add(toolAcc[k]);
                    onChunk(new StreamChunk { ToolCalls = calls });
                }
            }
        }

        private void EmitDelta(JObject json, Dictionary<int, ToolCall> toolAcc, Action<StreamChunk> onChunk)
        {
            var chunk = new StreamChunk();
            var usage = json["usage"];
            if (usage != null && usage.Type == JTokenType.Object)
                chunk.Usage = new UsageInfo
                {
                    PromptTokens = (int?)usage["prompt_tokens"] ?? 0,
                    CompletionTokens = (int?)usage["completion_tokens"] ?? 0,
                    TotalTokens = (int?)usage["total_tokens"] ?? 0
                };
            var choices = json["choices"] as JArray;
            if (choices != null && choices.Count > 0)
            {
                var delta = choices[0]["delta"] ?? choices[0]["message"];
                chunk.FinishReason = (string)choices[0]["finish_reason"];
                if (delta != null)
                {
                    chunk.Text = (string)delta["content"];
                    chunk.Reasoning = (string)(delta["reasoning_content"] ?? delta["reasoning"]);
                    var tcs = delta["tool_calls"] as JArray;
                    if (tcs != null)
                        foreach (var tc in tcs)
                        {
                            int idx = (int?)tc["index"] ?? toolAcc.Count;
                            ToolCall acc;
                            if (!toolAcc.TryGetValue(idx, out acc)) { acc = new ToolCall { ArgumentsJson = "" }; toolAcc[idx] = acc; }
                            if (tc["id"] != null) acc.Id = (string)tc["id"];
                            var fn = tc["function"];
                            if (fn != null)
                            {
                                if (fn["name"] != null) acc.Name = (acc.Name ?? "") + (string)fn["name"];
                                if (fn["arguments"] != null) acc.ArgumentsJson += (string)fn["arguments"];
                            }
                        }
                }
            }
            if (chunk.Text != null || chunk.Reasoning != null || chunk.Usage != null || chunk.FinishReason != null)
                onChunk(chunk);
        }

        private void EmitJsonResponse(string body, Action<StreamChunk> onChunk)
        {
            var json = JObject.Parse(body);
            var chunk = new StreamChunk();
            var usage = json["usage"];
            if (usage != null)
                chunk.Usage = new UsageInfo
                {
                    PromptTokens = (int?)usage["prompt_tokens"] ?? 0,
                    CompletionTokens = (int?)usage["completion_tokens"] ?? 0,
                    TotalTokens = (int?)usage["total_tokens"] ?? 0
                };
            var choices = json["choices"] as JArray;
            if (choices != null && choices.Count > 0)
            {
                var msg = choices[0]["message"];
                chunk.FinishReason = (string)choices[0]["finish_reason"];
                if (msg != null)
                {
                    chunk.Text = (string)msg["content"];
                    chunk.Reasoning = (string)(msg["reasoning_content"] ?? msg["reasoning"]);
                    var tcs = msg["tool_calls"] as JArray;
                    if (tcs != null && tcs.Count > 0)
                    {
                        chunk.ToolCalls = new List<ToolCall>();
                        foreach (var tc in tcs)
                            chunk.ToolCalls.Add(new ToolCall
                            {
                                Id = (string)tc["id"],
                                Name = tc["function"] != null ? (string)tc["function"]["name"] : null,
                                ArgumentsJson = tc["function"] != null ? (string)tc["function"]["arguments"] : "{}"
                            });
                    }
                }
            }
            onChunk(chunk);
        }

        public static string HttpError(int status, string body)
        {
            string detail = body ?? "";
            try
            {
                var j = JObject.Parse(detail);
                var err = j["error"];
                if (err != null) detail = (string)(err["message"] ?? err) ?? detail;
            }
            catch
            {
                // HTML SSO/proxy: lấy title/text ngắn, không follow login
                if (detail.IndexOf("<html", StringComparison.OrdinalIgnoreCase) >= 0)
                    detail = "Server trả HTML (có thể là trang đăng nhập SSO/proxy/WAF). Kiểm tra Base URL, proxy và mạng nội bộ.";
            }
            if (detail.Length > 500) detail = detail.Substring(0, 500) + "…";
            string hint = status == 401 || status == 403 ? " Kiểm tra API key, quyền model và Base URL (có /v1 chưa?)."
                : status == 404 ? " Kiểm tra Base URL và tên model."
                : status == 429 ? " Gateway giới hạn tốc độ, chờ rồi thử lại."
                : status >= 500 ? " Gateway lỗi phía server, thử lại sau."
                : "";
            return "HTTP " + status + ": " + detail + hint;
        }
    }
}
