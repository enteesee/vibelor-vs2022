---
id: checkpoint-context
title: Checkpoint / Rules / Quản lý context
description: Việc dài nhiều phiên, rules dự án & nén context
keywords: checkpoint, rules, context, agents.md, khôi phục, undo, resume, tiếp tục, nhiều phiên, dài, giai đoạn, git
---
# Checkpoint / Rules / Quản lý context (cho việc dài nhiều phiên)

Chỉ dùng cho việc >6 bước, nhiều phiên hoặc context gần đầy. Việc nhỏ làm xong ngay không tạo checkpoint.

## Quy trình bắt buộc
1. **Đọc luật dự án & trạng thái thật**: kiểm tra `AGENTS.md`, `.vibelor/rules`, `.vibelor/checkpoint.md` (nếu có) cùng `git_status`/`git_diff`. Nếu checkpoint lệch repo thật, luôn tin repo thật.
2. **Chia giai đoạn bàn giao được**: mỗi giai đoạn xong = build/test xanh + cập nhật checkpoint. Không ôm hết một lượt.
3. **Một file checkpoint duy nhất** (`.vibelor/checkpoint.md`, ≤60 dòng): cập nhật bằng `edit_file` sau mỗi lát xanh hoặc trước khi dừng. Ghi sự thật đã kiểm chứng: Mục tiêu, Đã xong (file + build/test), Đang làm, Chưa làm, Quyết định đã chốt, Lỗi đang kẹt, Bước tiếp theo.
4. **Nén context khi phiên dài**: khi lịch sử sắp bị cắt hoặc bắt đầu lặp, tóm tắt gọn nhưng BẮT BUỘC giữ 4 thứ: (a) lỗi nguyên văn đang kẹt, (b) quyết định đã chốt, (c) file đã đổi, (d) kết quả build/test gần nhất.

## Bẫy lỗi thường gặp
- Ghi ý định như đã xong vào checkpoint -> chỉ ghi việc đã có bằng chứng tool.
- Ghi API key, mật khẩu, chuỗi kết nối nội bộ vào checkpoint/báo cáo -> tuyệt đối cấm.
- Ghi đè thay đổi chưa commit của người dùng hoặc tự ý switch/reset/commit/push khi chưa được yêu cầu rõ việc git.
- Chạy git qua `run_terminal` thay vì tool `git_*` (né hộp duyệt), hoặc tự giải quyết conflict bằng cách đoán nội dung.
- Luật dự án mâu thuẫn yêu cầu hiện tại -> dừng, nêu rõ mâu thuẫn để người dùng chọn.

## Kiểm chứng
- Đối chiếu `git_status` với mục "Đã xong" trong checkpoint; xác nhận không có bí mật trước khi bàn giao.
