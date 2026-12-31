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
        public string Notice; // thông báo vận hành (retry/timeout) để UI hiện rõ, không vào lịch sử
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
        /// <summary>Usage snapshot cuối của lượt StreamChat gần nhất qua
        /// client này (vd ping kiểm tra kết nối) để nơi gọi cộng thống kê.</summary>
        public UsageInfo LastUsage { get; private set; }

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
            s = Regex.Replace(s, @"(Bearer\s+)[A-Za-z0-9._\-+/=]{8,}", "$1[REDACTED]", RegexOptions.IgnoreCase);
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

        public static bool IsTransient(Exception ex)
        {
            if (ex is TimeoutException) return true;
            string m = ex.Message ?? "";
            return m.StartsWith("HTTP 429") || m.StartsWith("HTTP 500") || m.StartsWith("HTTP 502") ||
                   m.StartsWith("HTTP 503") || m.StartsWith("HTTP 504") ||
                   m.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("connection", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("kết nối", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string ShortReason(string m)
        {
            if (string.IsNullOrEmpty(m)) return "không rõ";
            return m.Length > 120 ? m.Substring(0, 120) + "…" : m;
        }

        private string RedirectError(HttpResponseMessage resp)
        {
            string loc = resp.Headers.Location != null ? resp.Headers.Location.ToString() : "";
            return "HTTP " + (int)resp.StatusCode + ": server chuyển hướng" +
                   (loc.Length > 0 ? " tới " + ScrubSecrets(loc) : "") +
                   ". VibeLor không follow redirect (tránh trang đăng nhập SSO/proxy nuốt request). " +
                   "Kiểm tra Base URL đã đúng endpoint API chưa (thường kết thúc /v1 hoặc /compatible-mode/v1), proxy và mạng nội bộ.";
        }

        /// <summary>Trích danh sách model id từ JSON /models của nhiều gateway:
        /// chuẩn OpenAI {data:[{id}]}, một số gateway trả {models:[...]} hoặc phần tử
        /// là chuỗi trần / {name} / {model}. Trim, bỏ rỗng, khử trùng (không phân biệt
        /// hoa thường), giữ nguyên thứ tự gateway trả về.</summary>
        public static List<string> ParseModelIds(JObject json)
        {
            var list = new List<string>();
            if (json == null) return list;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in new[] { "data", "models" })
            {
                var arr = json[key] as JArray;
                if (arr == null) continue;
                foreach (var item in arr)
                {
                    string id = null;
                    if (item.Type == JTokenType.String) id = (string)item;
                    else if (item.Type == JTokenType.Object)
                        id = (string)item["id"] ?? (string)item["name"] ?? (string)item["model"];
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    id = id.Trim();
                    if (seen.Add(id)) list.Add(id);
                }
            }
            return list;
        }

        /// <summary>Lọc model theo từ khóa tìm kiếm trong hộp chọn model
        /// (chứa, không phân biệt hoa thường; rỗng = trả toàn bộ).</summary>
        public static List<string> FilterModels(List<string> models, string query)
        {
            var result = new List<string>();
            if (models == null) return result;
            string q = (query ?? "").Trim();
            foreach (var m in models)
                if (q.Length == 0 || m.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    result.Add(m);
            return result;
        }

        private static readonly string[] NonChatMarkers =
        {
            "embedding", "whisper", "tts", "dall-e", "moderation", "rerank",
            "text-to-speech", "speech-to-text", "image-generation"
        };

        /// <summary>Ẩn model không dùng cho chat (embedding/whisper/tts/ảnh...)
        /// khỏi list chọn mặc định — gateway lớn trả hàng trăm model gây nhiễu.
        /// Model đang chọn luôn được giữ dù trùng marker.</summary>
        public static List<string> FilterChatModels(List<string> models, string keepModel)
        {
            var result = new List<string>();
            if (models == null) return result;
            foreach (var m in models)
            {
                bool nonChat = false;
                foreach (var marker in NonChatMarkers)
                    if (m.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0) { nonChat = true; break; }
                if (!nonChat || string.Equals(m, keepModel, StringComparison.OrdinalIgnoreCase))
                    result.Add(m);
            }
            return result;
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
                        catch (OperationCanceledException)
                        {
                            if (ct.IsCancellationRequested) throw;
                            throw new TimeoutException("GET /models không phản hồi sau 30 giây.");
                        }
                        catch (Exception ex) { throw new Exception(ScrubSecrets(ex.Message)); }
                        using (resp)
                        {
                            string body = await ReadBodyCappedAsync(resp, ct).ConfigureAwait(false);
                            int status = (int)resp.StatusCode;
                            if (IsRedirect(status)) throw new Exception(RedirectError(resp));
                            if (!resp.IsSuccessStatusCode)
                            {
                                last = new Exception(HttpError(status, ScrubSecrets(body)));
                                if (IsCandidateRetry(status)) continue; // thiếu /v1: thử candidate kế
                                throw last;
                            }
                            JObject json;
                            try { json = JObject.Parse(body); }
                            catch { throw new Exception("HTTP 200 nhưng /models không trả JSON (gateway/SSO trả HTML?). Nội dung: " + ScrubSecrets(TruncateBody(body))); }
                            if (json["error"] != null) throw new Exception(HttpError(status, ScrubSecrets(body)));
                            RememberResolved(baseUrl);
                            return ParseModelIds(json);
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
            catch (OperationCanceledException) { throw; }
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
            bool emitted = false;
            Action<StreamChunk> tracked = chunk =>
            {
                if (!string.IsNullOrEmpty(chunk.Text) || !string.IsNullOrEmpty(chunk.Reasoning) ||
                    chunk.Usage != null || chunk.FinishReason != null ||
                    (chunk.ToolCalls != null && chunk.ToolCalls.Count > 0)) emitted = true;
                if (chunk.Usage != null) LastUsage = chunk.Usage.Clone();
                onChunk(chunk);
            };
            using (var client = CreateClient())
            {
                foreach (var baseUrl in candidates)
                {
                    for (int retry = 0; ; retry++)
                    {
                        var attempt = (JObject)payload.DeepClone();
                        string error;
                        try { error = await StreamChatAttemptAsync(client, baseUrl, attempt, messages, tracked, ct).ConfigureAwait(false); }
                        catch (Exception ex)
                        {
                            // Lỗi tạm thời (429/5xx/mạng/timeout chờ header) và CHƯA nhận chữ nào:
                            // tự thử lại 1 lần sau 2 giây, báo rõ trên UI. Đã có nội dung dở thì
                            // KHÔNG thử lại (tránh nhân đôi), lỗi mang theo hướng dẫn nhắn tiếp tục.
                            if (retry == 0 && !emitted && IsTransient(ex) && !ct.IsCancellationRequested)
                            {
                                onChunk(new StreamChunk { Notice = "Gateway lỗi tạm thời (" + ShortReason(ex.Message) +
                                    "). Đang tự thử lại sau 2 giây…" });
                                await Task.Delay(2000, ct).ConfigureAwait(false);
                                continue;
                            }
                            if (emitted && !(ex is OperationCanceledException))
                                throw new Exception(ex.Message +
                                    " Nội dung đã nhận ở trên được giữ nguyên — nhắn \"tiếp tục\" để model làm tiếp từ đó.", ex);
                            throw;
                        }
                        if (error == null) { RememberResolved(baseUrl); return; }
                        last = new Exception(error);
                        break; // 403/404 -> candidate kế
                    }
                }
            }
            throw new Exception((last != null ? last.Message : "Không gọi được chat/completions.") +
                                " Đã thử: " + string.Join(", ", candidates) + ".");
        }

        /// <returns>null nếu stream xong; chuỗi lỗi nếu 403/404 để thử candidate kế.
        /// Lỗi khác (redirect, 400 sau retry, 401, 429, 5xx, mạng) throw luôn.</returns>
        private async Task<string> StreamChatAttemptAsync(HttpClient client, string baseUrl, JObject payload,
            List<ChatMessage> messages, Action<StreamChunk> onChunk, CancellationToken ct)
        {
            bool retried400 = false;
            bool strippedImages = false;
            while (true)
            {
                using (var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/chat/completions"))
                {
                    req.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                    using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        int firstByte = Math.Max(15, _s.FirstByteTimeoutSeconds);
                        cts.CancelAfter(TimeSpan.FromSeconds(firstByte));
                        HttpResponseMessage resp;
                        try { resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false); }
                        catch (OperationCanceledException)
                        {
                            if (ct.IsCancellationRequested) throw; // user bấm Dừng
                            throw new TimeoutException("Model không phản hồi sau " + firstByte +
                                " giây chờ (gateway/model quá tải hoặc treo). Chưa nhận được nội dung nào; " +
                                "thử lại, đổi model nhẹ hơn, hoặc tăng \"Timeout chờ phản hồi\" trong Cài đặt.");
                        }
                        catch (Exception ex) { throw new Exception(ScrubSecrets(ex.Message)); }
                        // Đã có header: bỏ timeout chờ, chuyển sang timeout im lặng giữa stream
                        cts.CancelAfter(Timeout.InfiniteTimeSpan);
                        using (resp)
                        {
                            int status = (int)resp.StatusCode;
                            if (IsRedirect(status)) throw new Exception(RedirectError(resp));
                            if (!resp.IsSuccessStatusCode)
                            {
                                string body = await ReadBodyCappedAsync(resp, ct).ConfigureAwait(false);
                                // 400 trước khi stream bắt đầu nên chưa có chữ
                                // nào phát ra: thử lại an toàn, không nhân đôi.
                                // Hai cờ riêng (retried400 / strippedImages)
                                // mỗi cờ dùng 1 lần nên tối đa 2 lần thử lại,
                                // không vòng lặp vô hạn.
                                if (status == 400)
                                {
                                    bool changed = false;
                                    bool bodyMentionsImage =
                                        body.IndexOf("image", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        body.IndexOf("vision", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        body.IndexOf("multimodal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        body.IndexOf("content", StringComparison.OrdinalIgnoreCase) >= 0;
                                    // Ảnh là thủ phạm rõ (body nhắc image/
                                    // vision/multimodal/content), hoặc đã thử
                                    // bỏ reasoning/tools mà vẫn 400: gỡ ảnh
                                    // thành placeholder rồi gửi lại. Body
                                    // không nhắc ảnh ở lần 400 đầu thì giữ
                                    // ảnh, thử bỏ reasoning/tools trước —
                                    // tránh mất ảnh oan khi lỗi do field khác.
                                    if (!strippedImages && PayloadHasImages(payload) &&
                                        (bodyMentionsImage || retried400))
                                    {
                                        strippedImages = true;
                                        payload["messages"] = BuildMessagesJson(messages, false);
                                        changed = true;
                                        onChunk(new StreamChunk { Notice =
                                            "Model/gateway từ chối ảnh đính kèm — đã tự gửi lại không kèm ảnh " +
                                            "(ảnh thành dòng placeholder, file text/code đính kèm vẫn gửi). " +
                                            "Đổi model vision hoặc tắt 'Gửi ảnh cho model' trong Cài đặt nếu lặp lại." });
                                    }
                                    // Provider từ chối reasoning_effort / tools: bỏ dần rồi thử lại
                                    if (!retried400)
                                    {
                                        retried400 = true;
                                        foreach (var field in new[] { "reasoning_effort", "stream_options", "temperature" })
                                            if (payload[field] != null &&
                                                (body.IndexOf(field, StringComparison.OrdinalIgnoreCase) >= 0 || field == "reasoning_effort"))
                                            { payload.Remove(field); changed = true; }
                                        if (payload["tools"] != null &&
                                            body.IndexOf("tool", StringComparison.OrdinalIgnoreCase) >= 0)
                                        {
                                            payload.Remove("tools");
                                            payload.Remove("tool_choice"); // không để tool_choice mồ côi
                                            changed = true;
                                        }
                                    }
                                    if (changed) continue;
                                }
                                string error = HttpError(status, ScrubSecrets(body));
                                if (IsCandidateRetry(status)) return error;
                                throw new Exception(error);
                            }
                            await ReadStreamAsync(resp, onChunk, ct).ConfigureAwait(false);
                            return null;
                        }
                    }
                }
            }
        }

        /// <summary>Dựng mảng messages gửi gateway. Tin có ảnh gửi được
        /// (còn DataBase64 + sendImages bật) thì content là mảng phần tử
        /// kiểu OpenAI vision: [{type:text,...},{type:image_url,...}];
        /// file text/code đính kèm gộp vào phần text, ảnh không gửi được
        /// (tắt gửi ảnh / dữ liệu đã gỡ khỏi lịch sử cũ) thành placeholder
        /// text. Không có ảnh gửi được thì content là chuỗi như cũ để
        /// gateway strict/model text-only không bị vỡ format.</summary>
        public static JArray BuildMessagesJson(List<ChatMessage> messages, bool sendImages)
        {
            var arr = new JArray();
            if (messages == null) return arr;
            foreach (var m in messages)
            {
                if (m == null) continue;
                var o = new JObject { ["role"] = m.Role };
                var text = new StringBuilder(m.Content ?? "");
                var imageParts = new JArray();
                if (m.Attachments != null)
                    foreach (var att in m.Attachments)
                    {
                        if (att == null) continue;
                        if (att.IsImage && sendImages && !string.IsNullOrEmpty(att.DataBase64))
                        {
                            imageParts.Add(new JObject
                            {
                                ["type"] = "image_url",
                                ["image_url"] = new JObject
                                {
                                    ["url"] = "data:" + ImageMimeOf(att) +
                                              ";base64," + att.DataBase64
                                }
                            });
                        }
                        else
                        {
                            if (text.Length > 0) text.Append("\n\n");
                            text.Append(AttachmentRules.TextBlockForModel(att));
                        }
                    }
                if (imageParts.Count > 0)
                {
                    var parts = new JArray();
                    if (text.Length > 0)
                        parts.Add(new JObject { ["type"] = "text", ["text"] = text.ToString() });
                    foreach (var part in imageParts) parts.Add(part);
                    o["content"] = parts;
                }
                else
                {
                    o["content"] = text.ToString(); // gateway strict bắt buộc có field content
                }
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
            return arr;
        }

        // Mime ảnh để dựng data URL: ưu tiên MimeType đã lưu; thiếu thì
        // ngửi tiền tố base64 (magic bytes mã hóa thành tiền tố cố định),
        // cuối cùng mặc định png.
        private static string ImageMimeOf(ChatAttachment att)
        {
            if (!string.IsNullOrWhiteSpace(att.MimeType)) return att.MimeType.Trim();
            string b64 = att.DataBase64 ?? "";
            if (b64.StartsWith("iVBOR")) return "image/png";
            if (b64.StartsWith("/9j/")) return "image/jpeg";
            if (b64.StartsWith("R0lGOD")) return "image/gif";
            if (b64.StartsWith("UklGR")) return "image/webp";
            if (b64.StartsWith("Qk")) return "image/bmp";
            return "image/png";
        }

        private static bool PayloadHasImages(JObject payload)
        {
            var msgs = payload["messages"] as JArray;
            if (msgs == null) return false;
            foreach (var m in msgs)
            {
                var content = m["content"] as JArray;
                if (content == null) continue;
                foreach (var part in content)
                    if ((string)part["type"] == "image_url") return true;
            }
            return false;
        }

        private JObject BuildPayload(List<ChatMessage> messages, JArray tools, int maxTokens, bool stream)
        {
            var payload = new JObject
            {
                ["model"] = _s.Model,
                ["messages"] = BuildMessagesJson(messages, _s.SendImagesToModel),
                ["stream"] = stream,
                ["temperature"] = _s.Temperature,
                ["max_tokens"] = Math.Max(16, maxTokens)
            };
            if (stream) payload["stream_options"] = new JObject { ["include_usage"] = true };
            if (!string.IsNullOrWhiteSpace(_s.ReasoningEffort)) payload["reasoning_effort"] = _s.ReasoningEffort;
            if (tools != null && tools.Count > 0) { payload["tools"] = tools; payload["tool_choice"] = "auto"; }
            return payload;
        }

        private static string TruncateBody(string body)
        {
            if (string.IsNullOrEmpty(body)) return "(rỗng)";
            string one = body.Replace("\r", " ").Replace("\n", " ");
            return one.Length > 300 ? one.Substring(0, 300) + "…" : one;
        }

        // Đọc stream có hủy thật: ReadAsync nhận token nên nút Dừng ăn cả khi gateway
        // treo không gửi byte nào (ReadLineAsync không nhận token).
        private async Task<string> ReadBodyCappedAsync(HttpResponseMessage resp, CancellationToken ct)
        {
            using (var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                return await ReadAllCancellableAsync(stream, ct, 64 * 1024).ConfigureAwait(false);
        }

        private async Task<string> ReadAllCancellableAsync(Stream stream, CancellationToken ct, int maxBytes = 16 * 1024 * 1024)
        {
            var ms = new MemoryStream();
            var buf = new byte[8192];
            int n;
            while ((n = await ReadIdleAsync(stream, buf, ct).ConfigureAwait(false)) > 0)
            {
                if (ms.Length + n > maxBytes)
                {
                    if (maxBytes <= 64 * 1024) { ms.Write(buf, 0, (int)Math.Max(0, maxBytes - ms.Length)); break; }
                    throw new Exception("Gateway trả body quá lớn (>" + (maxBytes / 1024 / 1024) + "MB) — đã dừng để không phình RAM trong Visual Studio.");
                }
                ms.Write(buf, 0, n);
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        /// Đọc 1 khối với timeout im lặng: stream đứng hình quá lâu thì báo rõ thay vì treo.
        private async Task<int> ReadIdleAsync(Stream stream, byte[] buf, CancellationToken ct)
        {
            int idle = Math.Max(15, _s.StreamIdleTimeoutSeconds);
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(idle));
                try { return await stream.ReadAsync(buf, 0, buf.Length, cts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested) throw;
                    throw new TimeoutException("Stream từ model im lặng quá " + idle +
                        " giây (gateway treo giữa chừng). Tăng \"Timeout im lặng stream\" trong Cài đặt nếu model suy luận lâu không gửi chữ.");
                }
            }
        }

        private async Task ReadStreamAsync(HttpResponseMessage resp, Action<StreamChunk> onChunk, CancellationToken ct)
        {
            string contentType = resp.Content.Headers.ContentType != null ? resp.Content.Headers.ContentType.MediaType : "";
            using (var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
            {
                bool sse = contentType != null &&
                           contentType.IndexOf("text/event-stream", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!sse)
                {
                    // Gateway không stream (kể cả Content-Type sai/thiếu): đọc cả cục,
                    // nhận diện JSON theo ký tự đầu thay vì tin content-type.
                    string body = await ReadAllCancellableAsync(stream, ct).ConfigureAwait(false);
                    string trimmed = body.TrimStart();
                    if (trimmed.StartsWith("{")) { EmitJsonResponse(body, onChunk); return; }
                    if (trimmed.StartsWith("data:"))
                    {
                        // SSE nhưng content-type sai: xử lý như SSE bên dưới bằng body đã đọc
                        EmitSseText(body, onChunk, ct);
                        return;
                    }
                    throw new Exception("Gateway trả nội dung không phải JSON/SSE: " + ScrubSecrets(TruncateBody(body)));
                }
                // SSE thật: đọc từng khối có hủy, tách dòng dần
                var toolAcc = new Dictionary<int, ToolCall>();
                var pending = new StringBuilder();
                var buf = new byte[8192];
                var decoder = Encoding.UTF8.GetDecoder();
                int n;
                bool done = false;
                bool sawFinish = false;
                Action<StreamChunk> tracked = chunk =>
                {
                    if (chunk.FinishReason != null) sawFinish = true;
                    onChunk(chunk);
                };
                while (!done && (n = await ReadIdleAsync(stream, buf, ct).ConfigureAwait(false)) > 0)
                {
                    var chars = new char[decoder.GetCharCount(buf, 0, n)];
                    int used = decoder.GetChars(buf, 0, n, chars, 0);
                    pending.Append(chars, 0, used);
                    string text = pending.ToString();
                    int idx;
                    while ((idx = text.IndexOf('\n')) >= 0)
                    {
                        string line = text.Substring(0, idx).TrimEnd('\r');
                        text = text.Substring(idx + 1);
                        if (ProcessSseLine(line, toolAcc, tracked)) { done = true; break; }
                    }
                    pending.Clear(); pending.Append(text);
                    if (pending.Length > 1024 * 1024)
                        throw new Exception("Gateway gửi một dòng SSE quá dài (>1MB) — đã dừng để không phình RAM.");
                }
                if (!done && pending.Length > 0)
                    ProcessSseLine(pending.ToString().TrimEnd('\r'), toolAcc, tracked);
                if (!done && !sawFinish)
                    throw new Exception("Stream từ model bị cắt giữa chừng (không có [DONE]/finish_reason). Câu trả lời/tool-call dở không được thực thi.");
                EmitToolCalls(toolAcc, onChunk);
            }
        }

        private void EmitSseText(string body, Action<StreamChunk> onChunk, CancellationToken ct)
        {
            var toolAcc = new Dictionary<int, ToolCall>();
            foreach (var raw in body.Split('\n'))
            {
                ct.ThrowIfCancellationRequested();
                if (ProcessSseLine(raw.TrimEnd('\r'), toolAcc, onChunk)) break;
            }
            EmitToolCalls(toolAcc, onChunk);
        }

        private static void EmitToolCalls(Dictionary<int, ToolCall> toolAcc, Action<StreamChunk> onChunk)
        {
            if (toolAcc.Count == 0) return;
            var calls = new List<ToolCall>();
            var keys = new List<int>(toolAcc.Keys); keys.Sort();
            foreach (var k in keys) calls.Add(toolAcc[k]);
            onChunk(new StreamChunk { ToolCalls = calls });
        }

        /// <returns>true khi gặp [DONE].</returns>
        private bool ProcessSseLine(string line, Dictionary<int, ToolCall> toolAcc, Action<StreamChunk> onChunk)
        {
            if (!line.StartsWith("data:")) return false;
            string data = line.Substring(5).Trim();
            if (data == "[DONE]") return true;
            if (data.Length == 0) return false;
            JObject json;
            try { json = JObject.Parse(data); } catch { return false; }
            EmitDelta(json, toolAcc, onChunk);
            return false;
        }

        internal static string TextOf(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return null;
            if (token.Type == JTokenType.String) return (string)token;
            if (token.Type == JTokenType.Array)
            {
                var sb = new StringBuilder();
                foreach (var part in (JArray)token)
                {
                    var t = part["text"] ?? part["content"];
                    if (t != null && t.Type == JTokenType.String) sb.Append((string)t);
                }
                return sb.Length > 0 ? sb.ToString() : null;
            }
            return token.ToString(Formatting.None);
        }

        private void ThrowIfErrorObject(JObject json)
        {
            var err = json["error"];
            if (err != null && err.Type != JTokenType.Null)
                throw new Exception(HttpError(200, ScrubSecrets(json.ToString(Formatting.None))));
        }

        /// <summary>Đọc usage mọi kiểu gateway: prompt/completion_tokens
        /// (OpenAI chat), input/output_tokens (Responses/một số gateway),
        /// cached_tokens trong prompt_tokens_details hoặc trực tiếp. Số âm/
        /// float/quá lớn đều clamp, không để cast (int?) ném giữa stream.</summary>
        public static UsageInfo ParseUsage(JToken usage)
        {
            if (usage == null || usage.Type != JTokenType.Object) return null;
            int prompt = UsageInt(usage["prompt_tokens"] ?? usage["input_tokens"]);
            int completion = UsageInt(usage["completion_tokens"] ?? usage["output_tokens"]);
            int cached = UsageInt(usage["cached_tokens"]);
            var details = usage["prompt_tokens_details"] ?? usage["input_tokens_details"];
            if (cached == 0 && details != null && details.Type == JTokenType.Object)
                cached = UsageInt(details["cached_tokens"]);
            return new UsageInfo
            {
                PromptTokens = prompt,
                CompletionTokens = completion,
                TotalTokens = UsageInt(usage["total_tokens"]),
                CachedTokens = Math.Min(cached, prompt)
            };
        }

        private static int UsageInt(JToken token)
        {
            if (token == null) return 0;
            try
            {
                double v = token.Value<double>();
                if (double.IsNaN(v) || v <= 0) return 0;
                return v >= int.MaxValue ? int.MaxValue : (int)v;
            }
            catch { return 0; }
        }

        private void EmitDelta(JObject json, Dictionary<int, ToolCall> toolAcc, Action<StreamChunk> onChunk)
        {
            ThrowIfErrorObject(json);
            var chunk = new StreamChunk();
            chunk.Usage = ParseUsage(json["usage"]);
            var choices = json["choices"] as JArray;
            if (choices != null && choices.Count > 0)
            {
                var delta = choices[0]["delta"] ?? choices[0]["message"];
                chunk.FinishReason = (string)choices[0]["finish_reason"];
                if (delta != null)
                {
                    chunk.Text = TextOf(delta["content"]);
                    chunk.Reasoning = TextOf(delta["reasoning_content"] ?? delta["reasoning"]);
                    var tcs = delta["tool_calls"] as JArray;
                    if (tcs != null)
                        foreach (var tc in tcs)
                        {
                            // Thiếu index: chunk tiếp nối thuộc call gần nhất, không tạo call ma
                            int idx = (int?)tc["index"] ?? (toolAcc.Count > 0 ? MaxKey(toolAcc) : 0);
                            ToolCall acc;
                            if (!toolAcc.TryGetValue(idx, out acc)) { acc = new ToolCall { ArgumentsJson = "" }; toolAcc[idx] = acc; }
                            if (tc["id"] != null && tc["id"].Type == JTokenType.String) acc.Id = (string)tc["id"];
                            var fn = tc["function"];
                            if (fn != null)
                            {
                                string nameFrag = TextOf(fn["name"]);
                                if (!string.IsNullOrEmpty(nameFrag))
                                {
                                    // Gateway lặp tên đầy đủ mỗi delta thì ghi đè, fragment thật mới cộng dồn
                                    if (string.IsNullOrEmpty(acc.Name) || nameFrag.StartsWith(acc.Name) || acc.Name.StartsWith(nameFrag))
                                        acc.Name = nameFrag.Length >= (acc.Name ?? "").Length ? nameFrag : acc.Name;
                                    else
                                        acc.Name += nameFrag;
                                }
                                var argsTok = fn["arguments"];
                                if (argsTok != null)
                                {
                                    acc.ArgumentsJson += argsTok.Type == JTokenType.String
                                        ? (string)argsTok : argsTok.ToString(Formatting.None);
                                    if (acc.ArgumentsJson.Length > 512 * 1024)
                                        throw new Exception("Tool-call arguments quá dài (>512KB) — model/gateway bất thường, đã dừng.");
                                }
                            }
                        }
                }
            }
            if (chunk.Text != null || chunk.Reasoning != null || chunk.Usage != null || chunk.FinishReason != null)
                onChunk(chunk);
        }

        private static int MaxKey(Dictionary<int, ToolCall> d)
        {
            int max = 0; foreach (var k in d.Keys) if (k > max) max = k; return max;
        }

        private void EmitJsonResponse(string body, Action<StreamChunk> onChunk)
        {
            JObject json;
            try { json = JObject.Parse(body); }
            catch { throw new Exception("Gateway trả JSON hỏng: " + ScrubSecrets(TruncateBody(body))); }
            ThrowIfErrorObject(json);
            var chunk = new StreamChunk();
            chunk.Usage = ParseUsage(json["usage"]);
            var choices = json["choices"] as JArray;
            if (choices != null && choices.Count > 0)
            {
                var msg = choices[0]["message"];
                chunk.FinishReason = (string)choices[0]["finish_reason"];
                if (msg != null)
                {
                    chunk.Text = TextOf(msg["content"]);
                    chunk.Reasoning = TextOf(msg["reasoning_content"] ?? msg["reasoning"]);
                    var tcs = msg["tool_calls"] as JArray;
                    if (tcs != null && tcs.Count > 0)
                    {
                        chunk.ToolCalls = new List<ToolCall>();
                        foreach (var tc in tcs)
                        {
                            var fn = tc["function"];
                            var argsTok = fn != null ? fn["arguments"] : null;
                            chunk.ToolCalls.Add(new ToolCall
                            {
                                Id = tc["id"] != null && tc["id"].Type == JTokenType.String ? (string)tc["id"] : null,
                                Name = fn != null ? TextOf(fn["name"]) : null,
                                ArgumentsJson = argsTok == null ? "{}"
                                    : argsTok.Type == JTokenType.String ? (string)argsTok
                                    : argsTok.ToString(Formatting.None)
                            });
                        }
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
