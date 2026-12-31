# VibeLor — Vibe code A-Z trong Visual Studio 2022

**VibeLor** là extension AI coding chạy ngay trong **Visual Studio 2022** (Community / Professional / Enterprise, x64), dùng **API OpenAI-compatible** do bạn tự cấu hình: gateway nội bộ công ty, Qwen, DashScope, OpenRouter, OpenAI…

Không cần nâng cấp Visual Studio 2026. Không cần chuyển sang VS Code. Không bị khóa vào model của một hãng.

> **VibeLor sinh ra cho trường hợp này:** bạn bị khóa ở Visual Studio 2022, phải dùng gateway/model nội bộ vì riêng tư hoặc chi phí, model có thể yếu (Qwen Flash) và token phải tiết kiệm — nhưng vẫn muốn agent tự đọc project, sửa nhiều file, build/test, tự sửa lỗi, với duyệt diff rõ ràng trước mọi thay đổi.

Phiên bản hiện tại: **1.2.29** · Giấy phép: **MIT** · Nền tảng: Visual Studio 2022 (17.x), Windows x64

---

## Mục lục

- [Cài đặt nhanh](#cài-đặt-nhanh)
- [Giao diện](#giao-diện)
- [Tính năng](#tính-năng)
- [So sánh với các extension code khác cho Visual Studio](#so-sánh-với-các-extension-code-khác-cho-visual-studio)
- [Cách dùng hiệu quả](#cách-dùng-hiệu-quả)
- [Cài đặt chi tiết](#cài-đặt-chi-tiết)
- [Skill & luật của tôi](#skill--luật-của-tôi)
- [Riêng tư & mạng nội bộ](#riêng-tư--mạng-nội-bộ)
- [Xử lý sự cố](#xử-lý-sự-cố)
- [Clone về build](#clone-về-build-tích-hợp-visual-studio-2022)
- [Cấu trúc repo & test](#cấu-trúc-repo--test)
- [Giới hạn thật](#giới-hạn-thật-đọc-trước-khi-kỳ-vọng)

---

## Cài đặt nhanh

1. Vào **GitHub Releases** của repo này, tải `VibeLor.VS2022-x64.zip`, giải nén.
2. Đóng Visual Studio 2022, double-click `VibeLor.VS2022.vsix`, chọn Visual Studio 2022, bấm **Install**.
3. Mở lại VS2022: tab **VibeLor tự hiện mặc định** (dock cùng Solution Explorer, hiện sau khi VS khởi động xong để không làm lag lúc mở). Không cần thì đóng tab; tắt tự hiện trong **Cài đặt**. Mở lại bất cứ lúc nào: **View > Other Windows > VibeLor**, **Tools > VibeLor** hoặc `Ctrl+Alt+Shift+I`.
4. Bấm **Cài đặt**, nhập **Base URL** + **API key**, bấm **Chọn ▾** ở ô Model để xổ list model gateway trả về rồi bấm chọn (không phải gõ tay; gateway chặn `/models` vẫn gõ tay được), **Kiểm tra kết nối**, **Lưu**.
5. Chọn chế độ **Agent** + duyệt **Ask**, gõ yêu cầu, ví dụ: *"Thêm tính năng xuất Excel cho form báo cáo, build kiểm chứng giúp tôi"*.

> Bản release chính thức được build bằng GitHub Actions trên Windows (MSBuild + VSCT) nên menu Tools/chuột phải đầy đủ. Chỉ tải zip từ GitHub Releases của repo này.

---

## Giao diện

> Các ảnh dưới đây là **ảnh minh họa dựng lại từ code UI** (đúng layout, màu, chữ trong code), **không phải screenshot Visual Studio thật**. Giao diện thật theo theme sáng/tối/blue của Visual Studio của bạn. Dựng lại ảnh bằng `python scripts/render-ui-images.py`.

| Chat/agent (theme tối) | Thẻ chào + chip gợi ý (theme sáng) |
|---|---|
| ![Chat VibeLor theme tối](docs/images/chat-dark.png) | ![Chat VibeLor theme sáng](docs/images/chat-light.png) |

| Cài đặt API — chọn model từ list | Duyệt diff trước khi áp dụng |
|---|---|
| ![Cài đặt VibeLor](docs/images/settings-dark.png) | ![Duyệt diff VibeLor](docs/images/approval-diff-dark.png) |

| AI hỏi chọn phương án (bấm chọn) | Form nhập prompt + hàng đợi |
|---|---|
| ![Hộp chọn phương án VibeLor](docs/images/choice-dark.png) | ![Composer VibeLor](docs/images/composer-demo.png) |

| Hành động AI gọn một dòng, gom một khối | Chọn/copy từng đoạn trong chat |
|---|---|
| ![Khối hành động VibeLor](docs/images/action-demo.png) | ![Chọn copy từng đoạn VibeLor](docs/images/select-copy-demo.png) |

| Luật của tôi — bật/tắt từng rule | Panel Git — pull/merge/push qua duyệt |
|---|---|
| ![Luật của tôi VibeLor](docs/images/rules-demo.png) | ![Panel Git VibeLor](docs/images/git-demo.png) |

| Đính kèm ảnh/file — paste, nút +, kéo-thả |  |
|---|---|
| ![Đính kèm VibeLor](docs/images/attach-demo.png) |  |

Điểm chính của giao diện:

- **Phân biệt rõ 3 loại thẻ:** **YÊU CẦU** (bạn) / **TRẢ LỜI** (VibeLor) / **HÀNH ĐỘNG** (việc AI đang làm). Code hiển thị dạng **code block thật** (header ngôn ngữ, nút icon sao chép, tô màu cú pháp, cuộn ngang riêng), không phải text thường.
- **Hành động gọn một dòng, gom một khối:** một prompt chạy nhiều tool thì mỗi việc đúng một dòng ~26px — chấm trạng thái + tên hành động + file/lệnh rút gọn + `+thêm −bớt` + *Đang chạy…/Xong/Lỗi*; pill **Chi tiết/Diff** bấm mới xổ nội dung, lỗi tự xổ để thấy lý do. Không tốn diện tích khi agent chạy dài.
- **Composer ghim đáy kiểu Cline/Copilot:** một thẻ liền mạch, ô nhập tự giãn, chip `@file`/lệnh tắt hiện khi gõ, pill model/chế độ/duyệt gọn, nút gửi bo góc kiểu logo. Thẻ tin nhắn/hành động **trong suốt hòa nền** (không hộp sáng + viền gây rối), hướng dẫn đầu chat mới gọn 2 dòng + nút × đóng.
- **Hàng đợi tin nhắn (queue):** AI đang xử lý vẫn gửi tiếp được, tin vào khay ngay trên ô nhập (chỉ hiện dòng đầu), sửa/xóa/đẩy lên đầu được, lượt xong tự chạy mục tiếp theo. Bấm **■ Dừng** hay lượt lỗi thì hàng đợi tạm dừng chờ **▶ Tiếp tục**, không chạy mù.
- **Popup bấm chọn rõ ràng:** hộp duyệt thay đổi, hộp chọn phương án (phím 1–6, badge Khuyến nghị), tick *tự duyệt loại này từ nay*.
- **Trạng thái model sống/timeout rõ ràng:** dòng trạng thái hiện đã chạy bao nhiêu giây, model đang phản hồi hay đang chờ chữ tiếp theo, còn bao nhiêu giây nữa báo timeout; chấm trạng thái chuyển vàng khi im lặng lâu. AI không chết đột ngột không lời giải thích.
- **Chữ trong chat chọn/copy từng đoạn được như text thường** (kéo dê + Ctrl+C, chuột phải sao chép đoạn chọn/toàn bộ). **Cài đặt và Lịch sử không khóa khi đang xử lý.**

---

## Tính năng

### Chat & Agent

- **3 chế độ:** `Agent` (tự làm A-Z bằng tool), `Chat` (hỏi đáp/giải thích), `Plan` (chỉ lập kế hoạch, khóa tool ghi ở tầng thực thi).
- **Streaming** realtime, nút **■ Dừng** hủy giữa chừng (stream/tool/terminal/build, kill cả cây tiến trình).
- **Chọn model từ list, hết nhập tay:** dropdown model ngay ở composer + nút **Chọn ▾** trong Cài đặt (tìm kiếm lọc, cache local, tự ẩn model embedding/whisper/tts). Preset nhà cung cấp điền sẵn Base URL.
- **@file / @folder**, tự nhận file đang mở + đoạn code đang chọn + tên solution làm ngữ cảnh.
- **Đính kèm ảnh/file:** nút **+** trước `@` `/`, **Ctrl+V dán ảnh chụp màn hình** từ clipboard (không cần lưu file), chuột phải Paste và **kéo-thả** file vào ô nhập. Khay chip trên ô nhập: thumbnail ảnh (bấm xem lớn) + chip file (badge đuôi, tên, dung lượng), nút × gỡ từng tệp. Giới hạn 8 tệp/tin, ảnh ≤5MB (PNG/JPEG/GIF/WebP/BMP, nhận diện theo nội dung), file text/code ≤512KB (nội dung gửi kèm, cắt 30.000 ký tự/file, chặn file nhạy cảm như `.env`/key), tổng ≤12MB. Ảnh gửi dạng **vision** (`image_url` base64) khi model hỗ trợ; model/gateway từ chối ảnh thì tự gửi lại không kèm ảnh và báo rõ. Tắt hẳn trong Cài đặt nếu gateway không hỗ trợ. Đính kèm đi theo hàng đợi/sửa mục queue/lịch sử; ảnh cũ hơn 2 tin gần nhất tự gỡ khỏi lịch sử để tiết kiệm token.
- **Chuột phải đoạn code đang chọn** chỉ hiện 1 dòng **VibeLor**, hover xổ submenu: Giải thích / **Viết chú thích** / Sửa lỗi / Refactor / Viết test / Gợi ý code, kèm Mở VibeLor / Cài đặt / Chat mới. Menu **Tools** cũng gom 1 dòng tương tự.
- **Lệnh tắt:** `/fix`, `/test`, `/review`, `/explain`, `/comment`.
- **Lịch sử chat** lưu local, mở lại phiên cũ; **thống kê token đã tiêu** (phiên/hôm nay/7–30 ngày/tổng/theo model, bấm nhãn token ở thanh trạng thái) + % context window theo lượt gần nhất.
- **Gợi ý code inline kiểu Copilot:** ghost text, `Tab` nhận, `Esc` bỏ (mặc định tắt vì tốn token; gọi tay `Ctrl+Alt+Shift+Space`).

### Agent tự làm việc bằng tool

Agent gọi tool thật, không chỉ nói miệng — đọc cả project, sửa từng file hoặc nhiều file, tạo mới project, build/test và tự sửa lỗi:

| Nhóm tool | Việc |
|---|---|
| `read_file` / `list_files` / `search_text` | Đọc code, cây thư mục, tìm text/regex kèm file:dòng |
| `edit_file` / `write_file` / `create_file` / `delete_file` | Sửa/tạo/xóa file, xem **diff màu** trước khi áp dụng, Undo hoàn tác |
| `run_terminal` | Chạy lệnh trong workspace |
| `build_solution` / `run_tests` | Build bằng MSBuild của VS2022, chạy `dotnet test` |
| `get_diagnostics` / `open_file` | Đọc Error List của VS, mở file tại dòng |
| `ask_user_options` | AI hiện list phương án kèm đánh đổi, bạn bấm chọn, agent thực thi đúng phương án đó |
| `git_*` (21 tool) | Full git qua duyệt — xem mục dưới |

- **Duyệt thay đổi từng loại:** preset `Ask` / `AutoEdit` / `FullAuto`, hoặc `Custom` tick auto-approve riêng từng loại — sửa file, tạo file, xóa file, terminal, build/test, git. Loại nào không tick, agent **phải hỏi confirm trước từng thay đổi** loại đó; không có kênh hỏi thì chặn, không tự duyệt ngầm.
- **Checkpoint** khôi phục toàn bộ file của lượt sửa gần nhất; **Undo** hoàn tác từng file.
- Mọi đường dẫn **kẹp trong workspace**, chặn symlink/junction thoát ra ngoài, chặn đọc file nhạy cảm (`.env`, `*.key`, `*.pem`…).
- **Native tool-calling** nếu model/gateway hỗ trợ; không hỗ trợ thì tự **fallback JSON** (hợp Qwen/gateway nội bộ).

### Full git qua duyệt

Nút **Git** trên header mở panel bấm trực tiếp, và AI gọi được đúng các tool đó khi bạn yêu cầu việc git:

- Trạng thái repo (branch/upstream ahead-behind/file bẩn), **Fetch / Pull code mới nhất (fast-forward) / Pull merge / Push / Push -u**.
- Stage + commit, stash cất/lấy, chuyển/tạo/xóa branch, **merge vào branch hiện tại**, rebase/cherry-pick/revert, xem status/diff/log/remote/tag/stash, git init/clone.
- Mọi thao tác ghi qua hộp duyệt hiện đúng thao tác + trạng thái repo. **Thao tác nguy hiểm luôn hỏi từng lần** kể cả đã tick auto-approve Git (force push `--force-with-lease`, reset --hard, clean thật, xóa branch ép/remote, stash drop, rebase, commit --amend…) — hộp duyệt đỏ, Enter = từ chối.
- Pull mặc định **fast-forward only**; conflict thì dừng, liệt kê file conflict, hướng dẫn continue/abort, không tự đoán. Plan chỉ đọc git. URL chứa mật khẩu/token bị chặn; xác thực remote dùng Git Credential Manager/SSH key của máy bạn.
- VibeLor **không tự commit/push** khi bạn chưa yêu cầu rõ việc git.

### Không chết đột ngột & tiết kiệm token

- Timeout chờ phản hồi + timeout im lặng stream (chỉnh trong Cài đặt), phân biệt bạn bấm Dừng với timeout.
- Lỗi tạm thời 429/5xx/mạng khi chưa nhận chữ nào: tự thử lại 1 lần và báo rõ. Chạm trần token đầu ra: tự nối tiếp tối đa 2 lần. Trả lời rỗng: tự hỏi lại 1 lần. Lỗi giữa chừng giữ nguyên nội dung đã nhận.
- Kết quả tool cũ tự nén, output tool có trần cắt giữa giữ phần lỗi, ngân sách lịch sử trừ dự trữ đầu ra, cảnh báo khi ngữ cảnh >85%.
- Thanh trạng thái hiện **token phiên · hôm nay · % context theo lượt gọi gần nhất**; bấm vào nhãn token mở **thống kê đầy đủ** (vào/ra/cache, số lượt gọi, trung bình/lượt, theo model, đặt lại được), lưu bền local kể cả chat mới/khởi động lại, gồm cả gợi ý inline và ping kiểm tra kết nối. Số liệu lấy từ usage gateway trả về; lượt gateway không trả usage thì không đếm được.
- **Context window (mặc định 250.000) là trần của MỘT lượt gọi API**, không phải trần tổng phiên: agent nhiều bước gửi lại lịch sử mỗi bước nên tổng phiên vượt 100% context là bình thường, % context chỉ tính theo lượt gần nhất. Ngân sách lịch sử gửi mỗi lượt tối đa ~60% context (250.000 → ~150.000 token ước lượng), phần còn lại dự trữ output + định nghĩa tool; lịch sử vượt ngân sách tự nén/cắt phần cũ.

---

## So sánh với các extension code khác cho Visual Studio

> Bảng dưới chỉ gồm công cụ **chạy trong Visual Studio** (không phải VS Code — Cline/Continue/Cursor không có bản Visual Studio chính thức nên không đưa vào). Thông tin đối thủ kiểm tra từ tài liệu/marketplace của hãng ngày **30/12/2026**; các bên cập nhật rất nhanh, hãy kiểm tra lại trước khi quyết định. Bảng này **không giấu điểm yếu của VibeLor**.

| Tiêu chí | **VibeLor** | GitHub Copilot (VS) | Tabnine | Amazon Q Developer | ReSharper AI + Junie | Visual Assist | IntelliCode (tích hợp sẵn) |
|---|---|---|---|---|---|---|---|
| Chạy trong **Visual Studio 2022** | ✅ Mục đích chính, mọi bản 17.x | ✅ Chính thức | ✅ 2022 (17.8+) & 2026 | ✅ Qua AWS Toolkit | ✅ Qua ReSharper | ✅ Lâu đời, mạnh C/C++ | ✅ Tích hợp sẵn, miễn phí |
| **Agent** tự sửa nhiều file + build/test | ✅ Agent/Chat/Plan, tool thật | ✅ Agent mode | ⚠️ Agent ở gói cao | ✅ Agentic chat | ⚠️ Junie (Preview) | ⚠️ VA Agent (Claude/Codex/local) | ❌ Chỉ gợi ý hoàn thành |
| **Model/gateway tự chọn** (OpenAI-compatible, nội bộ) | ✅ Chỉ gọi Base URL bạn nhập, chọn model từ list gateway | ⚠️ VS2022: BYOK giới hạn vài provider (OpenAI/Anthropic/Google); gateway tùy ý chưa phải đường chính | ⚠️ Triển khai riêng VPC/on-prem/air-gapped (doanh nghiệp) | ❌ Model của AWS | ⚠️ Quota JetBrains AI, BYOK/local tùy cấu hình | ⚠️ Claude Code/Codex hoặc model local Gemma | ❌ Model local của Microsoft |
| **Gợi ý code inline** | ⚠️ Có, đơn giản, tốn token, mặc định tắt | ✅ Tốt nhất nhóm này | ✅ Mạnh | ✅ Có | ✅ Có | ✅ Hoàn thành + điều hướng rất nhanh | ✅ Whole-line C#, chạy local |
| **Duyệt diff / auto-approve từng loại** | ✅ Tick riêng sửa/tạo/xóa/terminal/build/git, nguy hiểm luôn hỏi | ⚠️ Duyệt theo agent mode | ⚠️ Tùy gói | ⚠️ Duyệt diff/lệnh | ⚠️ Theo Junie | ⚠️ Diff-review bắt buộc với AI | — |
| **Full git qua duyệt** (pull/merge/push…) | ✅ Panel Git + 21 tool `git_*` | ⚠️ Qua agent/terminal | ⚠️ Qua agent/MCP gói cao | ⚠️ Qua agent/lệnh | ✅ Junie quản lý git workflow | ❌ Không phải thế mạnh | ❌ |
| **Queue tin nhắn, rule bật/tắt, skill chuyên môn** | ✅ Queue sửa/xóa được, rule on/off từng cái, skill AI Vision/ONNX/Cognex/WPF-WinForms | ⚠️ Instructions tùy chỉnh | ⚠️ Coaching guidelines gói cao | ⚠️ Rules `.amazonq/rules` | ⚠️ Tùy cấu hình | ❌ | ❌ |
| **MCP / mở rộng tool** | ❌ **Chưa có** | ⚠️ Tùy phiên bản | ✅ Gói Agentic | ✅ Có | ⚠️ ACP/agent ngoài đang mở dần | ❌ | ❌ |
| **Riêng tư** | ✅ Không telemetry, key mã hóa DPAPI trên máy, chỉ gọi Base URL bạn nhập | Dữ liệu qua GitHub/Microsoft theo chính sách Copilot | ✅ Zero retention, air-gapped được | Dữ liệu qua AWS | Dữ liệu qua JetBrains/model đã chọn | ✅ AI local không gửi code lên cloud | ✅ Model local, không gửi code |
| **Chi phí** | **Miễn phí (MIT)**, tự trả token gateway của bạn | Free giới hạn + thuê bao | Thuê bao doanh nghiệp, báo giá qua sales | Free giới hạn + gói Pro; **plugin IDE ngừng hỗ trợ 30/04/2027** theo AWS | Cần ReSharper + quota JetBrains AI | License trả phí (trial 30 ngày) | Miễn phí |
| **Độ chín muồi / cộng đồng** | ⚠️ **Mới**, cộng đồng nhỏ, chưa nghiệm thu rộng trên máy công ty thật | ✅ Lớn nhất | ✅ Lớn, doanh nghiệp | ✅ Lớn (nhưng sắp ngừng plugin) | ✅ Lớn trong giới .NET | ✅ Rất lâu đời | ✅ Của Microsoft |

**Đọc bảng cho đúng:**

- **Chọn VibeLor khi:** bạn khóa ở Visual Studio 2022, bắt buộc dùng gateway/Qwen nội bộ (riêng tư/chi phí), muốn agent tự làm A-Z + full git với duyệt từng loại thay đổi, và chấp nhận một extension mới, mã nguồn mở, tự chịu trách nhiệm kiểm chứng.
- **Chọn Copilot khi:** cần gợi ý inline chất lượng cao nhất + agent chín muồi và không ngại thuê bao/dữ liệu qua GitHub.
- **Chọn Tabnine khi:** doanh nghiệp cần triển khai air-gapped/on-prem có hợp đồng, SSO, kiểm soát tuân thủ — và có ngân sách báo giá.
- **Cân nhắc kỹ Amazon Q:** tính năng tốt, có MCP, nhưng AWS đã thông báo ngừng hỗ trợ plugin IDE vào 30/04/2027 — không nên bắt đầu phụ thuộc mới.
- **Đã dùng ReSharper/Visual Assist:** cứ giữ — chúng mạnh ở phân tích/điều hướng/refactor mà VibeLor không thay thế; VibeLor bổ sung phần agent + gateway nội bộ. IntelliCode miễn phí cho hoàn thành local, dùng song song được.

Nguồn đối chiếu: [Microsoft Learn — model/BYOK trong Visual Studio](https://learn.microsoft.com/en-us/visualstudio/ide/copilot-select-add-models?view=vs-2022) · [AWS Toolkit / Amazon Q trên Marketplace](https://marketplace.visualstudio.com/items?itemName=AmazonWebServices.AWSToolkitforVisualStudio2022) · [JetBrains — Junie trong Visual Studio](https://blog.jetbrains.com/dotnet/2026/07/22/resharper-2026-2-release/) · [Visual Assist](https://www.wholetomato.com/teams-business)

---

## Cách dùng hiệu quả

### Chọn chế độ và mức duyệt

- Việc rõ ràng, muốn agent tự làm: **Agent + Ask** (an toàn nhất). Quen rồi thì **AutoEdit**, hoặc **Custom** tick đúng loại bạn tin (ví dụ tự sửa + build/test, xóa file + terminal + git vẫn hỏi). **FullAuto** chỉ khi bạn chấp nhận giao toàn quyền chạy lệnh trong workspace.
- Hỏi/giải thích code: **Chat**. Việc lớn chưa rõ hướng: **Plan** trước, chốt phương án rồi chuyển **Agent**.
- Đang chạy mà thấy sai hướng: bấm **■ Dừng** (hàng đợi tự tạm dừng), gửi tin chấn chỉnh chạy ngay, rồi **▶ Tiếp tục** hàng đợi khi đã đúng hướng.
- Việc nối tiếp nhau: cứ gửi dồn vào **hàng đợi** lúc AI đang xử lý, sửa/xóa/đẩy lên đầu ngay trên ô nhập.

### Viết prompt hiệu quả (nhất là với Qwen Flash)

- Nêu rõ **kết quả mong muốn + phạm vi file + cách kiểm chứng**: *"Thêm nút xuất Excel cho `Forms/ReportForm.cs`, dùng lại ReportExporter sẵn có, build và chạy test liên quan"* tốt hơn *"làm xuất Excel"*.
- Đính kèm ngữ cảnh bằng `@duong/dan/file`; bôi đen đoạn code rồi chuột phải nếu chỉ hỏi/sửa đoạn đó.
- Việc lớn chia nhỏ từng bước — model yếu làm việc nhỏ chắc hơn việc to.
- Agent báo lỗi build/test còn tồn đọng thì đọc kỹ phần nó báo, đừng bảo "cứ làm tiếp" mù quáng.

---

## Cài đặt chi tiết

| Mục | Mặc định | Ý nghĩa |
|---|---|---|
| Base URL | (trống) | Endpoint OpenAI-compatible, ví dụ `https://gateway-noi-bo/v1` |
| API key | (trống) | Lưu mã hóa DPAPI, không ghi log |
| Model | `qwen3.8-flash` | Chọn từ list gateway (nút **Chọn ▾** hoặc dropdown ở composer) hoặc gõ tay |
| Reasoning effort | `medium` | `low` / `medium` / `high` / không gửi |
| Max output tokens | 16384 | Trần token trả lời mỗi lượt |
| Context window | 250000 | Trần một lượt gọi API; ngân sách lịch sử ~60% (150000), còn lại dự trữ output + tool |
| Temperature | 0.2 | Thấp = ổn định, hợp viết code |
| Số bước agent tối đa | 40 | Chạm trần thì dừng và báo, nhắn "tiếp tục" |
| Native tool-calling | Bật | Tắt nếu gateway/model không hỗ trợ tools (tự fallback JSON) |
| Chế độ duyệt | `Ask` | `Ask` / `AutoEdit` / `FullAuto` / `Custom` tick từng loại |
| Timeout | 120s | Chờ phản hồi + im lặng stream, chỉnh được |
| Gợi ý code inline | Tắt | Bật thì tốn token theo mỗi lần gõ |
| Proxy | `system` | `system` / `manual` (+ Proxy URL) / `off` |
| Header phụ JSON | (trống) | Header thêm cho gateway nội bộ, không ghi đè Authorization |
| Hiện mặc định khi mở VS | Bật | Bỏ tick nếu muốn mở tay bằng `Ctrl+Alt+Shift+I` |

---

## Skill & luật của tôi

Thiết kế 3 lớp để model yếu không bị loãng ngữ cảnh bởi skill quá dài (skill dài chưa chắc đã tốt — chỉ cần đủ để model thực hiện đầy đủ các bước khi code và tránh lỗi):

1. **Core skill luôn nạp** (`skills/00-core.md`): quy trình 8 bước bắt buộc (đọc yêu cầu → đọc code liên quan trước khi sửa → kế hoạch ngắn → sửa nhỏ từng file + rà diff → build/test → đọc lỗi gốc, sửa, chạy lại → rà diff cuối → báo cáo kèm bằng chứng) + luật cứng (không bịa API/file, không sửa ngoài phạm vi, build lỗi không báo xong).
2. **Skill chuyên môn nạp theo nhu cầu, tối đa 1 mỗi lượt** (chỉ metadata ~215 token luôn hiện): debug · C#/.NET/VS2022 · **AI Vision + ONNX Runtime** (letterbox/NMS/INT8/Execution Provider…) · **Cognex VisionPro** (QuickBuild/ToolBlock/PatMax/license…) · **Design WPF/WinForms C#** (layout/MVVM/DPI/HMI…) · refactor/test/review · checkpoint/rules/context.
3. **Luật của tôi:** **Cài đặt > Luật của tôi** thêm/sửa/xóa rule, tick **bật/tắt từng rule** — chỉ rule đang bật mới vào system prompt để AI áp dụng (ví dụ xưng hô, quy ước team), rule tắt AI không thấy. File luật dự án `AGENTS.md` / `.vibelor/rules` cũng bật/tắt từng file được.

Thêm skill riêng: thả file `.md` vào thư mục skill (Cài đặt > Thư mục skill), không sửa code.

---

## Riêng tư & mạng nội bộ

- Chỉ gọi **Base URL bạn nhập**. Không telemetry, không analytics, không gửi dữ liệu đi nơi khác.
- **API key + mật khẩu proxy + header phụ mã hóa DPAPI** theo tài khoản Windows, không ghi log, không nằm trong repo.
- Cài đặt, lịch sử chat, skill nằm ở `%AppData%\VibeLor\VS2022` trên máy của bạn.
- Proxy hệ thống/thủ công/tắt; không follow redirect SSO; secret bị scrub khỏi thông báo lỗi.
- Gateway chặn `GET /models` vẫn kiểm tra kết nối bằng ping chat và vẫn gõ tay tên model được.

---

## Xử lý sự cố

- **Cài xong không thấy VibeLor đâu cả / menu không hiện:** gỡ bản cũ (≤1.2.7 có lỗi GUID menu) trong **Extensions > Manage Extensions**, cài bản mới nhất từ Releases. Tự build từ code thì **Clean/Rebuild** trước.
- **"VibeLorPackage did not load correctly":** bản cũ (≤1.2.3) đòi `Microsoft.VisualStudio.Threading` 17.14. Từ 1.2.4 pin baseline SDK 17.0, chạy mọi VS2022 17.x. Còn lỗi: xem `%AppData%\VibeLor\VS2022\package-load.log`.
- **Mở Visual Studio rất lag sau khi cài:** bản 1.2.13 ép hiện tab lúc VS nạp solution; từ 1.2.14 tab hoãn hiện tới khi VS rảnh. Muốn nhanh nhất: bỏ tick *Hiện VibeLor mặc định* trong Cài đặt.
- **Build lỗi `neutral is an invalid culture identifier`:** bản ≤1.2.10 ghi `Language="neutral"` trong manifest; từ 1.2.11 là `en-US`. Kẹt code cũ thì sửa tay một dòng đó rồi Clean/Rebuild.
- **Kiểm tra kết nối lỗi:** kiểm tra Base URL có đúng đuôi `/v1` chưa, proxy nội bộ, key còn hạn không.
- **Model trả lời mà không gọi tool:** tắt **Native tool-calling** để dùng JSON fallback, hoặc đổi model hỗ trợ tools tốt hơn.
- **Agent chạm giới hạn bước/token:** tăng **Số bước agent tối đa** / **Max output tokens**, hoặc nhắn "tiếp tục".
- **Phím tắt:** mở VibeLor `Ctrl+Alt+Shift+I`, gợi ý inline `Ctrl+Alt+Shift+Space` (tránh trùng Debug.Immediate / Edit.ToggleCompletionMode của VS). Đổi trong **Tools > Options > Environment > Keyboard** nếu bị chiếm.

---

## Clone về build tích hợp Visual Studio 2022

Yêu cầu: Visual Studio 2022 (17.x) + workload **Visual Studio extension development** + .NET Framework 4.8 targeting pack.

```powershell
git clone https://github.com/enteesee/vibelor-vs2022.git
cd vibelor-vs2022
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
```

Script tự tìm MSBuild của VS2022, build Release, in đường dẫn file `.vsix`. Hoặc mở `VibeLor.VS2022.sln` trong VS2022, chọn project `VibeLor.VS2022`, bấm **F5** chạy thử trong Experimental Instance.

---

## Cấu trúc repo & test

```
src/VibeLor.Core/      Lõi agent (netstandard2.0): API client streaming, tool, git, diff, skill, storage
src/VibeLor.VS2022/    Extension VS2022 (net48, VSSDK baseline 17.0, VSIX classic non-SDK):
                       package, tool window WPF dựng bằng code, VSCT menu, inline completion
skills/                Skill .md đóng kèm (core + chuyên môn)
docs/images/           Ảnh minh họa giao diện (dựng lại từ code UI)
tests/VibeLor.Tests/   Test lõi (chạy được cả Linux/Windows)
scripts/build.ps1      Build trên Windows/VS2022
.github/workflows/     CI Windows build VSIX + GitHub Release zip x64 khi push tag v*
```

```powershell
dotnet run --project tests\VibeLor.Tests -c Release
```

187 test lõi: chuẩn hóa URL/candidate fallback/scrub secret, diff, file tool + chặn thoát workspace, terminal, undo/checkpoint, duyệt từ chối, parse tool-call, chọn skill Core + tối đa 1 specialist, rule bật/tắt, queue, full git thật trên repo tạm + remote bare (pull mới nhất/merge/push/conflict + abort, nguy hiểm luôn hỏi, Plan chỉ đọc), chọn/copy từng đoạn chat, % context theo lượt gọi gần nhất (không theo tổng phiên), `@file`/`@folder`, lưu key không dạng rõ, session.

---

## Giới hạn thật (đọc trước khi kỳ vọng)

- **Chưa nghiệm thu rộng trên máy công ty thật:** gateway/Qwen nội bộ, proxy/CA nội bộ và Visual Studio 2022 Professional của bạn là bước kiểm chứng cuối. Lõi + extension đã build thật trên CI Windows và test tự động đạt.
- **Chưa có MCP**, chưa có cloud agent, độ chín muồi kém Copilot/Cline. Gợi ý inline đơn giản, tốn token, chất lượng không bằng Copilot.
- Chất lượng code do model quyết định phần lớn: Qwen Flash yếu hơn Claude/GPT — skill + build/test tự sửa giúp giảm lỗi, không biến model yếu thành model mạnh. Thay model ngon hơn chỉ đổi tên model trong Cài đặt.
- Ảnh giao diện là minh họa dựng lại từ code UI, không phải screenshot VS thật.
- Agent chạy lệnh terminal theo chế độ duyệt; để `FullAuto` là giao toàn quyền chạy lệnh trong workspace, cân nhắc kỹ.

## Giấy phép

MIT. Dùng tự do trong công ty.
