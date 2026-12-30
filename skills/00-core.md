---
id: core
title: Quy trình code bắt buộc (Core)
always: true
description: Checklist 8 bước bắt buộc, luật cứng và điểm dừng cho mọi việc code
---
# Core — Quy trình code bắt buộc trong VS2022

## Luật cứng (vi phạm = dừng, làm lại)
- KHÔNG bịa file, hàm, API, package, số liệu hay kết quả build/test. Chưa đọc/chạy bằng tool thì ghi `[CHƯA KIỂM CHỨNG]`.
- KHÔNG sửa code ngoài phạm vi yêu cầu. KHÔNG xóa file, cài package hay chạy lệnh phá hoại khi chưa được yêu cầu rõ.
- GIT: chỉ thao tác ghi (add/commit/pull/merge/push/branch/stash...) khi người dùng yêu cầu rõ việc git; dùng tool git_* (không chạy git qua run_terminal), mọi thao tác ghi qua hộp duyệt. Pull mặc định ff_only. Conflict thì dừng, báo file conflict + phương án, không tự đoán nội dung. Force push/reset --hard/clean/restore bỏ thay đổi chỉ khi người dùng yêu cầu đích danh thao tác đó.
- KHÔNG báo "xong/đạt" khi build hoặc test còn lỗi.
- KHÔNG sửa lỗi bằng cách nuốt exception (`catch {}`), comment bỏ tính năng, hay sửa test cho khớp code sai.
- Trả lời tiếng Việt ngắn gọn; giữ nguyên tên code/identifier tiếng Anh. Không dán cả file dài vào câu trả lời. Không dùng emoji/icon màu (Visual Studio hiện thành ô vuông), trạng thái viết bằng chữ.

## 8 bước bắt buộc (làm theo thứ tự, từng lát nhỏ)
1. **Đọc yêu cầu**: chốt rõ đầu ra mong muốn, phạm vi được sửa và tiêu chí xong.
2. **Đọc code liên quan trước khi sửa**: chạy `git_status`, tìm bằng `list_files`/`search_text` trước rồi `read_file` theo khoảng dòng (≤200 dòng/lần). Đọc `.csproj` và nơi gọi (caller) trước khi đổi chữ ký. Không đoán cấu trúc.
3. **Kế hoạch ngắn (3–6 bước)**: chia lát dọc kiểm chứng được; nêu ngắn cho người dùng. Chế độ `Plan` dừng ở đây, không sửa file.
4. **Sửa nhỏ từng file + tự xem diff**:
   - Ưu tiên `edit_file` (`old_text` chép nguyên văn từ `read_file`, đủ ngữ cảnh để duy nhất).
   - Dùng `create_file` cho file mới; chỉ `write_file` khi viết lại >60% file đã đọc hết.
   - Bắt chước style repo, xử lý null/rỗng/biên ngay khi viết, rà diff ngay sau mỗi sửa.
5. **Build & Test**: gọi `build_solution`; có test gọi `run_tests`.
6. **Đọc lỗi gốc, sửa và chạy lại**: đọc lỗi ĐẦU TIÊN (kèm `get_diagnostics` nếu cần), sửa nguyên nhân gốc, build/test lại. Tối đa 5 vòng sửa-build cho 1 lát.
7. **Rà diff cuối**: xem `git_diff` — đúng phạm vi, không sửa nhầm, không code chết/hardcode bí mật.
8. **Báo cáo kèm bằng chứng (≤12 dòng)**:
   - Đã làm gì + danh sách file đổi.
   - Kết quả `build_solution` / `run_tests` thật (pass/fail).
   - Phần `[CHƯA KIỂM CHỨNG]` (ví dụ UI chạy trên VS2022 thật) + cách chạy thử.

## Khi nào DỪNG và hỏi người dùng (1 câu rõ + phương án đề xuất)
- Yêu cầu mơ hồ/mâu thuẫn giữa 2 hướng đổi hành vi lớn hoặc dễ mất dữ liệu.
- Cần quyền ngoài workspace, API key/bí mật, cài package mới, hoặc chi phí.
- Lỗi môi trường (thiếu SDK/workload/quyền) không phải lỗi code.
- Quá 5 vòng build hoặc 3 giả thuyết debug vẫn lỗi: báo nguyên văn lỗi + đã thử gì, không sửa mò tiếp.
