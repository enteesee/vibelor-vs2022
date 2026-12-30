using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace VibeLor.Core
{
    public class Skill
    {
        public string Id;
        public string Title;
        public string Description;
        public string[] Keywords;
        public bool AlwaysLoad;
        public string Body;
        public bool FromDisk;
    }

    public class SkillSelection
    {
        public readonly List<Skill> Core = new List<Skill>();
        public Skill Specialist;
        public readonly List<Skill> Catalog = new List<Skill>();
    }

    /// <summary>Hệ thống skill gọn kiểu Cline/Continue cho model yếu (Qwen 3.8 Flash):
    /// 1) Core luôn nạp (~600-900 token): quy trình 8 bước bắt buộc + luật cứng + điểm dừng.
    /// 2) Specialist nạp theo nhu cầu (~400-800 token): chỉ metadata trong context (~100-150 token),
    ///    khớp từ khóa mới nạp toàn văn, TỐI ĐA 1 specialist mỗi lượt.
    /// 3) Hỗ trợ thả thêm file .md tùy chỉnh (có hoặc không có frontmatter ---).</summary>
    public static class SkillLibrary
    {
        public const int MaxDiskSkillChars = 6000;

        private static readonly HashSet<string> BuiltInIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "core", "debug", "csharp-vs2022", "ai-vision", "refactor-test-review", "checkpoint-context"
        };

        private static readonly string[] LegacyBundledFiles =
        {
            "01-vibe-coding-a-z.md"
        };

        public static List<Skill> BuiltIn()
        {
            return new List<Skill>
            {
                new Skill
                {
                    Id = "core",
                    Title = "Quy trình code bắt buộc (Core)",
                    Description = "Checklist 8 bước bắt buộc, luật cứng và điểm dừng cho mọi việc code",
                    Keywords = new string[0],
                    AlwaysLoad = true,
                    Body =
                        "LUẬT CỨNG (vi phạm = dừng, làm lại):\n" +
                        "- KHÔNG bịa file, hàm, API, package, số liệu hay kết quả build/test. Chưa đọc/chạy ghi [CHƯA KIỂM CHỨNG].\n" +
                        "- KHÔNG sửa ngoài phạm vi yêu cầu. KHÔNG xóa file, cài package hay chạy lệnh phá hoại khi chưa yêu cầu rõ.\n" +
                        "- GIT: chỉ thao tác ghi (add/commit/pull/merge/push/branch/stash...) khi người dùng yêu cầu rõ việc git; dùng tool git_* (không chạy git qua run_terminal), mọi thao tác ghi qua hộp duyệt. Pull mặc định ff_only. Conflict thì dừng, báo file conflict + phương án, không tự đoán. Force push/reset --hard/clean/restore bỏ thay đổi chỉ khi được yêu cầu đích danh.\n" +
                        "- KHÔNG báo xong khi build hoặc test còn lỗi. KHÔNG nuốt exception (catch {}), comment bỏ tính năng, hay sửa test cho khớp code sai.\n" +
                        "- Trả lời tiếng Việt ngắn gọn, giữ nguyên identifier tiếng Anh, không dán cả file dài.\n\n" +
                        "8 BƯỚC BẮT BUỘC (từng lát nhỏ):\n" +
                        "1. Đọc yêu cầu: chốt đầu ra mong muốn, phạm vi được sửa, tiêu chí xong.\n" +
                        "2. Đọc code trước khi sửa: git_status -> list_files/search_text -> read_file theo khoảng dòng (<=200 dòng/lần). Đọc .csproj và caller trước khi đổi chữ ký.\n" +
                        "3. Kế hoạch ngắn 3-6 bước lát dọc kiểm chứng được. Chế độ Plan dừng tại đây.\n" +
                        "4. Sửa nhỏ từng file + xem diff: ưu tiên edit_file (old_text nguyên văn, duy nhất); create_file cho file mới; chỉ write_file khi viết lại >60% đã đọc hết. Xử lý null/biên, giữ style repo.\n" +
                        "5. Build & test: build_solution; có test thì run_tests.\n" +
                        "6. Đọc lỗi gốc, sửa, chạy lại: sửa lỗi ĐẦU TIÊN (kèm get_diagnostics nếu cần), tối đa 5 vòng.\n" +
                        "7. Rà diff cuối: git_diff đúng phạm vi, không code chết/hardcode bí mật.\n" +
                        "8. Báo cáo kèm bằng chứng (<=12 dòng): đã làm gì, file đổi, kết quả build/test thật, phần [CHƯA KIỂM CHỨNG], cách chạy thử.\n\n" +
                        "DỪNG & HỎI USER (1 câu rõ + đề xuất) khi: yêu cầu mơ hồ/mâu thuẫn đổi hành vi lớn; cần quyền ngoài workspace/bí mật/cài package/chi phí; lỗi môi trường thiếu SDK; hoặc quá 5 vòng build / 3 giả thuyết debug vẫn lỗi (báo nguyên văn lỗi + đã thử)."
                },
                new Skill
                {
                    Id = "debug",
                    Title = "Debug lỗi nguyên nhân gốc",
                    Description = "Điều tra crash/exception/lỗi build-runtime, sửa tối thiểu tại gốc",
                    Keywords = new[] { "lỗi", "bug", "error", "exception", "crash", "không chạy", "fix", "sửa lỗi", "debug", "treo", "deadlock", "null", "stack trace", "cs0" },
                    Body =
                        "QUY TRÌNH DEBUG:\n" +
                        "1. Thu thập lỗi nguyên văn: get_diagnostics + git_status/git_diff + read_file quanh stack trace (±40 dòng) và caller.\n" +
                        "2. Đặt đúng 1 giả thuyết (file:dòng + bằng chứng + cách chứng minh). Cấm sửa nhiều chỗ cùng lúc.\n" +
                        "3. Sửa tối thiểu tại gốc, kiểm tra caller bằng search_text, không tiện tay refactor.\n" +
                        "4. Chứng minh: build_solution -> tái hiện/run_tests -> gỡ log tạm -> build lại. Sai giả thuyết thì hoàn tác sửa thử; tối đa 3 giả thuyết rồi dừng báo rõ.\n" +
                        "BẪY LỖI: sửa lỗi biên dịch ĐẦU TIÊN trước; NullReference sửa nơi sinh null; treo UI kiểm tra .Result/.Wait(); cross-thread đưa về Dispatcher/Invoke; sửa collection khi duyệt; DllNotFound kiểm tra x86/x64 và output dir; double.Parse dùng InvariantCulture."
                },
                new Skill
                {
                    Id = "csharp-vs2022",
                    Title = "C# / .NET / Visual Studio 2022",
                    Description = "C#/.NET/WPF/VS2022 đúng framework & UI thread",
                    Keywords = new[] { "c#", "csharp", ".net", "net48", "netstandard", "wpf", "winforms", "asp.net", "xaml", "nuget", "visual studio", "vs2022", "vsix", "vsct", "msbuild", "dispatcher" },
                    Body =
                        "C# / .NET / VS2022:\n" +
                        "1. Đọc .csproj trước: TargetFramework, SDK-style hay non-SDK, LangVersion, package sẵn có.\n" +
                        "2. Đọc 1 file cùng loại trong repo; nghi ngờ API tồn tại ở framework đích thì search_text trong repo, không bịa.\n" +
                        "3. Build kiểm chứng sau mỗi lát, không thêm cảnh báo mới.\n" +
                        "BẪY LỖI: net48 (C# 7.3) không có record/init/file-scoped namespace/using var/System.Text.Json sẵn; project non-SDK phải thêm Compile Include; cấm .Result/.Wait() trên UI thread; chạm WPF/WinForms qua Dispatcher/Invoke; Border không kế thừa Control (dùng Border.BackgroundProperty/BorderBrushProperty); VSSDK dùng AsyncPackage + SwitchToMainThreadAsync, đổi .vsct khớp GUID/ID; dùng Path.Combine, InvariantCulture, using/Dispose và gỡ event handler khi view đóng."
                },
                new Skill
                {
                    Id = "ai-vision",
                    Title = "AI Vision công nghiệp",
                    Description = "Camera/OpenCV/YOLO, quang học mm/px, chỉ số TP/FP/FN",
                    Keywords = new[] { "vision", "camera", "ảnh", "opencv", "opencvsharp", "yolo", "onnx", "detection", "segmentation", "anomaly", "kiểm tra lỗi", "defect", "unet", "u-net", "fov", "calibration" },
                    Body =
                        "AI VISION CÔNG NGHIỆP:\n" +
                        "1. Chốt bài toán bằng số: kích thước lỗi (mm), chi phí FN vs FP, tốc độ dây chuyền/ms, camera/đèn/PC, số ảnh OK/NG thật.\n" +
                        "2. Lỗi rõ hình học/màu -> OpenCV cổ điển trước; lỗi đa dạng -> DL khi có đủ nhãn.\n" +
                        "3. Tính quang học bằng công thức: mm_per_pixel = FOV_mm / pixel (lỗi cần >=3-5px); blur_pixel = toc_do_mm_s * phoi_sang_s / mm_per_pixel. Số chưa đo ghi [GIẢ ĐỊNH].\n" +
                        "4. Tách train/val/test theo lô/ca trước khi huấn luyện/chỉnh ngưỡng; xem ca FP/FN thật.\n" +
                        "BẪY LỖI: cấm bịa accuracy/FPS ([CHƯA CÓ SỐ]); không dùng accuracy tổng trên tập 99% OK (báo Recall NG + FPR OK); quên Dispose Mat rò RAM; xử lý nặng trên UI thread; mất camera mà tự trả OK; gửi ảnh nhà máy ra ngoài.\n" +
                        "KIỂM CHỨNG: báo đủ tập đo, ngưỡng conf/IoU, TP/FP/FN/TN, Precision/Recall/FPR, latency avg/p95 trên phần cứng đích."
                },
                new Skill
                {
                    Id = "refactor-test-review",
                    Title = "Refactor an toàn / Viết test / Review code",
                    Description = "Refactor giữ hành vi, viết unit test, review mức S0-S3",
                    Keywords = new[] { "refactor", "tối ưu", "dọn", "clean", "đổi tên", "rename", "test", "unit test", "kiểm thử", "coverage", "review", "đánh giá", "kiểm tra code", "audit" },
                    Body =
                        "CHỌN ĐÚNG 1 CHẾ ĐỘ (không trộn vào 1 diff):\n" +
                        "- REFACTOR: run_tests trước làm mốc -> search_text mọi nơi dùng (kể cả XAML/config/reflection) -> sửa từng cụm nhỏ + build/test sau mỗi cụm -> rà git_diff giữ nguyên hành vi.\n" +
                        "- TEST: theo framework sẵn có -> 3-7 test trúng rủi ro (đường chính, biên null/rỗng/ngưỡng, lỗi IO/input, hồi quy) -> độc lập, không đụng mạng/dữ liệu thật -> run_tests thật, không sửa test cho khớp code sai.\n" +
                        "- REVIEW: mặc định chỉ báo cáo không tự sửa -> đọc code thật -> phân mức S0 (chặn) / S1 (cao) / S2 (trung) / S3 (nhẹ), mỗi mục kèm [S?] file:dòng + bằng chứng + hậu quả + cách sửa + phạm vi đã/chưa đọc."
                },
                new Skill
                {
                    Id = "checkpoint-context",
                    Title = "Checkpoint / Rules / Quản lý context",
                    Description = "Việc dài nhiều phiên, rules dự án & nén context",
                    Keywords = new[] { "checkpoint", "rules", "context", "agents.md", "khôi phục", "undo", "resume", "tiếp tục", "nhiều phiên", "dài", "giai đoạn", "git" },
                    Body =
                        "VIỆC DÀI / NHIỀU PHIÊN (việc nhỏ không cần checkpoint):\n" +
                        "1. Đọc AGENTS.md, .vibelor/rules, .vibelor/checkpoint.md (nếu có) + git_status/git_diff; lệch nhau thì tin repo thật.\n" +
                        "2. Chia giai đoạn bàn giao được (mỗi giai đoạn build/test xanh).\n" +
                        "3. Duy trì 1 file .vibelor/checkpoint.md (<=60 dòng), cập nhật bằng edit_file sau mỗi lát xanh hoặc khi dừng: Mục tiêu, Đã xong (có bằng chứng), Đang làm, Chưa làm, Quyết định chốt, Lỗi đang kẹt, Bước tiếp theo.\n" +
                        "4. Nén context bắt buộc giữ 4 thứ: lỗi gốc nguyên văn, quyết định đã chốt, file đã đổi, kết quả build/test gần nhất.\n" +
                        "CẤM: ghi ý định như đã xong, ghi key/mật khẩu vào checkpoint, ghi đè thay đổi chưa commit của user."
                }
            };
        }

        /// <summary>Đồng bộ skill đóng kèm vào thư mục user: ghi đè bản mới khi khác nội dung,
        /// dọn file đóng kèm cũ đã đổi tên (nếu đúng bản gốc của VibeLor), giữ nguyên skill user tự thêm.</summary>
        public static void SeedBundledSkills(string bundledDir, string targetDir)
        {
            if (string.IsNullOrWhiteSpace(bundledDir) || string.IsNullOrWhiteSpace(targetDir)) return;
            if (!Directory.Exists(bundledDir)) return;
            Directory.CreateDirectory(targetDir);

            foreach (var src in Directory.GetFiles(bundledDir, "*.md"))
            {
                try
                {
                    string dest = Path.Combine(targetDir, Path.GetFileName(src));
                    string hashFile = dest + ".vibelor-hash";
                    byte[] srcBytes = File.ReadAllBytes(src);
                    string srcHash = HashBytes(srcBytes);
                    if (!File.Exists(dest))
                    {
                        File.WriteAllBytes(dest, srcBytes);
                        File.WriteAllText(hashFile, srcHash);
                    }
                    else
                    {
                        string destHash = HashBytes(File.ReadAllBytes(dest));
                        string seededHash = File.Exists(hashFile) ? File.ReadAllText(hashFile).Trim() : null;
                        // Chỉ ghi đè khi file đích đúng bản VibeLor đã seed lần trước;
                        // user đã sửa tay thì giữ nguyên, không nuốt sửa đổi.
                        if (seededHash != null && destHash == seededHash && destHash != srcHash)
                        {
                            File.WriteAllBytes(dest, srcBytes);
                            File.WriteAllText(hashFile, srcHash);
                        }
                        else if (seededHash == null && destHash == srcHash)
                        {
                            File.WriteAllText(hashFile, srcHash);
                        }
                    }
                }
                catch { }
            }

            foreach (var legacy in LegacyBundledFiles)
            {
                try
                {
                    string oldPath = Path.Combine(targetDir, legacy);
                    if (!File.Exists(oldPath)) continue;
                    string head = File.ReadAllText(oldPath);
                    if (head.StartsWith("# 01 — Vibe Coding A-Z", StringComparison.Ordinal))
                        File.Delete(oldPath);
                }
                catch { }
            }
        }

        private static string HashBytes(byte[] bytes)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        public static List<Skill> LoadUserSkills(string folder)
        {
            var list = new List<Skill>();
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return list;
            var files = Directory.GetFiles(folder, "*.md");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                try
                {
                    string raw = File.ReadAllText(f);
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    var skill = ParseSkillMarkdown(Path.GetFileNameWithoutExtension(f), raw);
                    if (skill != null && !string.IsNullOrWhiteSpace(skill.Body))
                        list.Add(skill);
                }
                catch { /* 1 file skill hỏng không làm sập thư viện */ }
            }
            return list;
        }

        public static Skill ParseSkillMarkdown(string fileStem, string raw)
        {
            string norm = (raw ?? "").TrimStart('\uFEFF').Replace("\r\n", "\n");
            string id = fileStem;
            string title = null;
            string description = null;
            string[] keywords = null;
            bool always = false;
            string body = norm.Trim();

            if (norm.StartsWith("---\n", StringComparison.Ordinal))
            {
                int end = norm.IndexOf("\n---", 4, StringComparison.Ordinal);
                if (end > 0)
                {
                    string header = norm.Substring(4, end - 4);
                    int after = end + 4;
                    if (after < norm.Length && norm[after] == '\n') after++;
                    body = norm.Substring(after).Trim();

                    foreach (var line in header.Split('\n'))
                    {
                        int colon = line.IndexOf(':');
                        if (colon <= 0) continue;
                        string key = line.Substring(0, colon).Trim().ToLowerInvariant();
                        string val = line.Substring(colon + 1).Trim().Trim('"', '\'');
                        if (val.Length == 0) continue;
                        if (val.StartsWith("[") && val.EndsWith("]"))
                            val = val.Substring(1, val.Length - 2);
                        switch (key)
                        {
                            case "id": id = val; break;
                            case "title": title = val; break;
                            case "description": description = val; break;
                            case "always": always = val.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                            case "keywords":
                                var kw = new List<string>();
                                foreach (var part in val.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                                {
                                    string k = part.Trim().ToLowerInvariant();
                                    if (k.Length > 0) kw.Add(k);
                                }
                                keywords = kw.ToArray();
                                break;
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(id)) id = fileStem;
            if (!always && (id.Equals("core", StringComparison.OrdinalIgnoreCase) ||
                            fileStem.Equals("00-core", StringComparison.OrdinalIgnoreCase)))
                always = true;

            if (string.IsNullOrWhiteSpace(title))
                title = ExtractFirstHeading(body) ?? fileStem;
            if (string.IsNullOrWhiteSpace(description))
                description = ExtractSummaryLine(body) ?? title;
            if (keywords == null)
                keywords = always ? new string[0] : FallbackKeywordsFor(fileStem, title);
            if (body.Length > MaxDiskSkillChars)
                body = body.Substring(0, MaxDiskSkillChars) + "\n…(cắt bớt cho vừa context)";

            return new Skill
            {
                Id = id,
                Title = title,
                Description = description,
                Keywords = keywords,
                AlwaysLoad = always,
                Body = body,
                FromDisk = true
            };
        }

        private static string ExtractFirstHeading(string body)
        {
            foreach (var rawLine in body.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("# ", StringComparison.Ordinal))
                    return line.Substring(2).Trim();
            }
            return null;
        }

        private static string ExtractSummaryLine(string body)
        {
            foreach (var rawLine in body.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                line = line.TrimStart('-', '*', ' ');
                return line.Length > 110 ? line.Substring(0, 110) + "…" : line;
            }
            return null;
        }

        // Hỗ trợ file .md không có frontmatter do người dùng tự thả vào thư mục skills.
        private static string[] FallbackKeywordsFor(string fileStem, string title)
        {
            string n = (fileStem ?? "").ToLowerInvariant();
            if (n.Contains("debug") || n.Contains("02"))
                return new[] { "lỗi", "bug", "error", "exception", "crash", "không chạy", "fix", "sửa lỗi", "debug" };
            if (n.Contains("csharp") || n.Contains("03"))
                return new[] { "c#", "csharp", ".net", "wpf", "winforms", "asp.net", "xaml", "nuget", "visual studio", "vs2022" };
            if (n.Contains("vision") || n.Contains("04"))
                return new[] { "vision", "camera", "ảnh", "opencv", "yolo", "detection", "kiểm tra lỗi", "defect", "unet", "u-net" };
            if (n.Contains("refactor") || n.Contains("05"))
                return new[] { "refactor", "tối ưu", "dọn", "clean", "đổi tên", "rename", "test", "review", "kiểm thử" };
            if (n.Contains("checkpoint") || n.Contains("06"))
                return new[] { "checkpoint", "rules", "context", "agents.md", "khôi phục", "undo", "git" };

            var tokens = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(n) && seen.Add(n)) tokens.Add(n);
            foreach (var part in n.Split(new[] { '-', '_', ' ', '.' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Length < 2 || IsAllDigits(part)) continue;
                if (seen.Add(part)) tokens.Add(part);
            }
            return tokens.ToArray();
        }

        private static bool IsAllDigits(string s)
        {
            for (int i = 0; i < s.Length; i++)
                if (s[i] < '0' || s[i] > '9') return false;
            return s.Length > 0;
        }

        /// <summary>Gộp built-in và skill trên đĩa: skill trên đĩa cùng Id ghi đè built-in, không trùng lặp.</summary>
        public static List<Skill> LoadAll(string userSkillsFolder)
        {
            var merged = new List<Skill>(BuiltIn());
            var diskSkills = LoadUserSkills(userSkillsFolder);
            foreach (var ds in diskSkills)
            {
                int existing = merged.FindIndex(x => string.Equals(x.Id, ds.Id, StringComparison.OrdinalIgnoreCase));
                if (existing >= 0) merged[existing] = ds;
                else merged.Add(ds);
            }
            return merged;
        }

        /// <summary>Chọn skill theo mô hình Cline/Continue:
        /// - Core luôn nạp (AlwaysLoad == true).
        /// - Specialist chỉ giữ metadata trong Catalog; khớp keywords mới nạp toàn văn, TỐI ĐA 1 specialist/lượt.
        /// - Không khớp specialist nào thì chỉ trả Core.</summary>
        public static SkillSelection SelectWithMetadata(string task, string userSkillsFolder)
        {
            var all = LoadAll(userSkillsFolder);
            var selection = new SkillSelection();
            string t = NormalizeForMatch(task);

            Skill bestSpecialist = null;
            int bestScore = 0;

            foreach (var s in all)
            {
                if (s.AlwaysLoad)
                {
                    selection.Core.Add(s);
                    continue;
                }
                selection.Catalog.Add(s);
                int score = ScoreSpecialist(s, t);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestSpecialist = s;
                }
            }

            if (bestScore > 0) selection.Specialist = bestSpecialist;
            return selection;
        }

        public static string NormalizeForMatch(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string decomposed = s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in decomposed)
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                    sb.Append(c == 'đ' ? 'd' : c);
            return sb.ToString();
        }

        private static bool IsAscii(string s)
        {
            foreach (char c in s) if (c > 127) return false;
            return true;
        }

        private static int ScoreSpecialist(Skill s, string lowerTask)
        {
            if (string.IsNullOrEmpty(lowerTask) || s.Keywords == null || s.Keywords.Length == 0) return 0;
            int hits = 0;
            int specificity = 0;
            foreach (var rawKw in s.Keywords)
            {
                string kw = NormalizeForMatch(rawKw);
                if (kw.Length == 0) continue;
                bool hit = kw.Length <= 4 && IsAscii(kw)
                    ? System.Text.RegularExpressions.Regex.IsMatch(lowerTask, @"(?<![a-z0-9])" + System.Text.RegularExpressions.Regex.Escape(kw) + @"(?![a-z0-9])")
                    : lowerTask.Contains(kw);
                if (hit)
                {
                    hits++;
                    specificity += kw.Length >= 5 ? 2 : 1;
                }
            }
            if (hits == 0) return 0;
            int score = hits * 10 + specificity;
            // Skill tùy chỉnh do người dùng thêm ưu tiên thắng khi hòa điểm với skill mặc định
            if (s.FromDisk && !BuiltInIds.Contains(s.Id)) score += 5;
            return score;
        }

        /// <summary>Trả danh sách skill sẽ nạp toàn văn: Core luôn có + tối đa 1 specialist khớp việc.</summary>
        public static List<Skill> Select(string task, string userSkillsFolder)
        {
            var sel = SelectWithMetadata(task, userSkillsFolder);
            var result = new List<Skill>(sel.Core);
            if (sel.Specialist != null) result.Add(sel.Specialist);
            return result;
        }

        /// <summary>Danh mục metadata specialist gọn (~100-150 token) đưa vào system prompt kiểu Cline.</summary>
        public static string FormatCatalog(SkillSelection selection)
        {
            if (selection == null || selection.Catalog.Count == 0) return "";
            var sb = new StringBuilder();
            sb.AppendLine("DANH MỤC SKILL CHUYÊN MÔN (metadata; nạp toàn văn tối đa 1 skill khớp việc):");
            foreach (var s in selection.Catalog)
            {
                bool active = selection.Specialist != null &&
                              string.Equals(selection.Specialist.Id, s.Id, StringComparison.OrdinalIgnoreCase);
                sb.Append("- ").Append(s.Id).Append(": ").Append(s.Description ?? s.Title);
                if (s.Keywords != null && s.Keywords.Length > 0)
                {
                    int take = Math.Min(4, s.Keywords.Length);
                    sb.Append(" [");
                    for (int i = 0; i < take; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        sb.Append(s.Keywords[i]);
                    }
                    sb.Append("]");
                }
                if (active) sb.Append(" -> ĐANG NẠP");
                sb.AppendLine();
            }
            return sb.ToString().TrimEnd();
        }
    }

    public static class PromptBuilder
    {
        public static string SystemPrompt(AiSettings s, IHostServices host, string task)
        {
            var selection = SkillLibrary.SelectWithMetadata(task, s.SkillsFolder);
            string mode = s.Mode == AgentMode.Plan
                ? "CHẾ ĐỘ PLAN: chỉ đọc code và lập kế hoạch chi tiết, KHÔNG sửa file, KHÔNG chạy lệnh ghi."
                : s.Mode == AgentMode.Chat
                ? "CHẾ ĐỘ CHAT: trả lời/giải thích dựa trên ngữ cảnh đã có, KHÔNG có tool trong chế độ này, không sửa file."
                : "CHẾ ĐỘ AGENT: tự làm A-Z bằng tool cho tới khi xong và build/test đạt, hoặc kẹt thật thì báo rõ.";

            var sb = new StringBuilder();
            sb.AppendLine("Bạn là trợ lý lập trình trong Visual Studio 2022. Trả lời tiếng Việt ngắn gọn, đúng việc.");
            sb.AppendLine(mode);
            if (s.Mode != AgentMode.Chat)
                sb.AppendLine("CHỌN PHƯƠNG ÁN: khi có từ 2 hướng sửa/làm hợp lý trở lên, yêu cầu mơ hồ, " +
                    "hoặc các phương án có đánh đổi/rủi ro khác nhau (vd sửa tối thiểu vs refactor, đổi API vs giữ tương thích), " +
                    "gọi tool ask_user_options với 2-4 phương án cụ thể để người dùng chọn — phương án khuyến nghị đặt đầu tiên, " +
                    "ghi '(khuyến nghị)' trong label, description nêu hệ quả/đánh đổi. Người dùng chọn xong mới thực thi đúng " +
                    "phương án đó. Việc hiển nhiên chỉ có một cách đúng thì làm luôn, không hỏi cho có.");

            if (host != null)
            {
                if (!string.IsNullOrEmpty(host.SolutionName)) sb.AppendLine("Solution: " + host.SolutionName);
                if (!string.IsNullOrEmpty(host.WorkspaceRoot)) sb.AppendLine("Workspace: " + host.WorkspaceRoot);
                if (!string.IsNullOrEmpty(host.ActiveFilePath)) sb.AppendLine("File đang mở: " + host.ActiveFilePath);
                if (!string.IsNullOrEmpty(host.SelectedText))
                    sb.AppendLine("Đoạn đang chọn:\n```\n" + ToolExecutor.Truncate(host.SelectedText, 4000) + "\n```");
            }

            // Luật người dùng tự thêm: chỉ rule ĐANG BẬT mới vào prompt.
            // System prompt dựng lại mỗi lượt nên bật/tắt rule là áp dụng
            // ngay lượt tiếp theo, không cần chat mới.
            string userRules = UserRules.FormatEnabled(s.Rules);
            if (userRules.Length > 0) { sb.AppendLine(); sb.AppendLine(userRules); }

            if (host != null)
            {
                string rules = WorkspaceRules.Load(host.WorkspaceRoot, host.ActiveFilePath,
                    s.DisabledWorkspaceRules);
                if (rules.Length > 0) { sb.AppendLine(); sb.AppendLine(rules); }
            }

            foreach (var core in selection.Core)
            {
                sb.AppendLine();
                sb.AppendLine("=== CORE SKILL: " + core.Title + " ===");
                sb.AppendLine(core.Body);
            }

            string catalog = SkillLibrary.FormatCatalog(selection);
            if (catalog.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine(catalog);
            }

            if (selection.Specialist != null)
            {
                sb.AppendLine();
                sb.AppendLine("=== SPECIALIST SKILL: " + selection.Specialist.Title + " ===");
                sb.AppendLine(selection.Specialist.Body);
            }

            if (!s.NativeToolCalling && s.Mode != AgentMode.Chat)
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
