using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VibeLor.Core
{
    public class StreamChunk
    {
        public string Text;
        public string Reasoning;
        public List<ToolCall> ToolCalls;
        public UsageInfo Usage;
        public string FinishReason;
    }

    public class ApiPreset
    {
        public string Id;
        public string Label;
        public string BaseUrl; // "" = tự nhập (gateway nội bộ)
        public string Note;
    }

    /// <summary>Client OpenAI-compatible ngang Report Studio: gateway nội bộ / DashScope /
    /// OpenRouter / OpenAI. Base URL thiếu /v1 thì tự thử candidate cùng origin khi 403/404
    /// và nhớ endpoint thành công (ResolvedBaseUrl). Không follow redirect (tránh SSO nuốt
    /// request + rò Authorization sang host lạ), lỗi luôn scrub secret. Không telemetry.</summary>
    public class ApiClient
    {
        private readonly AiSettings _s;
        private readonly HttpMessageHandler _handler; // chỉ để test mock; null = handler thật
        public string ResolvedBaseUrl { get; private set; }

        public ApiClient(AiSettings settings) : this(settings, null) { }

        public ApiClient(AiSettings settings, HttpMessageHandler handler)
        {
            _s = settings;
            _handler = handler;
            ResolvedBaseUrl = SameOrigin(settings.ResolvedBaseUrl, settings.BaseUrl)
                ? NormalizeBaseUrl(settings.ResolvedBaseUrl) : "";
        }

        /// <summary>Preset nhà cung cấp/region (key region nào dùng đúng Base URL region đó).</summary>
        public static readonly List<ApiPreset> Presets = new List<ApiPreset>
        {
            new ApiPreset { Id = "dashscope_beijing", Label = "Qwen DashScope — Bắc Kinh (China)",
                BaseUrl = "https://dashscope.aliyuncs.com/compatible-mode/v1",
                Note = "API key tạo tại Alibaba Cloud China (Beijing)." },
            new ApiPreset { Id = "dashscope_intl", Label = "Qwen DashScope — Singapore (Quốc tế)",
                BaseUrl = "https://dashscope-intl.aliyuncs.com/compatible-mode/v1",
                Note = "API key tạo tại Alibaba Cloud International (Singapore)." },
            new ApiPreset { Id = "dashscope_us", Label = "Qwen DashScope — Mỹ (Virginia)",
                BaseUrl = "https://dashscope-us.aliyuncs.com/compatible-mode/v1",
                Note = "API key tạo tại Alibaba Cloud US (Virginia)." },
            new ApiPreset { Id = "dashscope_hk", Label = "Qwen DashScope — Hồng Kông",
                BaseUrl = "https://cn-hongkong.dashscope.aliyuncs.com/compatible-mode/v1",
                Note = "API key tạo tại Alibaba Cloud Hong Kong." },
            new ApiPreset { Id = "openrouter", Label = "OpenRouter",
                BaseUrl = "https://openrouter.ai/api/v1", Note = "Endpoint OpenAI-compatible của OpenRouter." },
            new ApiPreset { Id = "openai", Label = "OpenAI",
                BaseUrl = "https://api.openai.com/v1", Note = "Endpoint chính thức OpenAI API." },
            new ApiPreset { Id = "custom", Label = "Tùy chỉnh (Gateway nội bộ / Tự host)",
                BaseUrl = "", Note = "Gateway nội bộ công ty, LiteLLM, vLLM hoặc Ollama — tự dán Base URL." },
        };

        public static string NormalizeBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return "";
            url = url.Trim();
            int q = url.IndexOfAny(new[] { '?', '#' });
            if (q >= 0) url = url.Substring(0, q);
            // Bỏ userinfo (user:pass@) khỏi URL: auth đi bằng Bearer header, để trong URL là rò secret vào log/lỗi
            var m = Regex.Match(url, @"^(https?://)[^/@\s]+@", RegexOptions.IgnoreCase);
            if (m.Success) url = m.Groups[1].Value + url.Substring(m.Length);
            url = url.TrimEnd('/');
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var suffix in new[] { "/chat/completions", "/completions", "/models" })
                    if (url.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    {
                        url = url.Substring(0, url.Length - suffix.Length).TrimEnd('/');
                        changed = true;
                    }
            }
            return url;
        }

        private static bool SameOrigin(string a, string b)
        {
            Uri ua, ub;
            if (!Uri.TryCreate(NormalizeBaseUrl(a), UriKind.Absolute, out ua)) return false;
            if (!Uri.TryCreate(NormalizeBaseUrl(b), UriKind.Absolute, out ub)) return false;
            return string.Equals(ua.Scheme, ub.Scheme, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(ua.Authority, ub.Authority, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Candidate Base URL cùng origin (không bao giờ tự đổi host/region).
        /// Thiếu /v1: thử thêm /v1 rồi /compatible-mode/v1 (DashScope trần: compatible-mode trước,
        /// OpenRouter trần: /api/v1 trước). Đã có /v&lt;N&gt; ở cuối thì chỉ dùng đúng URL đó.</summary>
        public static List<string> CandidateBaseUrls(string baseUrl)
        {
            string primary = NormalizeBaseUrl(baseUrl);
            var list = new List<string>();
            if (primary.Length == 0) return list;
            list.Add(primary);
            Uri uri;
            string path = Uri.TryCreate(primary, UriKind.Absolute, out uri) ? uri.AbsolutePath.TrimEnd('/') : "";
            string host = uri != null ? uri.Host.ToLowerInvariant() : "";
            if (Regex.IsMatch(path, @"/v\d+$", RegexOptions.IgnoreCase)) return list;
            if (path.Length == 0 && host.Contains("dashscope") && host.EndsWith(".aliyuncs.com"))
            {
                list.Add(primary + "/compatible-mode/v1");
                list.Add(primary + "/v1");
            }
            else if (path.Length == 0 && host == "openrouter.ai")
            {
                list.Add(primary + "/api/v1");
                list.Add(primary + "/v1");
            }
            else if (path.EndsWith("/compatible-mode", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(primary + "/v1");
            }
            else
            {
                list.Add(primary + "/v1");
                list.Add(primary + "/compatible-mode/v1");
            }
            return list;
        }

        /// <summary>Thứ tự thử thật: endpoint đã thành công lần trước (cùng origin) trước, rồi candidate.</summary>
        public List<string> OrderedCandidates()
        {
            var list = new List<string>();
            if (!string.IsNullOrEmpty(ResolvedBaseUrl)) list.Add(ResolvedBaseUrl);
            foreach (var c in CandidateBaseUrls(_s.BaseUrl))
                if (!list.Contains(c)) list.Add(c);
            return list;
        }

        private void RememberResolved(string baseUrl)
        {
            ResolvedBaseUrl = baseUrl;
            _s.ResolvedBaseUrl = baseUrl; // host lưu settings là nhớ qua phiên
        }

        /// <summary>Scrub secret khỏi text lỗi/log: API key, mật khẩu proxy, giá trị header phụ,
        /// Bearer token, userinfo trong URL, query token/key/secret.</summary>
        public string ScrubSecrets(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            string s = text;
            var secrets = new List<string>();
            if (!string.IsNullOrWhiteSpace(_s.ApiKey)) secrets.Add(_s.ApiKey.Trim());
            Uri proxyUri;
            if (!string.IsNullOrWhiteSpace(_s.ProxyUrl) &&
                Uri.TryCreate(_s.ProxyUrl.Trim(), UriKind.Absolute, out proxyUri) &&
                !string.IsNullOrEmpty(proxyUri.UserInfo))
            {
                secrets.Add(Uri.UnescapeDataString(proxyUri.UserInfo));
                int colon = proxyUri.UserInfo.IndexOf(':');
                if (colon >= 0) secrets.Add(Uri.UnescapeDataString(proxyUri.UserInfo.Substring(colon + 1)));
            }
            if (!string.IsNullOrWhiteSpace(_s.ExtraHeadersJson))
            {
                try
                {
                    foreach (var p in JObject.Parse(_s.ExtraHeadersJson).Properties())
                    {
                        string v = p.Value.ToString();
                        if (v.Length >= 4) secrets.Add(v);
                    }
                }
                catch { }
            }
            foreach (var secret in secrets)
                if (secret.Length >= 4) s = s.Replace(secret, "[REDACTED]");
            s = Regex.Replace(s, @"(Bearer\s+)[A-Za-z0-9._\-]{8,}", "$1[REDACTED]", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"((?:https?|socks5h?)://)(?!\[REDACTED\]@)[^@\s/]+@", "$1[REDACTED]@", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"([?&](?:api_key|apikey|key|token|access_token|secret|auth|ticket|code|samlrequest|samlresponse|sig|signature)=)(?!\[REDACTED)[^&#\s""']+",
                "$1[REDACTED]", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\bsk-[A-Za-z0-9_\-]{8,}\b", "[REDACTED]");
            return s;
        }

        public static HttpClientHandler CreateHandler(AiSettings s)
        {
            var handler = new HttpClientHandler
            {
                // Không follow redirect: SSO/proxy hay 302 sang trang đăng nhập, follow là
                // gửi kèm Authorization sang host lạ + nhận HTML tưởng là API trả lời.
                AllowAutoRedirect = false
            };
            if (s.ProxyMode == "off") handler.UseProxy = false;
            else if (s.ProxyMode == "manual" && !string.IsNullOrWhiteSpace(s.ProxyUrl))
                handler.Proxy = new WebProxy(s.ProxyUrl);
            // "system": mặc định HttpClientHandler dùng proxy hệ thống (Windows registry / env)
            return handler;
        }

        private HttpClient CreateClient()
        {
            var client = _handler != null
                ? new HttpClient(_handler, false)
                : new HttpClient(CreateHandler(_s));
            client.Timeout = Timeout.InfiniteTimeSpan;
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

        private static bool IsRedirect(int status) { return status >= 300 && status < 400; }
        private static bool IsCandidateRetry(int status) { return status == 403 || status == 404; }

        private string RedirectError(HttpResponseMessage resp)
        {
            string loc = resp.Headers.Location != null ? resp.Headers.Location.ToString() : "";
            return "HTTP " + (int)resp.StatusCode + ": server chuyển hướng" +
                   (loc.Length > 0 ? " tới " + ScrubSecrets(loc) : "") +
                   ". VibeLor không follow redirect (tránh trang đăng nhập SSO/proxy nuốt request). " +
                   "Kiểm tra Base URL đã đúng endpoint API chưa (thường kết thúc /v1 hoặc /compatible-mode/v1), proxy và mạng nội bộ.";
        }

        public async Task<List<string>> ListModelsAsync(CancellationToken ct)
        {
            var candidates = OrderedCandidates();
            if (candidates.Count == 0) throw new Exception("Chưa nhập Base URL trong Cài đặt.");
            Exception last = null;
            using (var client = CreateClient())
            {
                foreach (var baseUrl in candidates)
                {
                    using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        cts.CancelAfter(TimeSpan.FromSeconds(30));
                        HttpResponseMessage resp;
                        try { resp = await client.GetAsync(baseUrl + "/models", cts.Token).ConfigureAwait(false); }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) { throw new Exception(ScrubSecrets(ex.Message)); }
                        using (resp)
                        {
                            string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            int status = (int)resp.StatusCode;
                            if (IsRedirect(status)) throw new Exception(RedirectError(resp));
                            if (!resp.IsSuccessStatusCode)
                            {
                                last = new Exception(HttpError(status, ScrubSecrets(body)));
                                if (IsCandidateRetry(status)) continue; // thiếu /v1: thử candidate kế
                                throw last;
                            }
                            RememberResolved(baseUrl);
                            var json = JObject.Parse(body);
                            var list = new List<string>();
                            var data = json["data"] as JArray;
                            if (data != null) foreach (var m in data) { var id = (string)m["id"]; if (id != null) list.Add(id); }
                            return list;
                        }
                    }
                }
            }
            throw new Exception((last != null ? last.Message : "Không gọi được /models.") +
                                " Đã thử: " + string.Join(", ", candidates) + ".");
        }

        public async Task<string> TestConnectionAsync(CancellationToken ct)
        {
            try
            {
                var models = await ListModelsAsync(ct).ConfigureAwait(false);
                return "Kết nối OK (" + ResolvedBaseUrl + "). Gateway trả " + models.Count + " model" +
                       (models.Count > 0 ? ": " + string.Join(", ", models.GetRange(0, Math.Min(8, models.Count))) : "") + ".";
            }
            catch (Exception ex)
            {
                // Nhiều gateway nội bộ chặn GET /models nhưng POST chat vẫn chạy: ping chat nhỏ.
                try
                {
                    var msgs = new List<ChatMessage> { new ChatMessage("user", "ping") };
                    await StreamChatAsync(msgs, null, 16, chunk => { }, ct).ConfigureAwait(false);
                    return "GET /models lỗi (" + ScrubSecrets(ex.Message) + ") nhưng chat/completions chạy được (" +
                           ResolvedBaseUrl + "). Model đang chọn dùng ngay được.";
                }
                catch (Exception ex2)
                {
                    throw new Exception(ScrubSecrets(ex.Message) + " | Chat ping cũng lỗi: " + ScrubSecrets(ex2.Message));
                }
            }
        }

        /// <summary>Stream chat. onChunk được gọi theo từng mảnh text/reasoning/tool-call.
        /// Candidate đầu 403/404 (thiếu /v1) thì thử candidate kế — chưa có chunk nào phát ra
        /// ở giai đoạn lỗi HTTP nên thử lại an toàn, không nhân đôi nội dung.</summary>
        public async Task StreamChatAsync(List<ChatMessage> messages, JArray tools, int maxTokens,
            Action<StreamChunk> onChunk, CancellationToken ct)
        {
            var candidates = OrderedCandidates();
            if (candidates.Count == 0) throw new Exception("Chưa nhập Base URL trong Cài đặt.");
            if (string.IsNullOrWhiteSpace(_s.Model)) throw new Exception("Chưa chọn model trong Cài đặt.");

            var payload = BuildPayload(messages, tools, maxTokens, true);
            Exception last = null;
            using (var client = CreateClient())
            {
                foreach (var baseUrl in candidates)
                {
                    var attempt = (JObject)payload.DeepClone();
                    string error = await StreamChatAttemptAsync(client, baseUrl, attempt, onChunk, ct).ConfigureAwait(false);
                    if (error == null) { RememberResolved(baseUrl); return; }
                    last = new Exception(error);
                    // StreamChatAttemptAsync chỉ trả lỗi candidate-retry khi còn đáng thử tiếp;
                    // lỗi khác nó tự throw. Tới đây nghĩa là 403/404 -> candidate kế.
                }
            }
            throw new Exception((last != null ? last.Message : "Không gọi được chat/completions.") +
                                " Đã thử: " + string.Join(", ", candidates) + ".");
        }

        /// <returns>null nếu stream xong; chuỗi lỗi nếu 403/404 để thử candidate kế.
        /// Lỗi khác (redirect, 400 sau retry, 401, 429, 5xx, mạng) throw luôn.</returns>
        private async Task<string> StreamChatAttemptAsync(HttpClient client, string baseUrl, JObject payload,
            Action<StreamChunk> onChunk, CancellationToken ct)
        {
            bool retried400 = false;
            while (true)
            {
                using (var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/chat/completions"))
                {
                    req.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                    using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        cts.CancelAfter(TimeSpan.FromSeconds(600));
                        HttpResponseMessage resp;
                        try { resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false); }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) { throw new Exception(ScrubSecrets(ex.Message)); }
                        using (resp)
                        {
                            int status = (int)resp.StatusCode;
                            if (IsRedirect(status)) throw new Exception(RedirectError(resp));
                            if (!resp.IsSuccessStatusCode)
                            {
                                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                                // Provider từ chối reasoning_effort / tools: bỏ dần rồi thử lại 1 lần
                                if (status == 400 && !retried400 &&
                                    (payload["reasoning_effort"] != null || payload["tools"] != null))
                                {
                                    retried400 = true;
                                    payload.Remove("reasoning_effort");
                                    if (body.IndexOf("tool", StringComparison.OrdinalIgnoreCase) >= 0) payload.Remove("tools");
                                    continue;
                                }
                                string error = HttpError(status, ScrubSecrets(body));
                                if (IsCandidateRetry(status)) return error;
                                throw new Exception(error);
                            }
                            await ReadStreamAsync(resp, onChunk, cts.Token).ConfigureAwait(false);
                            return null;
                        }
                    }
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

        /// <summary>body phải đã scrub secret trước (caller dùng ScrubSecrets).</summary>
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
