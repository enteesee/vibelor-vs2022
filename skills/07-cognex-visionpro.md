---
id: visionpro
title: Cognex VisionPro / QuickBuild
description: Cognex VisionPro/QuickBuild/PatMax, license
keywords: cognex, visionpro, quickbuild, patmax, patquick, patflex, cogtoolblock, cogjobmanager, cogjob, cogpmaligntool, cogblobtool, cogfixturetool, cogcalipertool, cogidtool, cogocrmax, cogserializer, cogrecorddisplay, cogacqfifo, vidi, visionpro deep learning, vpp, vision
---
# Cognex VisionPro — Đúng hệ, đúng license

## Quy trình
1. **Phân biệt hệ trước khi code**: VisionPro cổ điển trên PC (.NET, QuickBuild, `CogJobManager`/`CogJob`, `CogToolBlock`) khác VisionPro Deep Learning/ViDi (Blue Locate/Read, Red Analyze, Green Classify; `DLRuntime` cần cài VPDL), khác In-Sight/DataMan. Đọc project/references/version + .NET đích thật; không đoán DLL/API, không trộn API giữa các hệ.
2. **Kiến trúc job**: QuickBuild dựng job (image source, vision tools, I/O) lưu `.vpp`; app .NET load `CogSerializer.LoadObjectFromFile` cast `CogJobManager`, chạy `CogJob`, nhận `UserResultAvailable`/`FailureItemAvailable`; sau load flush queue tránh kết quả cũ. Handler ngoài UI thread -> `Invoke`/Dispatcher. Dùng xong `Shutdown()` JobManager/Job; load lại phải `Shutdown` bản cũ trước. `CogToolBlock` gom tools, expose `Inputs`/`Outputs` terminals + script; sau `Run` luôn kiểm tra `RunStatus.Result` (Accept/Warning/Reject/Error) + Message/Exception, lỗi nặng có thể chỉ lộ ở đó.
3. **Chọn tool đúng việc**: `CogPMAlignTool` (PatMax/PatQuick/PatFlex) định vị pose -> `CogFixtureTool` cho tool sau chạy theo vật; `CogBlobTool` phân đoạn/morphology/lọc/sắp xếp; `CogCaliperTool`/`CogFindLineTool`/`CogFindCircleTool` đo cạnh/hình học; `CogHistogramTool`/IPOneImage/Mask tiền xử lý; `CogIDTool` barcode; `CogOCRMaxTool`/`CogOCVTool` ký tự; `CogCalibCheckerboardTool`/`CogCalibNPointToNPointTool` hiệu chuẩn.
4. **Tọa độ**: mỗi ảnh có coordinate space tree; `@` là root (chưa calibrate là pixel, gốc góc trên-trái), `#` là pixel space, `SelectedSpaceName` quyết định hệ tool báo kết quả. Calibration gắn transform sang mm; fixture gắn pose vật. Gửi PLC/robot ghi rõ hệ + đơn vị + transform; kết quả ViDi View/Match đổi về Image/Pixel space trước khi vẽ/gửi.
5. **Thu ảnh**: `CogAcqFifoTool`/`ICogAcqFifo`, trigger manual/auto/free-run, exposure/strobe/ROI/timeout; auto trigger: Complete tự chạy khi `TriggerEnabled`, gọi `StartAcquire` là sai. Theo dõi Overrun/missed trigger, queue overflow; nhiều camera/1 job tự quản queue/trigger. Hiển thị `CogRecordDisplay` từ LastRun record, `Dispose` khi đóng form.
6. **License/version**: mỗi tool cần license USB key (PMAlign theo thuật toán, ID 1D/2D/verify, OCR, Blob, Caliper, số camera GigE); build được không chứng minh chạy được — kiểm tra license thật trên máy đích (QuickBuild/Cogtool/`GetLicensedFeatures` nếu hỗ trợ). `.vpp` load bằng assembly mới nhất: nâng version test lại job + backup `.vpp`/recipe. Không tắt GC bừa; đo latency/memory.

## Kiểm chứng
Ảnh OK/NG theo lô, `RunStatus` từng tool, score/threshold, TP/FP/FN, job avg/p95, trigger không mất, đúng PC/camera/license đích. Chưa có máy đích ghi `[CHƯA KIỂM CHỨNG]`, cấm hứa chạy.
