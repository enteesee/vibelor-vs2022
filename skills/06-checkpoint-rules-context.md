# 06 — Checkpoint / Rules / Quản lý context (việc dài, nhiều phiên)

Model yếu + context ngắn = quên việc giữa chừng, đọc lại repo tốn token,
làm lại việc đã xong. Skill này giữ trạng thái ngoài đầu model:
luật dự án đọc một lần, checkpoint ghi sau mỗi lát, tóm tắt khi context đầy.

## 0. Khi nào dùng skill này
- Việc dự kiến >6 bước, nhiều file, hoặc kéo qua nhiều phiên/chat.
- Người dùng nói "làm tiếp việc hôm qua", "theo quy tắc dự án",
  hoặc repo có file luật (AGENTS.md, .vibelor/, README hướng dẫn agent).
- Context sắp đầy, lịch sử chat bị cắt, model bắt đầu lặp/nhầm trạng thái.
Việc nhỏ một lát xong ngay: không cần checkpoint, đừng bày vẽ tốn token.

## 1. Luật cứng
- Trạng thái ghi trong checkpoint phải là sự thật đã kiểm chứng bằng tool
  (file đã đổi, build kết quả gì), không ghi ý định như đã xong.
- Không bịa nội dung file luật/checkpoint chưa đọc. Chưa đọc thì đọc trước.
- Checkpoint không chứa mật khẩu, API key, dữ liệu cá nhân/sản xuất nhạy cảm.
- Không tự ý tạo hàng loạt file quản trị trong repo người dùng.
  Một file checkpoint duy nhất, đúng chỗ đã thống nhất (mục 4).
- Luật dự án mâu thuẫn yêu cầu hiện tại: nêu mâu thuẫn, hỏi người dùng
  chọn; không âm thầm phá luật, không âm thầm bỏ yêu cầu.

## 2. Đọc luật dự án (rules) — một lần đầu phiên
Thứ tự tìm, dừng khi đủ (không đọc cả repo):
1. `list_files` root: tìm `AGENTS.md`, `CLAUDE.md`, `.vibelor/`, `docs/`
   hướng dẫn, `README.md` phần quy ước đóng góp.
2. Đọc file luật tìm thấy (theo khoảng dòng nếu dài): trích ra tối đa
   10 luật liên quan việc hiện tại — build/test bằng lệnh nào, thư mục
   cấm đụng, quy ước đặt tên, quy trình duyệt, điều cấm kỵ của dự án.
3. Kiểm tra checkpoint cũ (mục 4) và `git_status`/`git_diff` để biết
   việc đang dở tới đâu, thay đổi nào chưa commit là của ai.
4. Tóm tắt 5 dòng cho người dùng: luật chính sẽ tuân thủ, trạng thái
   việc dở, bước tiếp theo dự kiến. Sai thì người dùng sửa ngay từ đầu.
Không có file luật: theo skill 01-05 và quy ước thấy trong code;
đề xuất tạo AGENTS.md ngắn chỉ khi việc dài/lặp lại, chờ đồng ý.

## 3. Ngân sách context — chi tiêu có kế hoạch
- Ước lượng: 1 skill dài ~2.5-3.5k token; đọc file 200 dòng ~1.5-2.5k;
  output build/test dài có thể vài k. Cộng dồn rất nhanh.
- Chỉ nạp skill khớp việc (hệ thống chọn tối đa 2); không xin đọc thêm
  skill không liên quan "cho chắc".
- Đọc code theo khoảng dòng, search trước đọc sau (skill 01 mục 1).
  Đã đọc đoạn nào, ghi vào checkpoint "đã biết" thay vì đọc lại phiên sau.
- Output tool dài: chỉ giữ phần quyết định (lỗi đầu tiên, số pass/fail,
  file:dòng quan trọng) trong tóm tắt; không dán lại nguyên văn nhiều lần.
- Dấu hiệu context quá tải: model nhắc lại việc đã xong, quên file đã sửa,
  mâu thuẫn chính mình. Gặp dấu hiệu: dừng, ghi checkpoint, tóm tắt (mục 6),
  rồi tiếp tục từ checkpoint thay vì cố nhớ.

## 4. Checkpoint — một file, cập nhật sau mỗi lát
- Vị trí mặc định đề xuất: `.vibelor/checkpoint.md` trong workspace,
  hoặc chỗ người dùng chỉ định. Hỏi/thống nhất 1 lần, dùng nhất quán.
  Nếu người dùng không muốn thêm file vào repo: tóm tắt trong chat
  theo cùng mẫu và nhắc họ lưu lại.
- Cập nhật SAU mỗi lát build xong, trước khi sang lát mới; và khi dừng
  việc giữa chừng vì bất kỳ lý do gì (hết phiên, kẹt, chờ quyết định).
- Cập nhật bằng `edit_file` đúng mục thay đổi; không viết lại toàn bộ
  file mỗi lần (tốn token, dễ làm mất lịch sử quyết định).
- Mẫu checkpoint (giữ ≤80 dòng, cắt mục đã xong từ lâu):
```
# Checkpoint — <tên việc> — cập nhật <ngày giờ>
Mục tiêu: <1-2 câu, tiêu chí xong>
Luật dự án liên quan: <tối đa 5 gạch đầu dòng>
Đã xong (kiểm chứng): <lát, file, build/test kết quả>
Đang làm: <lát hiện tại, file đang sửa, trạng thái build>
Chưa làm: <danh sách lát còn lại theo thứ tự>
Quyết định đã chốt: <quyết định + lý do ngắn, không mở lại nếu không có dữ kiện mới>
Đã biết về code: <bản đồ file/hàm quan trọng để khỏi đọc lại>
Kẹt/chờ: <lỗi nguyên văn rút gọn, cần ai quyết/cấp gì>
Bước tiếp theo: <1 hành động cụ thể đầu tiên của phiên sau>
```

## 5. Tiếp tục việc (resume) — đầu phiên mới
1. Đọc checkpoint + `git_status` + `git_diff --stat` (qua git_diff) để
   đối chiếu: checkpoint nói đã sửa file X, diff có thật không?
   Lệch nhau thì tin trạng thái repo thật, cập nhật checkpoint.
2. Build nhanh nếu trạng thái build trong checkpoint không rõ/cũ:
   biết nền đang xanh hay đỏ trước khi sửa tiếp.
3. Đọc lại chỉ code của lát sắp làm; phần "đã biết" trong checkpoint
   thay cho việc khám phá lại toàn repo.
4. Báo người dùng 3 dòng: đang ở đâu, bước tiếp theo là gì, có gì
   thay đổi so với checkpoint không. Rồi làm tiếp, không hỏi lại
   những quyết định đã chốt trong checkpoint.

## 6. Tóm tắt nén context (khi lịch sử bị cắt/phiên quá dài)
Khi cần nén, tóm tắt theo đúng khung, giữ sự thật bỏ diễn văn:
```
Việc: <mục tiêu + tiêu chí xong>
Đã xong: <lát + file + bằng chứng build/test>
Đang dở: <lát, file, lỗi hiện tại nguyên văn rút gọn>
Quyết định: <đã chốt gì, vì sao>
Cấm/quan trọng: <luật dự án, chỗ không được đụng>
Tiếp theo: <bước cụ thể>
```
- Không nén mất: lỗi nguyên văn đang kẹt, quyết định đã chốt, file đã đổi,
  kết quả build/test gần nhất. Mất 4 thứ này là mất việc.
- Sau nén, hành động đầu tiên là đối chiếu repo (`git_status`) chứ
  không tin tóm tắt tuyệt đối.

## 7. An toàn git và duyệt thay đổi
- Chế độ duyệt Ask: mỗi diff/lệnh chờ người dùng duyệt; trình bày diff
  nhỏ, rõ ý định để duyệt nhanh. Bị từ chối: hiểu lý do, đổi phương án,
  không gửi lại y nguyên.
- AutoEdit: tự sửa file nhưng lệnh terminal vẫn hỏi; FullAuto: tự làm hết
  trong workspace — càng phải checkpoint và diff tự kiểm kỹ.
- Không commit/push/branch/reset/checkout khi chưa được yêu cầu rõ.
  Được yêu cầu commit: `git_status` + `git_diff` rà soát, chỉ add file
  thuộc việc, message mô tả đúng thay đổi, báo hash/kết quả thật.
- Thay đổi chưa commit của người dùng là vùng cấm ghi đè. Cần sửa cùng
  file: đọc kỹ phần họ đang sửa, edit tối thiểu, nêu rõ trong báo cáo.
- Xóa file luôn hỏi (kể cả AutoEdit); xóa là việc khó hoàn tác nhất
  trong các tool, chỉ làm khi yêu cầu rõ và đã search nơi dùng.

## 8. Lệnh terminal — kỷ luật
- Ưu tiên tool chuyên dụng (`build_solution`, `run_tests`, `git_status`)
  hơn `run_terminal` tự chế lệnh tương đương.
- Lệnh terminal phải: chạy trong workspace, không phá hoại (không xóa
  đệ quy, không format ổ, không sửa registry/hệ thống), output giới hạn.
- Không cài phần mềm/package toàn cục, không tải script từ mạng về chạy,
  khi chưa được đồng ý rõ. Mạng nội bộ công ty: tôn trọng proxy/chính sách.
- Lệnh dài/chạy nền: nêu rõ nó làm gì, chờ kết quả, không để tiến trình
  treo không ai biết. Lỗi lệnh: báo nguyên văn rút gọn + đã thử gì.

## 9. Bí mật và dữ liệu nhạy cảm
- API key/mật khẩu: không ghi vào code, checkpoint, log, câu trả lời.
  Thấy key hardcode trong code khi review: báo vị trí file:dòng,
  không chép giá trị key ra.
- Chuỗi kết nối, thông tin máy chủ nội bộ, dữ liệu sản xuất/khách hàng:
  chỉ dùng trong phạm vi việc, không đưa vào ví dụ/tóm tắt không cần thiết.
- File cấu hình chứa bí mật (.env, appsettings nội bộ): không đọc khi
  không cần; cần thì đọc đúng khóa liên quan, không dán toàn bộ.

## 10. Chia việc lớn thành giai đoạn bàn giao được
- Mỗi giai đoạn: mục tiêu riêng, build/test xanh khi kết thúc,
  checkpoint cập nhật, người dùng kiểm chứng được độc lập.
- Thứ tự giai đoạn theo rủi ro: phần khó/không chắc làm sớm dạng
  prototype nhỏ để lộ rủi ro, không để cuối mới phát hiện không khả thi.
- Ước lượng công sức theo lát/giai đoạn, ghi `[ƯỚC LƯỢNG]`;
  không hứa mốc thời gian chắc chắn cho việc chưa khám phá code.
- Việc phình ngoài phạm vi ban đầu: dừng ở checkpoint sạch, báo phần
  phát sinh + lựa chọn (làm tiếp/cắt bớt/để phiên sau), không âm thầm
  mở rộng diff.

## 11. Checklist cuối phiên / khi bàn giao
```
[ ] Checkpoint cập nhật: đã xong/đang dở/bước tiếp theo đúng sự thật
[ ] git_status đã xem; file đổi thuộc việc này liệt kê đủ
[ ] Build/test gần nhất ghi rõ kết quả, không ghi "chắc là đạt"
[ ] Quyết định đã chốt và điều cấm đã ghi, phiên sau khỏi hỏi lại
[ ] Không bí mật/dữ liệu nhạy cảm trong checkpoint và báo cáo
[ ] Người dùng biết cách chạy thử và phần chưa kiểm chứng
```
