using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VibeLor.Core
{
    public class CheckpointInfo
    {
        public string Id;
        public string Label;
        public DateTime Created;
        public int FileCount;
    }

    /// <summary>Checkpoint khôi phục file kiểu Cline (bản gọn): trước khi agent sửa file đầu tiên
    /// trong một lượt chạy, bản gốc được chép vào .vibelor/checkpoints/&lt;id&gt;/ trong workspace.
    /// Restore đưa mọi file về đúng trạng thái lúc checkpoint (file agent tạo mới bị xóa,
    /// file agent xóa được dựng lại). Lưu trên đĩa nên đóng/mở VS vẫn khôi phục được.
    /// Thêm ".vibelor/" vào .gitignore của repo người dùng để không commit checkpoint.</summary>
    public class CheckpointManager
    {
        private readonly Func<string> _rootOf;
        private readonly Func<string, string> _resolve; // rel -> full, đã kẹp trong workspace
        private string _activeId;
        private string _activeLabel;
        private string _activeRoot;
        private readonly HashSet<string> _recorded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public string ActiveId { get { return _activeId; } }
        public string StoreDir { get { return Path.Combine(_rootOf(), ".vibelor", "checkpoints"); } }

        public CheckpointManager(Func<string> workspaceRoot, Func<string, string> resolvePath)
        {
            _rootOf = workspaceRoot;
            _resolve = resolvePath;
        }

        // Tương thích ngược cho caller/test cũ truyền root cố định.
        public CheckpointManager(string workspaceRoot, Func<string, string> resolvePath)
            : this(() => workspaceRoot, resolvePath) { }

        /// <summary>Bắt đầu checkpoint mới (gọi đầu mỗi lượt agent). Chưa ghi file nào cho tới
        /// lần sửa đầu tiên — lượt chỉ đọc thì không để lại rác (manifest rỗng bị dọn khi restore/list).</summary>
        public string Begin(string label)
        {
            // Chỉ ghi nhận ý định: thư mục/manifest/prune chỉ tạo khi sửa file đầu tiên,
            // lượt chỉ-đọc không xóa checkpoint cũ và không để rác.
            _activeId = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            _activeLabel = label ?? "";
            try { _activeRoot = _rootOf(); } catch { _activeRoot = null; }
            _recorded.Clear();
            return _activeId;
        }

        private string ActiveStoreDir
        {
            get { return Path.Combine(_activeRoot ?? _rootOf(), ".vibelor", "checkpoints"); }
        }

        private void EnsureGitignore()
        {
            try
            {
                string root = _activeRoot ?? _rootOf();
                if (!Directory.Exists(Path.Combine(root, ".git"))) return;
                string gi = Path.Combine(root, ".gitignore");
                string text = File.Exists(gi) ? File.ReadAllText(gi) : "";
                foreach (var line in text.Split('\n'))
                    if (line.Trim().TrimEnd('/') == ".vibelor") return;
                File.AppendAllText(gi, (text.Length > 0 && !text.EndsWith("\n") ? "\n" : "") + ".vibelor/\n");
            }
            catch { }
        }

        /// <summary>Ghi bản gốc của file sắp bị sửa/xóa (chỉ lần đầu trong checkpoint).
        /// relPath tương đối workspace, oldContent null = file chưa tồn tại.</summary>
        public void RecordBeforeChange(string relPath, string oldContent)
        {
            RecordBeforeChangeBytes(relPath,
                oldContent == null ? null : new UTF8Encoding(false).GetBytes(oldContent));
        }

        /// <summary>Ghi byte gốc trước khi sửa. Lỗi ghi checkpoint THROW để chặn sửa file:
        /// thà không sửa còn hơn sửa mà không khôi phục được.</summary>
        public void RecordBeforeChangeBytes(string relPath, byte[] oldBytes)
        {
            if (string.IsNullOrEmpty(relPath)) return;
            if (_activeId == null) Begin("");
            if (_recorded.Contains(relPath)) return;
            string dir = Path.Combine(ActiveStoreDir, _activeId);
            Directory.CreateDirectory(dir);
            EnsureGitignore();
            string manifestPath = Path.Combine(dir, "manifest.json");
            JObject manifest;
            if (File.Exists(manifestPath)) manifest = ReadManifest(dir);
            else { WriteManifest(dir, _activeLabel ?? "", new JArray()); manifest = ReadManifest(dir); Prune(20); }
            var files = (JArray)manifest["files"];
            string blob = null;
            if (oldBytes != null)
            {
                blob = files.Count.ToString("D4") + ".blob";
                File.WriteAllBytes(Path.Combine(dir, blob), oldBytes);
            }
            files.Add(new JObject
            {
                ["path"] = relPath,
                ["existed"] = oldBytes != null,
                ["blob"] = blob
            });
            string tmp = manifestPath + ".tmp";
            File.WriteAllText(tmp, manifest.ToString(Formatting.None));
            if (File.Exists(manifestPath)) File.Replace(tmp, manifestPath, null);
            else File.Move(tmp, manifestPath);
            _recorded.Add(relPath);
        }

        public List<CheckpointInfo> List()
        {
            var list = new List<CheckpointInfo>();
            if (!Directory.Exists(StoreDir)) return list;
            foreach (var dir in Directory.GetDirectories(StoreDir))
            {
                try
                {
                    var m = ReadManifest(dir);
                    int count = ((JArray)m["files"]).Count;
                    if (count == 0) continue; // lượt chỉ đọc
                    list.Add(new CheckpointInfo
                    {
                        Id = Path.GetFileName(dir),
                        Label = (string)m["label"] ?? "",
                        Created = DateTime.Parse((string)m["created"]),
                        FileCount = count
                    });
                }
                catch { }
            }
            list.Sort((a, b) => b.Created.CompareTo(a.Created));
            return list;
        }

        /// <summary>Khôi phục checkpoint (mặc định checkpoint gần nhất có thay đổi).
        /// Trả danh sách file đã đưa về bản gốc.</summary>
        public List<string> Restore(string id = null)
        {
            if (string.IsNullOrEmpty(id))
            {
                var all = List();
                if (all.Count == 0) throw new Exception("Chưa có checkpoint nào để khôi phục.");
                id = all[0].Id;
            }
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"^[\w\-]+$"))
                throw new Exception("Checkpoint id không hợp lệ: " + id);
            string dir = Path.Combine(StoreDir, id);
            if (!Directory.Exists(dir)) throw new Exception("Không thấy checkpoint " + id + ".");
            if (File.Exists(Path.Combine(dir, "restored.txt")))
                throw new Exception("Checkpoint này đã khôi phục rồi. Chạy agent lượt mới để tạo checkpoint mới.");
            var manifest = ReadManifest(dir);
            // Preflight toàn bộ trước khi đụng file đầu tiên: manifest/blob
            // hỏng ở file thứ 7 không được để 6 file đầu đã bị ghi đè dở dang.
            var plan = new List<string[]>();
            foreach (var f in (JArray)manifest["files"])
            {
                string rel = (string)f["path"];
                string full = _resolve(rel);
                bool existed = (bool?)f["existed"] ?? false;
                string blob = null;
                if (existed)
                {
                    blob = Path.GetFileName((string)f["blob"] ?? "");
                    if (!System.Text.RegularExpressions.Regex.IsMatch(blob, @"^\d{4,}\.blob$") ||
                        !File.Exists(Path.Combine(dir, blob)))
                        throw new Exception("Manifest checkpoint hỏng (blob thiếu/không hợp lệ): " + rel + " — chưa khôi phục file nào.");
                }
                plan.Add(new[] { rel, full, existed ? "1" : "0", blob });
            }
            var restored = new List<string>();
            foreach (var item in plan)
            {
                string rel = item[0], full = item[1];
                if (item[2] == "0")
                {
                    if (File.Exists(full)) File.Delete(full);
                }
                else
                {
                    byte[] bytes = File.ReadAllBytes(Path.Combine(dir, item[3]));
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    File.WriteAllBytes(full, bytes);
                }
                restored.Add(rel);
            }
            File.WriteAllText(Path.Combine(dir, "restored.txt"), DateTime.Now.ToString("o"));
            if (id == _activeId) { _activeId = null; _recorded.Clear(); }
            return restored;
        }

        private void Prune(int keep)
        {
            try
            {
                if (!Directory.Exists(StoreDir)) return;
                var dirs = new List<string>(Directory.GetDirectories(StoreDir));
                dirs.Sort(StringComparer.OrdinalIgnoreCase); // id bắt đầu bằng timestamp
                while (dirs.Count > keep)
                {
                    if (Path.GetFileName(dirs[0]) == _activeId) { dirs.RemoveAt(0); continue; }
                    try { Directory.Delete(dirs[0], true); } catch { }
                    dirs.RemoveAt(0);
                }
            }
            catch { }
        }

        private void WriteManifest(string dir, string label, JArray files)
        {
            var m = new JObject
            {
                ["label"] = label.Length > 120 ? label.Substring(0, 120) : label,
                ["created"] = DateTime.Now.ToString("o"),
                ["files"] = files
            };
            File.WriteAllText(Path.Combine(dir, "manifest.json"), m.ToString(Formatting.None));
        }

        private JObject ReadManifest(string dir)
        {
            return JObject.Parse(File.ReadAllText(Path.Combine(dir, "manifest.json")));
        }
    }
}
