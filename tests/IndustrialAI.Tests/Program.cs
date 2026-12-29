using System;
using System.IO;
using IndustrialAI.Core;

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
        string root = Path.Combine(Path.GetTempPath(), "industrial-ai-test-" + Guid.NewGuid().ToString("N"));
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
            var settings = new AiSettings { Approval = ApprovalMode.FullAuto };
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

            // JSON tool-call fallback parsing
            var parsed = Agent.ParseJsonToolCall("```json\n{\"tool\":\"read_file\",\"args\":{\"path\":\"a.cs\"}}\n```");
            Check("json-toolcall", parsed != null && parsed.Name == "read_file");
            Check("json-toolcall-none", Agent.ParseJsonToolCall("chỉ là text") == null);

            // Skills select
            var skills = SkillLibrary.Select("sửa lỗi exception C# WPF", "");
            Check("skill-select", skills.Count >= 1 && skills.Count <= 2);

            // Storage settings roundtrip with protect
            string appDir = Path.Combine(root, "appdata");
            var storage = new Storage(appDir, s => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s)),
                s => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(s)));
            storage.SaveSettings(new AiSettings { BaseUrl = "https://gw/v1", ApiKey = "secret-key", Model = "qwen3.8-flash" });
            string raw = File.ReadAllText(Path.Combine(appDir, "settings.json"));
            Check("key-not-plain", !raw.Contains("secret-key"));
            var loaded = storage.LoadSettings();
            Check("settings-roundtrip", loaded.ApiKey == "secret-key" && loaded.Model == "qwen3.8-flash");

            // Session roundtrip
            var history = new System.Collections.Generic.List<ChatMessage>
            {
                new ChatMessage("system", "sys"), new ChatMessage("user", "làm tính năng X")
            };
            string id = storage.SaveSession(null, history);
            Check("session", storage.LoadSession(id).Count == 2 && storage.ListSessions().Count == 1);

            // Tool definitions valid
            Check("tool-defs", ToolExecutor.ToolDefinitions().Count == 14);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
        Console.WriteLine("TOTAL " + _passed + " passed, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }

    class RejectAll : IApprovalHandler
    {
        public bool Approve(string toolName, string description, FileChange change) { return false; }
    }
}
