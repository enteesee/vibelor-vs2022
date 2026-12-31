using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeLor.Core
{
    /// <summary>Một tệp đính kèm trong tin nhắn chat: ảnh (DataBase64, gửi
    /// dạng image_url cho model vision) hoặc file text/code (TextContent,
    /// gộp vào phần text). DataBase64 = null với Kind="image" nghĩa là dữ
    /// liệu ảnh đã bị gỡ khỏi lịch sử cũ để tiết kiệm token/file session
    /// (vẫn giữ Name/Kind để hiện placeholder) — không phải ảnh hỏng.</summary>
    public class ChatAttachment
    {
        public string Id;
        public string Name;
        public string Kind; // "image" | "text"
        public string MimeType;
        public string DataBase64; // chỉ ảnh; null = đã gỡ khỏi lịch sử cũ
        public string TextContent; // chỉ text/code
        public long SizeBytes; // dung lượng file gốc
        public int Width; // chỉ ảnh, 0 = không rõ
        public int Height; // chỉ ảnh, 0 = không rõ

        public bool IsImage
        {
            get { return string.Equals(Kind, "image", StringComparison.OrdinalIgnoreCase); }
        }

        public ChatAttachment Clone()
        {
            return new ChatAttachment
            {
                Id = Id,
                Name = Name,
                Kind = Kind,
                MimeType = MimeType,
                DataBase64 = DataBase64,
                TextContent = TextContent,
                SizeBytes = SizeBytes,
                Width = Width,
                Height = Height
            };
        }
    }

    /// <summary>Luật đính kèm dùng chung UI/Core: giới hạn số lượng/dung
    /// lượng, nhận diện ảnh theo magic bytes (không tin đuôi file/mime
    /// khai báo), whitelist file text/code, chặn file nhạy cảm/nhị phân,
    /// heuristic model có vision hay không. Mọi lỗi trả về là tiếng Việt
    /// rõ ràng để UI hiện thẳng cho người dùng.</summary>
    public static class AttachmentRules
    {
        public const int MaxCount = 8;
        public const long MaxImageBytes = 5L * 1024 * 1024;
        public const long MaxTextBytes = 512L * 1024;
        public const long MaxTotalBytes = 12L * 1024 * 1024;
        public const int MaxTextChars = 30000;

        /// <summary>Dung lượng tính vào giới hạn: SizeBytes nếu có, không thì
        /// ước lượng từ dữ liệu đang giữ (base64 ảnh / nội dung text).</summary>
        private static long EffectiveSize(ChatAttachment att)
        {
            if (att == null) return 0;
            if (att.SizeBytes > 0) return att.SizeBytes;
            if (att.IsImage && !string.IsNullOrEmpty(att.DataBase64))
                return (long)att.DataBase64.Length * 3 / 4;
            if (!string.IsNullOrEmpty(att.TextContent))
                return Encoding.UTF8.GetByteCount(att.TextContent);
            return 0;
        }

        /// <summary>Thêm vào danh sách đính kèm của một tin nhắn. Trả null
        /// khi đã thêm thành công; ngược lại trả lỗi tiếng Việt và KHÔNG
        /// thêm (danh sách giữ nguyên).</summary>
        public static string TryAdd(List<ChatAttachment> list, ChatAttachment att)
        {
            if (list == null) return "Danh sách đính kèm không hợp lệ.";
            if (att == null) return "Không có tệp đính kèm để thêm.";
            if (!att.IsImage && !string.Equals(att.Kind, "text", StringComparison.OrdinalIgnoreCase))
                return "Loại đính kèm \"" + (att.Kind ?? "") + "\" chưa hỗ trợ, chỉ ảnh + file text/code.";
            if (list.Count >= MaxCount)
                return "Đã đính kèm tối đa " + MaxCount + " tệp cho một tin nhắn. " +
                       "Bỏ bớt tệp cũ rồi thêm tiếp.";
            if (string.IsNullOrEmpty(att.Id))
                att.Id = Guid.NewGuid().ToString("N");
            foreach (var existing in list)
                if (existing != null && string.Equals(existing.Id, att.Id, StringComparison.Ordinal))
                    return "Tệp \"" + DisplayName(att) + "\" đã có trong danh sách đính kèm.";
            long size = EffectiveSize(att);
            if (att.IsImage && size > MaxImageBytes)
                return "Ảnh \"" + DisplayName(att) + "\" nặng " + FormatSize(size) +
                       ", vượt giới hạn " + FormatSize(MaxImageBytes) + "/ảnh. " +
                       "Nén/thu nhỏ ảnh rồi đính kèm lại.";
            if (!att.IsImage && size > MaxTextBytes)
                return "File text \"" + DisplayName(att) + "\" nặng " + FormatSize(size) +
                       ", vượt giới hạn " + FormatSize(MaxTextBytes) + "/file. " +
                       "Cắt lấy phần cần hỏi rồi đính kèm lại.";
            long total = size;
            foreach (var existing in list) total += EffectiveSize(existing);
            if (total > MaxTotalBytes)
                return "Tổng đính kèm sẽ là " + FormatSize(total) + ", vượt giới hạn " +
                       FormatSize(MaxTotalBytes) + " cho một tin nhắn. Bỏ bớt tệp rồi thêm tiếp.";
            list.Add(att);
            return null;
        }

        /// <summary>Đọc một file trên đĩa thành đính kèm. Ảnh nhận diện theo
        /// magic bytes (PNG/JPEG/GIF/WebP/BMP) bất kể đuôi file; file
        /// text/code theo whitelist đuôi, chặn file nhạy cảm
        /// (ToolExecutor.IsSensitiveFile) và nội dung nhị phân (NUL).
        /// Trả null + error tiếng Việt khi không đính kèm được.</summary>
        public static ChatAttachment FromFile(string path, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(path))
            {
                error = "Chưa chọn file để đính kèm.";
                return null;
            }
            string name = Path.GetFileName(path);
            if (ToolExecutor.IsSensitiveFile(path))
            {
                error = "File nhạy cảm \"" + name + "\" không đính kèm được để tránh rò " +
                        "secret lên gateway. Tự mở kiểm tra nếu cần.";
                return null;
            }
            FileInfo info;
            try { info = new FileInfo(path); }
            catch (Exception ex) { error = "Không đọc được file \"" + name + "\": " + ex.Message; return null; }
            if (!info.Exists)
            {
                error = "Không tìm thấy file \"" + name + "\" (đã bị di chuyển/xóa?).";
                return null;
            }
            // Đọc header trước để nhận diện ảnh theo magic bytes mà không
            // nạp cả file lớn vào RAM chỉ để rồi từ chối vì quá nặng.
            byte[] header;
            try
            {
                using (var fs = info.OpenRead())
                {
                    header = new byte[Math.Min(32, (int)Math.Min(info.Length, int.MaxValue))];
                    int read = 0;
                    while (read < header.Length)
                    {
                        int n = fs.Read(header, read, header.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (read < header.Length) Array.Resize(ref header, read);
                }
            }
            catch (Exception ex)
            {
                error = "Không đọc được file \"" + name + "\": " + ex.Message;
                return null;
            }

            string imageMime = DetectImageMime(header);
            if (imageMime != null)
            {
                if (info.Length > MaxImageBytes)
                {
                    error = "Ảnh \"" + name + "\" nặng " + FormatSize(info.Length) +
                            ", vượt giới hạn " + FormatSize(MaxImageBytes) + "/ảnh. " +
                            "Nén/thu nhỏ ảnh rồi đính kèm lại.";
                    return null;
                }
                byte[] bytes;
                try { bytes = File.ReadAllBytes(path); }
                catch (Exception ex)
                {
                    error = "Không đọc được file \"" + name + "\": " + ex.Message;
                    return null;
                }
                return FromImageBytes(name, bytes, imageMime, 0, 0, out error);
            }

            // Không phải ảnh thật: đuôi ảnh mà ruột không phải ảnh cũng rơi
            // vào nhánh dưới và bị từ chối rõ ràng, không gửi rác lên model.
            if (!IsTextFileName(name))
            {
                error = UnsupportedError(name);
                return null;
            }
            if (IsKnownBinaryMagic(header))
            {
                error = "File \"" + name + "\" là file nhị phân đội lốt text/code, " +
                        "không đính kèm được. Chỉ hỗ trợ ảnh + file text/code thật.";
                return null;
            }
            if (info.Length > MaxTextBytes)
            {
                error = "File text \"" + name + "\" nặng " + FormatSize(info.Length) +
                        ", vượt giới hạn " + FormatSize(MaxTextBytes) + "/file. " +
                        "Cắt lấy phần cần hỏi (vd đoạn log lỗi) rồi đính kèm lại.";
                return null;
            }
            byte[] raw;
            try { raw = File.ReadAllBytes(path); }
            catch (Exception ex)
            {
                error = "Không đọc được file \"" + name + "\": " + ex.Message;
                return null;
            }
            string content = DecodeText(raw);
            if (content.IndexOf('\0') >= 0)
            {
                error = "File \"" + name + "\" chứa dữ liệu nhị phân (ký tự NUL), " +
                        "không phải text/code. Chỉ hỗ trợ ảnh + file text/code.";
                return null;
            }
            if (content.Length > MaxTextChars)
            {
                content = content.Substring(0, MaxTextChars) +
                    "\n…(đã cắt bớt: file dài hơn " + MaxTextChars.ToString("N0") +
                    " ký tự, chỉ gửi phần đầu cho model)…";
            }
            return new ChatAttachment
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                Kind = "text",
                MimeType = "text/plain",
                TextContent = content,
                SizeBytes = info.Length
            };
        }

        /// <summary>Ảnh từ byte có sẵn (dán từ clipboard, chụp màn hình...).
        /// Mime thật lấy theo magic bytes, không tin mimeType khai báo.
        /// width/height để UI hiện kích thước, 0 = không rõ.</summary>
        public static ChatAttachment FromImageBytes(string name, byte[] bytes, string mimeType,
            int width, int height, out string error)
        {
            error = null;
            if (bytes == null || bytes.Length == 0)
            {
                error = "Ảnh đính kèm rỗng, không có dữ liệu để gửi.";
                return null;
            }
            string detected = DetectImageMime(bytes);
            if (detected == null)
            {
                error = "Không nhận diện được ảnh" +
                        (string.IsNullOrWhiteSpace(name) ? "" : " \"" + name.Trim() + "\"") +
                        ": chỉ hỗ trợ PNG/JPEG/GIF/WebP/BMP thật (kiểm tra theo nội dung file, " +
                        "không theo đuôi file).";
                return null;
            }
            if (bytes.Length > MaxImageBytes)
            {
                error = "Ảnh \"" + (string.IsNullOrWhiteSpace(name) ? "đính kèm" : name.Trim()) +
                        "\" nặng " + FormatSize(bytes.Length) + ", vượt giới hạn " +
                        FormatSize(MaxImageBytes) + "/ảnh. Nén/thu nhỏ ảnh rồi đính kèm lại.";
                return null;
            }
            string display = string.IsNullOrWhiteSpace(name)
                ? "anh-dinh-kem" + ExtensionForMime(detected) : name.Trim();
            return new ChatAttachment
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = display,
                Kind = "image",
                MimeType = detected,
                DataBase64 = Convert.ToBase64String(bytes),
                SizeBytes = bytes.Length,
                Width = Math.Max(0, width),
                Height = Math.Max(0, height)
            };
        }

        /// <summary>Nhận diện ảnh theo magic bytes đầu file. Trả mime
        /// (image/png...) hoặc null nếu không phải PNG/JPEG/GIF/WebP/BMP.</summary>
        public static string DetectImageMime(byte[] bytes)
        {
            if (bytes == null) return null;
            // PNG: 89 50 4E 47 0D 0A 1A 0A
            if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E &&
                bytes[3] == 0x47 && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A &&
                bytes[7] == 0x0A)
                return "image/png";
            // JPEG: FF D8 FF
            if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
                return "image/jpeg";
            // GIF: GIF87a / GIF89a
            if (bytes.Length >= 6 && bytes[0] == 'G' && bytes[1] == 'I' && bytes[2] == 'F' &&
                bytes[3] == '8' && (bytes[4] == '7' || bytes[4] == '9') && bytes[5] == 'a')
                return "image/gif";
            // WebP: RIFF....WEBP
            if (bytes.Length >= 12 && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' &&
                bytes[3] == 'F' && bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' &&
                bytes[11] == 'P')
                return "image/webp";
            // BMP: "BM" + 4 byte reserved bằng 0 (chỉ "BM" thì file text
            // bắt đầu bằng chữ BM cũng dính oan).
            if (bytes.Length >= 14 && bytes[0] == 'B' && bytes[1] == 'M' &&
                bytes[6] == 0 && bytes[7] == 0 && bytes[8] == 0 && bytes[9] == 0)
                return "image/bmp";
            return null;
        }

        /// <summary>Heuristic tên model có nhìn được ảnh không — chỉ để UI
        /// cảnh báo/gợi ý, không phải cam kết: gateway/model thật từ chối
        /// ảnh thì ApiClient tự gửi lại không kèm ảnh. Tên rỗng = false.</summary>
        public static bool ModelLikelyVision(string model)
        {
            if (string.IsNullOrWhiteSpace(model)) return false;
            string m = model.Trim().ToLowerInvariant();
            // Model không phải chat/vision dù tên có chứa từ khóa vision.
            foreach (var marker in new[] { "embedding", "rerank", "whisper", "tts",
                         "dall-e", "stable-diffusion", "imagen", "sora", "veo" })
                if (m.Contains(marker)) return false;
            foreach (var marker in new[] { "vision", "multimodal", "llava", "pixtral",
                         "mllama", "internvl", "minicpm-v", "glm-4v", "step-1v",
                         "kimi-vl", "paligemma", "molmo", "smolvlm", "qvq",
                         "-vl", "vl-", "-vlm", "vlm-", "gpt-4o", "gpt-4.1", "gpt-5",
                         "chatgpt-4o", "claude", "gemini", "llama-4", "grok-4" })
                if (m.Contains(marker)) return true;
            if (Regex.IsMatch(m, @"qwen[^/]*vl")) return true; // qwen2.5-vl, qwen-vl-max...
            if (Regex.IsMatch(m, @"glm-4(\.\d+)?v")) return true; // glm-4.1v, glm-4.5v...
            // o1/o3/o4 (o1-mini, openai/o3, o4-mini) — phải đứng riêng
            // thành đoạn tên, tránh dính oan kiểu "model-o12", "foo1".
            if (Regex.IsMatch(m, @"(^|[/\-_])o[134]([\-./_]|$)")) return true;
            return false;
        }

        /// <summary>Dung lượng kiểu Việt Nam: "812 B", "12,4 KB", "1,2 MB"
        /// (dấu phẩy thập phân, bỏ ",0" thừa). Không phụ thuộc culture máy.</summary>
        public static string FormatSize(long bytes)
        {
            if (bytes <= 0) return "0 B";
            string[] units = { "B", "KB", "MB", "GB" };
            double value = bytes;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }
            // Làm tròn 1 chữ số thập phân mà thành 1024,0 thì đẩy lên đơn vị trên.
            if (unit > 0 && unit < units.Length - 1 && Math.Round(value, 1) >= 1024)
            {
                value /= 1024;
                unit++;
            }
            if (unit == 0) return bytes + " B";
            string text = value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            if (text.EndsWith(".0")) text = text.Substring(0, text.Length - 2);
            return text.Replace('.', ',') + " " + units[unit];
        }

        /// <summary>Phần text gửi model cho một đính kèm khi không gửi được
        /// dữ liệu gốc: file text/code gộp nguyên nội dung; ảnh (model
        /// không vision / đã tắt gửi ảnh / dữ liệu đã gỡ khỏi lịch sử cũ)
        /// thành placeholder để model biết có ảnh nhưng không thấy được.</summary>
        public static string TextBlockForModel(ChatAttachment att)
        {
            if (att == null) return "";
            if (att.IsImage)
                return "[Ảnh đính kèm: " + DisplayName(att) +
                       " — không gửi được cho model này]";
            if (string.Equals(att.Kind, "text", StringComparison.OrdinalIgnoreCase))
                return "--- Tệp đính kèm: " + DisplayName(att) + " (" +
                       FormatSize(EffectiveSize(att)) + ") ---\n" + (att.TextContent ?? "");
            return "[Tệp đính kèm: " + DisplayName(att) +
                   " — không gửi được cho model này]";
        }

        /// <summary>Bản sao độc lập của danh sách (null -> danh sách rỗng,
        /// không bao giờ trả null) để draft UI/queue/history không đụng
        /// lẫn nhau khi sửa/xóa đính kèm.</summary>
        public static List<ChatAttachment> CloneList(List<ChatAttachment> src)
        {
            var result = new List<ChatAttachment>();
            if (src != null)
                foreach (var att in src)
                    if (att != null) result.Add(att.Clone());
            return result;
        }

        private static string DisplayName(ChatAttachment att)
        {
            return string.IsNullOrWhiteSpace(att.Name) ? "(không tên)" : att.Name.Trim();
        }

        private static string ExtensionForMime(string mime)
        {
            switch (mime)
            {
                case "image/jpeg": return ".jpg";
                case "image/gif": return ".gif";
                case "image/webp": return ".webp";
                case "image/bmp": return ".bmp";
                default: return ".png";
            }
        }

        private static string UnsupportedError(string name)
        {
            string ext = Path.GetExtension(name);
            string shown = string.IsNullOrEmpty(ext) ? name : ext;
            return "File \"" + name + "\" (" + shown + ") chưa hỗ trợ đính kèm: " +
                   "chỉ ảnh (PNG/JPEG/GIF/WebP/BMP) + file text/code. " +
                   "PDF/Office/zip/exe/dll chưa đọc được — hãy chụp màn hình, " +
                   "copy nội dung ra file text, hoặc trích đoạn cần hỏi.";
        }

        // Magic của file nhị phân phổ biến đội lốt đuôi text/code.
        private static bool IsKnownBinaryMagic(byte[] b)
        {
            if (b == null || b.Length < 4) return false;
            if (b[0] == 'P' && b[1] == 'K' && b[2] == 3 && b[3] == 4) return true; // zip/docx/xlsx...
            if (b[0] == '%' && b[1] == 'P' && b[2] == 'D' && b[3] == 'F') return true; // pdf
            if (b[0] == 'M' && b[1] == 'Z') return true; // exe/dll
            if (b[0] == 0x7F && b[1] == 'E' && b[2] == 'L' && b[3] == 'F') return true; // ELF
            if (b[0] == 0xD0 && b[1] == 0xCF && b[2] == 0x11 && b[3] == 0xE0) return true; // Office cũ OLE
            if (b[0] == 0x1F && b[1] == 0x8B) return true; // gzip
            if (b[0] == 'R' && b[1] == 'a' && b[2] == 'r' && b[3] == '!') return true; // rar
            if (b[0] == '7' && b[1] == 'z' && b[2] == 0xBC && b[3] == 0xAF) return true; // 7z
            return false;
        }

        private static readonly HashSet<string> TextExtensions = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".text", ".log", ".md", ".markdown", ".rst",
            ".json", ".jsonc", ".xml", ".xaml", ".csv", ".tsv",
            ".yml", ".yaml", ".toml", ".ini", ".cfg", ".conf", ".config", ".properties",
            ".cs", ".csx", ".cpp", ".cxx", ".cc", ".c", ".h", ".hpp", ".hh",
            ".java", ".py", ".js", ".mjs", ".cjs", ".ts", ".jsx", ".tsx", ".vue",
            ".html", ".htm", ".css", ".scss", ".less", ".sass",
            ".sql", ".sh", ".bash", ".zsh", ".ps1", ".psm1", ".bat", ".cmd",
            ".csproj", ".vbproj", ".fsproj", ".sln", ".props", ".targets",
            ".fs", ".fsx", ".vb", ".go", ".rs", ".rb", ".php", ".swift",
            ".kt", ".kts", ".scala", ".pl", ".lua", ".r", ".dart",
            ".proto", ".graphql", ".diff", ".patch", ".gitignore", ".editorconfig",
            ".gradle", ".cmake", ".mk", ".asm", ".s"
        };

        private static readonly HashSet<string> TextFileNames = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase)
        {
            "Dockerfile", "Makefile", "CMakeLists.txt", ".gitignore",
            ".editorconfig", "LICENSE", "README", "CHANGELOG"
        };

        private static bool IsTextFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (TextFileNames.Contains(name)) return true;
            string ext = Path.GetExtension(name);
            return ext.Length > 0 && TextExtensions.Contains(ext);
        }

        // Giải mã text: BOM UTF-8/UTF-16 theo DetectEncoding sẵn có; không
        // BOM thì thử UTF-8 chặt, hỏng mới fallback bảng mã tiếng Việt
        // Windows-1258 (file log/code cũ trên máy công ty), cuối cùng là
        // UTF-8 thay ký tự hỏng — không bao giờ ném lỗi vì encoding.
        private static string DecodeText(byte[] raw)
        {
            int bom;
            var enc = ToolExecutor.DetectEncoding(raw, out bom);
            if (bom > 0) return enc.GetString(raw, bom, raw.Length - bom);
            try
            {
                return new UTF8Encoding(false, true).GetString(raw);
            }
            catch (DecoderFallbackException)
            {
                try { return Encoding.GetEncoding(1258).GetString(raw); }
                catch { return new UTF8Encoding(false).GetString(raw); }
            }
        }
    }
}
