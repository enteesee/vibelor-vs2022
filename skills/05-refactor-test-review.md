---
id: refactor-test-review
title: Refactor an toàn / Viết test / Review code
description: Refactor giữ hành vi, viết unit test, review mức S0-S3
keywords: refactor, tối ưu, dọn, clean, đổi tên, rename, test, unit test, kiểm thử, coverage, review, đánh giá, kiểm tra code, audit
---
# Refactor / Viết test / Review code

Chọn đúng 1 chế độ theo yêu cầu; KHÔNG trộn refactor với thêm tính năng hoặc sửa bug trong cùng 1 diff.

## 1. Refactor (bắt buộc giữ nguyên hành vi)
- **Chuẩn bị**: `git_status` + chạy `run_tests` TRƯỚC để lấy mốc. Chưa có test vùng rủi ro thì viết characterization test trước.
- **Tra cứu**: `search_text` mọi nơi dùng symbol sắp đổi/xóa (caller, XAML, config, reflection).
- **Thực hiện từng cụm nhỏ**: mỗi cụm 1 phép biến đổi -> `build_solution` + `run_tests` ngay. Cấm viết lại cả file khi chỉ sửa nhỏ; tối ưu hiệu năng phải đo trước/sau bằng số.
- **Kết thúc**: rà `git_diff`, chứng minh hành vi giữ nguyên bằng kết quả test trước/sau.

## 2. Viết test (trúng rủi ro, không viết tràn lan)
- **Theo framework sẵn có** (MSTest/NUnit/xUnit/custom runner của repo); không tự thêm framework mới.
- **Phủ 4 nhóm** (việc nhỏ 3–7 test chắc tay): (a) đường chính, (b) biên (`null`, rỗng, `0`, âm, sát ngưỡng), (c) lỗi đầu vào/IO, (d) hồi quy cho bug vừa sửa.
- **Độc lập & xác định**: không phụ thuộc mạng thật/giờ hệ thống/thứ tự chạy; dùng temp dir riêng và dọn sạch.
- **Chạy thật**: `run_tests` và báo pass/fail thật. Cấm sửa test cho khớp code sai hoặc viết assert luôn đúng.

## 3. Review code (mặc định chỉ báo cáo, không tự sửa)
- **Đọc code thật**: ưu tiên `git_diff`, biên đầu vào, xử lý lỗi, threading, dispose, bảo mật. Không nhận xét file chưa đọc.
- **Phân mức S0–S3**: S0 Chặn (mất dữ liệu/bảo mật/crash chính), S1 Cao (biên/rò tài nguyên/deadlock), S2 Trung (bảo trì/thiếu test rủi ro), S3 Nhẹ (style).
- **Mỗi nhận xét bắt buộc có**: `[S0-S3] path/File.cs:dòng` + bằng chứng code + hậu quả + cách sửa cụ thể. Không khen chung chung, không bịa lỗi.

## Kiểm chứng
- Refactor/Test: mốc `build_solution` & `run_tests` trước/sau + `git_diff` sạch.
- Review: tổng hợp theo S0->S3 + ghi rõ phạm vi đã đọc và chưa đọc.
