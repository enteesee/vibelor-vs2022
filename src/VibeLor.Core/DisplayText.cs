using System.Text;

namespace VibeLor.Core
{
    /// <summary>Chuẩn hóa chữ hiển thị trong Visual Studio: WPF/net48 không
    /// render được emoji màu (COLR) và nhiều ký tự pictograph — model trả
    /// lời kèm ✅/❌/🔥/▶ là hiện ô vuông (user báo 30/12/2026). Thay các
    /// ký tự đó bằng chữ/ký hiệu Segoe UI chắc chắn có, bỏ pictograph còn
    /// lại. Chỉ dùng cho chữ hiển thị (chat/thông báo/nhãn), KHÔNG áp lên
    /// code block/diff để copy vẫn nguyên văn.</summary>
    public static class DisplayText
    {
        public static string Sanitize(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                // Cặp surrogate (emoji ngoài BMP: 🔥🚀😀...) -> bỏ cả cặp
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
                    continue;
                }
                if (char.IsLowSurrogate(c)) continue;
                switch (c)
                {
                    case '✅': case '✔': case '✓': sb.Append("[OK]"); continue;
                    case '❌': case '✖': case '✗': case '✘': sb.Append("[X]"); continue;
                    case '⚠': sb.Append("(!)"); continue;
                    case '▶': case '►': sb.Append('>'); continue;
                    case '◀': case '◄': sb.Append('<'); continue;
                    case '■': case '▪': sb.Append('#'); continue;
                    case '▾': case '▼': sb.Append('v'); continue;
                    case '▸': sb.Append('>'); continue;
                    case '★': case '☆': sb.Append('*'); continue;
                    case '●': case '○': sb.Append('•'); continue;
                    case '↑': sb.Append('^'); continue;
                    case '↓': sb.Append('v'); continue;
                    case '›': sb.Append('>'); continue;
                    case '‹': sb.Append('<'); continue;
                    case '\uFE0F': case '\u200D': continue; // variation selector / ZWJ của emoji
                }
                int code = c;
                // Pictograph/dingbat còn lại (2600-27BF, 2B00-2BFF, 2300-23FF
                // trừ vài ký hiệu kỹ thuật Segoe UI có) -> bỏ, tránh ô vuông.
                if ((code >= 0x2600 && code <= 0x27BF) ||
                    (code >= 0x2B00 && code <= 0x2BFF) ||
                    (code >= 0x2300 && code <= 0x23FF && code != 0x2318))
                    continue;
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
