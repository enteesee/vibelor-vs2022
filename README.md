# VibeLor — Extension Visual Studio 2022

Trợ lý **vibe code A-Z ngay trong Visual Studio 2022** (Community / Professional / Enterprise, x64), dùng **API OpenAI-compatible** như bản Report Studio: gateway nội bộ công ty, Qwen 3.8 Flash, DashScope, OpenRouter, OpenAI… Không cần nâng cấp Visual Studio 2026, không cần chuyển sang VS Code.

Kiểu Cline / Continue / Copilot, nhưng tối ưu cho **model yếu + ít token + riêng tư nội bộ**: skill định hướng từng bước cho Qwen, agent tự build/test kiểm chứng, chỉ gọi Base URL bạn nhập, không telemetry.

## Giao diện

> Các ảnh dưới đây là **ảnh minh họa dựng lại từ code UI** (`Theme.cs`, `ChatControl.cs`, `SettingsWindow.cs`, `ApprovalDialog.cs` — đúng layout, màu, chữ trong code), **không phải screenshot Visual Studio thật**. Giao diện thật theo theme sáng/tối/blue của Visual Studio của bạn. Dựng lại ảnh bằng `python scripts/render-ui-images.py`.

| Chat/agent (theme tối) | Thẻ chào + chip gợi ý (theme sáng) |
|---|---|
| ![Chat VibeLor theme tối](docs/images/chat-dark.png) | ![Chat VibeLor theme sáng](docs/images/chat-light.png) |

| Cài đặt API | Duyệt diff trước khi áp dụng |
|---|---|
| ![Cài đặt VibeLor](docs/images/settings-dark.png) | ![Duyệt diff VibeLor](docs/images/approval-diff-dark.png) |

| AI hỏi chọn phương án (bấm chọn) | Form nhập prompt + hàng đợi (composer) |
|---|---|
| ![Hộp chọn phương án VibeLor](docs/images/choice-dark.png) | ![Composer VibeLor](docs/images/composer-demo.png) |

| Hành động AI gọn một dòng, gom một khối | Chọn/copy từng đoạn trong chat |
|---|---|
| ![Khối hành động VibeLor](docs/images/action-demo.png) | ![Chọn copy từng đoạn VibeLor](docs/images/select-copy-demo.png) |

| Luật của tôi — thêm rule, bật/tắt từng rule | Panel Git — pull/merge/push qua duyệt |
|---|---|
| ![Luật của tôi VibeLor](docs/images/rules-demo.png) | ![Panel Git VibeLor](docs/images/git-demo.png) |

Giao diện (làm lại ở 1.2.16 theo góp ý Gemini Neon, composer làm lại ở 1.2.17): header gọn logo gradient + gateway + nút Cài đặt, hàng nút nhỏ Git / Chat mới / Lịch sử / Undo / Checkpoint; **composer ghim đáy kiểu Cline/Copilot** — một thẻ liền mạch bo góc lớn: chip `@file`/lệnh tắt hiện ngay khi gõ (ẩn khi không có), ô nhập tự giãn theo nội dung, vạch ngăn mảnh, toolbar trong thẻ gồm nút **@** (đính kèm file/thư mục) + nút **/** (lệnh tắt) + pill **model chọn từ list gateway** / chế độ Agent/Chat/Plan / mức duyệt **gọn** (cao 28px, hẹp, không tốn diện tích) + nút gửi **↑** ô vuông bo góc kiểu logo 28px (mờ khi chưa có chữ); **hàng đợi tin nhắn** (1.2.19, góp ý Gemini Neon): AI đang xử lý vẫn gõ gửi tiếp được, tin vào khay hàng đợi ngay trên ô nhập — mỗi mục chỉ hiện dòng đầu (mục đầu nhãn *Tiếp*, `+n dòng` nếu nhiều dòng), bấm ✎/nhấp đúp để sửa (nội dung hiện trong ô nhập, giữ nguyên vị trí, bản nháp đang gõ được cất tạm rồi trả lại, Enter lưu/Esc hủy, ô trống bấm ↑ sửa nhanh mục cuối), ↑ đẩy lên đầu, × xóa, *Xóa hết* khi ≥2 mục, tối đa 10 mục; lượt xong tự chạy mục tiếp theo, bấm **■ Dừng** ở thanh trạng thái (tách khỏi nút Gửi, hoặc Ctrl+Break) hay lượt lỗi thì hàng đợi **tạm dừng** giữ nguyên chờ bấm **▶ Tiếp tục**, không tự chạy mù; **Cài đặt và Lịch sử không khóa khi đang xử lý** — sửa/lưu cài đặt giữa lượt thì áp dụng từ lượt tiếp theo, xem lịch sử thoải mái, mở phiên khác mới hỏi dừng lượt hiện tại; thẻ tin nhắn full-width nền nổi nhẹ theo theme VS (palette suy từ màu nền tool window thật, đổi theme sáng/tối/blue là UI đổi theo), avatar vai trò Bạn/VibeLor; **code hiển thị dạng code block thật** (thẻ nền code, header ngôn ngữ + nút icon sao chép (bấm xong thành dấu tick), cuộn ngang riêng, tô màu từ khóa/chuỗi/số/chú thích), `code` nội dòng font mono nền code; **hành động AI gọn một dòng, gom một khối** (1.2.20): một prompt chạy nhiều tool thì các hành động liên tiếp xếp chung một khối, mỗi việc đúng một dòng ~26px — chấm trạng thái + tên hành động (Đọc file/Sửa file/Build…) + file/lệnh rút gọn + thống kê `+thêm −bớt` + *Đang chạy…/Xong/Lỗi*, pill **Chi tiết/Diff** màu accent ở cuối dòng bấm mới xổ nội dung (lỗi tự xổ để thấy lý do); thông báo/lỗi cũng gọn một dòng chấm màu + nhãn cùng họ màu; **chữ trong chat chọn/copy từng đoạn được như text thường** (1.2.21): kéo dê bôi đen đoạn cần lấy trong câu trả lời/yêu cầu/code block/chi tiết hành động/diff rồi Ctrl+C, hoặc chuột phải *Sao chép đoạn chọn* / *Sao chép toàn bộ*; hộp duyệt thay đổi và hộp chọn phương án bấm chọn rõ ràng (phím 1–6, badge Khuyến nghị, tick *tự duyệt loại này từ nay*); dòng trạng thái chấm màu + token/% context; tự cuộn thông minh kèm nút nổi **↓ Xuống cuối** khi đang đọc lại phía trên.

## Chức năng

### Chat & Agent
- **3 chế độ**: `Agent` (tự làm A-Z bằng tool), `Chat` (hỏi đáp/giải thích), `Plan` (chỉ lập kế hoạch, không sửa file).
- **Streaming** trả lời realtime, hiện trạng thái suy luận/bước đang làm, nút **■ Dừng** ở thanh trạng thái hủy giữa chừng (Ctrl+Break).
- **Đếm token** vào/ra + ~% context window ở dòng trạng thái.
- **Chọn model ngay trong chat**: dropdown ở composer xổ list model gateway trả về (tự tải lần đầu, cache local cho lần sau), bấm chọn là áp dụng lượt sau — không phải vào Cài đặt gõ tay. Trong Cài đặt, ô Model có nút **Chọn ▾** xổ list kèm ô tìm kiếm, tự tải khi mở/đổi Base URL/key, ẩn model embedding/whisper/tts (tick *Hiện tất cả* để xem hết), gateway chặn `/models` vẫn gõ tay được.
- **Lệnh tắt** trong ô chat: `/fix`, `/test`, `/review`, `/explain`, `/comment` (+ mô tả phía sau).
- **Chuột phải đoạn code đang chọn** chỉ hiện 1 dòng **VibeLor**, hover xổ submenu: Giải thích / **Viết chú thích** / Sửa lỗi / Refactor / Viết test / Gợi ý code tại con trỏ, kèm Mở VibeLor / Cài đặt API / Chat mới. Menu **Tools** cũng gom 1 dòng **VibeLor** xổ submenu tương tự.
- **Lịch sử chat**: lưu local trên máy, mở lại phiên cũ (nhấp đúp), chat mới không mất phiên cũ.
- **@file / @folder**: gõ `@duong/dan/file.cs` để đính kèm nội dung file, `@thu-muc` để nạp cây thư mục + file text bên trong.
- Tự nhận **file đang mở + đoạn code đang chọn + tên solution** làm ngữ cảnh.
- Tự cắt lịch sử theo context window để không tràn token; chạm giới hạn bước/token thì báo rõ, nhắn "tiếp tục" để làm tiếp.
- Markdown khi hiển thị: đoạn văn/tiêu đề/danh sách rõ ràng, **code block thật** (header ngôn ngữ, nút icon sao chép, tô màu cú pháp, cuộn ngang riêng), **đậm**, `code` nội dòng font mono; toàn bộ chữ chọn/copy từng đoạn được như text thường (kéo dê + Ctrl+C, chuột phải sao chép đoạn chọn/toàn bộ).
- Chip gợi ý prompt ở thẻ chào: bấm là điền sẵn vào ô nhập.

### Agent tự làm việc bằng tool
Agent gọi tool thật, không chỉ nói miệng:

| Tool | Việc |
|---|---|
| `read_file` / `list_files` / `search_text` | Đọc code, cây thư mục, tìm text/regex kèm file:dòng |
| `edit_file` / `write_file` / `create_file` | Sửa/tạo file, xem **diff màu** (nền xanh/đỏ, số dòng, thống kê +thêm/−bớt) trước khi áp dụng |
| `delete_file` | Xóa file (luôn hỏi, hoàn tác được) |
| `run_terminal` | Chạy lệnh trong workspace |
| `build_solution` | Build bằng MSBuild của VS2022 (fallback `dotnet build`) |
| `run_tests` | Chạy `dotnet test` |
| `git_status` / `git_diff` / `git_log` | Xem trạng thái (branch, ahead/behind, file bẩn), diff, lịch sử commit — đọc, không cần duyệt |
| `git_fetch` / `git_pull` / `git_push` | Tải/pull code mới nhất (mặc định fast-forward only, lệch lịch sử thì dừng)/push, push `-u`, push tag, xóa branch remote — qua hộp duyệt |
| `git_merge` / `git_rebase` / `git_cherry_pick` / `git_revert` | Merge/rebase/cherry-pick/revert, `abort`/`continue` khi conflict — conflict thì dừng liệt kê file, không tự đoán |
| `git_add` / `git_commit` | Stage (file hoặc tất cả) + commit/amend — qua hộp duyệt, hiện phần đã stage |
| `git_branch` / `git_remote` / `git_tag` / `git_stash` | List/tạo/chuyển/đổi tên/xóa branch, thêm/đổi/xóa remote, tag, stash push/pop/apply/drop |
| `git_restore` / `git_reset` / `git_clean` | Bỏ stage/bỏ thay đổi, reset soft/mixed/hard, clean untracked (mặc định chỉ xem thử) |
| `git_init` / `git_clone` | Tạo repo tại workspace / clone vào thư mục con trong workspace |
| `get_diagnostics` | Đọc Error List của Visual Studio |
| `open_file` | Mở file tại dòng trong editor |
| `ask_user_options` | AI gợi ý list phương án, bạn chọn một rồi agent thực thi đúng phương án đó |

- **Chọn phương án như Cline** (`ask_user_options`): khi có từ 2 hướng sửa/làm hợp lý, yêu cầu mơ hồ, hoặc phương án có đánh đổi/rủi ro khác nhau, AI hiện **list phương án** (khuyến nghị đặt đầu, kèm hệ quả/đánh đổi) để bạn bấm chọn — hoặc phím số `1`–`6` — rồi **thực thi đúng phương án đã chọn**. Bấm **Hủy/Esc** thì agent dừng lại, không tự làm phương án nào. Dùng được cả ở chế độ `Plan` để chốt hướng trước khi sang `Agent` làm.
- **Duyệt thay đổi như Cline**: preset `Ask` / `AutoEdit` / `FullAuto`, hoặc `Custom` tick auto-approve riêng từng loại — sửa file, tạo file, xóa file, terminal, build/test, **git** (Cài đặt → Quyền agent). Loại nào không tick, agent **phải hỏi confirm trước từng thay đổi** loại đó (hộp diff, Enter = áp dụng, Esc = từ chối); không có kênh hỏi thì chặn, không tự duyệt ngầm.
- **Full git qua duyệt (1.2.23)**: nút **Git** trên header mở panel bấm trực tiếp — trạng thái repo (branch/upstream ahead-behind/file bẩn), **Fetch / Pull mới nhất (fast-forward) / Pull merge / Push / Push -u**, stage + commit, stash, chuyển/tạo/xóa branch, **merge vào branch hiện tại**, xem status/diff/log/remote/tag/stash, git init/clone, và mục nguy hiểm. AI cũng gọi được đúng các tool `git_*` đó khi bạn yêu cầu việc git (skill cấm chạy git qua terminal để né duyệt). Mọi thao tác ghi qua hộp duyệt hiện đúng thao tác + trạng thái repo; tick auto-approve Git thì khỏi hỏi, **trừ thao tác nguy hiểm luôn hỏi từng lần** (force push dùng `--force-with-lease`, reset --hard, clean thật, restore bỏ thay đổi, xóa branch ép/branch remote, stash drop, rebase, commit --amend, stage file nhạy cảm) — hộp duyệt đỏ, Enter = từ chối. Chế độ Plan chỉ đọc git. Tham số branch/remote/URL đều validate (URL chứa mật khẩu/token bị chặn), xác thực remote dùng Git Credential Manager/SSH key của máy.
- **Undo** hoàn tác thay đổi file gần nhất của agent.
- Mọi đường dẫn bị **kẹp trong workspace**, không sửa file ngoài solution.
- **Native tool-calling** nếu model/gateway hỗ trợ; không hỗ trợ thì tự **fallback JSON** theo skill (hợp Qwen/gateway nội bộ).
- Sau khi sửa code, skill bắt agent **build + test + tự sửa lỗi** tới khi đạt hoặc báo rõ còn lỗi gì. Không bịa kết quả.

### Trong editor
- Chuột phải đoạn code đang chọn: **Giải thích / Sửa lỗi / Refactor / Viết test**.
- **Gợi ý code inline kiểu Copilot**: ghost text xám khi gõ, `Tab` nhận, `Esc` bỏ (bật trong Cài đặt, mặc định tắt vì tốn token). Gọi tay: `Ctrl+Alt+Shift+Space`.
- **Hiện mặc định khi mở Visual Studio**: tab VibeLor tự hiện (dock cùng Solution Explorer) sau khi VS khởi động xong, không cần tìm menu; không cần thì đóng tab như cửa sổ thường. Muốn tắt tự hiện: **Cài đặt** → bỏ tick *Hiện VibeLor mặc định khi mở Visual Studio*. Mở lại bất cứ lúc nào: **View > Other Windows > VibeLor**, **Tools > VibeLor** hoặc `Ctrl+Alt+Shift+I`.

### Skill định hướng Qwen 3.8 theo mô hình Cline / Continue (ít token)
Thiết kế tách 3 lớp để model yếu không bị loãng ngữ cảnh bởi skill quá dài:
1. **Core skill luôn nạp (`skills/00-core.md`, ~851 token ước lượng)**: quy trình 8 bước bắt buộc cho mọi việc code (đọc yêu cầu → đọc code/caller/`.csproj` trước khi sửa → kế hoạch ngắn → sửa nhỏ từng file + rà diff → build/test → đọc lỗi gốc sửa chạy lại → rà diff cuối → báo cáo kèm bằng chứng) cùng luật cứng (không bịa API/file, không sửa ngoài phạm vi, build lỗi không báo xong, điểm dừng hỏi người dùng).
2. **Skill chuyên môn nạp theo nhu cầu (`skills/02..08-*.md`, ~510–846 token/skill)**: debug, C#/.NET/VS2022, design WPF/WinForms, AI Vision + ONNX Runtime, Cognex VisionPro, refactor/test/review, checkpoint/rules/context. Trong system prompt luôn chỉ hiện **danh mục metadata ~215 token** (tên + mô tả ngắn + từ khóa); chỉ khi khớp yêu cầu mới nạp toàn văn **tối đa 1 skill chuyên môn mỗi lượt**. Không khớp thì chỉ nạp Core. Tổng ngân sách skill mỗi lượt khoảng **~1.070–1.910 token**.
3. **Luật của tôi + luật dự án (1.2.22)**: **Cài đặt > Luật của tôi** thêm/sửa/xóa rule, tick **bật/tắt từng rule** — chỉ rule đang bật mới nạp vào system prompt mỗi lượt để AI áp dụng (mọi solution), rule tắt AI không thấy; bật/tắt áp dụng từ lượt tiếp theo, không cần chat mới. File luật dự án `AGENTS.md` / `.vibelor/rules` trong workspace đang mở cũng liệt kê ngay dưới đó để tick bật/tắt **từng file**; luật dự án gần file thắng khi mâu thuẫn với luật của tôi.
- **AI Vision + ONNX Runtime (1.2.24)**: skill `skills/04-ai-vision.md` bao quát quang học mm/px + blur, OpenCV/YOLO/classification/detection/segmentation/anomaly/OCR, hợp đồng model (metadata/shape/dtype/dynamic axes/opset/labels), tiền xử lý letterbox/BGR-RGB/NCHW-NHWC/mean-std, hậu xử lý decode/NMS/gỡ letterbox, export + parity PyTorch↔ONNX Runtime, quantize INT8 static/dynamic, chọn package + Execution Provider CPU/CUDA/TensorRT/DirectML/OpenVINO trong C# (`InferenceSession` tái dùng + warmup, `SessionOptions`, `OrtValue`, Dispose), kiểm chứng Recall NG/FPR + latency avg/p95 trên máy đích. Gõ các từ như `onnxruntime`, `tensorrt`, `directml`, `openvino`, `letterbox`, `nms`, `int8` là skill tự nạp.
- **Cognex VisionPro (1.2.24)**: skill `skills/07-cognex-visionpro.md` phân biệt VisionPro cổ điển (QuickBuild/`CogJobManager`/`CogJob`/`CogToolBlock`, load `.vpp` bằng `CogSerializer`, queue + `Shutdown`, `RunStatus` Accept/Warning/Reject/Error) với VisionPro Deep Learning/ViDi (Blue Locate/Read, Red Analyze, Green Classify) và In-Sight/DataMan; chọn tool PatMax/`CogPMAlignTool`/`CogFixtureTool`/`CogBlobTool`/Caliper/ID/OCRMax/calibration, coordinate space `@`/`#`/`SelectedSpaceName`, thu ảnh `CogAcqFifoTool` trigger/Overrun, và luật license USB key theo tool/số camera — build được không chứng minh chạy được, phải kiểm tra license + job trên máy đích. Gõ `cognex`, `visionpro`, `quickbuild`, `patmax`, `cogtoolblock` là skill tự nạp.
- **Design WPF/WinForms C# (1.2.24)**: skill `skills/08-wpf-winforms-design.md` gồm phân cấp thị giác + một accent, spacing nhịp 4/8, đủ trạng thái normal/hover/disabled/focus/loading/empty/error, contrast chữ thường ≥4.5:1, Tab order/accessible name; WPF dùng Grid/DockPanel + `ResourceDictionary`/`Style`/`ControlTemplate`, MVVM, UI virtualization + container recycling; WinForms dùng `TableLayoutPanel`/`FlowLayoutPanel`/`Dock`/`Anchor`, high DPI/`AutoScaleMode`, `DataGridView` virtual mode chống flicker; kèm luật HMI công nghiệp và kiểm chứng render ở DPI 100/125/150% với dữ liệu dài/rỗng/lỗi. Gõ `thiết kế giao diện`, `design`, `layout`, `theme`, `mvvm` kèm WPF/WinForms là skill tự nạp.
- **Thêm skill riêng**: thả file `.md` (có frontmatter `---` khai báo `id/title/description/keywords/always` hoặc file `.md` thường không cần frontmatter) vào thư mục skill (Cài đặt > Thư mục skill), không sửa code. Khi cập nhật extension, skill đóng kèm tự đồng bộ sang `%AppData%\VibeLor\VS2022\skills` (ghi đè bản đóng kèm cũ và dọn file cũ đổi tên, giữ nguyên skill bạn tự thêm).

### Riêng tư & mạng nội bộ
- Chỉ gọi **Base URL bạn nhập**. Không telemetry, không analytics, không gửi dữ liệu đi nơi khác.
- **API key mã hóa DPAPI** theo tài khoản Windows, không ghi log, không nằm trong repo. Cài đặt có tùy chọn hiện/ẩn key khi nhập.
- Cài đặt, lịch sử chat, skill nằm ở `%AppData%\VibeLor\VS2022` trên máy của bạn.
- Proxy: hệ thống / thủ công / tắt. Header phụ JSON tùy chọn (không ghi đè Authorization).
- **Kiểm tra kết nối** + **Tải model** ngay trong Cài đặt (list hiện để bấm chọn, có tìm kiếm + cache); gateway chặn `GET /models` vẫn ping chat để xác nhận dùng được và vẫn gõ tay tên model được.

## Cài đặt nhanh (bản release)

1. Vào **GitHub Releases** của repo này, tải `VibeLor.VS2022-x64.zip`, giải nén.
2. Đóng Visual Studio 2022, double-click `VibeLor.VS2022.vsix`, chọn Visual Studio 2022, **Install**.
3. Mở lại VS2022: tab **VibeLor tự hiện mặc định** (dock cùng Solution Explorer, hiện sau khi VS khởi động xong để không làm lag lúc mở), không cần tìm menu; không cần thì đóng tab, tắt tự hiện trong **Cài đặt**. Mở lại: **View > Other Windows > VibeLor** (hoặc **Tools > VibeLor**, `Ctrl+Alt+Shift+I`).
4. Bấm **Cài đặt**, nhập Base URL + API key, bấm **Chọn ▾** ở ô Model để xổ list model gateway rồi bấm chọn (hoặc gõ tay), **Kiểm tra kết nối**, **Lưu**.
5. Chọn chế độ `Agent` + duyệt `Ask`, gõ yêu cầu, ví dụ: *"Thêm tính năng xuất Excel cho form báo cáo, build kiểm chứng giúp tôi"*.

> Bản release chính thức được build bằng GitHub Actions trên Windows (MSBuild + VSCT) nên menu Tools/chuột phải đầy đủ.

## Cách dùng

### Chọn chế độ và mức duyệt
- Việc rõ ràng, muốn agent tự làm: **Agent + Ask** (an toàn nhất, hỏi trước mọi thay đổi). Quen rồi thì **AutoEdit**, hoặc **Custom** tick đúng loại bạn tin (vd tự sửa + build/test, xóa file + terminal vẫn hỏi); **FullAuto** chỉ khi bạn chấp nhận giao toàn quyền chạy lệnh trong workspace.
- Hỏi/giải thích code: **Chat**. Việc lớn chưa rõ hướng: **Plan** trước, duyệt kế hoạch rồi chuyển **Agent** bảo làm theo.
- Đang chạy mà thấy sai hướng: bấm **■ Dừng** ở thanh trạng thái (hàng đợi tự tạm dừng), sửa yêu cầu/gửi tin chấn chỉnh chạy ngay, rồi bấm **▶ Tiếp tục** cho hàng đợi chạy tiếp khi đã đúng hướng. Thay đổi đã áp dụng vẫn giữ, **Undo** hoàn tác từng file.
- Việc nối tiếp nhau thì cứ gửi dồn vào **hàng đợi** lúc AI đang xử lý (Enter là vào queue), sửa/xóa/đẩy lên đầu ngay trên ô nhập — lượt xong tự chạy mục tiếp theo, không phải ngồi canh từng lượt.

### Viết prompt hiệu quả (nhất là với Qwen Flash)
- Nêu rõ **kết quả mong muốn + phạm vi file + cách kiểm chứng**: *"Thêm nút xuất Excel cho `Forms/ReportForm.cs`, dùng lại ReportExporter sẵn có, build và chạy test liên quan"* tốt hơn *"làm xuất Excel"*.
- Đính kèm ngữ cảnh bằng `@duong/dan/file` thay vì để agent tự mò; bôi đen đoạn code rồi chuột phải nếu chỉ hỏi/sửa đoạn đó.
- Việc lớn thì chia nhỏ từng bước, mỗi bước một prompt — model yếu làm việc nhỏ chắc hơn việc to.
- Agent báo lỗi build/test còn tồn đọng thì đọc kỹ phần nó báo, đừng bảo "cứ làm tiếp" mù quáng.

### Cài đặt chi tiết

| Mục | Mặc định | Ý nghĩa |
|---|---|---|
| Base URL | (trống) | Endpoint OpenAI-compatible, ví dụ `https://gateway-noi-bo/v1` |
| API key | (trống) | Lưu mã hóa DPAPI, không ghi log |
| Model | `qwen3.8-flash` | Chọn từ list gateway (nút **Chọn ▾** trong Cài đặt hoặc dropdown ở composer chat, có tìm kiếm + cache) hoặc gõ tay |
| Reasoning effort | `medium` | `low` / `medium` / `high` / không gửi (nếu gateway không hỗ trợ) |
| Max output tokens | 16384 | Trần token trả lời mỗi lượt |
| Context window | 250000 | Dùng để cắt lịch sử, tránh tràn context |
| Temperature | 0.2 | Thấp = ổn định, hợp viết code |
| Số bước agent tối đa | 40 | Chạm trần thì dừng và báo, nhắn "tiếp tục" |
| Native tool-calling | Bật | Tắt nếu gateway/model không hỗ trợ tools (tự fallback JSON) |
| Chế độ duyệt | `Ask` | `Ask` / `AutoEdit` / `FullAuto` / `Custom` (tick auto-approve từng loại: sửa/tạo/xóa file, terminal, build/test) |
| Gợi ý code inline | Tắt | Bật thì tốn token theo mỗi lần gõ |
| Proxy | `system` | `system` / `manual` (+ Proxy URL) / `off` |
| Header phụ JSON | (trống) | Header thêm cho gateway nội bộ, không ghi đè Authorization |
| Thư mục skill .md bổ sung | (trống) | Skill riêng của bạn/thuộc team |

### Xử lý sự cố thường gặp
- **"VibeLorPackage did not load correctly"**: bản cũ (≤1.2.3) biên dịch với SDK 17.14 nên đòi `Microsoft.VisualStudio.Threading` 17.14.0.0 — VS2022 bản thấp hơn không có, package không load được (build cũng báo thiếu Threading 17.14). Từ 1.2.4 SDK pin baseline 17.0, chạy mọi VS2022 17.x, không cần tự cài thêm NuGet Threading. Gỡ bản cũ trong **Extensions > Manage Extensions** rồi cài bản mới; còn lỗi thì xem `%AppData%\VibeLor\VS2022\package-load.log` và `ActivityLog.xml` (mở VS bằng `devenv /log`).
- **Build lỗi `GetDeploymentPathFromVsixManifest` / `neutral is an invalid culture identifier`** (gặp trên VS2022 17.9.5 khi tự build từ code): bản ≤1.2.10 ghi `Language="neutral"` trong `source.extension.vsixmanifest`, không phải culture hợp lệ. Từ **1.2.11** đổi thành `Language="en-US"` và CI chặn tái phát. Nếu đang kẹt ở code cũ, sửa tay đúng một chỗ đó trong manifest rồi Clean/Rebuild.
- **VSIX thiếu `Newtonsoft.Json.dll`** (CI báo "VSIX thiếu 'Newtonsoft.Json.dll'"): bản ≤1.2.4 dựa vào metadata `ForceIncludeInVSIX` mà `Microsoft.VsSDK.targets` bản cũ (BuildTools 17.1) không đọc, nên DLL bị `SuppressFromVsix` loại khỏi VSIX. Từ 1.2.5 csproj tự chèn DLL vào VSIX sau `GetVsixSourceItems`, không phụ thuộc phiên bản targets. Máy đã build bản thiếu DLL phải **Clean/Rebuild** (hoặc xóa `src\VibeLor.VS2022\bin\Release`) trước khi build lại — build tăng dần có thể giữ VSIX cũ.
- **Cài xong không thấy tool đâu cả** (không có View > Other Windows > VibeLor, Tools > VibeLor, chuột phải editor, `Ctrl+Alt+Shift+I` cũng không ăn): bản ≤1.2.5 thiếu `VSPackage.resx` nên bảng lệnh `Menus.ctmenu` không vào đúng `VSPackage.resources`, đồng thời mã menu Tools/editor ghi sai số nên shell lặng lẽ bỏ qua. 1.2.6 sửa hai lỗi đó nhưng vẫn còn GUID menu chính `guidSHLMainMenu` ghi sai (GUID bịa) nên cài 1.2.6/1.2.7 vẫn không thấy menu; từ **1.2.8** GUID đúng chuẩn `vsshlids.h`. Lưu ý: CI guard của 1.2.7–1.2.11 tự giết chính nó (match chữ trong comment + regex version không qua được dấu ngoặc trong mô tả) nên các bản đó không ra release — release mới nhất kẹt ở 1.2.6 bản lỗi. Từ **1.2.12** guard đã sửa nhưng 1.2.12–1.2.14 lại chết build extension vì `ChatControl.cs` dùng `SessionInfo` trần (class lồng trong `Storage`, phải ghi `Storage.SessionInfo`) nên vẫn không ra release; từ **1.2.15** đã sửa và CI chặn tái phát, chỉ cài từ 1.2.16 trở lên. Gỡ bản cũ trong **Extensions > Manage Extensions**, cài bản mới; tự build từ code thì **Clean/Rebuild** trước (build tăng dần có thể giữ DLL/VSIX cũ).
- **"Exception has been thrown by the target of an invocation" khi mở VibeLor** (cả 3 mục Tools đều lỗi): gốc là template XAML trong `Theme.cs` dùng `x:Name` mà thiếu khai báo `xmlns:x` — `Theme` chết ngay lần chạm đầu tiên với `XamlParseException: 'x' is an undeclared prefix` (log thật trên VS2022 17.9.5, 30/12/2026). Từ **1.2.13** đã khai báo đủ `xmlns:x` cho cả 6 template và CI chặn tái phát; chỉ cài từ 1.2.15 trở lên (1.2.13 mở được nhưng làm VS lag lúc khởi động, 1.2.14 không ra release vì lỗi build `SessionInfo`, xem mục trên/dưới). Lỗi khác nếu còn: từ 1.2.12 lỗi dựng giao diện/lệnh được bắt tại chỗ, hiện nguyên nhân thật ngay trong tab/hộp thoại và ghi đầy đủ inner exception vào `%AppData%\VibeLor\VS2022\package-load.log` — gửi file log đó để sửa đúng gốc.
- **Mở Visual Studio rất lag / xoay Not Responding sau khi cài** (bản 1.2.13, user báo 30/12/2026): package autoload rồi ép hiện tool window + lấy DTE đồng bộ ngay trong lúc VS đang nạp solution, tranh UI thread. Từ **1.2.14** (ra release ở 1.2.15) tab VibeLor hoãn hiện tới khi VS rảnh (sau khởi động xong) và DTE chỉ lấy lười khi agent cần; CI chặn tái phát. Muốn VS mở nhanh nhất thì bỏ tick *Hiện VibeLor mặc định* trong Cài đặt, mở tay bằng `Ctrl+Alt+Shift+I` khi cần.
- **Kiểm tra kết nối lỗi**: kiểm tra Base URL có đúng đuôi `/v1` chưa, proxy nội bộ, key còn hạn không. Gateway chặn `GET /models` không sao, nút kiểm tra sẽ ping chat thay thế.
- **Model trả lời mà không gọi tool**: tắt **Native tool-calling** để dùng JSON fallback, hoặc đổi model hỗ trợ tools tốt hơn.
- **Agent chạm giới hạn bước/token**: tăng **Số bước agent tối đa** / **Max output tokens**, hoặc nhắn "tiếp tục".
- **Diff duyệt hiện sai/khó đọc**: phóng to hộp duyệt (kéo góc), diff có nền màu; từ chối (Esc) rồi bảo agent sửa hẹp lại.
- **Phím tắt**: mở VibeLor là `Ctrl+Alt+Shift+I`, gợi ý inline thủ công là `Ctrl+Alt+Shift+Space`. Không dùng `Ctrl+Alt+I` (trùng Debug.Immediate của VS) và `Ctrl+Alt+Space` (trùng Edit.ToggleCompletionMode). Nếu profile/extension khác của bạn đã chiếm tổ hợp mới, đổi trong **Tools > Options > Environment > Keyboard** (tìm `VibeLor`).
- **Bản 1.2.7 sửa thêm**: Plan/Chat bị khóa tool ở tầng thực thi (model bịa tool ghi/xóa/lệnh cũng bị chặn), chặn symlink/junction thoát workspace, chặn đọc/@mention file nhạy cảm (`.env`, `*.key`, `*.pem`…), mật khẩu proxy + header phụ mã hóa DPAPI như API key, ghi settings/session atomic + sao lưu file hỏng thay vì reset mất key, nút Dừng dừng cả stream treo và terminal/build (kill cả cây tiến trình), hủy giữa vòng tool không làm hỏng lịch sử, lỗi SSE/gateway hiện rõ thay vì trả lời rỗng, tool window dựng trước package vẫn gắn đúng settings/host, ghost text inline tách riêng từng editor, Enter không duyệt xóa file/chạy lệnh, khóa đổi mode/duyệt/cài đặt/lịch sử khi agent đang chạy, Undo/Checkpoint hỏi xác nhận, build script pin đúng VS2022 17.x + Rebuild + kiểm ruột VSIX.

## So sánh trung thực với Cline / Continue / Copilot

> Theo hiểu biết tại thời điểm viết (12/2026); các bên cập nhật rất nhanh, hãy kiểm tra lại trước khi quyết định. Bảng này không giấu điểm yếu của VibeLor.

| Tiêu chí | VibeLor | Cline | Continue | GitHub Copilot |
|---|---|---|---|---|
| Chạy trong **Visual Studio 2022** | ✅ Mục đích chính | ❌ VS Code (và JetBrains) | ❌ VS Code / JetBrains | ✅ Chính thức |
| Dùng **gateway nội bộ / Qwen tự host** (OpenAI-compatible) | ✅ Chỉ gọi Base URL bạn nhập | ✅ Nhiều provider | ✅ Nhiều provider | ❌ Theo hiểu biết hiện tại không trỏ được gateway nội bộ tùy ý trong VS2022 |
| Chi phí | Miễn phí, tự trả token gateway của bạn | Miễn phí, tự trả token | Miễn phí, tự trả token | Thuê bao Copilot |
| Riêng tư | Không telemetry, key DPAPI trên máy | Mã nguồn mở, tự cấu hình provider | Mã nguồn mở, tự cấu hình | Dữ liệu qua GitHub/Microsoft theo chính sách Copilot |
| Agent sửa file + duyệt diff | ✅ Ask/AutoEdit/FullAuto/Custom tick từng loại, Undo từng file, Checkpoint khôi phục cả lượt | ✅ Mạnh hơn: checkpoint từng bước, plan/act chín muồi | ✅ Agent mode | ✅ Agent mode trong VS |
| Gợi ý code inline | ⚠️ Có, đơn giản, tốn token, mặc định tắt | ❌ Không phải thế mạnh | ✅ Autocomplete riêng | ✅ Tốt nhất trong nhóm này |
| MCP / mở rộng tool | ❌ Chưa có | ✅ Có | ✅ Có | ⚠️ Tùy phiên bản/nền tảng |
| @file/@folder, ngữ cảnh editor | ✅ Cơ bản | ✅ Phong phú hơn | ✅ Phong phú hơn | ✅ |
| Tối ưu cho model yếu (Qwen Flash, ít token) | ✅ Core skill ngắn + metadata + tối đa 1 specialist (~0.9–1.5k token) + JSON fallback | ⚠️ Dùng được nhưng prompt nặng hơn | ⚠️ Tùy cấu hình | ❌ Model của GitHub |
| Độ chín muồi / cộng đồng | ⚠️ Mới, chưa nghiệm thu máy công ty thật | ✅ Lớn, nhiều người dùng | ✅ Lớn | ✅ Lớn nhất |

**Khi nào chọn VibeLor**: bạn bị khóa ở Visual Studio 2022, phải dùng gateway/Qwen nội bộ vì riêng tư hoặc chi phí, và muốn agent tự sửa/build/test với duyệt diff rõ ràng.
**Khi nào không nên**: bạn dùng VS Code được (Cline/Continue chín muồi hơn, có MCP/checkpoint), hoặc cần gợi ý inline chất lượng cao nhất và không ngại thuê bao + dữ liệu qua GitHub (Copilot), hoặc cần tính năng VibeLor chưa có (MCP, checkpoint nhiều file).

## Clone về build tích hợp Visual Studio 2022

Yêu cầu: Visual Studio 2022 (17.x) + workload **Visual Studio extension development** + .NET Framework 4.8 targeting pack.

```powershell
git clone https://github.com/enteesee/vibelor-vs2022.git
cd vibelor-vs2022
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
```

Script tự tìm MSBuild của VS2022, build Release, in đường dẫn file `.vsix`. Cài như bước 2 ở trên.

Hoặc mở `VibeLor.VS2022.sln` trong VS2022, chọn project `VibeLor.VS2022`, bấm **F5** để chạy thử trong Experimental Instance.

Build thủ công:

```powershell
msbuild src\VibeLor.VS2022\VibeLor.VS2022.csproj /p:Configuration=Release /p:Platform=AnyCPU /p:DeployExtension=false /restore
```

## Cấu trúc repo

```
src/VibeLor.Core/      Lõi agent (netstandard2.0): API client streaming, tool, diff, skill, storage
src/VibeLor.VS2022/    Extension VS2022 (net48, VSSDK pin baseline 17.0 để chạy mọi VS2022 17.x,
                       project VSIX classic non-SDK —
                       SDK-style trên VS2022 không sinh .vsix): package, tool window WPF dựng bằng code
                       (Theme/ChatControl/SettingsWindow/ApprovalDialog), VSCT menu, inline completion
skills/                Skill .md đóng kèm
docs/images/           Ảnh minh họa giao diện (dựng lại từ code UI, không phải screenshot VS thật)
tests/VibeLor.Tests/   Test lõi (chạy được cả Linux/Windows)
scripts/build.ps1      Build trên Windows/VS2022
scripts/package-vsix.py  Đóng VSIX ngoài Windows (chỉ dự phòng, thiếu Menus.ctmenu thì script tự chặn; release chính thức là CI Windows)
scripts/render-ui-images.py  Dựng lại ảnh minh họa docs/images từ layout/màu/chữ code UI
.github/workflows/     CI Windows build VSIX + GitHub Release zip x64 khi push tag v*
```

## Test

```powershell
dotnet run --project tests\VibeLor.Tests -c Release
```

157 test lõi: chuẩn hóa URL, candidate fallback + scrub secret/redirect, diff, tạo/sửa/đọc/tìm file, chặn đường dẫn ngoài workspace, terminal, undo, checkpoint nhiều file, duyệt từ chối, parse JSON tool-call, chọn skill mô hình Core + tối đa 1 specialist + metadata catalog + skill user tự thêm + seed đồng bộ, luật của tôi bật/tắt từng rule + tắt từng file luật dự án `AGENTS.md`/`.vibelor/rules`, full git thật trên repo tạm + remote bare (init/add/commit/branch/merge/push/tag/clone/pull mới nhất/fetch/conflict + abort, từ chối duyệt không chạy, nguy hiểm luôn hỏi kể cả tick auto, Plan chỉ đọc, chặn branch/URL độc), chọn/copy từng đoạn chat, `@file`/`@folder`, lưu key không dạng rõ, session.

## Giới hạn thật (đọc trước khi kỳ vọng)

- Chưa nghiệm thu trên máy công ty thật: gateway/Qwen nội bộ, proxy/CA nội bộ và Visual Studio 2022 Professional của bạn là bước kiểm chứng cuối. Lõi + extension đã build thật và test tự động đạt; menu VSCT chỉ biên dịch đúng trên Windows (CI/release); mở tool window qua View > Other Windows > VibeLor, Tools > VibeLor hoặc `Ctrl+Alt+Shift+I`.
- Ảnh giao diện trong README là ảnh minh họa dựng lại từ code UI, không phải screenshot Visual Studio thật; màu sắc thật phụ thuộc theme VS và font Segoe UI/Consolas trên máy bạn.
- Chất lượng code do model quyết định phần lớn: Qwen 3.8 Flash yếu hơn Claude/GPT, skill + build/test tự sửa giúp giảm lỗi nhưng không biến model yếu thành model mạnh. Thay model ngon hơn chỉ đổi tên model trong Cài đặt.
- Gợi ý inline tốn token theo mỗi lần gõ, mặc định tắt; chất lượng không bằng Copilot.
- Agent chạy lệnh terminal theo chế độ duyệt; để `FullAuto` là giao toàn quyền chạy lệnh trong workspace, cân nhắc kỹ.
- Chưa có: @problems đầy đủ, MCP. Git đã full nhưng cố ý không tự commit/push khi chưa được yêu cầu rõ việc git, và thao tác nguy hiểm luôn qua hộp duyệt. Checkpoint hiện là bản gọn theo lượt lưu ở `.vibelor/checkpoints/` (khôi phục toàn bộ file của lượt sửa gần nhất).

## Giấy phép

MIT. Dùng tự do trong công ty.
