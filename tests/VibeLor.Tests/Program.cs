using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using VibeLor.Core;

class FakeHost : IHostServices
{
    public string WorkspaceRoot { get; set; }
    public string ActiveFilePath { get { return ""; } }
    public string SelectedText { get { return ""; } }
    public string SolutionName { get { return "Test.sln"; } }
    public void OpenFile(string path, int line) { }
    public string GetDiagnostics() { return "ok"; }
}

class Program
{
    static int _passed, _failed;
    static void Check(string name, bool condition, string detail = "")
    {
        if (condition) { _passed++; Console.WriteLine("PASS " + name); }
        else { _failed++; Console.WriteLine("FAIL " + name + " " + detail); }
    }

    static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "vibepilot-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // NormalizeBaseUrl
            Check("normalize-url", ApiClient.NormalizeBaseUrl("https://gw/v1/chat/completions") == "https://gw/v1");
            Check("normalize-models", ApiClient.NormalizeBaseUrl("https://gw/v1/models/") == "https://gw/v1");

            // Diff
            string diff = UnifiedDiff.Create("a.cs", "one\ntwo\nthree", "one\nTWO\nthree");
            Check("diff", diff.Contains("-two") && diff.Contains("+TWO"), diff);

            // Tools: create/edit/read/search/undo, path escape blocked
            var settings = new AiSettings(); settings.ApplyApprovalPreset(ApprovalMode.FullAuto);
            var host = new FakeHost { WorkspaceRoot = root };
            var tools = new ToolExecutor(settings, host, null);
            var create = tools.Execute(new ToolCall { Id = "1", Name = "create_file", ArgumentsJson = "{\"path\":\"src/Hello.cs\",\"content\":\"class Hello { string Name = \\\"old\\\"; }\"}" });
            Check("create-file", !create.IsError && File.Exists(Path.Combine(root, "src", "Hello.cs")), create.Output);
            var edit = tools.Execute(new ToolCall { Id = "2", Name = "edit_file", ArgumentsJson = "{\"path\":\"src/Hello.cs\",\"old_text\":\"\\\"old\\\"\",\"new_text\":\"\\\"new\\\"\"}" });
            Check("edit-file", !edit.IsError && File.ReadAllText(Path.Combine(root, "src", "Hello.cs")).Contains("new"), edit.Output);
            var read = tools.Execute(new ToolCall { Id = "3", Name = "read_file", ArgumentsJson = "{\"path\":\"src/Hello.cs\"}" });
            Check("read-file", read.Output.Contains("Hello"), read.Output);
            var search = tools.Execute(new ToolCall { Id = "4", Name = "search_text", ArgumentsJson = "{\"query\":\"Hello\",\"file_pattern\":\"*.cs\"}" });
            Check("search", search.Output.Contains("Hello.cs:1"), search.Output);
            var escape = tools.Execute(new ToolCall { Id = "5", Name = "read_file", ArgumentsJson = "{\"path\":\"../outside.txt\"}" });
            Check("path-escape-blocked", escape.IsError, escape.Output);
            var terminal = tools.Execute(new ToolCall { Id = "6", Name = "run_terminal", ArgumentsJson = "{\"command\":\"echo hello-agent\"}" });
            Check("terminal", terminal.Output.Contains("hello-agent"), terminal.Output);
            tools.UndoLastChange();
            Check("undo-edit", File.ReadAllText(Path.Combine(root, "src", "Hello.cs")).Contains("old"));
            var list = tools.Execute(new ToolCall { Id = "7", Name = "list_files", ArgumentsJson = "{}" });
            Check("list-files", list.Output.Contains("Hello.cs"), list.Output);

            // Approval Ask + reject
            var askSettings = new AiSettings { Approval = ApprovalMode.Ask };
            var askTools = new ToolExecutor(askSettings, host, new RejectAll());
            var rejected = askTools.Execute(new ToolCall { Id = "8", Name = "write_file", ArgumentsJson = "{\"path\":\"x.txt\",\"content\":\"y\"}" });
            Check("approval-reject", rejected.IsError && !File.Exists(Path.Combine(root, "x.txt")), rejected.Output);

            // ---- Auto-approve tick từng loại: tick loại nào tự làm loại đó,
            // không tick thì hỏi confirm trước từng thay đổi; không kênh hỏi = chặn ----
            var tick = new AiSettings { Approval = ApprovalMode.Custom, AutoApproveEditFile = true };
            var tickTools = new ToolExecutor(tick, host, new RejectAll());
            var tickEdit = tickTools.Execute(new ToolCall { Id = "t1", Name = "edit_file", ArgumentsJson = "{\"path\":\"src/Hello.cs\",\"old_text\":\"\\\"old\\\"\",\"new_text\":\"\\\"tick\\\"\"}" });
            Check("autoapprove-edit-ticked", !tickEdit.IsError, tickEdit.Output);
            var tickCreate = tickTools.Execute(new ToolCall { Id = "t2", Name = "create_file", ArgumentsJson = "{\"path\":\"nope.txt\",\"content\":\"x\"}" });
            Check("autoapprove-create-unticked-asks", tickCreate.IsError && !File.Exists(Path.Combine(root, "nope.txt")), tickCreate.Output);
            var tickTerm = tickTools.Execute(new ToolCall { Id = "t3", Name = "run_terminal", ArgumentsJson = "{\"command\":\"echo should-not-run\"}" });
            Check("autoapprove-terminal-unticked-asks", tickTerm.IsError && !tickTerm.Output.Contains("should-not-run"), tickTerm.Output);
            File.WriteAllText(Path.Combine(root, "del.txt"), "xoa");
            var tickDel = tickTools.Execute(new ToolCall { Id = "t4", Name = "delete_file", ArgumentsJson = "{\"path\":\"del.txt\"}" });
            Check("autoapprove-delete-unticked-asks", tickDel.IsError && File.Exists(Path.Combine(root, "del.txt")), tickDel.Output);
            tick.AutoApproveDeleteFile = true;
            var tickDel2 = tickTools.Execute(new ToolCall { Id = "t5", Name = "delete_file", ArgumentsJson = "{\"path\":\"del.txt\"}" });
            Check("autoapprove-delete-ticked", !tickDel2.IsError && !File.Exists(Path.Combine(root, "del.txt")), tickDel2.Output);
            var noHandler = new ToolExecutor(new AiSettings(), host, null);
            var blocked = noHandler.Execute(new ToolCall { Id = "t6", Name = "write_file", ArgumentsJson = "{\"path\":\"blocked.txt\",\"content\":\"x\"}" });
            Check("approval-no-handler-fail-closed", blocked.IsError && !File.Exists(Path.Combine(root, "blocked.txt")), blocked.Output);
            var preset = new AiSettings(); preset.ApplyApprovalPreset(ApprovalMode.AutoEdit);
            Check("preset-autoedit", preset.IsAutoApproved(ChangeKind.EditFile) && preset.IsAutoApproved(ChangeKind.CreateFile) &&
                !preset.IsAutoApproved(ChangeKind.DeleteFile) && !preset.IsAutoApproved(ChangeKind.Terminal) &&
                !preset.IsAutoApproved(ChangeKind.BuildTest));
            preset.ApplyApprovalPreset(ApprovalMode.Ask);
            Check("preset-ask-none", !preset.IsAutoApproved(ChangeKind.EditFile) && !preset.IsAutoApproved(ChangeKind.Terminal));

            // JSON tool-call fallback parsing
            var parsed = Agent.ParseJsonToolCall("```json\n{\"tool\":\"read_file\",\"args\":{\"path\":\"a.cs\"}}\n```");
            Check("json-toolcall", parsed != null && parsed.Name == "read_file");
            Check("json-toolcall-none", Agent.ParseJsonToolCall("chỉ là text") == null);

            // Skills select (mô hình Cline/Continue: core luôn có, tối đa 1 specialist, metadata catalog gọn)
            var selMatched = SkillLibrary.SelectWithMetadata("sửa lỗi exception null crash", "");
            Check("skill-core-always", selMatched.Core.Count == 1 && selMatched.Core[0].Id == "core");
            Check("skill-specialist-debug", selMatched.Specialist != null && selMatched.Specialist.Id == "debug",
                selMatched.Specialist != null ? selMatched.Specialist.Id : "null");

            var selMulti = SkillLibrary.Select("sửa lỗi exception C# WPF refactor test camera vision", "");
            Check("skill-max-one-specialist", selMulti.Count == 2 && selMulti[0].Id == "core",
                "count=" + selMulti.Count);

            var selNone = SkillLibrary.SelectWithMetadata("giải thích tổng quan giải pháp này", "");
            Check("skill-unmatched-core-only", selNone.Core.Count == 1 && selNone.Specialist == null,
                selNone.Specialist != null ? selNone.Specialist.Id : "none");
            Check("skill-catalog-metadata", selNone.Catalog.Count == 7 &&
                PromptBuilder.EstimateTokens(SkillLibrary.FormatCatalog(selNone)) <= 240,
                "tokens=" + PromptBuilder.EstimateTokens(SkillLibrary.FormatCatalog(selNone)));

            var selCsharp = SkillLibrary.SelectWithMetadata("nâng cấp giao diện WPF XAML trên VS2022 net48", "");
            Check("skill-match-csharp", selCsharp.Specialist != null && selCsharp.Specialist.Id == "csharp-vs2022");
            var selVision = SkillLibrary.SelectWithMetadata("tính mm/px camera opencv detection defect", "");
            Check("skill-match-vision", selVision.Specialist != null && selVision.Specialist.Id == "ai-vision");
            var selOnnx = SkillLibrary.SelectWithMetadata("tích hợp ONNX Runtime InferenceSession CUDA TensorRT letterbox NMS INT8", "");
            Check("skill-match-onnxruntime", selOnnx.Specialist != null && selOnnx.Specialist.Id == "ai-vision" &&
                selOnnx.Specialist.Body.Contains("InferenceSession") &&
                selOnnx.Specialist.Body.Contains("Microsoft.ML.OnnxRuntime.Gpu") &&
                selOnnx.Specialist.Body.Contains("DirectML") &&
                selOnnx.Specialist.Body.Contains("OpenVINO") &&
                selOnnx.Specialist.Body.Contains("calibration"),
                selOnnx.Specialist != null ? selOnnx.Specialist.Id : "null");
            var selOnnxNoAccent = SkillLibrary.SelectWithMetadata("toi uu model onnx bang directml openvino luong tu hoa", "");
            Check("skill-match-onnx-no-accent", selOnnxNoAccent.Specialist != null && selOnnxNoAccent.Specialist.Id == "ai-vision");
            var selVisionPro = SkillLibrary.SelectWithMetadata("tích hợp Cognex VisionPro QuickBuild CogToolBlock PatMax license", "");
            Check("skill-match-visionpro", selVisionPro.Specialist != null && selVisionPro.Specialist.Id == "visionpro" &&
                selVisionPro.Specialist.Body.Contains("CogJobManager") &&
                selVisionPro.Specialist.Body.Contains("RunStatus") &&
                selVisionPro.Specialist.Body.Contains("Shutdown") &&
                selVisionPro.Specialist.Body.Contains("SelectedSpaceName") &&
                selVisionPro.Specialist.Body.Contains("GetLicensedFeatures"),
                selVisionPro.Specialist != null ? selVisionPro.Specialist.Id : "null");
            var selVisionProOnly = SkillLibrary.SelectWithMetadata("VisionPro", "");
            Check("skill-match-visionpro-only", selVisionProOnly.Specialist != null && selVisionProOnly.Specialist.Id == "visionpro");
            var selUiWpf = SkillLibrary.SelectWithMetadata("thiết kế giao diện WPF MVVM layout theme DPI", "");
            Check("skill-match-ui-design-wpf", selUiWpf.Specialist != null && selUiWpf.Specialist.Id == "ui-design" &&
                selUiWpf.Specialist.Body.Contains("ResourceDictionary") &&
                selUiWpf.Specialist.Body.Contains("virtualization") &&
                selUiWpf.Specialist.Body.Contains("4.5:1"),
                selUiWpf.Specialist != null ? selUiWpf.Specialist.Id : "null");
            var selUiWinForms = SkillLibrary.SelectWithMetadata("design form WinForms DataGridView responsive", "");
            Check("skill-match-ui-design-winforms", selUiWinForms.Specialist != null && selUiWinForms.Specialist.Id == "ui-design" &&
                selUiWinForms.Specialist.Body.Contains("TableLayoutPanel") &&
                selUiWinForms.Specialist.Body.Contains("AutoScaleMode"));
            var selReview = SkillLibrary.SelectWithMetadata("review code và viết unit test", "");
            Check("skill-match-review", selReview.Specialist != null && selReview.Specialist.Id == "refactor-test-review");

            // System prompt không khớp specialist: có Core + metadata catalog, không nạp full specialist
            string sysGeneral = PromptBuilder.SystemPrompt(new AiSettings(), host, "giải thích tổng quan giải pháp này");
            Check("prompt-core-and-catalog-only",
                sysGeneral.Contains("=== CORE SKILL:") &&
                sysGeneral.Contains("DANH MỤC SKILL CHUYÊN MÔN") &&
                !sysGeneral.Contains("=== SPECIALIST SKILL:"));
            string sysDebug = PromptBuilder.SystemPrompt(new AiSettings(), host, "debug crash NullReferenceException");
            Check("prompt-loads-one-specialist",
                sysDebug.Contains("=== CORE SKILL:") &&
                sysDebug.Contains("=== SPECIALIST SKILL: Debug") &&
                sysDebug.Contains("-> ĐANG NẠP"));

            // Skill user tự thêm (có frontmatter và .md thường không frontmatter) + SeedBundledSkills
            string userSkillsDir = Path.Combine(root, "user-skills");
            Directory.CreateDirectory(userSkillsDir);
            File.WriteAllText(Path.Combine(userSkillsDir, "01-vibe-coding-a-z.md"), "# 01 — Vibe Coding A-Z cũ\nnội dung cũ");
            File.WriteAllText(Path.Combine(userSkillsDir, "custom-plc.md"),
                "---\nid: custom-plc\ntitle: PLC Modbus\ndescription: Giao tiếp PLC Modbus TCP\nkeywords: plc, modbus, siemens\n---\nLuôn kiểm tra timeout Modbus.");
            File.WriteAllText(Path.Combine(userSkillsDir, "sql-report.md"),
                "# Báo cáo SQL\nLuôn dùng parameterized query, không nối chuỗi SQL.");

            string repoSkills = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "skills"));
            if (Directory.Exists(repoSkills))
            {
                SkillLibrary.SeedBundledSkills(repoSkills, userSkillsDir);
                Check("seed-overwrites-and-cleans-legacy",
                    File.Exists(Path.Combine(userSkillsDir, "00-core.md")) &&
                    !File.Exists(Path.Combine(userSkillsDir, "01-vibe-coding-a-z.md")) &&
                    File.Exists(Path.Combine(userSkillsDir, "custom-plc.md")) &&
                    File.Exists(Path.Combine(userSkillsDir, "sql-report.md")));
                var bundledAll = SkillLibrary.LoadAll(repoSkills);
                var bundledCore = bundledAll.Find(x => x.Id == "core");
                int coreTokens = PromptBuilder.EstimateTokens(bundledCore.Body);
                bool specialistsWithinBudget = true;
                foreach (var sp in bundledAll)
                    if (!sp.AlwaysLoad && (PromptBuilder.EstimateTokens(sp.Body) < 350 || PromptBuilder.EstimateTokens(sp.Body) > 850))
                        specialistsWithinBudget = false;
                Check("bundled-skill-token-budget", coreTokens >= 550 && coreTokens <= 950 && specialistsWithinBudget,
                    "coreTokens=" + coreTokens);
                var bundledVision = bundledAll.Find(x => x.Id == "ai-vision");
                Check("bundled-ai-vision-onnx-knowledge", bundledVision != null &&
                    bundledVision.Body.Contains("InputMetadata") &&
                    bundledVision.Body.Contains("letterbox") &&
                    bundledVision.Body.Contains("NMS") &&
                    bundledVision.Body.Contains("OrtValue") &&
                    bundledVision.Body.Contains("_CUDA/_Tensorrt/_DML/_OpenVINO"));
                var bundledVisionPro = bundledAll.Find(x => x.Id == "visionpro");
                Check("bundled-visionpro-knowledge", bundledVisionPro != null &&
                    bundledVisionPro.Body.Contains("CogToolBlock") &&
                    bundledVisionPro.Body.Contains("CogSerializer.LoadObjectFromFile") &&
                    bundledVisionPro.Body.Contains("CogPMAlignTool") &&
                    bundledVisionPro.Body.Contains("CogFixtureTool") &&
                    bundledVisionPro.Body.Contains("CogAcqFifoTool") &&
                    bundledVisionPro.Body.Contains("Blue Locate"));
                var bundledUi = bundledAll.Find(x => x.Id == "ui-design");
                Check("bundled-ui-design-knowledge", bundledUi != null &&
                    bundledUi.Body.Contains("Grid") &&
                    bundledUi.Body.Contains("TableLayoutPanel") &&
                    bundledUi.Body.Contains("container recycling") &&
                    bundledUi.Body.Contains("AcceptButton") &&
                    bundledUi.Body.Contains("high-contrast"));
            }

            var selCustomFm = SkillLibrary.SelectWithMetadata("đọc thanh ghi modbus từ plc", userSkillsDir);
            Check("skill-user-frontmatter", selCustomFm.Specialist != null && selCustomFm.Specialist.Id == "custom-plc" &&
                selCustomFm.Specialist.Body.Contains("timeout Modbus"));
            var selCustomPlain = SkillLibrary.SelectWithMetadata("viết query sql lấy báo cáo tháng", userSkillsDir);
            Check("skill-user-plain-md", selCustomPlain.Specialist != null && selCustomPlain.Specialist.Id == "sql-report" &&
                selCustomPlain.Specialist.Body.Contains("parameterized"));

            // Storage settings roundtrip with protect
            string appDir = Path.Combine(root, "appdata");
            var storage = new Storage(appDir, s => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s)),
                s => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(s)));
            storage.SaveSettings(new AiSettings { BaseUrl = "https://gw/v1", ApiKey = "secret-key", Model = "qwen3.8-flash" });
            string raw = File.ReadAllText(Path.Combine(appDir, "settings.json"));
            Check("key-not-plain", !raw.Contains("secret-key"));
            var loaded = storage.LoadSettings();
            Check("settings-roundtrip", loaded.ApiKey == "secret-key" && loaded.Model == "qwen3.8-flash");
            // Hiện mặc định khi mở VS: mặc định bật, settings cũ thiếu field vẫn bật,
            // user bỏ tick (false) thì lưu/đọc lại giữ nguyên false.
            Check("show-on-startup-default", new AiSettings().ShowOnStartup && loaded.ShowOnStartup);
            File.WriteAllText(Path.Combine(appDir, "settings.json"), "{\"Model\":\"old\"}");
            Check("show-on-startup-old-settings", storage.LoadSettings().ShowOnStartup);
            storage.SaveSettings(new AiSettings { ShowOnStartup = false });
            Check("show-on-startup-off-roundtrip", storage.LoadSettings().ShowOnStartup == false);

            // Session roundtrip
            var history = new System.Collections.Generic.List<ChatMessage>
            {
                new ChatMessage("system", "sys"), new ChatMessage("user", "làm tính năng X")
            };
            string id = storage.SaveSession(null, history);
            Check("session", storage.LoadSession(id).Count == 2 && storage.ListSessions().Count == 1);

            // Tool definitions valid
            Check("tool-defs", ToolExecutor.ToolDefinitions().Count == 34); // 15 cũ + 19 tool git full (1.2.23)

            // ---- Candidate Base URL ----
            var cand = ApiClient.CandidateBaseUrls("https://gw.corp.local");
            Check("candidate-v1-compatible", cand.Count == 3 && cand[1] == "https://gw.corp.local/v1" &&
                cand[2] == "https://gw.corp.local/compatible-mode/v1", string.Join(",", cand));
            Check("candidate-versioned-single", ApiClient.CandidateBaseUrls("https://gw/v1").Count == 1);
            var candDs = ApiClient.CandidateBaseUrls("https://dashscope-intl.aliyuncs.com");
            Check("candidate-dashscope", candDs[1].EndsWith("/compatible-mode/v1"), string.Join(",", candDs));
            Check("candidate-compatible-mode", ApiClient.CandidateBaseUrls("https://gw/compatible-mode")[1] == "https://gw/compatible-mode/v1");
            Check("normalize-strip-userinfo", ApiClient.NormalizeBaseUrl("https://user:pass@gw/v1?key=abc") == "https://gw/v1");
            Check("presets", ApiClient.Presets.Exists(x => x.Id == "openrouter" && x.BaseUrl == "https://openrouter.ai/api/v1") &&
                ApiClient.Presets.Exists(x => x.Id == "openai") &&
                ApiClient.Presets.Exists(x => x.Id == "custom" && x.BaseUrl == "") &&
                ApiClient.Presets.Exists(x => x.BaseUrl.Contains("dashscope")));
            Check("handler-no-redirect", ApiClient.CreateHandler(new AiSettings()).AllowAutoRedirect == false);

            // ---- Mock: /models 404 ở URL trần -> /v1 OK, nhớ resolved ----
            var mockSettings = new AiSettings { BaseUrl = "https://gw.corp.local", ApiKey = "sk-secretkey123", Model = "qwen3.8-flash" };
            var mock = new MockHandler(req =>
                req.RequestUri.AbsolutePath == "/v1/models"
                    ? MockHandler.Json(200, "{\"data\":[{\"id\":\"qwen3.8-flash\"}]}")
                    : MockHandler.Json(404, "{\"error\":{\"message\":\"not found sk-secretkey123\"}}"));
            var client = new ApiClient(mockSettings, mock);
            var models = client.ListModelsAsync(CancellationToken.None).GetAwaiter().GetResult();
            Check("mock-models-fallback", models.Count == 1 && mock.Requests.Count == 2 &&
                mock.Requests[1].Contains("/v1/models"), string.Join(",", mock.Requests));
            Check("resolved-remembered", client.ResolvedBaseUrl == "https://gw.corp.local/v1" &&
                mockSettings.ResolvedBaseUrl == "https://gw.corp.local/v1");
            // Lần sau: resolved thử đầu tiên, 1 request là xong
            var mock2 = new MockHandler(req => MockHandler.Json(200, "{\"data\":[]}"));
            new ApiClient(mockSettings, mock2).ListModelsAsync(CancellationToken.None).GetAwaiter().GetResult();
            Check("resolved-first", mock2.Requests.Count == 1 && mock2.Requests[0].Contains("/v1/models"), string.Join(",", mock2.Requests));
            // Resolved origin khác (đổi gateway) bị bỏ qua
            var otherSettings = new AiSettings { BaseUrl = "https://other.local", ResolvedBaseUrl = "https://gw.corp.local/v1" };
            Check("resolved-other-origin-ignored", new ApiClient(otherSettings, mock2).OrderedCandidates()[0] == "https://other.local");

            // ---- List model chọn được: parse nhiều dạng gateway, lọc, ẩn non-chat ----
            var parsedModels = ApiClient.ParseModelIds(Newtonsoft.Json.Linq.JObject.Parse(
                "{\"data\":[{\"id\":\" qwen3.8-flash \"},{\"name\":\"gpt-x\"},{\"model\":\"claude-y\"}" +
                ",\"plain-model\",{\"id\":\"QWEN3.8-FLASH\"},{\"id\":\"\"}],\"models\":[{\"id\":\"extra-1\"}]}"));
            Check("parse-model-ids", parsedModels.Count == 5 && parsedModels[0] == "qwen3.8-flash" &&
                parsedModels.Contains("gpt-x") && parsedModels.Contains("plain-model") && parsedModels.Contains("extra-1"),
                string.Join(",", parsedModels));
            Check("filter-models", ApiClient.FilterModels(parsedModels, "QWEN").Count == 1 &&
                ApiClient.FilterModels(parsedModels, "").Count == parsedModels.Count &&
                ApiClient.FilterModels(null, "x").Count == 0);
            var chatOnly = ApiClient.FilterChatModels(
                new List<string> { "qwen3.8-flash", "text-embedding-3", "whisper-1", "dall-e-3" }, "whisper-1");
            Check("filter-chat-models", chatOnly.Count == 2 && chatOnly.Contains("qwen3.8-flash") &&
                chatOnly.Contains("whisper-1"), string.Join(",", chatOnly));
            Check("cached-models-default", new AiSettings().CachedModels.Count == 0 &&
                new AiSettings().CachedModelsBaseUrl == "");
            Check("slash-comment", PromptShortcuts.Expand("/comment đoạn này").Contains("chú thích") &&
                PromptShortcuts.Expand("/comment đoạn này").Contains("đoạn này"));
            Check("slash-fix", PromptShortcuts.Expand("/fix").Contains("sửa lỗi"));
            Check("slash-unknown-unchanged", PromptShortcuts.Expand("/khongco abc") == "/khongco abc" &&
                PromptShortcuts.Expand("hỏi thường") == "hỏi thường");
            Check("transient-errors", ApiClient.IsTransient(new Exception("HTTP 503: down")) &&
                ApiClient.IsTransient(new TimeoutException("x")) &&
                !ApiClient.IsTransient(new Exception("HTTP 401: bad key")));
            string big = new string('a', 5000) + "LOI-CUOI";
            string mid = ToolExecutor.TruncateMiddle(big, 1000);
            Check("truncate-middle-keeps-tail", mid.Length < 1200 && mid.Contains("LOI-CUOI") &&
                mid.Contains("tiết kiệm token"));
            Check("timeout-defaults", new AiSettings().FirstByteTimeoutSeconds == 120 &&
                new AiSettings().StreamIdleTimeoutSeconds == 120);

            // ---- Mock: chat 403 -> /v1 404 -> /compatible-mode/v1 stream OK ----
            var chatSettings = new AiSettings { BaseUrl = "https://gw2.local", ApiKey = "k", Model = "m" };
            var chatMock = new MockHandler(req =>
            {
                string path = req.RequestUri.AbsolutePath;
                if (path == "/compatible-mode/v1/chat/completions")
                    return MockHandler.Sse("data: {\"choices\":[{\"delta\":{\"content\":\"xin chào\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n");
                return MockHandler.Json(path.StartsWith("/v1") ? 404 : 403, "{\"error\":{\"message\":\"no\"}}");
            });
            string reply = "";
            new ApiClient(chatSettings, chatMock).StreamChatAsync(
                new List<ChatMessage> { new ChatMessage("user", "hi") }, null, 64,
                chunk => { if (chunk.Text != null) reply += chunk.Text; }, CancellationToken.None).GetAwaiter().GetResult();
            Check("mock-chat-candidate-fallback", reply == "xin chào" && chatMock.Requests.Count == 3 &&
                chatSettings.ResolvedBaseUrl == "https://gw2.local/compatible-mode/v1",
                reply + " " + string.Join(",", chatMock.Requests));

            // ---- Mock: redirect SSO không follow, lỗi scrub token trong Location ----
            var ssoMock = new MockHandler(req =>
            {
                var r = new HttpResponseMessage(HttpStatusCode.Redirect);
                r.Headers.Location = new Uri("https://sso.corp.local/login?ticket=ST-secret-ticket&code=abc123");
                return r;
            });
            string ssoError = "";
            try
            {
                new ApiClient(new AiSettings { BaseUrl = "https://gw.local/v1", ApiKey = "sk-secretkey123", Model = "m" }, ssoMock)
                    .ListModelsAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception ex) { ssoError = ex.Message; }
            Check("redirect-not-followed", ssoMock.Requests.Count == 1 && ssoError.Contains("không follow redirect"), ssoError);
            Check("redirect-scrubbed", !ssoError.Contains("ST-secret-ticket") && !ssoError.Contains("abc123"), ssoError);

            // ---- Scrub secret trong lỗi HTTP ----
            var scrubSettings = new AiSettings
            {
                BaseUrl = "https://gw.local/v1", ApiKey = "sk-secretkey123", Model = "m",
                ProxyMode = "manual", ProxyUrl = "http://proxyuser:proxypass@proxy.local:8080",
                ExtraHeadersJson = "{\"X-Gateway-Token\":\"header-secret-xyz\"}"
            };
            var scrubMock = new MockHandler(req => MockHandler.Json(401,
                "{\"error\":{\"message\":\"bad key sk-secretkey123 Bearer abcdefgh12345678 proxy proxypass header header-secret-xyz https://u:p@gw.local/?api_key=zzz999\"}}"));
            string scrubError = "";
            try { new ApiClient(scrubSettings, scrubMock).ListModelsAsync(CancellationToken.None).GetAwaiter().GetResult(); }
            catch (Exception ex) { scrubError = ex.Message; }
            Check("error-scrubbed", scrubError.Contains("HTTP 401") && !scrubError.Contains("sk-secretkey123") &&
                !scrubError.Contains("abcdefgh12345678") && !scrubError.Contains("proxypass") &&
                !scrubError.Contains("header-secret-xyz") && !scrubError.Contains("zzz999"), scrubError);

            // ---- Checkpoint: sửa + tạo + xóa rồi khôi phục toàn bộ ----
            var cpSettings = new AiSettings(); cpSettings.ApplyApprovalPreset(ApprovalMode.FullAuto);
            var cpTools = new ToolExecutor(cpSettings, host, null);
            File.WriteAllText(Path.Combine(root, "keep.txt"), "bản gốc");
            File.WriteAllText(Path.Combine(root, "gone.txt"), "sẽ bị xóa");
            cpTools.Checkpoints.Begin("test lượt sửa");
            cpTools.Execute(new ToolCall { Id = "c1", Name = "write_file", ArgumentsJson = "{\"path\":\"keep.txt\",\"content\":\"đã sửa\"}" });
            cpTools.Execute(new ToolCall { Id = "c2", Name = "create_file", ArgumentsJson = "{\"path\":\"new.txt\",\"content\":\"mới\"}" });
            cpTools.Execute(new ToolCall { Id = "c3", Name = "delete_file", ArgumentsJson = "{\"path\":\"gone.txt\"}" });
            Check("checkpoint-listed", cpTools.Checkpoints.List().Count >= 1 && cpTools.Checkpoints.List()[0].FileCount == 3);
            var restored = cpTools.Checkpoints.Restore();
            Check("checkpoint-restore", restored.Count == 3 &&
                File.ReadAllText(Path.Combine(root, "keep.txt")) == "bản gốc" &&
                !File.Exists(Path.Combine(root, "new.txt")) &&
                File.ReadAllText(Path.Combine(root, "gone.txt")) == "sẽ bị xóa");

            // ---- Rules: AGENTS.md + .vibelor/rules vào system prompt ----
            File.WriteAllText(Path.Combine(root, "AGENTS.md"), "LUẬT-ROOT: luôn build trước khi báo xong.");
            Directory.CreateDirectory(Path.Combine(root, ".vibelor", "rules"));
            File.WriteAllText(Path.Combine(root, ".vibelor", "rules", "style.md"), "LUẬT-STYLE: đặt tên tiếng Việt.");
            string rules = WorkspaceRules.Load(root, Path.Combine(root, "src", "Hello.cs"));
            Check("workspace-rules", rules.Contains("LUẬT-ROOT") && rules.Contains("LUẬT-STYLE"), rules);
            string sysPrompt = PromptBuilder.SystemPrompt(new AiSettings(), host, "làm tính năng");
            Check("rules-in-system-prompt", sysPrompt.Contains("LUẬT-ROOT"));

            // ---- Luật của tôi: thêm rule, bật/tắt từng rule ----
            var ruleSettings = new AiSettings
            {
                Rules = new System.Collections.Generic.List<UserRule>
                {
                    new UserRule { Title = "Chú thích", Content = "LUẬT-BẬT: luôn viết chú thích tiếng Việt.", Enabled = true },
                    new UserRule { Title = "Cấm đổi tên", Content = "LUẬT-TẮT: không đổi tên biến public.", Enabled = false },
                    new UserRule { Title = "", Content = "", Enabled = true }
                }
            };
            string sysRules = PromptBuilder.SystemPrompt(ruleSettings, host, "làm tính năng");
            Check("user-rule-on-applied", sysRules.Contains("LUẬT-BẬT") && sysRules.Contains("[Chú thích]"), sysRules);
            Check("user-rule-off-absent", !sysRules.Contains("LUẬT-TẮT") && !sysRules.Contains("Cấm đổi tên"));
            Check("user-rule-enabled-count", UserRules.EnabledCount(ruleSettings.Rules) == 1);
            // Bật lại rule đã tắt là lượt sau áp dụng ngay (prompt dựng lại mỗi lượt)
            ruleSettings.Rules[1].Enabled = true;
            Check("user-rule-reenabled", PromptBuilder.SystemPrompt(ruleSettings, host, "làm tính năng")
                .Contains("LUẬT-TẮT"));
            // Normalize: bỏ rỗng, cấp Id duy nhất, thiếu tiêu đề lấy dòng đầu
            var normalized = UserRules.Normalize(new System.Collections.Generic.List<UserRule>
            {
                new UserRule { Id = "x", Content = "Dòng đầu làm tiêu đề\ndòng hai", Enabled = true },
                new UserRule { Id = "x", Title = "Trùng id", Content = "nội dung", Enabled = true },
                null,
                new UserRule { Title = "  ", Content = "  ", Enabled = true }
            });
            Check("user-rule-normalize", normalized.Count == 2 &&
                normalized[0].Title == "Dòng đầu làm tiêu đề" &&
                normalized[0].Id != normalized[1].Id);
            // Tắt từng file luật dự án: AGENTS.md tắt thì mất, style.md vẫn nạp
            var discovered = WorkspaceRules.Discover(root, Path.Combine(root, "src", "Hello.cs"));
            Check("workspace-rules-discover", discovered.Exists(f => f.Key == "AGENTS.md") &&
                discovered.Exists(f => f.Key == ".vibelor/rules/style.md"));
            string rulesOff = WorkspaceRules.Load(root, Path.Combine(root, "src", "Hello.cs"),
                new System.Collections.Generic.List<string> { "AGENTS.md" });
            Check("workspace-rule-file-off", !rulesOff.Contains("LUẬT-ROOT") && rulesOff.Contains("LUẬT-STYLE"), rulesOff);
            var offSettings = new AiSettings
            {
                DisabledWorkspaceRules = new System.Collections.Generic.List<string> { ".vibelor/rules/style.md" }
            };
            string sysOff = PromptBuilder.SystemPrompt(offSettings, host, "làm tính năng");
            Check("workspace-rule-off-in-prompt", sysOff.Contains("LUẬT-ROOT") && !sysOff.Contains("LUẬT-STYLE"));
            // Lưu/đọc lại rule + trạng thái tắt file luật; Clone tách độc lập
            storage.SaveSettings(ruleSettings);
            var loadedRules = storage.LoadSettings();
            Check("user-rule-roundtrip", loadedRules.Rules.Count == 2 &&
                loadedRules.Rules[0].Enabled && loadedRules.Rules[1].Enabled &&
                loadedRules.Rules[0].Content.Contains("LUẬT-BẬT"));
            storage.SaveSettings(offSettings);
            Check("workspace-rule-off-roundtrip", storage.LoadSettings().DisabledWorkspaceRules
                .Contains(".vibelor/rules/style.md"));
            var cloned = ruleSettings.Clone();
            cloned.Rules[0].Enabled = false;
            cloned.DisabledWorkspaceRules.Add("AGENTS.md");
            Check("user-rule-clone-independent", ruleSettings.Rules[0].Enabled &&
                ruleSettings.DisabledWorkspaceRules.Count == 0);
            var copied = new AiSettings();
            copied.CopyFrom(ruleSettings);
            Check("user-rule-copyfrom", copied.Rules.Count == 3 && copied.Rules[0].Title == "Chú thích");

            // ---- @folder context ----
            Directory.CreateDirectory(Path.Combine(root, "mod", "bin"));
            File.WriteAllText(Path.Combine(root, "mod", "A.cs"), "class A { /* noi-dung-A */ }");
            File.WriteAllText(Path.Combine(root, "mod", "bin", "junk.cs"), "KHONG-DUOC-NAP");
            var agent = new Agent(new AiSettings(), host, null);
            string expanded = agent.ExpandMentions("xem @mod giúp tôi");
            Check("mention-folder", expanded.Contains("noi-dung-A") && expanded.Contains("mod/A.cs") &&
                !expanded.Contains("KHONG-DUOC-NAP"), expanded);
            string expandedFile = agent.ExpandMentions("xem @mod/A.cs");
            Check("mention-file-still-works", expandedFile.Contains("noi-dung-A"));

            // ---- 1.2.7: Plan/Chat không xuyên tool ghi/xóa/lệnh ----
            var planSettings = new AiSettings { Mode = AgentMode.Plan };
            planSettings.ApplyApprovalPreset(ApprovalMode.FullAuto);
            var planTools = new ToolExecutor(planSettings, host, null);
            var planWrite = planTools.Execute(new ToolCall { Id = "p1", Name = "write_file", ArgumentsJson = "{\"path\":\"plan-evil.txt\",\"content\":\"x\"}" });
            Check("plan-write-blocked", planWrite.IsError && !File.Exists(Path.Combine(root, "plan-evil.txt")), planWrite.Output);
            var chatSettings2 = new AiSettings { Mode = AgentMode.Chat };
            chatSettings2.ApplyApprovalPreset(ApprovalMode.FullAuto);
            var chatRead = new ToolExecutor(chatSettings2, host, null).Execute(
                new ToolCall { Id = "p2", Name = "read_file", ArgumentsJson = "{\"path\":\"mod/A.cs\"}" });
            Check("chat-tool-blocked", chatRead.IsError, chatRead.Output);

            // ---- build configuration injection bị chặn ----
            var injSettings = new AiSettings(); injSettings.ApplyApprovalPreset(ApprovalMode.FullAuto);
            var inj = new ToolExecutor(injSettings, host, null).Execute(new ToolCall
            { Id = "p3", Name = "build_solution", ArgumentsJson = "{\"configuration\":\"Release & echo PWNED\"}" });
            Check("build-config-injection-blocked", inj.IsError && inj.Output.Contains("configuration không hợp lệ"), inj.Output);

            // ---- file nhạy cảm không đọc/@mention ----
            File.WriteAllText(Path.Combine(root, ".env"), "SECRET=khong-duoc-lo");
            var sensSettings = new AiSettings(); sensSettings.ApplyApprovalPreset(ApprovalMode.FullAuto);
            var sens = new ToolExecutor(sensSettings, host, null).Execute(
                new ToolCall { Id = "p4", Name = "read_file", ArgumentsJson = "{\"path\":\".env\"}" });
            Check("read-env-blocked", sens.IsError && !sens.Output.Contains("khong-duoc-lo"), sens.Output);
            string mentionEnv = new Agent(new AiSettings(), host, null).ExpandMentions("xem @.env");
            Check("mention-env-blocked", !mentionEnv.Contains("khong-duoc-lo"), mentionEnv);

            // ---- 1.2.26: search/@folder/git-diff không rò file nhạy cảm ----
            var searchEnv = new ToolExecutor(sensSettings, host, null).Execute(
                new ToolCall { Id = "p4b", Name = "search_text", ArgumentsJson = "{\"query\":\"SECRET\"}" });
            Check("search-env-blocked", !searchEnv.Output.Contains("khong-duoc-lo"), searchEnv.Output);
            Directory.CreateDirectory(Path.Combine(root, "cfg"));
            File.WriteAllText(Path.Combine(root, "cfg", ".env"), "SECRET=khong-duoc-lo-2");
            File.WriteAllText(Path.Combine(root, "cfg", "ok.txt"), "noi-dung-ok");
            string mentionFolder = new Agent(new AiSettings(), host, null).ExpandMentions("xem @cfg");
            Check("mention-folder-env-blocked", mentionFolder.Contains("noi-dung-ok") &&
                !mentionFolder.Contains("khong-duoc-lo-2"), mentionFolder);
            string redacted = ToolExecutor.RedactSensitiveDiff(
                "diff --git a/.env b/.env\nindex 111..222 100644\n--- a/.env\n+++ b/.env\n@@ -1 +1 @@\n-SECRET=cu\n+SECRET=khong-duoc-lo\n" +
                "diff --git a/A.cs b/A.cs\n@@ -1 +1 @@\n-old\n+new\n");
            Check("git-diff-env-redacted", !redacted.Contains("khong-duoc-lo") &&
                redacted.Contains("+new") && redacted.Contains("diff --git a/.env"), redacted);

            // ---- 1.2.26: routing skill "anh" không nạp vision, CS0246 nạp debug ----
            var selAnh = SkillLibrary.SelectWithMetadata("Anh sửa giúp em hàm này cho gọn", "");
            Check("skill-anh-not-vision", selAnh.Specialist == null || selAnh.Specialist.Id != "ai-vision",
                selAnh.Specialist != null ? selAnh.Specialist.Id : "(none)");
            var selCs = SkillLibrary.SelectWithMetadata("CS0246 khi build", "");
            Check("skill-cs0246-debug", selCs.Specialist != null && selCs.Specialist.Id == "debug",
                selCs.Specialist != null ? selCs.Specialist.Id : "(none)");

            // ---- 1.2.26: emoji/icon màu không thành ô vuông ----
            string disp = DisplayText.Sanitize("Xong ✅ lỗi ❌ cảnh báo ⚠️ chạy ▶ dừng ■ lửa \uD83D\uDD25 tiếng Việt giữ nguyên");
            Check("display-emoji-sanitized", disp.Contains("[OK]") && disp.Contains("[X]") &&
                disp.Contains("tiếng Việt giữ nguyên") && !disp.Contains("✅") && !disp.Contains("▶"), disp);

            // ---- 1.2.27: .git nội bộ không đọc/ghi, push delete+branch chặn, queue requeue ----
            Directory.CreateDirectory(Path.Combine(root, ".git", "hooks"));
            File.WriteAllText(Path.Combine(root, ".git", "config"), "url = https://token@x");
            var protTools = new ToolExecutor(sensSettings, host, null);
            var readGit = protTools.Execute(new ToolCall { Id = "p4c", Name = "read_file",
                ArgumentsJson = "{\"path\":\".git/config\"}" });
            Check("read-git-config-blocked", readGit.IsError && !readGit.Output.Contains("token@"), readGit.Output);
            var writeHook = protTools.Execute(new ToolCall { Id = "p4d", Name = "create_file",
                ArgumentsJson = "{\"path\":\".git/hooks/pre-commit\",\"content\":\"evil\"}" });
            Check("write-git-hook-blocked", writeHook.IsError &&
                !File.Exists(Path.Combine(root, ".git", "hooks", "pre-commit")), writeHook.Output);
            var qFront = new PromptQueue();
            qFront.Enqueue("mot"); qFront.Enqueue("hai");
            QueuedPrompt dq; qFront.TryDequeueNext(out dq);
            Check("queue-requeue-front", qFront.RequeueFront(dq.Text) && qFront.Items[0].Text == "mot" && qFront.Count == 2);

            // ---- edit giữ CRLF + BOM ----
            string crlfPath = Path.Combine(root, "crlf.txt");
            File.WriteAllBytes(crlfPath, new byte[] { 0xEF, 0xBB, 0xBF }
                .Concat(Encoding.UTF8.GetBytes("dong mot\r\ndong hai\r\n")).ToArray());
            var crlfSettings = new AiSettings(); crlfSettings.ApplyApprovalPreset(ApprovalMode.FullAuto);
            var crlfTools = new ToolExecutor(crlfSettings, host, null);
            var crlfEdit = crlfTools.Execute(new ToolCall { Id = "p5", Name = "edit_file",
                ArgumentsJson = "{\"path\":\"crlf.txt\",\"old_text\":\"dong hai\",\"new_text\":\"dong 2\"}" });
            byte[] crlfBytes = File.ReadAllBytes(crlfPath);
            Check("edit-preserves-crlf-bom", !crlfEdit.IsError && crlfBytes[0] == 0xEF &&
                Encoding.UTF8.GetString(crlfBytes).Contains("dong 2\r\n"), crlfEdit.Output);

            // ---- checkpoint lượt chỉ-đọc không prune/xóa checkpoint cũ ----
            int cpBefore = cpTools.Checkpoints.List().Count;
            cpTools.Checkpoints.Begin("lượt chỉ đọc");
            Check("checkpoint-readonly-no-prune", cpTools.Checkpoints.List().Count == cpBefore);

            // ---- storage: proxy/header không plaintext, session id traversal chặn ----
            string appDir2 = Path.Combine(root, "appdata2");
            var storage2 = new Storage(appDir2,
                s => Convert.ToBase64String(Encoding.UTF8.GetBytes("enc:" + s)),
                s => Encoding.UTF8.GetString(Convert.FromBase64String(s)).Substring(4));
            storage2.SaveSettings(new AiSettings
            {
                ApiKey = "key-bi-mat", ProxyUrl = "http://user:proxy-bi-mat@127.0.0.1:8080",
                ExtraHeadersJson = "{\"X-Token\":\"header-bi-mat\"}"
            });
            string settingsRaw = File.ReadAllText(Path.Combine(appDir2, "settings.json"));
            Check("storage-secrets-not-plaintext", !settingsRaw.Contains("key-bi-mat") &&
                !settingsRaw.Contains("proxy-bi-mat") && !settingsRaw.Contains("header-bi-mat"), settingsRaw);
            var roundtrip = storage2.LoadSettings();
            Check("storage-secrets-roundtrip", roundtrip.ApiKey == "key-bi-mat" &&
                roundtrip.ProxyUrl.Contains("proxy-bi-mat") && roundtrip.ExtraHeadersJson.Contains("header-bi-mat"));
            bool traversalBlocked = false;
            try { storage2.LoadSession("../settings"); } catch { traversalBlocked = true; }
            Check("session-id-traversal-blocked", traversalBlocked);

            // ---- SSE error object + JSON content-type sai không nuốt im lặng ----
            var sseErrMock = new MockHandler(req => MockHandler.Sse(
                "data: {\"error\":{\"message\":\"gateway loi that\"}}\n\n"));
            string sseErr = "";
            try
            {
                new ApiClient(new AiSettings { BaseUrl = "https://gw.local/v1", Model = "m" }, sseErrMock)
                    .StreamChatAsync(new List<ChatMessage> { new ChatMessage("user", "hi") }, null, 64, c => { }, CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            catch (Exception ex) { sseErr = ex.Message; }
            Check("sse-error-surfaced", sseErr.Contains("gateway loi that"), sseErr);

            var plainJsonMock = new MockHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"choices\":[{\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"chao tu gateway\"}]},\"finish_reason\":\"stop\"}]}",
                    Encoding.UTF8, "text/plain")
            });
            string plainText = "";
            new ApiClient(new AiSettings { BaseUrl = "https://gw.local/v1", Model = "m" }, plainJsonMock)
                .StreamChatAsync(new List<ChatMessage> { new ChatMessage("user", "hi") }, null, 64,
                    c => { if (c.Text != null) plainText += c.Text; }, CancellationToken.None)
                .GetAwaiter().GetResult();
            Check("json-textplain-content-parts", plainText.Contains("chao tu gateway"), plainText);

            // ---- skill keyword không dấu / latest không khớp test ----
            Check("skill-keyword-diacritic", SkillLibrary.NormalizeForMatch("Sửa Lỗi") == "sua loi");
            var latestSel = SkillLibrary.SelectWithMetadata("cập nhật latest version", "");
            Check("skill-latest-not-test", latestSel.Specialist == null ||
                !latestSel.Specialist.Id.Contains("test"), latestSel.Specialist != null ? latestSel.Specialist.Id : "none");
            // ---- 1.2.13: ask_user_options — AI gợi ý list phương án, user chọn rồi thực thi ----
            var fakeChoice = new FakeChoice { Index = 1 };
            var choiceTools = new ToolExecutor(new AiSettings(), host, null, fakeChoice);
            var picked = choiceTools.Execute(new ToolCall { Id = "c1", Name = "ask_user_options",
                ArgumentsJson = "{\"question\":\"Sửa lỗi này theo hướng nào?\",\"options\":[{\"label\":\"Sửa tối thiểu (khuyến nghị)\",\"description\":\"Ít rủi ro\"},{\"label\":\"Refactor toàn bộ\",\"description\":\"Sạch nhưng lâu\"}]}" });
            Check("choice-picked", !picked.IsError && picked.Output.Contains("Refactor toàn bộ") &&
                picked.Output.Contains("Thực thi"), picked.Output);
            Check("choice-handler-got-options", fakeChoice.LastOptions != null &&
                fakeChoice.LastOptions.Count == 2 && fakeChoice.LastQuestion.Contains("hướng nào"));
            // Model yếu gửi options dạng chuỗi vẫn chạy
            fakeChoice.Index = 0;
            var pickedStr = choiceTools.Execute(new ToolCall { Id = "c2", Name = "ask_user_options",
                ArgumentsJson = "{\"question\":\"Chọn?\",\"options\":[\"Cách A\",\"Cách B\",\"Cách A\"]}" });
            Check("choice-string-options-dedupe", !pickedStr.IsError && pickedStr.Output.Contains("Cách A") &&
                fakeChoice.LastOptions.Count == 2, pickedStr.Output);
            // Hủy chọn: agent phải dừng, không tự thực thi
            fakeChoice.Index = -1;
            var cancelled = choiceTools.Execute(new ToolCall { Id = "c3", Name = "ask_user_options",
                ArgumentsJson = "{\"question\":\"Chọn?\",\"options\":[\"A\",\"B\"]}" });
            Check("choice-cancelled-stops", !cancelled.IsError && cancelled.Output.Contains("DỪNG LẠI"), cancelled.Output);
            // Ít hơn 2 phương án: lỗi rõ để model gọi lại đúng
            var tooFew = choiceTools.Execute(new ToolCall { Id = "c4", Name = "ask_user_options",
                ArgumentsJson = "{\"question\":\"Chọn?\",\"options\":[\"Chỉ một\"]}" });
            Check("choice-too-few-error", tooFew.IsError && tooFew.Output.Contains("ít nhất 2"), tooFew.Output);
            // Không kênh hỏi: không kẹt vòng lặp, model tự chọn + nêu giả định
            var noChoiceResult = new ToolExecutor(new AiSettings(), host, null).Execute(
                new ToolCall { Id = "c5", Name = "ask_user_options",
                    ArgumentsJson = "{\"question\":\"Chọn?\",\"options\":[\"A\",\"B\"]}" });
            Check("choice-no-handler-graceful", !noChoiceResult.IsError &&
                noChoiceResult.Output.Contains("Không có kênh hỏi"), noChoiceResult.Output);
            // Plan được hỏi chốt hướng; Chat không chạy tool nào kể cả hỏi phương án
            fakeChoice.Index = 0;
            var planChoice = new ToolExecutor(new AiSettings { Mode = AgentMode.Plan }, host, null, fakeChoice)
                .Execute(new ToolCall { Id = "c6", Name = "ask_user_options",
                    ArgumentsJson = "{\"question\":\"Chốt hướng?\",\"options\":[\"A\",\"B\"]}" });
            Check("choice-plan-allowed", !planChoice.IsError && planChoice.Output.Contains("đã chọn"), planChoice.Output);
            var chatChoice = new ToolExecutor(new AiSettings { Mode = AgentMode.Chat }, host, null, fakeChoice)
                .Execute(new ToolCall { Id = "c7", Name = "ask_user_options",
                    ArgumentsJson = "{\"question\":\"Chốt?\",\"options\":[\"A\",\"B\"]}" });
            Check("choice-chat-blocked", chatChoice.IsError, chatChoice.Output);
            // Tool có mặt trong danh sách quảng bá cho model
            bool advertised = false;
            foreach (var t in ToolExecutor.ToolDefinitions())
                if ((string)t["function"]["name"] == "ask_user_options") advertised = true;
            Check("choice-tool-advertised", advertised);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
            // Cài đặt sửa giữa lượt chạy: draft/clone không đụng settings đang chạy,
            // chỉ khi CopyFrom (lượt kết thúc) mới áp — Cài đặt/Lịch sử không khóa khi xử lý
            var liveSettings = new AiSettings { BaseUrl = "https://gw-old/v1", Model = "model-cu" };
            liveSettings.CachedModels.Add("model-cu");
            var draftSettings = liveSettings.Clone();
            draftSettings.BaseUrl = "https://gw-new/v1";
            draftSettings.Model = "model-moi";
            draftSettings.CachedModels.Add("model-moi");
            Check("settings-draft-isolated", liveSettings.Model == "model-cu" &&
                liveSettings.BaseUrl == "https://gw-old/v1" && liveSettings.CachedModels.Count == 1);
            liveSettings.CopyFrom(draftSettings);
            Check("settings-pending-applied", liveSettings.Model == "model-moi" &&
                liveSettings.BaseUrl == "https://gw-new/v1" && liveSettings.CachedModels.Count == 2);
            draftSettings.CachedModels.Add("them-sau");
            Check("settings-copyfrom-detached", liveSettings.CachedModels.Count == 2);

            // Hàng đợi tin nhắn: FIFO, sửa/xóa/đẩy lên đầu, tạm dừng sau Dừng/lỗi
            var queue = new PromptQueue();
            var q1 = queue.Enqueue("  việc một  ");
            var qRequeue = queue.Enqueue("việc hai\ndòng phụ");
            var q3 = queue.Enqueue("việc ba");
            Check("queue-enqueue-trim", queue.Count == 3 && q1.Text == "việc một");
            Check("queue-enqueue-empty-null", queue.Enqueue("   ") == null && queue.Count == 3);
            QueuedPrompt next;
            Check("queue-fifo", queue.TryDequeueNext(out next) && next.Id == q1.Id && queue.Count == 2);
            queue.Enqueue("việc bốn");
            Check("queue-move-to-front", queue.MoveToFront(q3.Id) && queue.Items[0].Id == q3.Id &&
                queue.Items[1].Id == qRequeue.Id);
            // Sửa giữ nguyên vị trí; đang sửa mục đầu thì giữ lại không tự chạy
            Check("queue-edit-begin", queue.BeginEdit(q3.Id) == "việc ba" && queue.IsHeadHeldForEdit);
            Check("queue-head-held-while-editing", !queue.TryDequeueNext(out next) && queue.Count == 3);
            Check("queue-edit-commit-keeps-place", queue.CommitEdit("việc ba đã sửa") &&
                queue.Items[0].Text == "việc ba đã sửa" && queue.EditingId == null);
            // Sửa mục phía sau không chặn mục đầu
            queue.BeginEdit(qRequeue.Id);
            Check("queue-edit-nonhead-not-blocking", queue.TryDequeueNext(out next) && next.Text == "việc ba đã sửa");
            queue.CancelEdit();
            Check("queue-edit-cancel", queue.EditingId == null && queue.Find(qRequeue.Id).Text.Contains("việc hai"));
            // Sửa thành rỗng = xóa mục
            queue.BeginEdit(qRequeue.Id);
            Check("queue-edit-empty-removes", queue.CommitEdit("  ") && queue.Find(qRequeue.Id) == null);
            // Tạm dừng: không tự chạy tiếp, Tiếp tục mới chạy
            queue.Pause("đã bấm Dừng");
            Check("queue-paused-blocks", queue.IsPaused && !queue.TryDequeueNext(out next));
            queue.Resume();
            Check("queue-resume-runs", !queue.IsPaused && queue.TryDequeueNext(out next));
            // Xóa mục đang sửa thoát trạng thái sửa; xóa hết thì hết tạm dừng
            var qx = queue.Enqueue("sẽ xóa");
            queue.BeginEdit(qx.Id);
            queue.Pause("lỗi");
            Check("queue-remove-editing", queue.Remove(qx.Id) && queue.EditingId == null &&
                queue.Count == 0 && !queue.IsPaused);
            // Giới hạn 10 mục
            var full = new PromptQueue();
            for (int i = 0; i < PromptQueue.MaxItems; i++) full.Enqueue("mục " + i);
            Check("queue-full", full.IsFull && full.Enqueue("thừa") == null && full.Count == PromptQueue.MaxItems);
            full.Clear();
            Check("queue-clear", full.Count == 0 && !full.IsPaused && full.EditingId == null);
            // Preview chỉ dòng đầu + đếm dòng còn lại
            int extra;
            string preview = PromptQueue.FirstLinePreview("\n  Dòng đầu tiên  \ndòng hai\n\ndòng ba", 90, out extra);
            Check("queue-preview-first-line", preview == "Dòng đầu tiên" && extra == 2, preview);
            string longPreview = PromptQueue.FirstLinePreview(new string('a', 200), 90, out extra);
            Check("queue-preview-truncated", longPreview.Length == 90 && longPreview.EndsWith("…") && extra == 0);

            // ---- % context: theo lượt gọi gần nhất, KHÔNG theo tổng phiên ----
            // Tái hiện lỗi 306% context (user báo 30/12/2026): agent chạy 10
            // bước, mỗi bước prompt 76.500 token trên context 250.000 — tổng
            // phiên 765.000 = 306% context, nhưng mức chiếm context thật của
            // lượt gần nhất chỉ ~31%.
            var usageAgent = new Agent(new AiSettings(), new FakeHost { WorkspaceRoot = root }, null);
            for (int i = 0; i < 10; i++)
            {
                usageAgent.BeginUsageRequest();
                usageAgent.RecordUsage(new UsageInfo { PromptTokens = 76000, CompletionTokens = 500, TotalTokens = 76500 });
            }
            Check("usage-total-accumulates-session", usageAgent.TotalUsage.EffectiveTotalTokens == 765000,
                "total=" + usageAgent.TotalUsage.EffectiveTotalTokens);
            Check("usage-context-percent-last-request-only",
                Math.Abs(usageAgent.LastUsage.ContextPercent(250000) - 30.6) < 0.01 &&
                usageAgent.LastUsage.ContextPercent(250000) < 100,
                "pct=" + usageAgent.LastUsage.ContextPercent(250000));
            // Gateway gửi usage lặp nhiều chunk trong cùng một stream (snapshot
            // tích lũy của request): chỉ tính một lần theo snapshot cuối.
            usageAgent.BeginUsageRequest();
            usageAgent.RecordUsage(new UsageInfo { PromptTokens = 80000, CompletionTokens = 100, TotalTokens = 80100 });
            usageAgent.RecordUsage(new UsageInfo { PromptTokens = 80000, CompletionTokens = 900, TotalTokens = 80900 });
            usageAgent.RecordUsage(new UsageInfo { PromptTokens = 80000, CompletionTokens = 900, TotalTokens = 80900 });
            Check("usage-repeated-chunks-not-double-counted",
                usageAgent.TotalUsage.EffectiveTotalTokens == 765000 + 80900 &&
                usageAgent.LastUsage.EffectiveTotalTokens == 80900,
                "total=" + usageAgent.TotalUsage.EffectiveTotalTokens);
            // Gateway thiếu total_tokens: tự cộng vào+ra.
            var noTotal = new UsageInfo { PromptTokens = 1000, CompletionTokens = 250, TotalTokens = 0 };
            Check("usage-effective-total-fallback", noTotal.EffectiveTotalTokens == 1250 &&
                Math.Abs(noTotal.ContextPercent(10000) - 12.5) < 0.01);
            usageAgent.Reset();
            Check("usage-reset-clears-total-and-last", usageAgent.TotalUsage.EffectiveTotalTokens == 0 &&
                usageAgent.LastUsage.EffectiveTotalTokens == 0);

            // Snapshot giảm giữa stream không trừ ngược tổng phiên; delta chỉ phần tăng.
            var deltaAgent = new Agent(new AiSettings(), new FakeHost { WorkspaceRoot = root }, null);
            deltaAgent.BeginUsageRequest();
            var d1 = deltaAgent.RecordUsage(new UsageInfo { PromptTokens = 1000, CompletionTokens = 100, TotalTokens = 1100, CachedTokens = 400 });
            var d2 = deltaAgent.RecordUsage(new UsageInfo { PromptTokens = 900, CompletionTokens = 50, TotalTokens = 950, CachedTokens = 300 });
            Check("usage-snapshot-decrease-no-subtract",
                d1.EffectiveTotalTokens == 1100 && d2.EffectiveTotalTokens == 0 &&
                deltaAgent.TotalUsage.EffectiveTotalTokens == 1100 &&
                deltaAgent.TotalUsage.CachedTokens == 400 &&
                deltaAgent.RequestsWithUsage == 1,
                "total=" + deltaAgent.TotalUsage.EffectiveTotalTokens);
            // ParseUsage: input/output_tokens + cached trong details, số âm/float clamp.
            var parsedUsage = ApiClient.ParseUsage(Newtonsoft.Json.Linq.JObject.Parse(
                "{\"input_tokens\":2000,\"output_tokens\":300,\"input_tokens_details\":{\"cached_tokens\":1500}}"));
            Check("usage-parse-input-output-cached",
                parsedUsage.PromptTokens == 2000 && parsedUsage.CompletionTokens == 300 &&
                parsedUsage.EffectiveTotalTokens == 2300 && parsedUsage.CachedTokens == 1500);
            var parsedNeg = ApiClient.ParseUsage(Newtonsoft.Json.Linq.JObject.Parse(
                "{\"prompt_tokens\":-5,\"completion_tokens\":10.9}"));
            Check("usage-parse-negative-clamped",
                parsedNeg.PromptTokens == 0 && parsedNeg.CompletionTokens == 10);
            // Ngân sách lịch sử: 250k -> 150k (60%); max output quá lớn bị kẹp nửa context.
            var budgetSettings = new AiSettings { ContextWindow = 250000, MaxOutputTokens = 16384 };
            Check("history-budget-250k-is-150k",
                budgetSettings.HistoryBudgetTokens == 150000 &&
                budgetSettings.EffectiveMaxOutputTokens == 16384,
                "budget=" + budgetSettings.HistoryBudgetTokens);
            var smallCtx = new AiSettings { ContextWindow = 8000, MaxOutputTokens = 65536 };
            Check("effective-max-output-clamped-half-context",
                smallCtx.EffectiveMaxOutputTokens == 4000 && smallCtx.HistoryBudgetTokens >= 2000,
                "eff=" + smallCtx.EffectiveMaxOutputTokens + " budget=" + smallCtx.HistoryBudgetTokens);
            // Thống kê bền vững: cộng delta theo ngày/model, đọc lại từ đĩa, reset.
            string statsDir = Path.Combine(Path.GetTempPath(), "vibelor-stats-" + Guid.NewGuid().ToString("N"));
            var statsStorage = new Storage(statsDir);
            statsStorage.RecordTokenUsage("qwen-test",
                new UsageInfo { PromptTokens = 1000, CompletionTokens = 200, TotalTokens = 1200, CachedTokens = 500 }, true);
            var stats2 = statsStorage.RecordTokenUsage("qwen-test",
                new UsageInfo { PromptTokens = 0, CompletionTokens = 100, TotalTokens = 100 }, false);
            var statsReloaded = new Storage(statsDir).LoadTokenStats();
            Check("token-stats-persist-day-model",
                stats2.Total.TotalTokens == 1300 && stats2.Total.Requests == 1 &&
                statsReloaded.Total.PromptTokens == 1000 &&
                statsReloaded.Total.CachedTokens == 500 &&
                statsReloaded.Day(DateTime.Now).TotalTokens == 1300 &&
                statsReloaded.LastDays(7, DateTime.Now).TotalTokens == 1300 &&
                statsReloaded.ByModel["qwen-test"].TotalTokens == 1300,
                "total=" + statsReloaded.Total.TotalTokens);
            var statsReset = statsStorage.ResetTokenStats();
            Check("token-stats-reset", statsReset.Total.TotalTokens == 0 &&
                new Storage(statsDir).LoadTokenStats().Total.TotalTokens == 0);

            // ---- Full git qua duyệt: repo tạm + remote bare thật ----
            string gitRoot = Path.Combine(Path.GetTempPath(), "vibelor-git-" + Guid.NewGuid().ToString("N"));
            string repoA = Path.Combine(gitRoot, "repoA");
            string bare = Path.Combine(gitRoot, "remote.git");
            Directory.CreateDirectory(repoA);
            RunTestProcess("git", "init --bare -b main \"" + bare + "\"", gitRoot);
            var gitHostA = new FakeHost { WorkspaceRoot = repoA };
            var approveAll = new ApproveAll();
            var gitA = new ToolExecutor(new AiSettings { Approval = ApprovalMode.Ask }, gitHostA, approveAll);
            Func<string, string, ToolResult> ga = (name, json) =>
                gitA.Execute(new ToolCall { Id = name, Name = name, ArgumentsJson = json });
            Check("git-init", !ga("git_init", "{\"branch\":\"main\"}").IsError);
            RunTestProcess("git", "config user.email test@vibelor.local", repoA);
            RunTestProcess("git", "config user.name VibeLorTest", repoA);
            File.WriteAllText(Path.Combine(repoA, "a.txt"), "one\n");
            Check("git-add", !ga("git_add", "{\"paths\":[\"a.txt\"]}").IsError);
            var commit1 = ga("git_commit", "{\"message\":\"commit one\"}");
            Check("git-commit", !commit1.IsError && commit1.Output.Contains("commit one"), commit1.Output);
            Check("git-branch-create-switch", !ga("git_branch",
                "{\"action\":\"create\",\"name\":\"feature\",\"switch\":true}").IsError);
            File.WriteAllText(Path.Combine(repoA, "a.txt"), "one\nfeature\n");
            ga("git_add", "{\"all\":true}");
            ga("git_commit", "{\"message\":\"feature change\"}");
            Check("git-branch-switch", !ga("git_branch",
                "{\"action\":\"switch\",\"name\":\"main\"}").IsError);
            var merge = ga("git_merge", "{\"ref\":\"feature\"}");
            Check("git-merge", !merge.IsError && File.ReadAllText(Path.Combine(repoA, "a.txt")).Contains("feature"), merge.Output);
            Check("git-remote-add", !ga("git_remote",
                "{\"action\":\"add\",\"name\":\"origin\",\"url\":\"" + bare.Replace("\\", "\\\\") + "\"}").IsError);
            var push = ga("git_push", "{\"remote\":\"origin\",\"branch\":\"main\",\"set_upstream\":true}");
            Check("git-push", !push.IsError, push.Output);
            Check("git-tag", !ga("git_tag", "{\"action\":\"create\",\"name\":\"v1\"}").IsError &&
                !ga("git_push", "{\"tags\":true}").IsError);
            var gitLog = ga("git_log", "{\"max_count\":5}");
            Check("git-log", !gitLog.IsError && gitLog.Output.Contains("feature change"), gitLog.Output);
            Check("git-status-clean", ga("git_status", "{}").Output.Contains("sạch"));
            Check("git-approval-asked", approveAll.Count >= 8, "count=" + approveAll.Count);

            // Clone repo B, A đẩy commit mới, B pull code mới nhất
            var cloneTools = new ToolExecutor(new AiSettings { Approval = ApprovalMode.Ask },
                new FakeHost { WorkspaceRoot = gitRoot }, new ApproveAll());
            var clone = cloneTools.Execute(new ToolCall { Id = "clone", Name = "git_clone",
                ArgumentsJson = "{\"url\":\"" + bare.Replace("\\", "\\\\") + "\",\"directory\":\"repoB\"}" });
            Check("git-clone", !clone.IsError && File.Exists(Path.Combine(gitRoot, "repoB", "a.txt")), clone.Output);
            string repoB = Path.Combine(gitRoot, "repoB");
            RunTestProcess("git", "config user.email test@vibelor.local", repoB);
            RunTestProcess("git", "config user.name VibeLorTest", repoB);
            var gitB = new ToolExecutor(new AiSettings { Approval = ApprovalMode.Ask },
                new FakeHost { WorkspaceRoot = repoB }, new ApproveAll());
            Func<string, string, ToolResult> gb = (name, json) =>
                gitB.Execute(new ToolCall { Id = name, Name = name, ArgumentsJson = json });
            File.WriteAllText(Path.Combine(repoA, "a.txt"), "one\nfeature\nnewest\n");
            ga("git_add", "{\"all\":true}"); ga("git_commit", "{\"message\":\"newest\"}"); ga("git_push", "{}");
            var pull = gb("git_pull", "{}");
            Check("git-pull-latest", !pull.IsError &&
                File.ReadAllText(Path.Combine(repoB, "a.txt")).Contains("newest"), pull.Output);
            Check("git-fetch", !gb("git_fetch", "{}").IsError);

            // Conflict: hai bên sửa cùng dòng, pull merge phải báo conflict, abort khôi phục
            File.WriteAllText(Path.Combine(repoA, "a.txt"), "A-side\nfeature\nnewest\n");
            ga("git_add", "{\"all\":true}"); ga("git_commit", "{\"message\":\"A side\"}"); ga("git_push", "{}");
            File.WriteAllText(Path.Combine(repoB, "a.txt"), "B-side\nfeature\nnewest\n");
            gb("git_add", "{\"all\":true}"); gb("git_commit", "{\"message\":\"B side\"}");
            var conflictPull = gb("git_pull", "{\"mode\":\"merge\"}");
            Check("git-pull-conflict-reported", conflictPull.IsError &&
                conflictPull.Output.Contains("conflict"), conflictPull.Output);
            Check("git-merge-abort", !gb("git_merge", "{\"action\":\"abort\"}").IsError);

            // Từ chối duyệt = không chạy; nguy hiểm luôn hỏi kể cả tick auto Git
            var rejectGit = new ToolExecutor(new AiSettings { Approval = ApprovalMode.Ask }, gitHostA, new RejectAll());
            Check("git-push-rejected", rejectGit.Execute(new ToolCall { Id = "r1", Name = "git_push",
                ArgumentsJson = "{}" }).IsError);
            var autoGit = new ToolExecutor(new AiSettings
                { Approval = ApprovalMode.Custom, AutoApproveGit = true }, gitHostA, new RejectAll());
            Check("git-auto-fetch-no-ask", !autoGit.Execute(new ToolCall { Id = "r2", Name = "git_fetch",
                ArgumentsJson = "{}" }).IsError);
            Check("git-force-push-always-asks", autoGit.Execute(new ToolCall { Id = "r3", Name = "git_push",
                ArgumentsJson = "{\"force\":true}" }).IsError);
            Check("git-reset-hard-always-asks", autoGit.Execute(new ToolCall { Id = "r4", Name = "git_reset",
                ArgumentsJson = "{\"mode\":\"hard\"}" }).IsError);
            Check("git-clean-dry-run", !autoGit.Execute(new ToolCall { Id = "r5", Name = "git_clean",
                ArgumentsJson = "{\"dry_run\":true}" }).IsError);

            // Plan chỉ đọc git; tham số nguy hiểm bị validate chặn
            var planGit = new ToolExecutor(new AiSettings { Mode = AgentMode.Plan }, gitHostA, new ApproveAll());
            Check("git-plan-log-ok", !planGit.Execute(new ToolCall { Id = "p1", Name = "git_log",
                ArgumentsJson = "{}" }).IsError);
            Check("git-plan-push-blocked", planGit.Execute(new ToolCall { Id = "p2", Name = "git_push",
                ArgumentsJson = "{}" }).IsError);
            Check("git-plan-branch-list-ok", !planGit.Execute(new ToolCall { Id = "p3", Name = "git_branch",
                ArgumentsJson = "{\"action\":\"list\"}" }).IsError);
            Check("git-plan-branch-create-blocked", planGit.Execute(new ToolCall { Id = "p4", Name = "git_branch",
                ArgumentsJson = "{\"action\":\"create\",\"name\":\"x\"}" }).IsError);
            Check("git-invalid-branch-blocked", ga("git_branch",
                "{\"action\":\"create\",\"name\":\"--upload-pack=evil\"}").IsError);
            Check("git-remote-password-url-blocked", ga("git_remote",
                "{\"action\":\"add\",\"name\":\"evil\",\"url\":\"https://user:secret@example.com/r.git\"}").IsError);
            try { Directory.Delete(gitRoot, true); } catch { }

            // ---- Đính kèm: magic bytes, FromFile, giới hạn, vision, payload, queue ----
            string attRoot = Path.Combine(Path.GetTempPath(), "vibelor-att-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(attRoot);
            byte[] pngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };
            byte[] jpgBytes = { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46 };
            byte[] gifBytes = Encoding.ASCII.GetBytes("GIF89a....");
            byte[] webpBytes = Encoding.ASCII.GetBytes("RIFF....WEBP");
            byte[] bmpBytes = { (byte)'B', (byte)'M', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
            Check("att-magic-bytes",
                AttachmentRules.DetectImageMime(pngBytes) == "image/png" &&
                AttachmentRules.DetectImageMime(jpgBytes) == "image/jpeg" &&
                AttachmentRules.DetectImageMime(gifBytes) == "image/gif" &&
                AttachmentRules.DetectImageMime(webpBytes) == "image/webp" &&
                AttachmentRules.DetectImageMime(bmpBytes) == "image/bmp" &&
                AttachmentRules.DetectImageMime(Encoding.ASCII.GetBytes("BM text thuong")) == null &&
                AttachmentRules.DetectImageMime(Encoding.ASCII.GetBytes("PK\x03\x04zip")) == null &&
                AttachmentRules.DetectImageMime(new byte[] { 0x89, 0x50 }) == null &&
                AttachmentRules.DetectImageMime(null) == null);
            Check("att-format-size-vn",
                AttachmentRules.FormatSize(0) == "0 B" &&
                AttachmentRules.FormatSize(812) == "812 B" &&
                AttachmentRules.FormatSize(1024) == "1 KB" &&
                AttachmentRules.FormatSize(12698) == "12,4 KB" &&
                AttachmentRules.FormatSize(1258291) == "1,2 MB" &&
                AttachmentRules.FormatSize(AttachmentRules.MaxImageBytes) == "5 MB",
                AttachmentRules.FormatSize(12698) + "/" + AttachmentRules.FormatSize(1258291));

            // FromFile: ảnh thật đội đuôi .txt vẫn là ảnh; text đội đuôi .png bị từ chối
            File.WriteAllBytes(Path.Combine(attRoot, "anh.txt"), pngBytes);
            string attErr;
            var attImg = AttachmentRules.FromFile(Path.Combine(attRoot, "anh.txt"), out attErr);
            Check("att-fromfile-image-magic-not-ext", attImg != null && attImg.IsImage &&
                attImg.MimeType == "image/png" && attErr == null &&
                attImg.DataBase64 == Convert.ToBase64String(pngBytes), attErr ?? "");
            File.WriteAllText(Path.Combine(attRoot, "gia.png"), "khong phai anh");
            var attFake = AttachmentRules.FromFile(Path.Combine(attRoot, "gia.png"), out attErr);
            Check("att-fromfile-fake-png-rejected", attFake == null && attErr.Contains("chưa hỗ trợ"), attErr ?? "");
            File.WriteAllText(Path.Combine(attRoot, "Code.cs"), "class Code { /* noi-dung-code */ }");
            var attText = AttachmentRules.FromFile(Path.Combine(attRoot, "Code.cs"), out attErr);
            Check("att-fromfile-text-code", attText != null && attText.Kind == "text" &&
                attText.TextContent.Contains("noi-dung-code") && attText.SizeBytes > 0, attErr ?? "");
            // File nhạy cảm + nhị phân + loại chưa hỗ trợ
            File.WriteAllText(Path.Combine(attRoot, ".env"), "SECRET=khong-duoc-lo-att");
            var attSens = AttachmentRules.FromFile(Path.Combine(attRoot, ".env"), out attErr);
            Check("att-fromfile-sensitive-blocked", attSens == null && attErr.Contains("nhạy cảm") &&
                !attErr.Contains("khong-duoc-lo-att"), attErr ?? "");
            File.WriteAllText(Path.Combine(attRoot, "credentials.json"), "{}");
            Check("att-fromfile-credentials-blocked",
                AttachmentRules.FromFile(Path.Combine(attRoot, "credentials.json"), out attErr) == null &&
                attErr.Contains("nhạy cảm"), attErr ?? "");
            File.WriteAllBytes(Path.Combine(attRoot, "bin.txt"),
                new byte[] { (byte)'a', 0, (byte)'b', 0, (byte)'c' });
            var attBin = AttachmentRules.FromFile(Path.Combine(attRoot, "bin.txt"), out attErr);
            Check("att-fromfile-binary-nul-blocked", attBin == null && attErr.Contains("nhị phân"), attErr ?? "");
            File.WriteAllBytes(Path.Combine(attRoot, "tai-lieu.pdf"),
                Encoding.ASCII.GetBytes("%PDF-1.7 noi dung"));
            var attPdf = AttachmentRules.FromFile(Path.Combine(attRoot, "tai-lieu.pdf"), out attErr);
            Check("att-fromfile-pdf-unsupported", attPdf == null && attErr.Contains("chưa hỗ trợ") &&
                attErr.Contains("chỉ ảnh"), attErr ?? "");
            File.WriteAllBytes(Path.Combine(attRoot, "nen.zip"),
                new byte[] { (byte)'P', (byte)'K', 3, 4, 0, 0 });
            Check("att-fromfile-zip-unsupported",
                AttachmentRules.FromFile(Path.Combine(attRoot, "nen.zip"), out attErr) == null &&
                attErr.Contains("chưa hỗ trợ"), attErr ?? "");
            Check("att-fromfile-missing",
                AttachmentRules.FromFile(Path.Combine(attRoot, "khong-co.cs"), out attErr) == null &&
                attErr.Contains("Không tìm thấy"), attErr ?? "");
            // Text dài hơn 30.000 ký tự (nhưng dưới 512KB): cắt kèm ghi chú
            File.WriteAllText(Path.Combine(attRoot, "log-dai.log"), new string('x', 40000));
            var attLong = AttachmentRules.FromFile(Path.Combine(attRoot, "log-dai.log"), out attErr);
            Check("att-fromfile-text-truncated", attLong != null &&
                attLong.TextContent.Length <= AttachmentRules.MaxTextChars + 200 &&
                attLong.TextContent.Contains("đã cắt bớt"), attErr ?? "");
            // Text quá 512KB: lỗi rõ giới hạn
            File.WriteAllText(Path.Combine(attRoot, "log-khung.log"), new string('y', 600000));
            var attHuge = AttachmentRules.FromFile(Path.Combine(attRoot, "log-khung.log"), out attErr);
            Check("att-fromfile-text-oversize", attHuge == null && attErr.Contains("512 KB"), attErr ?? "");
            // Ảnh quá 5MB: lỗi rõ giới hạn
            var bigPng = new byte[AttachmentRules.MaxImageBytes + 10];
            Array.Copy(pngBytes, bigPng, pngBytes.Length);
            File.WriteAllBytes(Path.Combine(attRoot, "anh-khung.png"), bigPng);
            var attBigImg = AttachmentRules.FromFile(Path.Combine(attRoot, "anh-khung.png"), out attErr);
            Check("att-fromfile-image-oversize", attBigImg == null && attErr.Contains("5 MB"), attErr ?? "");
            // FromImageBytes: mime khai sai vẫn lấy magic thật; rỗng/quá lớn lỗi
            var attPaste = AttachmentRules.FromImageBytes("dan.png", pngBytes, "image/jpeg", 800, 600, out attErr);
            Check("att-fromimagebytes-magic-wins", attPaste != null && attPaste.MimeType == "image/png" &&
                attPaste.Width == 800 && attPaste.Height == 600, attErr ?? "");
            Check("att-fromimagebytes-empty",
                AttachmentRules.FromImageBytes("x.png", new byte[0], "image/png", 0, 0, out attErr) == null &&
                attErr.Contains("rỗng"), attErr ?? "");
            Check("att-fromimagebytes-oversize",
                AttachmentRules.FromImageBytes("x.png", bigPng, "image/png", 0, 0, out attErr) == null &&
                attErr.Contains("5 MB"), attErr ?? "");
            Check("att-fromimagebytes-not-image",
                AttachmentRules.FromImageBytes("x.png", Encoding.ASCII.GetBytes("hello"), "image/png", 0, 0, out attErr) == null &&
                attErr.Contains("Không nhận diện"), attErr ?? "");

            // TryAdd: đầy 8, trùng Id, từng loại quá giới hạn, tổng quá giới hạn
            var attList = new List<ChatAttachment>();
            string attAddErr = null;
            for (int i = 0; i < AttachmentRules.MaxCount; i++)
                attAddErr = AttachmentRules.TryAdd(attList, new ChatAttachment
                { Id = "a" + i, Name = "f" + i + ".txt", Kind = "text", TextContent = "x", SizeBytes = 10 });
            Check("att-tryadd-ok-8", attAddErr == null && attList.Count == 8);
            Check("att-tryadd-full", AttachmentRules.TryAdd(attList, new ChatAttachment
                { Id = "a9", Name = "f9.txt", Kind = "text", TextContent = "x", SizeBytes = 10 }) != null &&
                attList.Count == 8);
            var attDup = new List<ChatAttachment> { attList[0] };
            Check("att-tryadd-duplicate-id", AttachmentRules.TryAdd(attDup, attList[0].Clone()) != null &&
                attDup.Count == 1);
            Check("att-tryadd-image-oversize", AttachmentRules.TryAdd(new List<ChatAttachment>(),
                new ChatAttachment { Id = "i1", Name = "to.png", Kind = "image",
                    SizeBytes = AttachmentRules.MaxImageBytes + 1 }) != null);
            Check("att-tryadd-text-oversize", AttachmentRules.TryAdd(new List<ChatAttachment>(),
                new ChatAttachment { Id = "t1", Name = "to.log", Kind = "text",
                    SizeBytes = AttachmentRules.MaxTextBytes + 1 }) != null);
            var attTotal = new List<ChatAttachment>();
            AttachmentRules.TryAdd(attTotal, new ChatAttachment { Id = "b1", Name = "1.png", Kind = "image", SizeBytes = 4718592 });
            AttachmentRules.TryAdd(attTotal, new ChatAttachment { Id = "b2", Name = "2.png", Kind = "image", SizeBytes = 4718592 });
            string attTotalErr = AttachmentRules.TryAdd(attTotal, new ChatAttachment
                { Id = "b3", Name = "3.png", Kind = "image", SizeBytes = 4718592 });
            Check("att-tryadd-total-oversize", attTotalErr != null && attTotalErr.Contains("Tổng") &&
                attTotal.Count == 2, attTotalErr ?? "");
            Check("att-tryadd-null", AttachmentRules.TryAdd(attList, null) != null);
            // CloneList độc lập + null thành rỗng
            var attCloned = AttachmentRules.CloneList(attTotal);
            attCloned[0].Name = "da-sua.png";
            Check("att-clonelist-independent", attTotal[0].Name == "1.png" &&
                AttachmentRules.CloneList(null).Count == 0);
            Check("att-textblock-for-model",
                AttachmentRules.TextBlockForModel(attText).StartsWith("--- Tệp đính kèm: Code.cs (") &&
                AttachmentRules.TextBlockForModel(attText).Contains("noi-dung-code") &&
                AttachmentRules.TextBlockForModel(attImg) ==
                    "[Ảnh đính kèm: anh.txt — không gửi được cho model này]");

            // Heuristic vision
            string attVisionFail = "";
            foreach (var m in new[] { "qwen2.5-vl-72b-instruct", "qwen3-vl-plus", "qwen-vl-max",
                         "gpt-4o-mini", "gpt-4.1", "gpt-5", "claude-sonnet-4-5", "gemini-2.5-flash",
                         "llava-1.6", "pixtral-12b", "internvl2", "minicpm-v-2.6", "glm-4v-plus",
                         "glm-4.5v", "step-1v", "o3-mini", "openai/o4-mini", "o1", "kimi-vl-a3b",
                         "llama-3.2-90b-vision-instruct", "deepseek-vl2" })
                if (!AttachmentRules.ModelLikelyVision(m)) attVisionFail += m + " ";
            Check("att-model-vision-true", attVisionFail == "", attVisionFail);
            attVisionFail = "";
            foreach (var m in new[] { "", "qwen3.8-flash", "qwen3-coder-plus", "deepseek-chat",
                         "gpt-4", "model-o12", "foo1-bar", "text-embedding-vision", "whisper-1" })
                if (AttachmentRules.ModelLikelyVision(m)) attVisionFail += m + " ";
            Check("att-model-vision-false", attVisionFail == "" &&
                !AttachmentRules.ModelLikelyVision(null), attVisionFail);

            // BuildMessagesJson: có ảnh / tắt gửi ảnh / không đính kèm / ảnh đã gỡ data
            var attMsg = new ChatMessage("user", "xem giúp")
            {
                Attachments = new List<ChatAttachment> { attImg.Clone(), attText.Clone() }
            };
            var attJson = ApiClient.BuildMessagesJson(
                new List<ChatMessage> { attMsg }, true);
            var attContent = attJson[0]["content"] as Newtonsoft.Json.Linq.JArray;
            Check("att-payload-image-array", attContent != null && attContent.Count == 2 &&
                (string)attContent[0]["type"] == "text" &&
                ((string)attContent[0]["text"]).Contains("xem giúp") &&
                ((string)attContent[0]["text"]).Contains("noi-dung-code") &&
                (string)attContent[1]["type"] == "image_url" &&
                ((string)attContent[1]["image_url"]["url"]).StartsWith("data:image/png;base64,"),
                attJson.ToString());
            var attJsonOff = ApiClient.BuildMessagesJson(new List<ChatMessage> { attMsg }, false);
            string attOffText = (string)attJsonOff[0]["content"];
            Check("att-payload-images-off-string", attOffText != null &&
                attOffText.Contains("[Ảnh đính kèm: anh.txt") &&
                attOffText.Contains("noi-dung-code") &&
                !attJsonOff.ToString().Contains("image_url"), attJsonOff.ToString());
            var attJsonPlain = ApiClient.BuildMessagesJson(
                new List<ChatMessage> { new ChatMessage("user", "chao") }, true);
            Check("att-payload-plain-string", (string)attJsonPlain[0]["content"] == "chao");
            var attStripped = attImg.Clone(); attStripped.DataBase64 = null;
            var attJsonStripped = ApiClient.BuildMessagesJson(new List<ChatMessage>
            {
                new ChatMessage("user", "anh cu") { Attachments = new List<ChatAttachment> { attStripped } }
            }, true);
            Check("att-payload-stripped-placeholder",
                ((string)attJsonStripped[0]["content"]).Contains("[Ảnh đính kèm: anh.txt"));
            // SendImagesToModel: mặc định bật, Clone/CopyFrom mang theo
            var attSettings = new AiSettings();
            Check("att-send-images-default-on", attSettings.SendImagesToModel);
            attSettings.SendImagesToModel = false;
            var attSettingsCopy = new AiSettings();
            attSettingsCopy.CopyFrom(attSettings.Clone());
            Check("att-send-images-clone-copyfrom", !attSettingsCopy.SendImagesToModel);

            // Fallback 400: gateway từ chối image_url -> gửi lại không ảnh + Notice
            var attBodies = new List<string>();
            var attNotices = new List<string>();
            var attMock = new MockHandler(req =>
            {
                attBodies.Add(req.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                if (attBodies.Count == 1)
                    return MockHandler.Json(400, "{\"error\":{\"message\":\"image_url not supported by this model\"}}");
                return MockHandler.Sse("data: {\"choices\":[{\"delta\":{\"content\":\"da xem placeholder\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n");
            });
            string attReply = "";
            new ApiClient(new AiSettings { BaseUrl = "https://gw.local/v1", Model = "m-text" }, attMock)
                .StreamChatAsync(new List<ChatMessage> { attMsg }, null, 64, chunk =>
                {
                    if (chunk.Text != null) attReply += chunk.Text;
                    if (chunk.Notice != null) attNotices.Add(chunk.Notice);
                }, CancellationToken.None).GetAwaiter().GetResult();
            Check("att-400-image-fallback", attReply == "da xem placeholder" &&
                attBodies.Count == 2 && attBodies[0].Contains("image_url") &&
                !attBodies[1].Contains("image_url") &&
                attBodies[1].Contains("[Ảnh đính kèm: anh.txt") &&
                attNotices.Exists(n => n.Contains("từ chối ảnh đính kèm")),
                string.Join(" | ", attNotices));
            // 400 do reasoning_effort (body không nhắc ảnh): giữ ảnh ở lần thử lại
            var attBodies2 = new List<string>();
            var attMock2 = new MockHandler(req =>
            {
                attBodies2.Add(req.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                if (attBodies2.Count == 1)
                    return MockHandler.Json(400, "{\"error\":{\"message\":\"reasoning_effort unsupported\"}}");
                return MockHandler.Sse("data: {\"choices\":[{\"delta\":{\"content\":\"ok\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n");
            });
            new ApiClient(new AiSettings { BaseUrl = "https://gw.local/v1", Model = "m-vision" }, attMock2)
                .StreamChatAsync(new List<ChatMessage> { attMsg }, null, 64, chunk => { },
                    CancellationToken.None).GetAwaiter().GetResult();
            Check("att-400-reasoning-keeps-image", attBodies2.Count == 2 &&
                attBodies2[1].Contains("image_url") &&
                !attBodies2[1].Contains("reasoning_effort"));

            // Queue đính kèm: text rỗng + tệp, clone draft, commit edit
            var attQueue = new PromptQueue();
            var attDraft = attImg.Clone();
            var attQueued = attQueue.Enqueue("", new List<ChatAttachment> { attDraft });
            attDraft.Name = "draft-da-sua.png";
            Check("att-queue-empty-text-with-file", attQueued != null && attQueued.Text == "" &&
                attQueued.Attachments.Count == 1 &&
                attQueued.Attachments[0].Name == "anh.txt");
            Check("att-queue-empty-no-file-null", attQueue.Enqueue("  ") == null &&
                attQueue.Enqueue("", new List<ChatAttachment>()) == null && attQueue.Count == 1);
            attQueue.BeginEdit(attQueued.Id);
            Check("att-queue-commit-edit-keep-attachments",
                attQueue.CommitEdit("sua chu") && attQueued.Text == "sua chu" &&
                attQueued.Attachments.Count == 1);
            attQueue.BeginEdit(attQueued.Id);
            var attNewDraft = new List<ChatAttachment> { attText.Clone() };
            Check("att-queue-commit-edit-new-attachments",
                attQueue.CommitEdit("", attNewDraft) && attQueue.Count == 1 &&
                attQueued.Text == "" && attQueued.Attachments.Count == 1 &&
                attQueued.Attachments[0].Kind == "text");
            attNewDraft[0].Name = "draft-sua-sau.cs";
            Check("att-queue-commit-edit-cloned", attQueued.Attachments[0].Name == "Code.cs");
            attQueue.BeginEdit(attQueued.Id);
            Check("att-queue-commit-edit-empty-both-removes",
                attQueue.CommitEdit(" ", new List<ChatAttachment>()) && attQueue.Count == 0);
            Check("att-queue-requeue-front-attachments",
                attQueue.RequeueFront("", new List<ChatAttachment> { attImg.Clone() }) &&
                attQueue.Items[0].Attachments.Count == 1 && attQueue.Items[0].Text == "");

            // Agent: task rỗng + đính kèm -> câu mặc định, clone vào History,
            // ảnh cũ hơn 2 tin user-có-ảnh gần nhất bị gỡ DataBase64.
            // BaseUrl rỗng nên RunAsync ném lỗi sau khi đã thêm tin + TrimHistory.
            var attAgent = new Agent(new AiSettings { Mode = AgentMode.Chat },
                new FakeHost { WorkspaceRoot = attRoot }, null);
            for (int i = 1; i <= 3; i++)
                attAgent.History.Add(new ChatMessage("user", "anh " + i)
                {
                    Attachments = new List<ChatAttachment>
                    {
                        new ChatAttachment { Id = "old" + i, Name = "old" + i + ".png",
                            Kind = "image", MimeType = "image/png", DataBase64 = "AAAA", SizeBytes = 3 }
                    }
                });
            var attNew = attImg.Clone();
            string attRunError = "";
            try
            {
                attAgent.RunAsync("", ev => { }, CancellationToken.None,
                    new List<ChatAttachment> { attNew }).GetAwaiter().GetResult();
            }
            catch (Exception ex) { attRunError = ex.Message; }
            attNew.Name = "draft-sau-khi-gui.png";
            var attUserMsgs = attAgent.History.FindAll(m => m.Role == "user");
            Check("att-agent-empty-task-default-content", attRunError.Contains("Base URL") &&
                attUserMsgs.Count == 4 &&
                attUserMsgs[3].Content == "Xem tệp đính kèm và cho biết bạn thấy gì / cần làm gì tiếp." &&
                attUserMsgs[3].Attachments[0].Name == "anh.txt",
                attRunError + " / " + (attUserMsgs.Count > 3 ? attUserMsgs[3].Content : "?"));
            Check("att-agent-trim-old-images",
                attUserMsgs[0].Attachments[0].DataBase64 == null &&
                attUserMsgs[1].Attachments[0].DataBase64 == null &&
                attUserMsgs[2].Attachments[0].DataBase64 == "AAAA" &&
                attUserMsgs[3].Attachments[0].DataBase64 != null &&
                attUserMsgs[0].Attachments[0].Name == "old1.png");

            // Session roundtrip giữ đính kèm (kể cả IsImage chỉ-đọc)
            var attStorage = new Storage(Path.Combine(attRoot, "appdata"));
            string attSessionId = attStorage.SaveSession(null, new List<ChatMessage>
            {
                new ChatMessage("user", "xem anh")
                {
                    Attachments = new List<ChatAttachment> { attImg.Clone(), attText.Clone() }
                }
            });
            var attLoaded = attStorage.LoadSession(attSessionId);
            Check("att-session-roundtrip", attLoaded.Count == 1 &&
                attLoaded[0].Attachments != null && attLoaded[0].Attachments.Count == 2 &&
                attLoaded[0].Attachments[0].IsImage &&
                attLoaded[0].Attachments[0].DataBase64 == attImg.DataBase64 &&
                attLoaded[0].Attachments[1].TextContent.Contains("noi-dung-code"));
            try { Directory.Delete(attRoot, true); } catch { }

        Console.WriteLine("TOTAL " + _passed + " passed, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }

    static void RunTestProcess(string fileName, string arguments, string workDir)
    {
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = fileName, Arguments = arguments, WorkingDirectory = workDir,
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        using (var p = System.Diagnostics.Process.Start(psi))
        {
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit();
        }
    }

    class ApproveAll : IApprovalHandler
    {
        public int Count;
        public bool Approve(string toolName, string description, FileChange change, ChangeKind kind)
        { Count++; return true; }
    }

    class RejectAll : IApprovalHandler
    {
        public bool Approve(string toolName, string description, FileChange change, ChangeKind kind) { return false; }
    }

    /// <summary>Fake chọn phương án: chọn theo chỉ số, hoặc hủy khi Index = -1.</summary>
    class FakeChoice : IChoiceHandler
    {
        public int Index;
        public string LastQuestion;
        public List<ChoiceOption> LastOptions;
        public ChoiceOption Choose(string question, List<ChoiceOption> options)
        {
            LastQuestion = question; LastOptions = options;
            return Index < 0 ? null : options[Index];
        }
    }

    /// <summary>Mock HTTP cho ApiClient: ghi lại URL đã gọi, trả response theo kịch bản.</summary>
    class MockHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
        public readonly List<string> Requests = new List<string>();
        public MockHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) { _respond = respond; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.Method + " " + request.RequestUri);
            return Task.FromResult(_respond(request));
        }
        public static HttpResponseMessage Json(int status, string body)
        {
            return new HttpResponseMessage((HttpStatusCode)status)
            { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
        public static HttpResponseMessage Sse(string body)
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(body, Encoding.UTF8, "text/event-stream") };
        }
    }
}
