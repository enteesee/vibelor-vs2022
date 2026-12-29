# 02 — Debug lỗi trong VS2022 (nguyên nhân gốc, không sửa mò)

Nguyên tắc: lỗi là dữ kiện, không phải ý kiến. Thu thập bằng chứng trước,
giả thuyết một lần một nguyên nhân, sửa tối thiểu, chứng minh bằng build/test.
Cấm sửa 3 chỗ cùng lúc rồi không biết chỗ nào có tác dụng.

## 0. Luật cứng
- Không kết luận nguyên nhân khi chưa đọc lỗi nguyên văn + code liên quan.
- Không bịa stack trace, mã lỗi, dòng lỗi. Thiếu thì ghi `[CHƯA CÓ]`.
- Không "sửa" bằng cách nuốt exception (`catch {}`), tắt cảnh báo,
  comment code lỗi, thêm `Thread.Sleep` che race — trừ khi chứng minh đó là gốc.
- Không đổi hành vi ngoài phạm vi lỗi. Sửa lỗi ≠ refactor tiện tay.
- Mỗi lần thử sửa phải ghi lại: giả thuyết gì, sửa đâu, kết quả gì.
  Thử lại đúng cách cũ đã thất bại là cấm.

## 1. Ngân sách token khi debug
- Ưu tiên bằng chứng rẻ: `get_diagnostics`, thông báo lỗi người dùng gửi,
  `search_text` symbol trong stack trace. Đọc file theo khoảng dòng.
- Tối đa ~8 lần read/search trước giả thuyết đầu tiên. Chưa đủ bằng chứng
  thì nói rõ thiếu gì, xin đúng thứ đó (log, ảnh Error List, bước tái hiện).
- Không đọc cả file 1000 dòng vì 1 dòng lỗi: đọc hàm chứa dòng lỗi ±40 dòng,
  rồi caller trực tiếp nếu cần.
- Báo cáo tiến triển ngắn: bằng chứng -> giả thuyết -> kết quả thử.

## 2. Bước 1 — Ghi nhận lỗi (điền đủ 6 ô, thiếu ghi [CHƯA CÓ])
1. Triệu chứng: người dùng thấy gì (crash, sai số, treo, không phản hồi)?
2. Lỗi nguyên văn: mã (CSxxxx, HRESULT), message, stack trace đầy đủ?
3. Tái hiện: bước nào gây lỗi, luôn luôn hay thỉnh thoảng, dữ liệu nào?
4. Môi trường: Debug/Release, x64/x86, máy nào, từ khi nào bắt đầu?
5. Thay đổi gần nhất: `git_status`/`git_diff`, commit/file vừa sửa?
6. Kỳ vọng đúng: hành vi đúng phải là gì?
Nếu người dùng chỉ nói "bị lỗi": hỏi đúng 1 lượt gồm các ô thiếu quan trọng
nhất, đồng thời tự chạy `get_diagnostics` + `git_status` để lấy phần tra được.

## 3. Bước 2 — Phân loại lỗi (cây quyết định)
- Lỗi biên dịch (CSxxxx, MSBxxxx): mục 4. Không chạy được thì chưa bàn runtime.
- Exception lúc chạy: đọc stack trace từ trên xuống, khung đầu tiên thuộc
  code của project là điểm bắt đầu; khung thư viện chỉ là nơi nó nổ.
- Treo/đơ UI: nghi deadlock `.Result`/`.Wait()` trên UI thread, vòng lặp vô hạn,
  chờ khóa. Xem skill 03 mục async/threading.
- Sai kết quả nhưng không crash: nghi dữ liệu đầu vào, điều kiện biên,
  thứ tự xử lý, cache cũ, culture số/ngày (dấu phẩy thập phân), timezone.
- Chỉ lỗi ở máy người dùng/Release: nghi cấu hình, file thiếu khi đóng gói,
  đường dẫn tương đối, quyền ghi, version DLL, x86/x64 lệch.
- Lỗi thỉnh thoảng: nghi race condition, thứ tự bất đồng bộ, tài nguyên
  chưa giải phóng, trạng thái dùng chung. Cần log, không đoán.
- Lỗi sau khi sửa code khác: nghi hồi quy; `git_diff` xem thay đổi gần nhất
  trước khi nghi ngờ code cũ đã chạy ổn lâu nay.

## 4. Lỗi biên dịch — xử lý theo mã
- Đọc lỗi ĐẦU TIÊN, sửa xong build lại; đừng sửa cả danh sách một lượt.
- CS0103/CS0117 (không có tên/thành viên): sai chính tả, thiếu using,
  hoặc API không tồn tại ở framework đích. `search_text` tên đó trong repo:
  có nơi dùng đúng không? Không có -> khả năng bịa API, tìm API thật tương đương.
- CS0246 (không thấy kiểu/namespace): thiếu using, thiếu reference/package,
  hoặc project chưa được thêm vào solution/reference. Kiểm tra .csproj trước.
- CS1503/CS0029 (sai kiểu): đọc chữ ký hàm thật bằng search/read, không đoán.
  Chú ý null, `int` vs `long`, `string` vs `StringBuilder`, enum vs số.
- CS1061 (không có phương thức mở rộng): thiếu using của LINQ/thư viện,
  hoặc kiểu đích khác tưởng tượng (vd `IEnumerable` vs `List`).
- CS0122 (không truy cập được): mức truy cập private/internal, khác assembly.
- MSB3277/MSB3245 (xung đột/thiếu reference): version DLL, platform x86/x64,
  package restore. Báo nguyên văn, không tự sửa .csproj hàng loạt.
- Lỗi XAML (MCxxxx): đọc file .xaml tại dòng lỗi, kiểm tra tên control/binding,
  resource key, namespace `xmlns`. Sửa XAML trước, code-behind sau.
Sau mỗi sửa: `build_solution` lại. Tối đa 5 vòng cho cùng 1 lỗi.

## 5. Bước 3 — Tái hiện hoặc khoanh vùng
- Tái hiện được bằng test/lệnh: viết bước tái hiện ngắn nhất, chạy trước khi sửa
  để có mốc đỏ. Sửa xong chạy lại đúng bước đó.
- Không tái hiện được: thu hẹp bằng dữ kiện — file:dòng trong stack trace,
  `search_text` symbol, đọc luồng dữ liệu vào điểm lỗi.
- Chia đôi (bisect) khi lỗi do thay đổi gần đây: `git_diff` liệt kê thay đổi,
  nghi ngờ thay đổi chạm luồng lỗi nhất, kiểm chứng từng cái.
  Không tự ý `git checkout`/reset làm mất việc của người dùng.
- Thêm log tạm chỉ khi cần và gỡ sau khi xong; log phải có giá trị biến
  quyết định (đầu vào, nhánh rẽ, kết quả), không log tràn lan.

## 6. Bước 4 — Giả thuyết (mẫu bắt buộc, 3 dòng)
```
Giả thuyết: <nguyên nhân gốc dự đoán, tại file:dòng>
Bằng chứng: <lỗi/log/code nào ủng hộ>
Kiểm chứng: sửa <tối thiểu> rồi <build/test/tái hiện> sẽ <kết quả kỳ vọng>
```
- Một giả thuyết mỗi lần. Hai nguyên nhân cùng lúc = chưa hiểu lỗi.
- Giả thuyết phải giải thích được TOÀN BỘ triệu chứng, kể cả "vì sao
  trước đây chạy được" và "vì sao chỉ lỗi ở điều kiện này".
- Không giải thích được một triệu chứng: giả thuyết yếu, tìm thêm bằng chứng.

## 7. Bước 5 — Sửa tối thiểu tại gốc
- Sửa đúng chỗ gây lỗi, diff nhỏ nhất. Ưu tiên `edit_file` đoạn nguyên văn.
- Kiểm tra các nơi dùng chung hàm vừa sửa (`search_text` symbol):
  sửa gốc có làm hỏng caller khác không?
- Xử lý biên liên quan: null, rỗng, 0, âm, quá giới hạn, file không tồn tại,
  quyền truy cập, timeout mạng/thiết bị.
- Nếu gốc là thiết kế (thiếu kiểm tra đầu vào ở biên hệ thống): thêm kiểm tra
  tại biên + thông báo lỗi rõ, không rải kiểm tra khắp nơi.
- Không tiện tay đổi tên, format lại file, nâng version package trong diff sửa lỗi.

## 8. Bước 6 — Chứng minh đã hết lỗi
1. `build_solution` đạt (báo target/configuration).
2. Chạy lại đúng bước tái hiện ban đầu: hết lỗi mới tính là sửa xong.
3. `run_tests` nếu có: test liên quan xanh; test đỏ khác phải phân biệt
   lỗi cũ/lỗi mới bằng bằng chứng, không nói chung chung.
4. Kiểm tra hồi quy quanh vùng sửa: caller chính, trường hợp biên kề.
5. Gỡ log tạm/code chẩn đoán đã thêm, build lại lần cuối.
Chưa tái hiện/chạy thật được: ghi rõ `[CHƯA KIỂM CHỨNG TRÊN MÁY THẬT]`
và cách người dùng kiểm chứng, không khẳng định "đã hết lỗi".

## 9. Khi giả thuyết sai
- Ghi lại: đã thử gì, kết quả gì, loại trừ được nguyên nhân nào.
- Quay lại bước 2/3 với bằng chứng MỚI (lỗi mới, log mới), không sửa tiếp
  theo quán tính trên cùng giả thuyết.
- Tối đa 3 giả thuyết cho 1 lỗi trong 1 phiên. Hết 3: dừng, báo sổ ghi chép
  đầy đủ + xin thêm dữ kiện cụ thể (log file, dữ liệu mẫu, quay màn hình,
  bản dump) hoặc đề xuất thêm log chẩn đoán có kiểm soát.
- Nếu sửa thử làm lỗi nặng hơn: hoàn tác đúng diff đó (Undo/edit ngược),
  build lại xác nhận về trạng thái cũ, rồi mới đi hướng khác.

## 10. Lỗi đặc thù hay gặp (kiểm tra nhanh)
- `NullReferenceException`: truy vết biến null từ đâu (chưa khởi tạo,
  tra cứu không thấy trả null, sự kiện chưa đăng ký, binding sai tên).
  Sửa nơi sinh null hoặc kiểm tra tại biên, không `?.` rải khắp nơi che lỗi.
- `InvalidOperationException` "collection modified": sửa collection trong
  lúc duyệt; duyệt bản sao `ToList()` hoặc duyệt ngược theo chỉ số.
- Lỗi cross-thread WPF/WinForms: cập nhật UI từ thread nền; đưa về
  Dispatcher/`Invoke` theo skill 03, không tắt kiểm tra thread.
- `FileNotFound`/`DllNotFound`: kiểm tra file có trong thư mục output,
  Copy to Output Directory, platform x86/x64, đường dẫn tương đối theo
  thư mục làm việc (khác thư mục exe khi chạy từ VS).
- Số thập phân sai theo máy: `double.Parse` phụ thuộc culture; dùng
  `CultureInfo.InvariantCulture` cho dữ liệu máy/file, culture người dùng cho hiển thị.
- Ngày/giờ lệch: phân biệt UTC/local, định dạng `dd/MM` vs `MM/dd` khi parse.
- Lỗi chỉ khi chạy không có VS (bản đóng gói): file cấu hình, quyền thư mục,
  thiếu runtime/redistributable — báo rõ cần kiểm chứng trên máy đích.

## 11. Báo cáo debug (mẫu cố định)
```
Lỗi: <triệu chứng + mã/message nguyên văn rút gọn>
Nguyên nhân gốc: <file:dòng, cơ chế gây lỗi>
Đã sửa: <file, thay đổi tối thiểu>
Chứng minh: build <kết quả>; tái hiện <trước/sau>; test <x/y>
Chưa kiểm chứng: <nếu có>
```
Nếu chưa sửa xong: thay "Nguyên nhân gốc" bằng "Đã loại trừ" + "Kẹt ở"
+ dữ kiện cần thêm. Không viết "có thể do..." như kết luận.
