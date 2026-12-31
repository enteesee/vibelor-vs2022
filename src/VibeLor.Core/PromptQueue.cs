using System;
using System.Collections.Generic;

namespace VibeLor.Core
{
    /// <summary>Một tin nhắn đang chờ trong hàng đợi (queue) của phiên chat.</summary>
    public sealed class QueuedPrompt
    {
        public string Id { get; internal set; }
        public string Text { get; internal set; }
        /// <summary>Tệp đính kèm của mục này (không bao giờ null ở mục do
        /// queue tạo; rỗng = không đính kèm). Text có thể rỗng khi có
        /// đính kèm — Agent tự dùng câu mặc định khi chạy.</summary>
        public List<ChatAttachment> Attachments { get; internal set; }
    }

    /// <summary>
    /// Hàng đợi tin nhắn kiểu Cline/Copilot: AI đang xử lý mà người dùng gửi
    /// tiếp thì tin vào queue thay vì bị chặn; lượt hiện tại xong (thành công)
    /// tự chạy mục đầu hàng đợi theo thứ tự FIFO. Mỗi mục sửa/xóa/đẩy lên đầu
    /// được ngay trên ô nhập. Bấm Dừng hoặc lượt lỗi thì queue chuyển sang
    /// Tạm dừng (giữ nguyên, không tự chạy tiếp) — người dùng bấm Tiếp tục mới
    /// chạy, tránh AI đi sai hướng mà vẫn đốt token chạy mù các mục sau.
    /// Đang sửa mục đầu hàng đợi thì mục đó được giữ lại (không tự chạy giữa
    /// lúc sửa); sửa mục phía sau không chặn mục đầu.
    /// Logic thuần ở Core để test được không cần WPF/VS.
    /// </summary>
    public sealed class PromptQueue
    {
        public const int MaxItems = 10;

        private readonly List<QueuedPrompt> _items = new List<QueuedPrompt>();

        public IReadOnlyList<QueuedPrompt> Items { get { return _items; } }
        public int Count { get { return _items.Count; } }
        public bool IsFull { get { return _items.Count >= MaxItems; } }

        /// <summary>Queue đang tạm dừng (sau khi bấm Dừng / lượt lỗi): giữ nguyên
        /// các mục, chỉ chạy tiếp khi người dùng bấm Tiếp tục.</summary>
        public bool IsPaused { get; private set; }
        public string PauseReason { get; private set; }

        /// <summary>Mục đang được sửa trong ô nhập prompt (null = không sửa).</summary>
        public string EditingId { get; private set; }

        /// <summary>Thêm vào cuối hàng đợi. Trả về mục đã thêm, hoặc null khi
        /// tin trống không kèm tệp / hàng đợi đã đầy (MaxItems) — caller giữ
        /// nguyên chữ + đính kèm trong ô nhập và báo rõ, không nuốt tin.
        /// Đính kèm được clone: draft UI sửa/xóa sau đó không đụng queue.</summary>
        public QueuedPrompt Enqueue(string text, List<ChatAttachment> attachments = null)
        {
            var cloned = AttachmentRules.CloneList(attachments);
            if ((string.IsNullOrWhiteSpace(text) && cloned.Count == 0) || IsFull) return null;
            var item = new QueuedPrompt
            {
                Id = Guid.NewGuid().ToString("N"),
                Text = (text ?? "").Trim(),
                Attachments = cloned
            };
            _items.Add(item);
            return item;
        }

        public QueuedPrompt Find(string id)
        {
            if (id == null) return null;
            foreach (var item in _items)
                if (item.Id == id) return item;
            return null;
        }

        public int IndexOf(string id)
        {
            if (id == null) return -1;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Id == id) return i;
            return -1;
        }

        /// <summary>Xóa một mục. Xóa đúng mục đang sửa thì thoát trạng thái sửa.</summary>
        public bool Remove(string id)
        {
            int idx = IndexOf(id);
            if (idx < 0) return false;
            _items.RemoveAt(idx);
            if (EditingId == id) EditingId = null;
            if (_items.Count == 0) { IsPaused = false; PauseReason = null; }
            return true;
        }

        public void Clear()
        {
            _items.Clear();
            EditingId = null;
            IsPaused = false;
            PauseReason = null;
        }

        /// <summary>Đẩy một mục lên đầu hàng đợi (ưu tiên chạy tiếp theo),
        /// giữ nguyên thứ tự tương đối của các mục còn lại.</summary>
        public bool MoveToFront(string id)
        {
            int idx = IndexOf(id);
            if (idx <= 0) return idx == 0;
            var item = _items[idx];
            _items.RemoveAt(idx);
            _items.Insert(0, item);
            return true;
        }

        /// <summary>Bắt đầu sửa một mục: trả về nội dung để hiện trong ô nhập,
        /// mục giữ nguyên vị trí trong hàng đợi. Đang sửa mục khác thì chuyển
        /// sang mục này (caller tự quyết lưu/hủy bản sửa cũ trước khi gọi).</summary>
        public string BeginEdit(string id)
        {
            var item = Find(id);
            if (item == null) return null;
            EditingId = id;
            return item.Text;
        }

        /// <summary>Lưu bản sửa vào đúng vị trí cũ, giữ nguyên đính kèm của
        /// mục. Nội dung trống = xóa mục (sửa thành rỗng thì không còn gì
        /// để chạy). Trả về false khi không có mục nào đang sửa. Muốn sửa
        /// cả đính kèm (kể cả text rỗng mà vẫn giữ tệp) dùng overload
        /// CommitEdit(text, attachments).</summary>
        public bool CommitEdit(string text)
        {
            if (EditingId == null) return false;
            string id = EditingId;
            EditingId = null;
            if (string.IsNullOrWhiteSpace(text)) { Remove(id); return true; }
            var item = Find(id);
            if (item == null) return false;
            item.Text = text.Trim();
            return true;
        }

        /// <summary>Lưu bản sửa kèm danh sách đính kèm MỚI (clone, draft UI
        /// sửa tiếp không đụng queue; null/rỗng = không còn đính kèm).
        /// Text trống mà còn đính kèm thì giữ mục; trống cả hai = xóa mục.
        /// Trả về false khi không có mục nào đang sửa.</summary>
        public bool CommitEdit(string text, List<ChatAttachment> attachments)
        {
            if (EditingId == null) return false;
            string id = EditingId;
            EditingId = null;
            var cloned = AttachmentRules.CloneList(attachments);
            if (string.IsNullOrWhiteSpace(text) && cloned.Count == 0) { Remove(id); return true; }
            var item = Find(id);
            if (item == null) return false;
            item.Text = (text ?? "").Trim();
            item.Attachments = cloned;
            return true;
        }

        public void CancelEdit()
        {
            EditingId = null;
        }

        /// <summary>Đẩy lại đầu hàng đợi khi lượt chưa khởi động được (chưa
        /// cấu hình API): mục đã dequeue không bị mất, đính kèm clone theo
        /// (text trống mà có đính kèm vẫn đẩy lại được).</summary>
        public bool RequeueFront(string text, List<ChatAttachment> attachments = null)
        {
            var cloned = AttachmentRules.CloneList(attachments);
            if ((string.IsNullOrWhiteSpace(text) && cloned.Count == 0) || IsFull) return false;
            _items.Insert(0, new QueuedPrompt
            {
                Id = Guid.NewGuid().ToString("N"),
                Text = (text ?? "").Trim(),
                Attachments = cloned
            });
            return true;
        }

        public void Pause(string reason)
        {
            if (_items.Count == 0) return;
            IsPaused = true;
            PauseReason = reason;
        }

        public void Resume()
        {
            IsPaused = false;
            PauseReason = null;
        }

        /// <summary>Mục sắp chạy có đang bị giữ vì người dùng đang sửa nó không.</summary>
        public bool IsHeadHeldForEdit
        {
            get { return _items.Count > 0 && EditingId != null && _items[0].Id == EditingId; }
        }

        /// <summary>Lấy mục đầu hàng đợi để chạy. Không lấy khi: rỗng, đang tạm
        /// dừng, hoặc mục đầu đang được sửa (chờ lưu/hủy mới chạy bản đúng).</summary>
        public bool TryDequeueNext(out QueuedPrompt item)
        {
            item = null;
            if (_items.Count == 0 || IsPaused || IsHeadHeldForEdit) return false;
            item = _items[0];
            _items.RemoveAt(0);
            return true;
        }

        /// <summary>Dòng đầu để hiện trên khay hàng đợi (chỉ 1 dòng, cắt đuôi
        /// bằng … khi dài) + số dòng còn lại phía sau để UI gắn nhãn "+n dòng".</summary>
        public static string FirstLinePreview(string text, int maxLength, out int extraLines)
        {
            extraLines = 0;
            if (string.IsNullOrWhiteSpace(text)) return "";
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            string first = "";
            int firstIndex = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length > 0) { first = lines[i].Trim(); firstIndex = i; break; }
            }
            if (firstIndex < 0) return "";
            for (int i = firstIndex + 1; i < lines.Length; i++)
                if (lines[i].Trim().Length > 0) extraLines++;
            if (maxLength > 1 && first.Length > maxLength)
                first = first.Substring(0, maxLength - 1).TrimEnd() + "…";
            return first;
        }
    }
}
