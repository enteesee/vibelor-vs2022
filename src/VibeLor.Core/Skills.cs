using System;
using System.Collections.Generic;
using System.IO;

namespace VibeLor.Core
{
    public class Skill
    {
        public string Id;
        public string Title;
        public string[] Keywords;
        public string Body;
    }

    /// <summary>Skill định hướng model yếu (Qwen 3.8 Flash): từng bước rành mạch,
    /// chỉ nạp skill khớp việc để ít token. Người dùng thả thêm .md vào thư mục skills.</summary>
    public static class SkillLibrary
    {
        public static List<Skill> BuiltIn()
        {
            return new List<Skill>
            {
                new Skill { Id="vibe-coding", Title="Vibe coding A-Z", Keywords=new[]{"làm","tạo","build","feature","tính năng","app","chức năng"},
                    Body="QUY TRÌNH BẮT BUỘC:\n1. list_files + search_text để hiểu code hiện có TRƯỚC khi viết. Không đoán cấu trúc.\n2. Nêu kế hoạch ngắn 3-6 bước. Chế độ Plan thì dừng ở kế hoạch.\n3. Sửa nhỏ nhất có thể: ưu tiên edit_file, chỉ write_file khi file mới hoặc viết lại >60%.\n4. Mỗi lần sửa xong: build_solution. Lỗi thì đọc lỗi, sửa đúng dòng, build lại. Tối đa tự sửa 5 vòng rồi báo rõ còn lỗi gì.\n5. Có test thì run_tests. Không có test, nêu cách kiểm chứng tay.\n6. Kết thúc: tóm tắt file đã đổi + cách chạy thử. Không bịa kết quả build/test." },
                new Skill { Id="debug", Title="Debug lỗi", Keywords=new[]{"lỗi","bug","error","exception","crash","không chạy","fix","sửa lỗi"},
                    Body="DEBUG:\n1. get_diagnostics + đọc stack trace/file dòng lỗi bằng read_file.\n2. search_text symbol liên quan, tìm nguyên nhân gốc, không vá triệu chứng.\n3. Giả thuyết 1 nguyên nhân, sửa tối thiểu, build/test lại để chứng minh.\n4. Chưa hết lỗi: lặp lại bước 2 với bằng chứng mới, không sửa mò nhiều chỗ cùng lúc." },
                new Skill { Id="csharp", Title="C# / .NET / Visual Studio 2022", Keywords=new[]{"c#","csharp",".net","wpf","winforms","asp.net","xaml","nuget"},
                    Body="C#/.NET VS2022:\n- Tôn trọng target framework của project (net48 khác net8): không dùng API không có ở bản đích.\n- async/await đúng: không .Result/.Wait() trên UI thread; ConfigureAwait(false) trong thư viện.\n- WPF: UI thread qua Dispatcher; binding INotifyPropertyChanged; không sửa UI từ thread nền.\n- Thêm package thì nêu rõ tên + version; ưu tiên không thêm dependency nếu thư viện chuẩn làm được.\n- Build bằng build_solution sau mỗi thay đổi." },
                new Skill { Id="cpp", Title="C++", Keywords=new[]{"c++","cpp","cmake","opencv","native"},
                    Body="C++:\n- RAII, smart pointer, không raw new/delete trừ khi code cũ bắt buộc.\n- Kiểm tra include/link trong .vcxproj/CMake trước khi thêm thư viện.\n- Chú ý x64/Win32, Debug/Release, runtime /MD /MT khớp thư viện ngoài." },
                new Skill { Id="python", Title="Python", Keywords=new[]{"python","pip","venv","script"},
                    Body="PYTHON:\n- Tôn trọng version Python của project; type hint cho hàm mới.\n- Không thêm dependency nặng nếu stdlib đủ; ghi requirements khi thêm package." },
                new Skill { Id="ai-vision", Title="AI Vision công nghiệp", Keywords=new[]{"vision","camera","ảnh","opencv","yolo","detection","kiểm tra lỗi","defect"},
                    Body="AI VISION:\n- Số liệu (precision/recall/latency/FOV/mm-per-pixel) phải tính bằng code/tool, không ước lượng miệng.\n- Phân biệt TP/FP/FN, điều kiện đo (ánh sáng, tốc độ dây chuyền, độ phân giải).\n- Không khẳng định độ chính xác khi chưa có dữ liệu đo; ghi rõ [CHƯA CÓ SỐ]." },
                new Skill { Id="refactor", Title="Refactor an toàn", Keywords=new[]{"refactor","tối ưu","dọn","clean","đổi tên","rename"},
                    Body="REFACTOR:\n1. git_status trước; hành vi giữ nguyên, chỉ đổi cấu trúc.\n2. search_text mọi nơi dùng symbol trước khi đổi tên/xóa.\n3. Sửa từng cụm nhỏ, build + test sau mỗi cụm." },
                new Skill { Id="test", Title="Viết test", Keywords=new[]{"test","unit test","kiểm thử","coverage"},
                    Body="TEST:\n- Theo framework sẵn có của solution (MSTest/NUnit/xUnit), không tự thêm framework mới.\n- Test hành vi biên: rỗng, null, giới hạn, lỗi. Tên test nói rõ kỳ vọng.\n- Chạy run_tests và báo kết quả thật." },
                new Skill { Id="review", Title="Review code", Keywords=new[]{"review","đánh giá","kiểm tra code","audit"},
                    Body="REVIEW: đọc diff/code thật; xếp lỗi theo mức nghiêm trọng; mỗi nhận xét kèm file:dòng và cách sửa cụ thể. Không khen chung chung, không bịa lỗi." },
            };
        }

        public static List<Skill> LoadUserSkills(string folder)
        {
            var list = new List<Skill>();
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return list;
            foreach (var f in Directory.GetFiles(folder, "*.md"))
            {
                try
                {
                    string body = File.ReadAllText(f);
                    if (body.Length > 12000) body = body.Substring(0, 12000);
                    list.Add(new Skill
                    {
                        Id = Path.GetFileNameWithoutExtension(f),
                        Title = Path.GetFileNameWithoutExtension(f),
                        Keywords = KeywordsFor(Path.GetFileNameWithoutExtension(f)),
                        Body = body
                    });
                }
                catch { /* 1 file skill hỏng không làm sập thư viện */ }
            }
            return list;
        }

        // Skill file dài đóng kèm phải thắng built-in ngắn: gán keywords thật theo tên file.
        private static string[] KeywordsFor(string name)
        {
            string n = name.ToLowerInvariant();
            if (n.Contains("vibe") || n.Contains("01")) return new[]{"làm","tạo","build","feature","tính năng","app","chức năng","code","viết"};
            if (n.Contains("debug") || n.Contains("02")) return new[]{"lỗi","bug","error","exception","crash","không chạy","fix","sửa lỗi","debug"};
            if (n.Contains("csharp") || n.Contains("03")) return new[]{"c#","csharp",".net","wpf","winforms","asp.net","xaml","nuget","visual studio"};
            if (n.Contains("vision") || n.Contains("04")) return new[]{"vision","camera","ảnh","opencv","yolo","detection","kiểm tra lỗi","defect","unet","u-net"};
            if (n.Contains("refactor") || n.Contains("05")) return new[]{"refactor","tối ưu","dọn","clean","đổi tên","rename","test","review","kiểm thử"};
            if (n.Contains("checkpoint") || n.Contains("06")) return new[]{"checkpoint","rules","context","agents.md","khôi phục","undo","git"};
            return new[]{ n };
        }

        /// <summary>Chọn tối đa 2 skill khớp nhất để ít token.</summary>
        public static List<Skill> Select(string task, string userSkillsFolder)
        {
            var all = BuiltIn();
            all.AddRange(LoadUserSkills(userSkillsFolder));
            string t = (task ?? "").ToLowerInvariant();
            var scored = new List<KeyValuePair<int, Skill>>();
            foreach (var s in all)
            {
                int score = 0;
                foreach (var k in s.Keywords) if (t.Contains(k)) score++;
                if (s.Id == "vibe-coding") score += 1; // nền mặc định
                if (s.Body != null && s.Body.Length > 2000) score += 2; // skill file dài kỹ lưỡng thắng built-in ngắn
                scored.Add(new KeyValuePair<int, Skill>(score, s));
            }
            scored.Sort((a, b) => b.Key.CompareTo(a.Key));
            var picked = new List<Skill>();
            foreach (var kv in scored)
            {
                if (picked.Count >= 2) break;
                if (kv.Key > 0 || picked.Count == 0) picked.Add(kv.Value);
            }
            return picked;
        }
    }

    public static class PromptBuilder
    {
        public static string SystemPrompt(AiSettings s, IHostServices host, string task)
        {
            var skills = SkillLibrary.Select(task, s.SkillsFolder);
            string mode = s.Mode == AgentMode.Plan
                ? "CHẾ ĐỘ PLAN: chỉ đọc code và lập kế hoạch chi tiết, KHÔNG sửa file, KHÔNG chạy lệnh ghi."
                : s.Mode == AgentMode.Chat
                ? "CHẾ ĐỘ CHAT: trả lời/giải thích, chỉ đọc file khi cần, không sửa file trừ khi người dùng yêu cầu rõ."
                : "CHẾ ĐỘ AGENT: tự làm A-Z bằng tool cho tới khi xong việc và build/test đạt, hoặc kẹt thật thì báo rõ.";
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Bạn là trợ lý lập trình trong Visual Studio 2022. Trả lời tiếng Việt, ngắn, đúng việc.");
            sb.AppendLine(mode);
            sb.AppendLine("LUẬT CỨNG:");
            sb.AppendLine("- Dùng tool để đọc code thật trước khi kết luận. Không bịa file/hàm/kết quả build.");
            sb.AppendLine("- Sửa file bằng edit_file (old_text nguyên văn duy nhất); file mới bằng create_file.");
            sb.AppendLine("- Sau khi sửa code: build_solution; có test thì run_tests; lỗi thì tự sửa tiếp.");
            sb.AppendLine("- Không xóa file, không chạy lệnh phá hoại, không commit/push git trừ khi được yêu cầu rõ.");
            sb.AppendLine("- Ít token: đọc đúng khoảng dòng cần, không đọc cả repo; trả lời gọn.");
            sb.AppendLine("- Thiếu thông tin quyết định thì hỏi 1 câu rõ; còn lại tự quyết phương án tốt nhất.");
            if (host != null)
            {
                if (!string.IsNullOrEmpty(host.SolutionName)) sb.AppendLine("Solution: " + host.SolutionName);
                if (!string.IsNullOrEmpty(host.WorkspaceRoot)) sb.AppendLine("Workspace: " + host.WorkspaceRoot);
                if (!string.IsNullOrEmpty(host.ActiveFilePath)) sb.AppendLine("File đang mở: " + host.ActiveFilePath);
                if (!string.IsNullOrEmpty(host.SelectedText))
                    sb.AppendLine("Đoạn đang chọn:\n```\n" + ToolExecutor.Truncate(host.SelectedText, 4000) + "\n```");
            }
            if (host != null)
            {
                string rules = WorkspaceRules.Load(host.WorkspaceRoot, host.ActiveFilePath);
                if (rules.Length > 0) { sb.AppendLine(); sb.AppendLine(rules); }
            }
            foreach (var skill in skills)
            {
                sb.AppendLine();
                sb.AppendLine("=== SKILL: " + skill.Title + " ===");
                sb.AppendLine(skill.Body);
            }
            if (!s.NativeToolCalling)
            {
                sb.AppendLine();
                sb.AppendLine("GỌI TOOL BẰNG JSON: khi cần tool, trả DUY NHẤT một khối ```json {\"tool\":\"tên\",\"args\":{...}} ``` rồi dừng. Hệ thống trả kết quả ở tin nhắn sau.");
            }
            return sb.ToString();
        }

        public static int EstimateTokens(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return (int)Math.Ceiling(text.Length / 3.2); // ước lượng bảo thủ cho VI/code
        }
    }
}
