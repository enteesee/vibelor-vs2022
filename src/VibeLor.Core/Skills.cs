using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace VibeLor.Core
{
    public class Skill
    {
        public string Id;
        public string Title;
        public string Description;
        public string[] Keywords;
        public bool AlwaysLoad;
        public string Body;
        public bool FromDisk;
    }

    public class SkillSelection
    {
        public readonly List<Skill> Core = new List<Skill>();
        public Skill Specialist;
        public readonly List<Skill> Catalog = new List<Skill>();
    }

    /// <summary>Hệ thống skill gọn kiểu Cline/Continue cho model yếu (Qwen 3.8 Flash):
    /// 1) Core luôn nạp (~600-900 token): quy trình 8 bước bắt buộc + luật cứng + điểm dừng.
    /// 2) Specialist nạp theo nhu cầu (~400-800 token): chỉ metadata trong context (~100-150 token),
    ///    khớp từ khóa mới nạp toàn văn, TỐI ĐA 1 specialist mỗi lượt.
    /// 3) Hỗ trợ thả thêm file .md tùy chỉnh (có hoặc không có frontmatter ---).</summary>
    public static class SkillLibrary
    {
        public const int MaxDiskSkillChars = 6000;

        private static readonly HashSet<string> BuiltInIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "core", "debug", "csharp-vs2022", "ui-design", "ai-vision", "visionpro", "refactor-test-review", "checkpoint-context"
        };

        private static readonly string[] LegacyBundledFiles =
        {
            "01-vibe-coding-a-z.md"
        };

        public static List<Skill> BuiltIn()
        {
            return new List<Skill>
            {
                new Skill
                {
                    Id = "core",
                    Title = "Quy trình code bắt buộc (Core)",
                    Description = "Checklist 8 bước bắt buộc, luật cứng và điểm dừng cho mọi việc code",
                    Keywords = new string[0],
                    AlwaysLoad = true,
                    Body =
                        "LUẬT CỨNG (vi phạm = dừng, làm lại):\n" +
                        "- KHÔNG bịa file, hàm, API, package, số liệu hay kết quả build/test. Chưa đọc/chạy ghi [CHƯA KIỂM CHỨNG].\n" +
                        "- KHÔNG sửa ngoài phạm vi yêu cầu. KHÔNG xóa file, cài package hay chạy lệnh phá hoại khi chưa yêu cầu rõ.\n" +
                        "- GIT: chỉ thao tác ghi (add/commit/pull/merge/push/branch/stash...) khi người dùng yêu cầu rõ việc git; dùng tool git_* (không chạy git qua run_terminal), mọi thao tác ghi qua hộp duyệt. Pull mặc định ff_only. Conflict thì dừng, báo file conflict + phương án, không tự đoán. Force push/reset --hard/clean/restore bỏ thay đổi chỉ khi được yêu cầu đích danh.\n" +
                        "- KHÔNG báo xong khi build hoặc test còn lỗi. KHÔNG nuốt exception (catch {}), comment bỏ tính năng, hay sửa test cho khớp code sai.\n" +
                        "- Trả lời tiếng Việt ngắn gọn, giữ nguyên identifier tiếng Anh, không dán cả file dài. KHÔNG dùng emoji/icon màu (Visual Studio hiện thành ô vuông), trạng thái viết bằng chữ.\n\n" +
                        "8 BƯỚC BẮT BUỘC (từng lát nhỏ):\n" +
                        "1. Đọc yêu cầu: chốt đầu ra mong muốn, phạm vi được sửa, tiêu chí xong.\n" +
                        "2. Đọc code trước khi sửa: git_status -> list_files/search_text -> read_file theo khoảng dòng (<=200 dòng/lần). Đọc .csproj và caller trước khi đổi chữ ký.\n" +
                        "3. Kế hoạch ngắn 3-6 bước lát dọc kiểm chứng được. Chế độ Plan dừng tại đây.\n" +
                        "4. Sửa nhỏ từng file + xem diff: ưu tiên edit_file (old_text nguyên văn, duy nhất); create_file cho file mới; chỉ write_file khi viết lại >60% đã đọc hết. Xử lý null/biên, giữ style repo.\n" +
                        "5. Build & test: build_solution; có test thì run_tests.\n" +
                        "6. Đọc lỗi gốc, sửa, chạy lại: sửa lỗi ĐẦU TIÊN (kèm get_diagnostics nếu cần), tối đa 5 vòng.\n" +
                        "7. Rà diff cuối: git_diff đúng phạm vi, không code chết/hardcode bí mật.\n" +
                        "8. Báo cáo kèm bằng chứng (<=12 dòng): đã làm gì, file đổi, kết quả build/test thật, phần [CHƯA KIỂM CHỨNG], cách chạy thử.\n\n" +
                        "DỪNG & HỎI USER (1 câu rõ + đề xuất) khi: yêu cầu mơ hồ/mâu thuẫn đổi hành vi lớn; cần quyền ngoài workspace/bí mật/cài package/chi phí; lỗi môi trường thiếu SDK; hoặc quá 5 vòng build / 3 giả thuyết debug vẫn lỗi (báo nguyên văn lỗi + đã thử)."
                },
                new Skill
                {
                    Id = "debug",
                    Title = "Debug lỗi nguyên nhân gốc",
                    Description = "Debug crash/exception/build-runtime tại gốc",
                    Keywords = new[] { "lỗi", "bug", "error", "exception", "crash", "không chạy", "fix", "sửa lỗi", "debug", "treo", "deadlock", "null", "stack trace", "cs0" },
                    Body =
                        "QUY TRÌNH DEBUG:\n" +
                        "1. Thu thập lỗi nguyên văn: get_diagnostics + git_status/git_diff + read_file quanh stack trace (±40 dòng) và caller.\n" +
                        "2. Đặt đúng 1 giả thuyết (file:dòng + bằng chứng + cách chứng minh). Cấm sửa nhiều chỗ cùng lúc.\n" +
                        "3. Sửa tối thiểu tại gốc, kiểm tra caller bằng search_text, không tiện tay refactor.\n" +
                        "4. Chứng minh: build_solution -> tái hiện/run_tests -> gỡ log tạm -> build lại. Sai giả thuyết thì hoàn tác sửa thử; tối đa 3 giả thuyết rồi dừng báo rõ.\n" +
                        "BẪY LỖI: sửa lỗi biên dịch ĐẦU TIÊN trước; NullReference sửa nơi sinh null; treo UI kiểm tra .Result/.Wait(); cross-thread đưa về Dispatcher/Invoke; sửa collection khi duyệt; DllNotFound kiểm tra x86/x64 và output dir; double.Parse dùng InvariantCulture."
                },
                new Skill
                {
                    Id = "csharp-vs2022",
                    Title = "C# / .NET / Visual Studio 2022",
                    Description = "C#/.NET/WPF/VS2022, UI thread",
                    Keywords = new[] { "c#", "csharp", ".net", "net48", "netstandard", "wpf", "winforms", "asp.net", "xaml", "nuget", "visual studio", "vs2022", "vsix", "vsct", "msbuild", "dispatcher" },
                    Body =
                        "C# / .NET / VS2022:\n" +
                        "1. Đọc .csproj trước: TargetFramework, SDK-style hay non-SDK, LangVersion, package sẵn có.\n" +
                        "2. Đọc 1 file cùng loại trong repo; nghi ngờ API tồn tại ở framework đích thì search_text trong repo, không bịa.\n" +
                        "3. Build kiểm chứng sau mỗi lát, không thêm cảnh báo mới.\n" +
                        "BẪY LỖI: net48 (C# 7.3) không có record/init/file-scoped namespace/using var/System.Text.Json sẵn; project non-SDK phải thêm Compile Include; cấm .Result/.Wait() trên UI thread; chạm WPF/WinForms qua Dispatcher/Invoke; Border không kế thừa Control (dùng Border.BackgroundProperty/BorderBrushProperty); VSSDK dùng AsyncPackage + SwitchToMainThreadAsync, đổi .vsct khớp GUID/ID; dùng Path.Combine, InvariantCulture, using/Dispose và gỡ event handler khi view đóng."
                },
                new Skill
                {
                    Id = "ui-design",
                    Title = "Design WPF / WinForms C#",
                    Description = "WPF/WinForms UI: layout, DPI, theme, MVVM",
                    Keywords = new[] { "giao diện", "thiết kế", "wpf", "winforms", "design", "ui", "ux", "layout", "theme", "mvvm", "style", "template", "datagrid", "màn hình", "form", "responsive", "dpi", "fluent", "accessibility", "contrast", "spacing", "đẹp", "xaml", "c#" },
                    Body =
                        "# Design WPF/WinForms C# — Đẹp mà dùng được\n" +
                        "\n" +
                        "## Quy trình\n" +
                        "1. **Đọc trước khi sửa**: framework/version, theme/resource/màn hình cùng loại, kích thước cửa sổ đích, DPI, chuột/cảm ứng, dữ liệu thật (dài/rỗng/lỗi). Giữ ngôn ngữ thiết kế sẵn có của app; không tự đổi theme toàn cục khi chỉ sửa một màn hình.\n" +
                        "2. **Phân cấp thị giác**: tiêu đề -> nội dung chính -> trạng thái -> hành động chính/phụ/nguy hiểm. Một accent chính, nền/chữ trung tính; màu trạng thái luôn kèm chữ/icon (OK/NG/Alarm không chỉ dựa vào màu). Spacing nhịp 4/8 nhất quán, font hệ thống của project (Segoe UI), thang chữ rõ, không nhồi control, nút vận hành đủ lớn.\n" +
                        "3. **Đủ trạng thái**: normal/hover/pressed/disabled/focus/selected/loading/empty/error/success. Contrast chữ thường >=4.5:1, chữ lớn/UI >=3:1; focus bàn phím nhìn thấy, Tab order logic, icon-only có tooltip + accessible name, phím tắt không trùng. Không disable cài đặt/lịch sử/thông tin cần xem chỉ vì đang xử lý, trừ hành động thật sự xung đột.\n" +
                        "4. **WPF**: `Grid`/`DockPanel`/`StackPanel`/`WrapPanel` đúng việc, cột/hàng Auto/*, `MinWidth`/`MinHeight`; tránh `Canvas`/tọa độ tuyệt đối và Width/Height cứng. `ScrollViewer` đúng chỗ, wrap/trim có chủ đích. Màu/font/spacing/radius gom vào `ResourceDictionary`/`Style`/`ControlTemplate`/`DataTemplate`, không rải hex/margin tùy tiện. Theo MVVM nếu project đã MVVM (binding/`INotifyPropertyChanged`/`ICommand`/validation), code-behind chỉ việc view. Danh sách lớn giữ UI virtualization + container recycling; không bọc list trong `StackPanel`/`ScrollViewer` làm mất virtualization. Việc nặng async ngoài UI thread, cấm `.Result`/`.Wait()`. `Border` không kế thừa `Control`.\n" +
                        "5. **WinForms**: `TableLayoutPanel`/`FlowLayoutPanel`/`SplitContainer` + `Dock`/`Anchor`/`AutoSize`; tránh tọa độ tuyệt đối không neo. `MinimumSize`, padding/margin nhất quán, `TabIndex` logic, `AcceptButton`/`CancelButton` hợp lý. High DPI theo framework đích (manifest/`AutoScaleMode` nhất quán giữa form và UserControl), test 100/125/150%. `DataGridView` lớn cân nhắc virtual mode, `DoubleBuffered`, `SuspendLayout`/`BeginUpdate` chống flicker. Custom paint xử lý resize/DPI, `Dispose` font/brush/image tránh rò GDI. Cập nhật UI từ thread nền bằng `Invoke`/`BeginInvoke`.\n" +
                        "6. **HMI công nghiệp**: ảnh camera giữ tỉ lệ, overlay không che lỗi; trạng thái + số đo quan trọng không bị cuộn mất; log/bảng không chiếm hết màn hình.\n" +
                        "\n" +
                        "## Kiểm chứng\n" +
                        "Render/chụp ở kích thước thật + cửa sổ nhỏ/lớn, DPI 100/125/150%, chữ tiếng Việt dài, dữ liệu rỗng/dài/lỗi, light/dark/high-contrast nếu app hỗ trợ. Chưa xem ảnh thật ghi `[CHƯA KIỂM CHỨNG]`, cấm báo đẹp/xong."
                },
                new Skill
                {
                    Id = "ai-vision",
                    Title = "AI Vision công nghiệp + ONNX Runtime",
                    Description = "OpenCV/YOLO/ONNX Runtime, EP GPU, TP/FP/FN",
                    Keywords = new[] { "vision", "camera", "xử lý ảnh", "hình ảnh", "opencv", "opencvsharp", "yolo", "onnx", "onnxruntime", "ort", "inference", "inferencesession", "execution provider", "cuda", "tensorrt", "directml", "openvino", "detection", "segmentation", "classification", "anomaly", "ocr", "kiểm tra lỗi", "defect", "unet", "u-net", "fov", "calibration", "letterbox", "nms", "int8", "fp16", "quantization", "lượng tử hóa", "tensor", "nhận diện", "phát hiện vật thể" },
                    Body =
                        "AI VISION + ONNX RUNTIME — SỐ LIỆU THẬT:\n" +
                        "1. Chốt bằng số: lỗi nhỏ nhất (mm), chi phí FN vs FP, latency cho phép (ms), camera/đèn/PC/GPU, ảnh OK/NG thật. Thiếu mục quyết định thì hỏi.\n" +
                        "2. Lỗi rõ hình học/màu -> OpenCV trước; đa dạng + đủ nhãn -> classification/detection/segmentation/anomaly/OCR. mm_per_pixel = FOV_mm / pixel (lỗi tin cậy >=3-5px, đo vật chuẩn); blur_px = tốc_độ_mm_s * phơi_sáng_s / mm_per_pixel (>1px với lỗi nhỏ là hỏng). Chưa đo: [GIẢ ĐỊNH].\n" +
                        "3. Tách train/val/test theo lô/ca trước khi huấn luyện/chỉnh ngưỡng; xem ca FP/FN. Cấm accuracy tổng trên tập 99% OK — báo Recall NG + FPR OK.\n" +
                        "4. Hợp đồng ONNX: đọc metadata thật (InputMetadata/OutputMetadata: tên, shape, dtype, dynamic axes, opset, labels), không đoán theo tên file. Tiền xử lý khớp lúc train: resize/letterbox+pad, BGR/RGB, NCHW/NHWC, /255, mean/std, FP32/FP16/INT8. Hậu xử lý: kiểm tra graph đã có sigmoid/softmax/NMS chưa; decode đúng layout ([1,4+nc,N] hay [1,N,4+nc], cxcywh/xyxy), lọc conf, NMS theo lớp/IoU, gỡ letterbox (trừ pad, chia scale, clip); mask segmentation resize về ảnh gốc rồi threshold.\n" +
                        "5. Export & parity: eval(), input mẫu đúng shape/dtype, dynamic axes chỉ trục thật biến thiên (batch/H/W), opset không vượt ORT/EP đích. onnx.checker + so PyTorch vs ONNX Runtime cùng tiền xử lý (sai số + chỉ số task) trước simplify/quantize. INT8: CNN ưu tiên static + calibration set đại diện sản xuất; dynamic hợp transformer/RNN hơn; xong đo lại Recall/FPR + latency.\n" +
                        "6. C# ONNX Runtime: đúng 1 họ package theo EP, không trộn native khác version: CPU Microsoft.ML.OnnxRuntime, CUDA/TensorRT Microsoft.ML.OnnxRuntime.Gpu (+ native theo OS nếu bản đó yêu cầu), DirectML Microsoft.ML.OnnxRuntime.DirectML, OpenVINO Intel.ML.OnnxRuntime.OpenVino. Đối chiếu ORT <-> CUDA/cuDNN/TensorRT/driver, x64, DLL native trong output. InferenceSession tạo một lần, tái dùng + warmup; SessionOptions chỉnh GraphOptimizationLevel/IntraOp/InterOp threads, append EP ưu tiên (_CUDA/_Tensorrt/_DML/_OpenVINO) + CPU fallback nhưng kiểm chứng EP thật chạy (log/profiling), node lạ rơi CPU làm chậm. Ưu tiên OrtValue hơn NamedOnnxValue; SessionOptions/RunOptions/InferenceSession/OrtValue/kết quả Run đều Dispose.\n" +
                        "7. Dây chuyền: ngoài UI thread, hàng đợi giới hạn + bỏ frame cũ, Dispose Mat/tensor, shadow trước loại bỏ. Mất camera/model/timeout báo lỗi, không tự trả OK; không gửi ảnh sản xuất ra ngoài.\n" +
                        "KIỂM CHỨNG: ghi tập đo (OK/NG), conf/IoU, TP/FP/FN/TN, Precision/Recall/FPR, model/opset/EP/package, latency avg+p95 (tiền+inference+hậu xử lý) trên máy đích. Chưa đo ghi [CHƯA CÓ SỐ], cấm bịa accuracy/FPS."
                },
                new Skill
                {
                    Id = "visionpro",
                    Title = "Cognex VisionPro / QuickBuild",
                    Description = "Cognex VisionPro/QuickBuild/PatMax, license",
                    Keywords = new[] { "cognex", "visionpro", "quickbuild", "patmax", "patquick", "patflex", "cogtoolblock", "cogjobmanager", "cogjob", "cogpmaligntool", "cogblobtool", "cogfixturetool", "cogcalipertool", "cogidtool", "cogocrmax", "cogserializer", "cogrecorddisplay", "cogacqfifo", "vidi", "visionpro deep learning", "vpp", "vision" },
                    Body =
                        "# Cognex VisionPro — Đúng hệ, đúng license\n" +
                        "\n" +
                        "## Quy trình\n" +
                        "1. **Phân biệt hệ trước khi code**: VisionPro cổ điển trên PC (.NET, QuickBuild, `CogJobManager`/`CogJob`, `CogToolBlock`) khác VisionPro Deep Learning/ViDi (Blue Locate/Read, Red Analyze, Green Classify; `DLRuntime` cần cài VPDL), khác In-Sight/DataMan. Đọc project/references/version + .NET đích thật; không đoán DLL/API, không trộn API giữa các hệ.\n" +
                        "2. **Kiến trúc job**: QuickBuild dựng job (image source, vision tools, I/O) lưu `.vpp`; app .NET load `CogSerializer.LoadObjectFromFile` cast `CogJobManager`, chạy `CogJob`, nhận `UserResultAvailable`/`FailureItemAvailable`; sau load flush queue tránh kết quả cũ. Handler ngoài UI thread -> `Invoke`/Dispatcher. Dùng xong `Shutdown()` JobManager/Job; load lại phải `Shutdown` bản cũ trước. `CogToolBlock` gom tools, expose `Inputs`/`Outputs` terminals + script; sau `Run` luôn kiểm tra `RunStatus.Result` (Accept/Warning/Reject/Error) + Message/Exception, lỗi nặng có thể chỉ lộ ở đó.\n" +
                        "3. **Chọn tool đúng việc**: `CogPMAlignTool` (PatMax/PatQuick/PatFlex) định vị pose -> `CogFixtureTool` cho tool sau chạy theo vật; `CogBlobTool` phân đoạn/morphology/lọc/sắp xếp; `CogCaliperTool`/`CogFindLineTool`/`CogFindCircleTool` đo cạnh/hình học; `CogHistogramTool`/IPOneImage/Mask tiền xử lý; `CogIDTool` barcode; `CogOCRMaxTool`/`CogOCVTool` ký tự; `CogCalibCheckerboardTool`/`CogCalibNPointToNPointTool` hiệu chuẩn.\n" +
                        "4. **Tọa độ**: mỗi ảnh có coordinate space tree; `@` là root (chưa calibrate là pixel, gốc góc trên-trái), `#` là pixel space, `SelectedSpaceName` quyết định hệ tool báo kết quả. Calibration gắn transform sang mm; fixture gắn pose vật. Gửi PLC/robot ghi rõ hệ + đơn vị + transform; kết quả ViDi View/Match đổi về Image/Pixel space trước khi vẽ/gửi.\n" +
                        "5. **Thu ảnh**: `CogAcqFifoTool`/`ICogAcqFifo`, trigger manual/auto/free-run, exposure/strobe/ROI/timeout; auto trigger: Complete tự chạy khi `TriggerEnabled`, gọi `StartAcquire` là sai. Theo dõi Overrun/missed trigger, queue overflow; nhiều camera/1 job tự quản queue/trigger. Hiển thị `CogRecordDisplay` từ LastRun record, `Dispose` khi đóng form.\n" +
                        "6. **License/version**: mỗi tool cần license USB key (PMAlign theo thuật toán, ID 1D/2D/verify, OCR, Blob, Caliper, số camera GigE); build được không chứng minh chạy được — kiểm tra license thật trên máy đích (QuickBuild/Cogtool/`GetLicensedFeatures` nếu hỗ trợ). `.vpp` load bằng assembly mới nhất: nâng version test lại job + backup `.vpp`/recipe. Không tắt GC bừa; đo latency/memory.\n" +
                        "\n" +
                        "## Kiểm chứng\n" +
                        "Ảnh OK/NG theo lô, `RunStatus` từng tool, score/threshold, TP/FP/FN, job avg/p95, trigger không mất, đúng PC/camera/license đích. Chưa có máy đích ghi `[CHƯA KIỂM CHỨNG]`, cấm hứa chạy."
                },
                new Skill
                {
                    Id = "refactor-test-review",
                    Title = "Refactor an toàn / Viết test / Review code",
                    Description = "Refactor, unit test, review S0-S3",
                    Keywords = new[] { "refactor", "tối ưu", "dọn", "clean", "đổi tên", "rename", "test", "unit test", "kiểm thử", "coverage", "review", "đánh giá", "kiểm tra code", "audit" },
                    Body =
                        "CHỌN ĐÚNG 1 CHẾ ĐỘ (không trộn vào 1 diff):\n" +
                        "- REFACTOR: run_tests trước làm mốc -> search_text mọi nơi dùng (kể cả XAML/config/reflection) -> sửa từng cụm nhỏ + build/test sau mỗi cụm -> rà git_diff giữ nguyên hành vi.\n" +
                        "- TEST: theo framework sẵn có -> 3-7 test trúng rủi ro (đường chính, biên null/rỗng/ngưỡng, lỗi IO/input, hồi quy) -> độc lập, không đụng mạng/dữ liệu thật -> run_tests thật, không sửa test cho khớp code sai.\n" +
                        "- REVIEW: mặc định chỉ báo cáo không tự sửa -> đọc code thật -> phân mức S0 (chặn) / S1 (cao) / S2 (trung) / S3 (nhẹ), mỗi mục kèm [S?] file:dòng + bằng chứng + hậu quả + cách sửa + phạm vi đã/chưa đọc."
                },
                new Skill
                {
                    Id = "checkpoint-context",
                    Title = "Checkpoint / Rules / Quản lý context",
                    Description = "Việc dài, rules, nén context",
                    Keywords = new[] { "checkpoint", "rules", "context", "agents.md", "khôi phục", "undo", "resume", "tiếp tục", "nhiều phiên", "dài", "giai đoạn", "git" },
                    Body =
                        "VIỆC DÀI / NHIỀU PHIÊN (việc nhỏ không cần checkpoint):\n" +
                        "1. Đọc AGENTS.md, .vibelor/rules, .vibelor/checkpoint.md (nếu có) + git_status/git_diff; lệch nhau thì tin repo thật.\n" +
                        "2. Chia giai đoạn bàn giao được (mỗi giai đoạn build/test xanh).\n" +
                        "3. Duy trì 1 file .vibelor/checkpoint.md (<=60 dòng), cập nhật bằng edit_file sau mỗi lát xanh hoặc khi dừng: Mục tiêu, Đã xong (có bằng chứng), Đang làm, Chưa làm, Quyết định chốt, Lỗi đang kẹt, Bước tiếp theo.\n" +
                        "4. Nén context bắt buộc giữ 4 thứ: lỗi gốc nguyên văn, quyết định đã chốt, file đã đổi, kết quả build/test gần nhất.\n" +
                        "CẤM: ghi ý định như đã xong, ghi key/mật khẩu vào checkpoint, ghi đè thay đổi chưa commit của user."
                }
            };
        }

        /// <summary>Đồng bộ skill đóng kèm vào thư mục user: ghi đè bản mới khi khác nội dung,
        /// dọn file đóng kèm cũ đã đổi tên (nếu đúng bản gốc của VibeLor), giữ nguyên skill user tự thêm.</summary>
        public static void SeedBundledSkills(string bundledDir, string targetDir)
        {
            if (string.IsNullOrWhiteSpace(bundledDir) || string.IsNullOrWhiteSpace(targetDir)) return;
            if (!Directory.Exists(bundledDir)) return;
            Directory.CreateDirectory(targetDir);

            foreach (var src in Directory.GetFiles(bundledDir, "*.md"))
            {
                try
                {
                    string dest = Path.Combine(targetDir, Path.GetFileName(src));
                    string hashFile = dest + ".vibelor-hash";
                    byte[] srcBytes = File.ReadAllBytes(src);
                    string srcHash = HashBytes(srcBytes);
                    if (!File.Exists(dest))
                    {
                        File.WriteAllBytes(dest, srcBytes);
                        File.WriteAllText(hashFile, srcHash);
                    }
                    else
                    {
                        string destHash = HashBytes(File.ReadAllBytes(dest));
                        string seededHash = File.Exists(hashFile) ? File.ReadAllText(hashFile).Trim() : null;
                        // Chỉ ghi đè khi file đích đúng bản VibeLor đã seed lần trước;
                        // user đã sửa tay thì giữ nguyên, không nuốt sửa đổi.
                        if (seededHash != null && destHash == seededHash && destHash != srcHash)
                        {
                            File.WriteAllBytes(dest, srcBytes);
                            File.WriteAllText(hashFile, srcHash);
                        }
                        else if (seededHash == null && destHash == srcHash)
                        {
                            File.WriteAllText(hashFile, srcHash);
                        }
                    }
                }
                catch { }
            }

            foreach (var legacy in LegacyBundledFiles)
            {
                try
                {
                    string oldPath = Path.Combine(targetDir, legacy);
                    if (!File.Exists(oldPath)) continue;
                    string head = File.ReadAllText(oldPath);
                    if (head.StartsWith("# 01 — Vibe Coding A-Z", StringComparison.Ordinal))
                        File.Delete(oldPath);
                }
                catch { }
            }
        }

        private static string HashBytes(byte[] bytes)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        public static List<Skill> LoadUserSkills(string folder)
        {
            var list = new List<Skill>();
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return list;
            var files = Directory.GetFiles(folder, "*.md");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                try
                {
                    string raw = File.ReadAllText(f);
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    var skill = ParseSkillMarkdown(Path.GetFileNameWithoutExtension(f), raw);
                    if (skill != null && !string.IsNullOrWhiteSpace(skill.Body))
                        list.Add(skill);
                }
                catch { /* 1 file skill hỏng không làm sập thư viện */ }
            }
            return list;
        }

        public static Skill ParseSkillMarkdown(string fileStem, string raw)
        {
            string norm = (raw ?? "").TrimStart('\uFEFF').Replace("\r\n", "\n");
            string id = fileStem;
            string title = null;
            string description = null;
            string[] keywords = null;
            bool always = false;
            string body = norm.Trim();

            if (norm.StartsWith("---\n", StringComparison.Ordinal))
            {
                int end = norm.IndexOf("\n---", 4, StringComparison.Ordinal);
                if (end > 0)
                {
                    string header = norm.Substring(4, end - 4);
                    int after = end + 4;
                    if (after < norm.Length && norm[after] == '\n') after++;
                    body = norm.Substring(after).Trim();

                    foreach (var line in header.Split('\n'))
                    {
                        int colon = line.IndexOf(':');
                        if (colon <= 0) continue;
                        string key = line.Substring(0, colon).Trim().ToLowerInvariant();
                        string val = line.Substring(colon + 1).Trim().Trim('"', '\'');
                        if (val.Length == 0) continue;
                        if (val.StartsWith("[") && val.EndsWith("]"))
                            val = val.Substring(1, val.Length - 2);
                        switch (key)
                        {
                            case "id": id = val; break;
                            case "title": title = val; break;
                            case "description": description = val; break;
                            case "always": always = val.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                            case "keywords":
                                var kw = new List<string>();
                                foreach (var part in val.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                                {
                                    string k = part.Trim().ToLowerInvariant();
                                    if (k.Length > 0) kw.Add(k);
                                }
                                keywords = kw.ToArray();
                                break;
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(id)) id = fileStem;
            if (!always && (id.Equals("core", StringComparison.OrdinalIgnoreCase) ||
                            fileStem.Equals("00-core", StringComparison.OrdinalIgnoreCase)))
                always = true;

            if (string.IsNullOrWhiteSpace(title))
                title = ExtractFirstHeading(body) ?? fileStem;
            if (string.IsNullOrWhiteSpace(description))
                description = ExtractSummaryLine(body) ?? title;
            if (keywords == null)
                keywords = always ? new string[0] : FallbackKeywordsFor(fileStem, title);
            if (body.Length > MaxDiskSkillChars)
                body = body.Substring(0, MaxDiskSkillChars) + "\n…(cắt bớt cho vừa context)";

            return new Skill
            {
                Id = id,
                Title = title,
                Description = description,
                Keywords = keywords,
                AlwaysLoad = always,
                Body = body,
                FromDisk = true
            };
        }

        private static string ExtractFirstHeading(string body)
        {
            foreach (var rawLine in body.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("# ", StringComparison.Ordinal))
                    return line.Substring(2).Trim();
            }
            return null;
        }

        private static string ExtractSummaryLine(string body)
        {
            foreach (var rawLine in body.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                line = line.TrimStart('-', '*', ' ');
                return line.Length > 110 ? line.Substring(0, 110) + "…" : line;
            }
            return null;
        }

        // Hỗ trợ file .md không có frontmatter do người dùng tự thả vào thư mục skills.
        private static string[] FallbackKeywordsFor(string fileStem, string title)
        {
            string n = (fileStem ?? "").ToLowerInvariant();
            if (n.Contains("cognex") || n.Contains("visionpro") || n.Contains("07"))
                return new[] { "cognex", "visionpro", "quickbuild", "patmax", "patquick", "cogtoolblock", "cogjobmanager", "cogpmaligntool", "cogblobtool", "cogfixturetool", "vidi", "vpp", "vision" };
            if (n.Contains("wpf") || n.Contains("winforms") || n.Contains("design") || n.Contains("08"))
                return new[] { "giao diện", "thiết kế", "wpf", "winforms", "design", "ui", "layout", "theme", "mvvm", "dpi", "xaml", "c#" };
            if (n.Contains("debug") || n.Contains("02"))
                return new[] { "lỗi", "bug", "error", "exception", "crash", "không chạy", "fix", "sửa lỗi", "debug" };
            if (n.Contains("csharp") || n.Contains("03"))
                return new[] { "c#", "csharp", ".net", "wpf", "winforms", "asp.net", "xaml", "nuget", "visual studio", "vs2022" };
            if (n.Contains("vision") || n.Contains("04") || n.Contains("onnx"))
                return new[] { "vision", "camera", "ảnh", "opencv", "yolo", "onnx", "onnxruntime", "ort", "inference", "cuda", "tensorrt", "directml", "openvino", "detection", "segmentation", "kiểm tra lỗi", "defect", "unet", "u-net", "letterbox", "nms", "int8", "quantization" };
            if (n.Contains("refactor") || n.Contains("05"))
                return new[] { "refactor", "tối ưu", "dọn", "clean", "đổi tên", "rename", "test", "review", "kiểm thử" };
            if (n.Contains("checkpoint") || n.Contains("06"))
                return new[] { "checkpoint", "rules", "context", "agents.md", "khôi phục", "undo", "git" };

            var tokens = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(n) && seen.Add(n)) tokens.Add(n);
            foreach (var part in n.Split(new[] { '-', '_', ' ', '.' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Length < 2 || IsAllDigits(part)) continue;
                if (seen.Add(part)) tokens.Add(part);
            }
            return tokens.ToArray();
        }

        private static bool IsAllDigits(string s)
        {
            for (int i = 0; i < s.Length; i++)
                if (s[i] < '0' || s[i] > '9') return false;
            return s.Length > 0;
        }

        /// <summary>Gộp built-in và skill trên đĩa: skill trên đĩa cùng Id ghi đè built-in, không trùng lặp.</summary>
        public static List<Skill> LoadAll(string userSkillsFolder)
        {
            var merged = new List<Skill>(BuiltIn());
            var diskSkills = LoadUserSkills(userSkillsFolder);
            foreach (var ds in diskSkills)
            {
                int existing = merged.FindIndex(x => string.Equals(x.Id, ds.Id, StringComparison.OrdinalIgnoreCase));
                if (existing >= 0) merged[existing] = ds;
                else merged.Add(ds);
            }
            return merged;
        }

        /// <summary>Chọn skill theo mô hình Cline/Continue:
        /// - Core luôn nạp (AlwaysLoad == true).
        /// - Specialist chỉ giữ metadata trong Catalog; khớp keywords mới nạp toàn văn, TỐI ĐA 1 specialist/lượt.
        /// - Không khớp specialist nào thì chỉ trả Core.</summary>
        public static SkillSelection SelectWithMetadata(string task, string userSkillsFolder)
        {
            var all = LoadAll(userSkillsFolder);
            var selection = new SkillSelection();
            string t = NormalizeForMatch(task);

            Skill bestSpecialist = null;
            int bestScore = 0;

            foreach (var s in all)
            {
                if (s.AlwaysLoad)
                {
                    selection.Core.Add(s);
                    continue;
                }
                selection.Catalog.Add(s);
                int score = ScoreSpecialist(s, t);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestSpecialist = s;
                }
            }

            if (bestScore > 0) selection.Specialist = bestSpecialist;
            return selection;
        }

        public static string NormalizeForMatch(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string decomposed = s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in decomposed)
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                    sb.Append(c == 'đ' ? 'd' : c);
            return sb.ToString();
        }

        private static bool IsAscii(string s)
        {
            foreach (char c in s) if (c > 127) return false;
            return true;
        }

        private static int ScoreSpecialist(Skill s, string lowerTask)
        {
            if (string.IsNullOrEmpty(lowerTask) || s.Keywords == null || s.Keywords.Length == 0) return 0;
            int hits = 0;
            int specificity = 0;
            foreach (var rawKw in s.Keywords)
            {
                string kw = NormalizeForMatch(rawKw);
                if (kw.Length == 0) continue;
                // Keyword mã lỗi dạng "cs0" phải khớp CS0246/CS0103 thật:
                // cho phép chữ số nối tiếp, chỉ chặn chữ cái nối tiếp.
                bool isErrorCodePrefix = System.Text.RegularExpressions.Regex.IsMatch(kw, @"^[a-z]+[0-9]$");
                bool hit = kw.Length <= 4 && IsAscii(kw)
                    ? System.Text.RegularExpressions.Regex.IsMatch(lowerTask, @"(?<![a-z0-9])" + System.Text.RegularExpressions.Regex.Escape(kw) +
                        (isErrorCodePrefix ? @"(?![a-z])" : @"(?![a-z0-9])"))
                    : lowerTask.Contains(kw);
                if (hit)
                {
                    hits++;
                    specificity += kw.Length >= 5 ? 2 : 1;
                }
            }
            if (hits == 0) return 0;
            int score = hits * 10 + specificity;
            // Skill tùy chỉnh do người dùng thêm ưu tiên thắng khi hòa điểm với skill mặc định
            if (s.FromDisk && !BuiltInIds.Contains(s.Id)) score += 5;
            return score;
        }

        /// <summary>Trả danh sách skill sẽ nạp toàn văn: Core luôn có + tối đa 1 specialist khớp việc.</summary>
        public static List<Skill> Select(string task, string userSkillsFolder)
        {
            var sel = SelectWithMetadata(task, userSkillsFolder);
            var result = new List<Skill>(sel.Core);
            if (sel.Specialist != null) result.Add(sel.Specialist);
            return result;
        }

        /// <summary>Danh mục metadata specialist gọn (~100-150 token) đưa vào system prompt kiểu Cline.</summary>
        public static string FormatCatalog(SkillSelection selection)
        {
            if (selection == null || selection.Catalog.Count == 0) return "";
            var sb = new StringBuilder();
            sb.AppendLine("DANH MỤC SKILL CHUYÊN MÔN (metadata; nạp toàn văn tối đa 1 skill khớp việc):");
            foreach (var s in selection.Catalog)
            {
                bool active = selection.Specialist != null &&
                              string.Equals(selection.Specialist.Id, s.Id, StringComparison.OrdinalIgnoreCase);
                sb.Append("- ").Append(s.Id).Append(": ").Append(s.Description ?? s.Title);
                if (s.Keywords != null && s.Keywords.Length > 0)
                {
                    int take = Math.Min(4, s.Keywords.Length);
                    sb.Append(" [");
                    for (int i = 0; i < take; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        sb.Append(s.Keywords[i]);
                    }
                    sb.Append("]");
                }
                if (active) sb.Append(" -> ĐANG NẠP");
                sb.AppendLine();
            }
            return sb.ToString().TrimEnd();
        }
    }

    public static class PromptBuilder
    {
        public static string SystemPrompt(AiSettings s, IHostServices host, string task)
        {
            var selection = SkillLibrary.SelectWithMetadata(task, s.SkillsFolder);
            string mode = s.Mode == AgentMode.Plan
                ? "CHẾ ĐỘ PLAN: chỉ đọc code và lập kế hoạch chi tiết, KHÔNG sửa file, KHÔNG chạy lệnh ghi."
                : s.Mode == AgentMode.Chat
                ? "CHẾ ĐỘ CHAT: trả lời/giải thích dựa trên ngữ cảnh đã có, KHÔNG có tool trong chế độ này, không sửa file."
                : "CHẾ ĐỘ AGENT: tự làm A-Z bằng tool cho tới khi xong và build/test đạt, hoặc kẹt thật thì báo rõ.";

            var sb = new StringBuilder();
            sb.AppendLine("Bạn là trợ lý lập trình trong Visual Studio 2022. Trả lời tiếng Việt ngắn gọn, đúng việc. Không dùng emoji/icon màu (hiện thành ô vuông trong VS).");
            sb.AppendLine(mode);
            if (s.Mode != AgentMode.Chat)
                sb.AppendLine("CHỌN PHƯƠNG ÁN: khi có từ 2 hướng sửa/làm hợp lý trở lên, yêu cầu mơ hồ, " +
                    "hoặc các phương án có đánh đổi/rủi ro khác nhau (vd sửa tối thiểu vs refactor, đổi API vs giữ tương thích), " +
                    "gọi tool ask_user_options với 2-4 phương án cụ thể để người dùng chọn — phương án khuyến nghị đặt đầu tiên, " +
                    "ghi '(khuyến nghị)' trong label, description nêu hệ quả/đánh đổi. Người dùng chọn xong mới thực thi đúng " +
                    "phương án đó. Việc hiển nhiên chỉ có một cách đúng thì làm luôn, không hỏi cho có.");

            if (host != null)
            {
                if (!string.IsNullOrEmpty(host.SolutionName)) sb.AppendLine("Solution: " + host.SolutionName);
                if (!string.IsNullOrEmpty(host.WorkspaceRoot)) sb.AppendLine("Workspace: " + host.WorkspaceRoot);
                if (!string.IsNullOrEmpty(host.ActiveFilePath)) sb.AppendLine("File đang mở: " + host.ActiveFilePath);
                if (!string.IsNullOrEmpty(host.SelectedText))
                    sb.AppendLine("Đoạn đang chọn:\n```\n" + ToolExecutor.Truncate(host.SelectedText, 4000) + "\n```");
            }

            // Luật người dùng tự thêm: chỉ rule ĐANG BẬT mới vào prompt.
            // System prompt dựng lại mỗi lượt nên bật/tắt rule là áp dụng
            // ngay lượt tiếp theo, không cần chat mới.
            string userRules = UserRules.FormatEnabled(s.Rules);
            if (userRules.Length > 0) { sb.AppendLine(); sb.AppendLine(userRules); }

            if (host != null)
            {
                string rules = WorkspaceRules.Load(host.WorkspaceRoot, host.ActiveFilePath,
                    s.DisabledWorkspaceRules);
                if (rules.Length > 0) { sb.AppendLine(); sb.AppendLine(rules); }
            }

            foreach (var core in selection.Core)
            {
                sb.AppendLine();
                sb.AppendLine("=== CORE SKILL: " + core.Title + " ===");
                sb.AppendLine(core.Body);
            }

            string catalog = SkillLibrary.FormatCatalog(selection);
            if (catalog.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine(catalog);
            }

            if (selection.Specialist != null)
            {
                sb.AppendLine();
                sb.AppendLine("=== SPECIALIST SKILL: " + selection.Specialist.Title + " ===");
                sb.AppendLine(selection.Specialist.Body);
            }

            if (!s.NativeToolCalling && s.Mode != AgentMode.Chat)
            {
                sb.AppendLine();
                sb.AppendLine("GỌI TOOL BẰNG JSON: khi cần tool, trả DUY NHẤT một khối ```json {\"tool\":\"tên\",\"args\":{...}} ``` rồi dừng. Hệ thống trả kết quả ở tin nhắn sau.");
            }
            return sb.ToString();
        }

        public static int EstimateTokens(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return (int)Math.Ceiling(text.Length / 3.2); // ước lượng bảo thủ cho VI/code
        }
    }
}
