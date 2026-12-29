# 04 — AI Vision công nghiệp (số liệu thật, không ước lượng miệng)

Bài toán vision công nghiệp sai một ngưỡng là lọt lỗi hoặc dừng dây chuyền.
Model yếu hay bịa độ chính xác, quên điều kiện đo, trộn đơn vị.
Skill này bắt mọi khẳng định phải có số, có điều kiện, có cách đo lại.

## 0. Luật cứng
- KHÔNG bịa: accuracy, precision, recall, FPS, latency, kích thước lỗi
  phát hiện được, thông số camera/ống kính. Chưa đo ghi `[CHƯA CÓ SỐ]`.
- Mọi số phải kèm: đo trên dữ liệu nào, bao nhiêu mẫu, điều kiện gì
  (ánh sáng, tốc độ, khoảng cách, độ phân giải), đo bằng code/tool nào.
- Không kết luận "đạt yêu cầu nhà máy" khi chưa có tiêu chí nghiệm thu
  bằng số từ người dùng (lọt lỗi tối đa, báo nhầm tối đa, tốc độ dây chuyền).
- Không đổi ngưỡng/model/tham số trên hệ đang chạy thật khi chưa có
  bộ dữ liệu kiểm chứng và đường quay lui (giữ cấu hình cũ).
- Ảnh/dữ liệu sản xuất của nhà máy là dữ liệu nhạy cảm: không gửi ra ngoài,
  không đưa vào ví dụ công khai, chỉ xử lý trong workspace được cấp.

## 1. Bước 1 — Định nghĩa bài toán bằng số (trước khi code)
Điền đủ, thiếu thì hỏi đúng các ô thiếu:
1. Đối tượng/lỗi cần phát hiện: loại lỗi, kích thước nhỏ nhất (mm),
   vị trí, tần suất xuất hiện thật.
2. Hậu quả: lọt lỗi (FN) nguy hiểm hơn hay báo nhầm (FP) tốn kém hơn?
   Tỉ lệ chấp nhận được cho mỗi loại?
3. Dây chuyền: tốc độ (sản phẩm/phút hoặc m/phút), thời gian cho phép
   xử lý mỗi ảnh (ms), kích hoạt bằng sensor hay chạy liên tục?
4. Phần cứng sẵn có: camera (độ phân giải, màu/mono, global/rolling shutter),
   ống kính, khoảng cách làm việc, đèn, PC/GPU, hệ điều hành.
5. Dữ liệu sẵn có: bao nhiêu ảnh OK/NG, đã gán nhãn chưa, ai gán,
   ảnh có đại diện điều kiện thật (ca, ánh sáng, lô vật liệu) không?
Chưa có 1+2 thì chưa chọn model/thuật toán; chưa có 5 thì chưa hứa độ chính xác.

## 2. Cây quyết định chọn hướng giải
- Lỗi rõ hình học/màu/độ tương phản, điều kiện ổn định
  -> xử lý ảnh cổ điển trước (OpenCV: threshold, contour, template matching,
  blob, đo kích thước). Rẻ, giải thích được, ít dữ liệu.
- Lỗi đa dạng, khó mô tả bằng luật (xước, bẩn, biến dạng)
  -> học máy/deep learning (phân loại ảnh, detection YOLO, segmentation,
  anomaly detection) — nhưng cần dữ liệu gán nhãn đủ và đại diện.
- Chỉ cần OK/NG toàn ảnh -> classification. Cần vị trí lỗi -> detection.
  Cần diện tích/hình dạng lỗi -> segmentation. Cần số đo mm -> calibration
  + thuật toán đo, model chỉ hỗ trợ tìm vùng.
- Ít ảnh NG (lỗi hiếm): cân nhắc anomaly detection học từ ảnh OK,
  hoặc tăng cường dữ liệu; nói rõ giới hạn, không hứa recall cao.
- Chạy trên PC công nghiệp yếu/không GPU: ưu tiên thuật toán nhẹ,
  model nhỏ (nano/small), giảm độ phân giải có kiểm chứng; đo latency thật.
Đề xuất hướng phải kèm: vì sao hợp dữ liệu/phần cứng này, rủi ro chính,
cách kiểm chứng nhanh nhất (prototype trên ảnh mẫu trước khi tích hợp).

## 3. Quang học và hình học — tính bằng công thức, ghi rõ giả định
- Độ phân giải không gian: `mm_per_pixel = FOV_mm / so_pixel_chieu_tuong_ung`.
  FOV tính từ kích thước sensor, tiêu cự, khoảng cách — hoặc đo trực tiếp
  bằng thước/vật chuẩn trong ảnh. Ưu tiên đo vật chuẩn thật.
- Lỗi nhỏ nhất phát hiện tin cậy thường cần ≥3-5 pixel theo chiều nhỏ nhất;
  lỗi 1-2 pixel là vùng may rủi, phải nói rõ và đo thử, không hứa.
- Chuyển động: `blur_pixel = toc_do_mm_s * thoi_gian_phoi_sang_s / mm_per_pixel`.
  Blur >1 pixel với lỗi nhỏ là hỏng; giảm phơi sáng + tăng đèn/strobe.
  Rolling shutter + vật chuyển động = méo hình; kiểm tra loại shutter.
- Độ sâu trường ảnh, góc camera, phản xạ bề mặt (kim loại, màng bóng):
  nêu rủi ro và cách thử (đổi góc đèn, phân cực, nền tương phản).
- Calibration đo lường: dùng vật chuẩn kích thước đã biết, kiểm tra sai số
  tại nhiều vị trí trong FOV (mép ảnh méo ống kính hơn tâm), ghi sai số mm.
Mọi phép tính trình bày công thức + số đầu vào + nguồn số đầu vào.
Số đầu vào là giả định thì ghi `[GIẢ ĐỊNH]`, không trình bày như số đo.

## 4. Dữ liệu — nơi quyết định chất lượng thật
- Tách tập train/validation/test TRƯỚC khi huấn luyện/chỉnh ngưỡng;
  test chỉ dùng nghiệm thu cuối, không chỉnh theo test rồi báo số test.
- Chia theo lô/ca/ngày nếu có thể: ảnh cùng một sản phẩm/loạt chụp liên tiếp
  nằm cả train lẫn test là rò rỉ, số đẹp giả tạo.
- Gán nhãn: định nghĩa lỗi bằng văn bản + ảnh ví dụ biên (lỗi nhỏ nhất
  tính là NG, vết nào vẫn OK). Nhãn mập mờ thì model học mập mờ.
- Mất cân bằng OK/NG: báo riêng recall lớp NG và tỉ lệ báo nhầm trên OK;
  accuracy tổng trên tập 99% OK là vô nghĩa, cấm dùng để khoe.
- Tăng cường dữ liệu (xoay, sáng, nhiễu) phải giống biến thiên thật;
  không tạo lỗi giả không tồn tại trên dây chuyền.
- Lưu phiên bản dữ liệu + cấu hình huấn luyện/ngưỡng cùng kết quả đo,
  để đo lại được. Không ghi đè dữ liệu gốc khi tiền xử lý.

## 5. Chỉ số — định nghĩa và cách báo cáo
- TP: lỗi thật, báo lỗi. FP: OK mà báo lỗi (báo nhầm).
  FN: lỗi thật mà báo OK (lọt lỗi). TN: OK, báo OK.
- `Precision = TP/(TP+FP)`; `Recall = TP/(TP+FN)`;
  `F1 = 2*P*R/(P+R)`; tỉ lệ báo nhầm `FPR = FP/(FP+TN)`.
- Detection: kèm ngưỡng IoU và confidence threshold đã dùng;
  mAP phải ghi mAP@0.5 hay mAP@0.5:0.95, không ghi "mAP" trơ.
- Latency: đo đầu-cuối (nhận ảnh -> ra quyết định) trên phần cứng đích,
  báo trung bình + p95/max, không chỉ FPS của model trên máy mạnh.
  FPS suy từ latency 1 ảnh khác FPS pipeline nhiều luồng — nói rõ cách đo.
- Mẫu báo cáo bắt buộc:
```
Tập đo: <nguồn, số ảnh OK/NG, điều kiện>
Ngưỡng: confidence=<x>, IoU=<y> (nếu detection)
Kết quả: TP/FP/FN/TN = ...; Precision/Recall/FPR = ...
Latency: trung bình/p95 = ... ms trên <phần cứng>
Giới hạn: <điều kiện chưa đo, loại lỗi chưa có mẫu>
```
- Ngưỡng vận hành chọn theo chi phí FN vs FP của nhà máy, không mặc định 0.5.
  Trình bày đánh đổi: hạ ngưỡng tăng recall nhưng tăng báo nhầm, bằng số đo.

## 6. Tích hợp code trong VS2022/C# (và Python nếu repo dùng)
- Đọc code hiện có trước: thư viện vision đang dùng (OpenCvSharp, Emgu CV,
  ONNX Runtime, TensorRT, SDK camera hãng nào), phiên bản, platform x64/x86.
  Không thêm thư viện vision thứ hai song song khi chưa có lý do rõ.
- DLL native: khớp x64/x86 với tiến trình, có mặt trong thư mục output,
  kiểm tra khi đóng gói. Lỗi DllNotFound/BadImageFormat thường ở đây.
- Vòng lặp camera: tách luồng thu ảnh / xử lý / hiển thị; hàng đợi có giới hạn,
  bỏ frame cũ khi quá tải thay vì tích lũy độ trễ; giải phóng Mat/ảnh đúng
  (`using`/Dispose) — rò rỉ bộ nhớ vision chạy vài giờ mới lộ.
- Không xử lý ảnh nặng trên UI thread; hiển thị ảnh xem trước có throttle,
  không vẽ lại mọi frame ở độ phân giải đầy đủ nếu UI không cần.
- Tham số (ngưỡng, ROI, độ phơi sáng, gain) đưa vào cấu hình chỉnh được,
  ghi log mỗi lần đổi; không hardcode số ma thuật trong code xử lý.
- Quyết định OK/NG phải truy vết được: lưu ảnh NG + điểm số + thời gian +
  phiên bản model/cấu hình, theo chính sách lưu trữ của nhà máy.
- Lỗi camera/mất kết nối/timeout: trạng thái rõ ràng, không tự báo OK
  khi không có ảnh. Mất ảnh mà báo OK là lỗi an toàn chất lượng nghiêm trọng.

## 7. Quy trình làm việc từng bước
1. Thu thập định nghĩa bài toán + tiêu chí số (mục 1).
2. Kiểm tra dữ liệu mẫu: mở xem ảnh thật, thống kê OK/NG bằng code,
   ghi nhận điều kiện chụp. Không thiết kế trên mô tả miệng.
3. Prototype offline trên ảnh mẫu: thuật toán/model chạy ngoài dây chuyền,
   đo chỉ số theo mục 5, xem tận mắt các ca FP/FN điển hình.
4. Phân tích lỗi: FP/FN do dữ liệu, nhãn, ánh sáng, ngưỡng hay giới hạn
   thuật toán? Sửa đúng tầng đó, đo lại trên cùng tập validation.
5. Tích hợp vào app: luồng camera, cấu hình, log, giao diện vận hành,
   xử lý mất kết nối. Build + test theo skill 01/03.
6. Chạy thử song song (shadow) trên dây chuyền nếu được: hệ thống chỉ ghi
   nhận, chưa điều khiển loại bỏ; so sánh với kiểm tra người/ hệ cũ.
7. Nghiệm thu bằng tập test độc lập + tiêu chí đã chốt; bàn giao kèm
   giới hạn đã biết và cách hiệu chỉnh lại khi điều kiện thay đổi.

## 8. Ngân sách token khi làm vision
- Thống kê dữ liệu bằng code chạy 1 lần (đếm file, kích thước, phân bố nhãn),
  không đọc/liệt kê từng ảnh vào ngữ cảnh.
- Không dán ma trận/log dài; tóm tắt chỉ số + vài ca lỗi điển hình (file ảnh).
- Đọc code vision theo khoảng dòng quanh pipeline; file xử lý ảnh thường dài,
  search tên hàm/giai đoạn trước khi đọc.
- Mỗi vòng chỉnh ngưỡng/tham số: 1 thay đổi, 1 lần đo, ghi kết quả.
  Chỉnh nhiều tham số cùng lúc là không học được gì và tốn vòng đo.

## 9. Cấm kỵ riêng vision
- Hứa "chính xác 99%" không có tập đo. Dùng ảnh demo đẹp thay dữ liệu thật.
- Chỉnh ngưỡng trên tập test rồi báo cáo chính số đó.
- Bỏ qua ca biên: sản phẩm lệch vị trí, thiếu sáng, bụi ống kính,
  vật liệu lô mới, tốc độ dây chuyền tăng.
- Coi điểm confidence là xác suất đúng tuyệt đối; nó là điểm xếp hạng
  theo ngưỡng đã hiệu chỉnh trên dữ liệu cụ thể.
- Tự ý thu thập/gửi ảnh sản xuất ra dịch vụ ngoài để "hỏi AI".
