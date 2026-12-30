---
id: ai-vision
title: AI Vision công nghiệp + ONNX Runtime
description: OpenCV/YOLO/ONNX Runtime, EP GPU, TP/FP/FN
keywords: vision, camera, xử lý ảnh, hình ảnh, opencv, opencvsharp, yolo, onnx, onnxruntime, ort, inference, inferencesession, execution provider, cuda, tensorrt, directml, openvino, detection, segmentation, classification, anomaly, ocr, kiểm tra lỗi, defect, unet, u-net, fov, calibration, letterbox, nms, int8, fp16, quantization, lượng tử hóa, tensor, nhận diện, phát hiện vật thể
---
# AI Vision + ONNX Runtime — Số liệu thật

## Quy trình
1. **Chốt bằng số**: lỗi nhỏ nhất (mm), chi phí FN vs FP, latency cho phép (ms), camera/đèn/PC/GPU, ảnh OK/NG thật. Thiếu mục quyết định thì hỏi.
2. **Chọn hướng**: lỗi rõ hình học/màu -> OpenCV trước; đa dạng + đủ nhãn -> classification/detection/segmentation/anomaly/OCR. `mm_per_pixel = FOV_mm / pixel` (lỗi tin cậy ≥3–5 px, đo vật chuẩn); `blur_px = tốc_độ_mm_s * phơi_sáng_s / mm_per_pixel` (>1 px với lỗi nhỏ là hỏng). Chưa đo: `[GIẢ ĐỊNH]`.
3. **Dữ liệu**: tách train/val/test theo lô/ca trước khi huấn luyện/chỉnh ngưỡng; xem ca FP/FN. Cấm accuracy tổng trên tập 99% OK — báo Recall NG + FPR OK.
4. **Hợp đồng ONNX**: đọc metadata thật (`InputMetadata`/`OutputMetadata`: tên, shape, dtype, dynamic axes, opset, labels), không đoán theo tên file. Tiền xử lý khớp lúc train: resize/letterbox+pad, BGR/RGB, NCHW/NHWC, `/255`, mean/std, FP32/FP16/INT8. Hậu xử lý: kiểm tra graph đã có sigmoid/softmax/NMS chưa; decode đúng layout (`[1,4+nc,N]` hay `[1,N,4+nc]`, cxcywh/xyxy), lọc conf, NMS theo lớp/IoU, gỡ letterbox (trừ pad, chia scale, clip); mask segmentation resize về ảnh gốc rồi threshold.
5. **Export & parity**: `eval()`, input mẫu đúng shape/dtype, dynamic axes chỉ trục thật biến thiên (batch/H/W), opset không vượt ORT/EP đích. `onnx.checker` + so PyTorch vs ONNX Runtime cùng tiền xử lý (sai số + chỉ số task) trước simplify/quantize. INT8: CNN ưu tiên static + calibration set đại diện sản xuất; dynamic hợp transformer/RNN hơn; xong đo lại Recall/FPR + latency.
6. **C# ONNX Runtime**: đúng 1 họ package theo EP, không trộn native khác version: CPU `Microsoft.ML.OnnxRuntime`, CUDA/TensorRT `Microsoft.ML.OnnxRuntime.Gpu` (+ native theo OS nếu bản đó yêu cầu), DirectML `Microsoft.ML.OnnxRuntime.DirectML`, OpenVINO `Intel.ML.OnnxRuntime.OpenVino`. Đối chiếu ORT ↔ CUDA/cuDNN/TensorRT/driver, x64, DLL native trong output. `InferenceSession` tạo một lần, tái dùng + warmup; `SessionOptions` chỉnh GraphOptimizationLevel/IntraOp/InterOp threads, append EP ưu tiên (`_CUDA/_Tensorrt/_DML/_OpenVINO`) + CPU fallback nhưng kiểm chứng EP thật chạy (log/profiling), node lạ rơi CPU làm chậm. Ưu tiên `OrtValue` hơn `NamedOnnxValue`; `SessionOptions`/`RunOptions`/`InferenceSession`/`OrtValue`/kết quả `Run` đều `Dispose`.
7. **Dây chuyền**: ngoài UI thread, hàng đợi giới hạn + bỏ frame cũ, `Dispose` `Mat`/tensor, shadow trước loại bỏ. Mất camera/model/timeout báo lỗi, không tự trả `OK`; không gửi ảnh sản xuất ra ngoài.

## Kiểm chứng
Ghi tập đo (OK/NG), conf/IoU, `TP/FP/FN/TN`, `Precision/Recall/FPR`, model/opset/EP/package, latency avg+p95 (tiền+inference+hậu xử lý) trên máy đích. Chưa đo ghi `[CHƯA CÓ SỐ]`, cấm bịa accuracy/FPS.
