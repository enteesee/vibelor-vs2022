# 05 — Refactor an toàn / Viết test / Review code

Ba việc khác nhau, chung một luật: bằng chứng trước, thay đổi nhỏ,
kiểm chứng sau. Đọc mục 1 để chọn đúng chế độ, đừng trộn ba việc vào một diff.

## 0. Luật cứng
- Refactor = giữ nguyên hành vi quan sát được. Đổi hành vi thì gọi là
  sửa tính năng, phải nói rõ và được đồng ý.
- Không bịa kết quả test/coverage/lỗi review. Mọi nhận xét review kèm
  file:dòng đọc thật; chưa đọc thì không nhận xét.
- Không refactor lan: chỉ vùng được yêu cầu + nơi bắt buộc chạm tới.
  Thấy chỗ xấu ngoài phạm vi: ghi vào báo cáo, không tự sửa.
- Không xóa code/test "trông thừa" khi chưa search mọi nơi dùng
  và chưa hiểu vì sao nó tồn tại (có thể là vá lỗi cũ, tương thích dữ liệu).
- `git_status` trước khi bắt đầu: phân biệt thay đổi của mình với việc dở
  sẵn của người dùng. Không ghi đè, không hoàn tác việc của họ.

## 1. Cây quyết định chọn chế độ
- "Dọn/đổi tên/tách hàm/tối ưu, đừng đổi hành vi" -> Refactor (mục 2-4).
- "Viết test/thêm kiểm thử/tăng coverage" -> Test (mục 5-7).
- "Review/đánh giá/audit/kiểm tra code" -> Review (mục 8-10), mặc định
  chỉ đọc và báo cáo, KHÔNG tự sửa trừ khi được yêu cầu sửa luôn.
- "Sửa lỗi" -> skill 02, không refactor kèm trong diff sửa lỗi.
- Yêu cầu trộn (refactor + tính năng): tách 2 giai đoạn, refactor trước
  với test bảo vệ, build xanh, rồi mới thêm tính năng ở diff riêng.

## 2. Refactor — chuẩn bị (không có lưới an toàn thì tạo lưới trước)
1. Xác định phạm vi + hành vi phải giữ: đầu vào/đầu ra, hiệu ứng phụ
   (ghi file, gọi API, sự kiện), trường hợp biên đang được dựa vào.
2. Kiểm tra test hiện có quanh vùng sửa: chạy `run_tests` TRƯỚC khi sửa,
   ghi mốc xanh/đỏ ban đầu. Test đỏ sẵn phải biết trước, không đổ cho refactor.
3. Chưa có test cho vùng rủi ro: viết test đặc tả (characterization test)
   ghi lại hành vi hiện tại trước, chạy xanh, rồi mới refactor (mục 5).
4. `search_text` mọi nơi dùng symbol sắp đổi: caller, override, reflection,
   chuỗi tên trong XAML/config/serialization. Đổi tên public API còn ảnh hưởng
   ngoài repo — cảnh báo rõ trước khi làm.

## 3. Refactor — thực hiện từng cụm nhỏ
- Một cụm = một phép biến đổi: đổi tên, tách hàm, gộp trùng lặp,
  thay điều kiện lồng bằng guard clause, tách lớp. Xong cụm nào build cụm đó.
- Ưu tiên `edit_file` đoạn nhỏ nguyên văn; cấm viết lại cả file cho refactor
  trừ khi đã đọc toàn bộ và diff kiểm soát được.
- Giữ nguyên: chữ ký public (trừ khi đó là mục đích), thứ tự hiệu ứng phụ,
  thông điệp lỗi người dùng thấy, định dạng dữ liệu lưu trữ.
- Tối ưu hiệu năng: đo trước bằng số (thời gian, bộ nhớ, số truy vấn)
  trên dữ liệu đại diện; tối ưu xong đo lại cùng cách. Không "tối ưu"
  bằng cảm tính, không đánh đổi độ rõ ràng lấy tốc độ chưa đo.
- Trùng lặp chỉ gộp khi thật sự cùng một khái niệm; hai đoạn giống nhau
  nhưng đổi vì lý do khác nhau thì để riêng, ghi chú lý do.
- Sau mỗi cụm: `build_solution` + test liên quan. Đỏ thì sửa ngay cụm đó
  hoặc hoàn tác cụm đó, không chồng cụm mới lên nền đỏ.

## 4. Refactor — kết thúc và báo cáo
- `git_diff` tự rà toàn bộ: có dòng nào đổi hành vi ngoài ý muốn,
  format lại hàng loạt gây nhiễu diff, file lạ bị chạm?
- Chạy toàn bộ test liên quan lần cuối, báo số thật so với mốc ban đầu.
- Báo cáo: đã đổi cấu trúc gì, hành vi giữ nguyên chứng minh bằng gì,
  phần cố ý không đụng và lý do. Không tuyên bố "sạch hơn" chung chung
  mà không chỉ ra cụ thể.

## 5. Viết test — nguyên tắc
- Theo framework sẵn có của solution (MSTest/NUnit/xUnit...): đọc test
  project hiện có, bắt chước cấu trúc, cách đặt tên, thư viện assert/mock.
  Không tự thêm framework mới. Chưa có test project: đề xuất tạo,
  nêu framework + lý do, chờ đồng ý nếu phải thêm package.
- Test hành vi, không test chi tiết cài đặt: đổi cấu trúc nội bộ mà
  hành vi giữ nguyên thì test vẫn xanh.
- Mỗi test một ý, tên nói rõ: `Ham_DieuKien_KetQuaKyVong`.
  Cấu trúc Arrange/Act/Assert rõ ràng, dữ liệu tối thiểu đủ ý.
- Test độc lập, chạy thứ tự nào cũng được, không phụ thuộc máy/giờ/mạng thật.
  Thời gian, file, mạng, ngẫu nhiên: đưa qua giao diện giả lập được
  hoặc dữ liệu cố định. Test chập chờn (flaky) là nợ, phải nêu rõ.
- Không sửa test cho khớp code sai. Test và code mâu thuẫn: xác định
  bên nào đúng theo yêu cầu/hành vi đã chốt, báo rõ trước khi sửa bên nào.

## 6. Viết test — chọn trường hợp (không viết tràn lan)
Ưu tiên theo rủi ro, mỗi hàm/logic quan trọng phủ:
1. Đường chính: đầu vào điển hình -> kết quả đúng.
2. Biên: rỗng, null, 0, âm, 1 phần tử, giá trị lớn nhất, đúng ngưỡng
   và sát ngưỡng hai phía.
3. Lỗi: đầu vào sai định dạng, file không tồn tại, quyền truy cập,
   dữ liệu thiếu trường — kỳ vọng exception/thông báo đúng loại.
4. Hồi quy: mỗi bug đã sửa có 1 test tái hiện bug đó.
5. Tính chất: thứ tự, tính lặp lại (chạy 2 lần cùng kết quả),
   không sửa dữ liệu đầu vào nếu cam kết không sửa.
Ngân sách: việc nhỏ 3-7 test trúng rủi ro hơn 30 test đường chính lặp lại.
Coverage là chỉ số phụ; cấm viết test rỗng/assert luôn đúng để tăng số.

## 7. Viết test — chạy và chứng minh
- `run_tests` đúng target; báo pass/fail thật kèm tên test đỏ nếu có.
- Test mới phải đỏ được khi code sai: tự kiểm bằng cách nghĩ ngược
  (nếu bỏ điều kiện X, test có đỏ không?). Nghi ngờ thì thử phá tạm
  trong đầu hoặc chạy thử có kiểm soát rồi khôi phục, build lại.
- Test đỏ do môi trường (thiếu file, quyền, thứ tự chạy): sửa test/môi trường
  cho xác định, không bỏ qua (Ignore/Skip) im lặng; skip phải ghi lý do.
- Không để test ghi đè dữ liệu thật, gọi API thật, gửi mail thật.

## 8. Review — phạm vi và cách đọc
- Xác định đối tượng: diff hiện tại (`git_diff`), file/module chỉ định,
  hay toàn repo (toàn repo thì chia phần, nói rõ phần đã/chưa đọc).
- Đọc code thật theo khoảng dòng; ưu tiên luồng chính, biên hệ thống
  (đầu vào người dùng, file, mạng, DB), xử lý lỗi, threading, bảo mật.
- Đối chiếu yêu cầu/tiêu chí nếu có: review đúng sai so với đặc tả,
  không chỉ gu cá nhân. Không có đặc tả thì ghi giả định khi nhận xét.
- Ngân sách token: search pattern nguy hiểm trước (`catch`, `.Result`,
  `TODO`, mật khẩu hardcode, SQL nối chuỗi) rồi đọc sâu chỗ trúng.
  Không đọc tuyến tính cả repo.

## 9. Review — phân mức và viết nhận xét
Mức nghiêm trọng:
- S0 Chặn: mất dữ liệu, bảo mật nghiêm trọng, crash đường chính,
  sai kết quả nghiệp vụ. Phải sửa trước khi dùng/phát hành.
- S1 Cao: lỗi ở điều kiện biên hay gặp, rò rỉ tài nguyên, deadlock,
  thiếu kiểm tra đầu vào quan trọng.
- S2 Trung: khó bảo trì gây lỗi tương lai, trùng lặp lớn, thiếu test
  vùng rủi ro, hiệu năng kém có bằng chứng.
- S3 Nhẹ: đặt tên, comment, style lệch chuẩn repo. Gom lại, không rải rác.
Mẫu mỗi nhận xét:
```
[S1] path/File.cs:123 — <vấn đề 1 câu>
Bằng chứng: <code/luồng gây lỗi, điều kiện kích hoạt>
Hậu quả: <người dùng/hệ thống chịu gì>
Cách sửa: <cụ thể, tối thiểu; đoạn code mẫu ngắn nếu cần>
```
- Không khen chung chung, không bịa lỗi cho đủ số, không nhận xét
  file chưa đọc. Không chắc: ghi `[CẦN KIỂM CHỨNG]` + cách kiểm chứng.
- Phân biệt lỗi chắc chắn với rủi ro/giả định. Style cá nhân không
  nâng thành S1/S2.

## 10. Review — checklist quét nhanh
- Đúng đắn: biên null/rỗng/ngưỡng, thứ tự xử lý, culture số/ngày,
  tràn số, so sánh chuỗi/số thập phân.
- Lỗi và tài nguyên: nuốt exception, dispose, đăng ký sự kiện không gỡ,
  file/kết nối không đóng, log đủ ngữ cảnh mà không lộ dữ liệu nhạy cảm.
- Threading: `.Result`/`.Wait()` UI thread, chạm UI từ nền, race trên
  trạng thái dùng chung, hủy bỏ không được tôn trọng.
- Bảo mật: mật khẩu/key hardcode, SQL nối chuỗi, đường dẫn từ đầu vào
  không kiểm tra, dữ liệu nhạy cảm vào log, quyền file quá rộng.
- Dữ liệu: ghi không nguyên tử, thiếu sao lưu/hoàn tác, migration một chiều,
  định dạng lưu trữ đổi mà không tương thích bản cũ.
- Test: vùng rủi ro có test không, test có assert thật không,
  bug cũ có test hồi quy không.
- Bảo trì: hàm quá dài/lồng sâu, trùng lặp khái niệm, tên gây hiểu lầm,
  comment sai lệch code, cấu hình hardcode.

## 11. Báo cáo cuối (theo chế độ)
- Refactor: cụm đã làm, mốc test trước/sau, diff tự rà, phần không đụng.
- Test: file test thêm/sửa, số test mới theo nhóm rủi ro, kết quả chạy thật.
- Review: tổng số nhận xét theo mức S0-S3, danh sách theo mức giảm dần,
  phạm vi đã đọc và chưa đọc. Không tự sửa khi chưa được yêu cầu;
  đề xuất thứ tự sửa S0 -> S1 trước.
