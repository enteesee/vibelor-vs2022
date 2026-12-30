using System;
using System.Collections.Generic;
using System.Text;

namespace VibeLor.Core
{
    public static class UnifiedDiff
    {
        public static string Create(string path, string oldText, string newText)
        {
            var a = Split(oldText);
            var b = Split(newText);
            var sb = new StringBuilder();
            sb.AppendLine("--- a/" + path);
            sb.AppendLine("+++ b/" + path);
            // LCS theo dòng, giới hạn kích thước để không treo với file lớn
            if (a.Length > 2000 || b.Length > 2000 || (long)a.Length * b.Length > 4000000)
            {
                sb.AppendLine("@@ file lớn: " + a.Length + " -> " + b.Length + " dòng (diff rút gọn) @@");
                int n = Math.Min(a.Length, b.Length);
                int shown = 0;
                for (int i = 0; i < n && shown < 200; i++)
                    if (a[i] != b[i]) { sb.AppendLine("-" + a[i]); sb.AppendLine("+" + b[i]); shown++; }
                return sb.ToString();
            }
            int[,] lcs = new int[a.Length + 1, b.Length + 1];
            for (int i = a.Length - 1; i >= 0; i--)
                for (int j = b.Length - 1; j >= 0; j--)
                    lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            var ops = new List<string>();
            int x = 0, y = 0;
            while (x < a.Length && y < b.Length)
            {
                if (a[x] == b[y]) { ops.Add(" " + a[x]); x++; y++; }
                else if (lcs[x + 1, y] >= lcs[x, y + 1]) { ops.Add("-" + a[x]); x++; }
                else { ops.Add("+" + b[y]); y++; }
            }
            while (x < a.Length) ops.Add("-" + a[x++]);
            while (y < b.Length) ops.Add("+" + b[y++]);
            // Chỉ in hunk quanh dòng thay đổi (±3 dòng ngữ cảnh)
            var keep = new bool[ops.Count];
            for (int i = 0; i < ops.Count; i++)
                if (ops[i][0] != ' ')
                    for (int k = Math.Max(0, i - 3); k <= Math.Min(ops.Count - 1, i + 3); k++) keep[k] = true;
            bool gap = false;
            for (int i = 0; i < ops.Count; i++)
            {
                if (!keep[i]) { if (!gap) { sb.AppendLine("@@ dòng " + (i + 1) + " … @@"); gap = true; } continue; }
                gap = false;
                sb.AppendLine(ops[i]);
            }
            return sb.ToString();
        }

        private static string[] Split(string s)
        {
            if (string.IsNullOrEmpty(s)) return new string[0];
            return s.Replace("\r\n", "\n").Split('\n');
        }
    }
}
