---
id: ai-vision
title: AI Vision công nghiệp
description: Camera/OpenCV/YOLO, quang học mm/px, chỉ số TP/FP/FN
keywords: vision, camera, ảnh, opencv, opencvsharp, yolo, onnx, detection, segmentation, anomaly, kiểm tra lỗi, defect, unet, u-net, fov, calibration
---
# AI Vision công nghiệp — Số liệu thật, không ước lượng miệng

## Quy trình bắt buộc
1. **Chốt bài toán bằng số trước khi code**: kích thước lỗi nhỏ nhất (mm), chi phí lọt lỗi (FN) vs báo nhầm (FP), tốc độ dây chuyền/thời gian cho phép (ms), camera/ống kính/đèn/PC, số ảnh OK/NG thật. Thiếu mục quyết định thì hỏi.
2. **Chọn hướng giải theo dữ liệu**: lỗi rõ hình học/màu/tương phản -> OpenCV cổ điển trước; lỗi đa dạng cần dữ liệu gán nhãn đủ -> classification/detection/segmentation/anomaly.
3. **Tính quang học bằng công thức**:
   - `mm_per_pixel = FOV_mm / pixel_chieu_tuong_ung` (ưu tiên đo vật chuẩn thật; lỗi tin cậy cần ≥3–5 px).
   - `blur_pixel = toc_do_mm_s * phoi_sang_s / mm_per_pixel` (blur >1 px với lỗi nhỏ là hỏng).
   - Số đầu vào chưa đo ghi `[GIẢ ĐỊNH]`.
4. **Dữ liệu & đánh giá offline**: tách train/val/test theo lô/ca trước khi huấn luyện hoặc chỉnh ngưỡng; xem trực tiếp các ca FP/FN điển hình.
5. **Tích hợp & nghiệm thu**: đọc code vision hiện có trước (OpenCvSharp/ONNX/SDK camera, x64/x86), chạy thử shadow trước khi điều khiển loại bỏ.

## Bẫy lỗi thường gặp
- **Bịa số liệu**: cấm hứa "chính xác 99%" hay bịa FPS/latency — chưa đo ghi `[CHƯA CÓ SỐ]`.
- **Sai chỉ số**: dùng accuracy tổng trên tập 99% OK là vô nghĩa; phải báo Recall lớp NG và FPR trên OK.
- **Rò rỉ dữ liệu**: ảnh cùng sản phẩm/lô nằm cả train lẫn test, hoặc chỉnh ngưỡng theo tập test rồi báo chính số đó.
- **Vòng lặp camera**: quên `Dispose`/`using` `Mat` gây rò RAM sau vài giờ; chạy xử lý nặng trên UI thread; tích lũy hàng đợi thay vì bỏ frame cũ.
- **Lỗi an toàn chất lượng**: mất kết nối camera/timeout mà tự trả `OK` (phải báo lỗi rõ, không trả OK).
- **Bảo mật**: không gửi ảnh sản xuất nhà máy ra dịch vụ ngoài.

## Kiểm chứng & mẫu báo cáo
- Mọi kết quả đo phải ghi đủ: tập đo (số OK/NG, điều kiện), ngưỡng (`conf`/`IoU`), `TP/FP/FN/TN`, `Precision/Recall/FPR`, latency trung bình & p95 trên phần cứng đích, và điều kiện chưa đo.
