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
        private readonly string _root;
        private readonly Func<string, string> _resolve; // rel -> full, đã kẹp trong workspace
        private string _activeId;
        private readonly HashSet<string> _recorded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public string ActiveId { get { return _activeId; } }
        public string StoreDir { get { return Path.Combine(_root, ".vibelor", "checkpoints"); } }

        public CheckpointManager(string workspaceRoot, Func<string, string> resolvePath)
        {
            _root = workspaceRoot;
            _resolve = resolvePath;
        }

        /// <summary>Bắt đầu checkpoint mới (gọi đầu mỗi lượt agent). Chưa ghi file nào cho tới
        /// lần sửa đầu tiên — lượt chỉ đọc thì không để lại rác (manifest rỗng bị dọn khi restore/list).</summary>
        public string Begin(string label)
        {
            _activeId = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            _recorded.Clear();
            string dir = Path.Combine(StoreDir, _activeId);
            Directory.CreateDirectory(dir);
            WriteManifest(dir, label ?? "", new JArray());
            Prune(20);
            return _activeId;
        }

        /// <summary>Ghi bản gốc của file sắp bị sửa/xóa (chỉ lần đầu trong checkpoint).
        /// relPath tương đối workspace, oldContent null = file chưa tồn tại.</summary>
        public void RecordBeforeChange(string relPath, string oldContent)
        {
            if (_activeId == null || string.IsNullOrEmpty(relPath)) return;
            if (!_recorded.Add(relPath)) return;
            try
            {
                string dir = Path.Combine(StoreDir, _activeId);
                Directory.CreateDirectory(dir);
                var manifest = ReadManifest(dir);
                var files = (JArray)manifest["files"];
                string blob = null;
                if (oldContent != null)
                {
                    blob = files.Count.ToString("D4") + ".blob";
                    File.WriteAllText(Path.Combine(dir, blob), oldContent, new UTF8Encoding(false));
                }
                files.Add(new JObject
                {
                    ["path"] = relPath,
                    ["existed"] = oldContent != null,
                    ["blob"] = blob
                });
                File.WriteAllText(Path.Combine(dir, "manifest.json"), manifest.ToString(Formatting.None));
            }
            catch { /* checkpoint lỗi không được chặn việc sửa file */ }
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
            string dir = Path.Combine(StoreDir, id);
            if (!Directory.Exists(dir)) throw new Exception("Không thấy checkpoint " + id + ".");
            var manifest = ReadManifest(dir);
            var restored = new List<string>();
            foreach (var f in (JArray)manifest["files"])
            {
                string rel = (string)f["path"];
                string full = _resolve(rel); // kẹp workspace, manifest bị sửa tay cũng không thoát được
                bool existed = (bool?)f["existed"] ?? false;
                if (!existed)
                {
                    if (File.Exists(full)) File.Delete(full);
                }
                else
                {
                    string blob = (string)f["blob"];
                    string content = File.ReadAllText(Path.Combine(dir, blob));
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    File.WriteAllText(full, content, new UTF8Encoding(false));
                }
                restored.Add(rel);
            }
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
