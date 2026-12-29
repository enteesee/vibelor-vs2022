---
id: debug
title: Debug lỗi nguyên nhân gốc
description: Điều tra crash/exception/lỗi build-runtime, sửa tối thiểu tại gốc
keywords: lỗi, bug, error, exception, crash, không chạy, fix, sửa lỗi, debug, treo, deadlock, null, stack trace, cs0
---
# Debug — Nguyên nhân gốc, không sửa mò

## Quy trình bắt buộc
1. **Thu thập bằng chứng nguyên văn**: chạy `get_diagnostics` + `git_status` + `git_diff` (nếu lỗi mới phát sinh). Đọc đúng hàm trong stack trace (`read_file` ±40 dòng) và caller trực tiếp. Thiếu dữ kiện (log, bước tái hiện) thì hỏi 1 lần, không đoán.
2. **Đặt đúng 1 giả thuyết** (nguyên nhân tại `file:dòng` + bằng chứng + cách kiểm chứng). Cấm sửa 2–3 chỗ cùng lúc.
3. **Sửa tối thiểu tại gốc**: chỉ chạm chỗ gây lỗi, kiểm tra caller bằng `search_text` để tránh hồi quy. Không tiện tay refactor.
4. **Chứng minh hết lỗi**: `build_solution` -> chạy lại bước tái hiện/`run_tests` -> gỡ log tạm (nếu có) -> build lại lần cuối.
5. **Giả thuyết sai**: hoàn tác sửa thử nếu làm lệch, ghi loại trừ, lấy bằng chứng mới. Quá 3 giả thuyết thì dừng và báo rõ đã loại trừ gì + cần thêm dữ kiện gì.

## Bẫy lỗi thường gặp
- **Lỗi biên dịch (CSxxxx/MSB)**: luôn sửa lỗi ĐẦU TIÊN trước rồi build lại. `CS0103`/`CS0117` = kiểm tra API có tồn tại ở target framework không; `CS0246` = kiểm tra `.csproj`/using; `MCxxxx` = sửa XAML trước code-behind.
- **`NullReferenceException`**: truy nơi sinh `null`, không rải `?.` che lỗi logic.
- **Treo/đơ UI**: tìm `.Result`/`.Wait()` trên UI thread hoặc vòng lặp/lock.
- **Cross-thread UI**: cập nhật control ngoài `Dispatcher`/`Invoke`.
- **`InvalidOperationException` (collection modified)**: sửa collection khi đang `foreach` -> duyệt bản sao hoặc duyệt ngược.
- **`FileNotFound`/`DllNotFound`**: kiểm tra thư mục output, Copy to Output Directory, platform x86/x64, đường dẫn tương đối.
- **Sai số/ngày theo máy**: `double.Parse` dính dấu `,`/`.` theo culture -> dùng `CultureInfo.InvariantCulture` cho dữ liệu máy.

## Kiểm chứng & báo cáo
- Nêu rõ: lỗi nguyên văn -> nguyên nhân gốc (`file:dòng`) -> sửa tối thiểu -> kết quả build/tái hiện/test thật. Chưa tái hiện được trên máy thật thì ghi `[CHƯA KIỂM CHỨNG TRÊN MÁY THẬT]`.
