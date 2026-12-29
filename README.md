# Industrial AI Assistant — Extension Visual Studio 2022

Trợ lý **vibe code A-Z ngay trong Visual Studio 2022** (Community / Professional / Enterprise, x64), dùng **API OpenAI-compatible** như Industrial Report Studio: gateway nội bộ công ty, Qwen 3.8 Flash, DashScope, OpenRouter, OpenAI… Không cần nâng cấp Visual Studio 2026.

Kiểu Cline / Continue / Copilot, nhưng tối ưu cho **model yếu + ít token + riêng tư nội bộ**: skill định hướng từng bước, code tự kiểm chứng build/test, chỉ gọi Base URL bạn nhập.

## Chức năng

### Chat & Agent
- **3 chế độ**: `Agent` (tự làm A-Z), `Chat` (hỏi đáp/giải thích), `Plan` (chỉ lập kế hoạch, không sửa file).
- **Streaming** trả lời realtime, hiện trạng thái suy luận, đếm token vào/ra từng phiên.
- **Lịch sử chat**: lưu local, mở lại phiên cũ, chat mới.
- **@file**: gõ `@duong/dan/file.cs` trong prompt để đính kèm nội dung file.
- Tự nhận **file đang mở + đoạn code đang chọn + tên solution** làm ngữ cảnh.
- Tự cắt lịch sử theo context window để không tràn token.

### Agent tự làm việc bằng tool
Agent gọi tool thật, không chỉ nói miệng:

| Tool | Việc |
|---|---|
| `read_file` / `list_files` / `search_text` | Đọc code, cây thư mục, tìm text/regex kèm file:dòng |
| `edit_file` / `write_file` / `create_file` | Sửa/tạo file, xem **diff màu** trước khi áp dụng |
| `delete_file` | Xóa file (luôn hỏi, hoàn tác được) |
| `run_terminal` | Chạy lệnh trong workspace |
| `build_solution` | Build bằng MSBuild của VS2022 (fallback `dotnet build`) |
| `run_tests` | Chạy `dotnet test` |
| `git_status` / `git_diff` | Xem trạng thái/diff git |
| `get_diagnostics` | Đọc Error List của Visual Studio |
| `open_file` | Mở file tại dòng trong editor |

- **Duyệt thay đổi 3 mức** như Cline: `Ask` (duyệt từng diff/lệnh), `AutoEdit` (tự sửa file, lệnh vẫn hỏi), `FullAuto` (tự làm hết).
- **Undo** hoàn tác thay đổi file gần nhất.
- Mọi đường dẫn bị **kẹp trong workspace**, không sửa file ngoài solution.
- **Native tool-calling** nếu model/gateway hỗ trợ; không hỗ trợ thì tự **fallback JSON** theo skill (hợp Qwen/gateway nội bộ).
- Sau khi sửa code, skill bắt agent **build + test + tự sửa lỗi** tới khi đạt hoặc báo rõ còn lỗi gì. Không bịa kết quả.

### Trong editor
- Chuột phải đoạn code đang chọn: **Giải thích / Sửa lỗi / Refactor / Viết test**.
- **Gợi ý code inline kiểu Copilot**: ghost text xám khi gõ, `Tab` nhận, `Esc` bỏ (bật trong Cài đặt, mặc định tắt vì tốn token). Gọi tay: `Ctrl+Alt+Space`.
- Mở trợ lý: **Tools > Industrial AI Assistant** hoặc `Ctrl+Alt+I`.

### Skill định hướng Qwen 3.8 (ít token)
- Skill đóng kèm: vibe coding A-Z, debug, C#/.NET/VS2022, AI Vision, refactor/test/review.
- Chỉ nạp **tối đa 2 skill khớp việc** vào prompt để tiết kiệm token.
- Thêm skill riêng: thả file `.md` vào thư mục skill (Cài đặt > Thư mục skill), không sửa code. Lần đầu chạy, skill đóng kèm tự copy vào `%AppData%\IndustrialAI\VS2022\skills` để bạn sửa/thêm.

### Giao diện
- Tool window gọn, hiện đại, **theo theme sáng/tối/blue của Visual Studio** (đổi theme VS là UI đổi theo).
- Thẻ tool, diff màu xanh/đỏ, hộp duyệt thay đổi rõ ràng.

### Riêng tư & mạng nội bộ
- Chỉ gọi **Base URL bạn nhập**. Không telemetry, không analytics, không gửi dữ liệu đi nơi khác.
- **API key mã hóa DPAPI** theo tài khoản Windows, không ghi log, không nằm trong repo.
- Proxy: hệ thống / thủ công / tắt. Header phụ JSON tùy chọn (không ghi đè Authorization).
- Kiểm tra kết nối + tải danh sách model ngay trong Cài đặt; gateway chặn `GET /models` vẫn ping chat để xác nhận dùng được.
- Cài đặt: Base URL, key, model, reasoning effort (low/medium/high), max output tokens, context window, temperature, số bước agent, native tool-calling bật/tắt.

## Cài đặt nhanh (bản release)

1. Vào **GitHub Releases** của repo này, tải `IndustrialAI.VS2022-x64.zip`, giải nén.
2. Đóng Visual Studio 2022, double-click `IndustrialAI.VS2022.vsix`, chọn Visual Studio 2022, **Install**.
3. Mở lại VS2022: **Tools > Industrial AI Assistant** (`Ctrl+Alt+I`).
4. Bấm **Cài đặt**, nhập Base URL + API key + model (ví dụ `qwen3.8-flash`), **Kiểm tra kết nối**, **Lưu**.
5. Chọn chế độ `Agent` + duyệt `Ask`, gõ yêu cầu, ví dụ: *"Thêm tính năng xuất Excel cho form báo cáo, build kiểm chứng giúp anh"*.

> Bản release chính thức được build bằng GitHub Actions trên Windows (MSBuild + VSCT) nên menu Tools/chuột phải đầy đủ.

## Clone về build tích hợp Visual Studio 2022

Yêu cầu: Visual Studio 2022 (17.x) + workload **Visual Studio extension development** + .NET Framework 4.8 targeting pack.

```powershell
git clone https://github.com/enteesee/industrial-ai-vs2022.git
cd industrial-ai-vs2022
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
```

Script tự tìm MSBuild của VS2022, build Release, in đường dẫn file `.vsix`. Cài như bước 2 ở trên.

Hoặc mở `IndustrialAI.VS2022.sln` trong VS2022, chọn project `IndustrialAI.VS2022`, bấm **F5** để chạy thử trong Experimental Instance.

Build thủ công:

```powershell
msbuild src\IndustrialAI.VS2022\IndustrialAI.VS2022.csproj /p:Configuration=Release /p:Platform=AnyCPU /p:DeployExtension=false /restore
```

## Cấu trúc repo

```
src/IndustrialAI.Core/      Lõi agent (netstandard2.0): API client streaming, tool, diff, skill, storage
src/IndustrialAI.VS2022/    Extension VS2022 (net48, VSSDK 17.14): package, tool window WPF, VSCT menu, inline completion
skills/                     Skill .md đóng kèm
tests/IndustrialAI.Tests/   Test lõi (chạy được cả Linux/Windows)
scripts/build.ps1           Build trên Windows/VS2022
scripts/package-vsix.py     Đóng VSIX ngoài Windows (bản dự phòng)
.github/workflows/          CI Windows build VSIX + GitHub Release zip x64 khi push tag v*
```

## Test

```powershell
dotnet run --project tests\IndustrialAI.Tests -c Release
```

19 test lõi: chuẩn hóa URL, diff, tạo/sửa/đọc/tìm file, chặn đường dẫn ngoài workspace, terminal, undo, duyệt từ chối, parse JSON tool-call, chọn skill, lưu key không dạng rõ, session.

## Giới hạn thật (đọc trước khi kỳ vọng)

- Chưa nghiệm thu trên máy công ty thật: gateway/Qwen nội bộ, proxy/CA nội bộ và Visual Studio 2022 Professional của bạn là bước kiểm chứng cuối. Lõi + extension đã build thật và test tự động đạt; menu VSCT chỉ biên dịch đúng trên Windows (CI/release), bản đóng VSIX ngoài Windows có thể thiếu menu Tools/chuột phải, mở tool window qua View > Other Windows.
- Chất lượng code do model quyết định phần lớn: Qwen 3.8 Flash yếu hơn Claude/GPT, skill + build/test tự sửa giúp giảm lỗi nhưng không biến model yếu thành model mạnh. Thay model ngon hơn chỉ đổi tên model trong Cài đặt.
- Gợi ý inline tốn token theo mỗi lần gõ, mặc định tắt.
- Agent chạy lệnh terminal theo chế độ duyệt; để `FullAuto` là giao toàn quyền chạy lệnh trong workspace, cân nhắc kỹ.
- Chưa có: sửa nhiều file theo checkpoint từng file như Cline (hiện duyệt từng thay đổi + Undo từng file), @folder/@problems đầy đủ, MCP, tự commit git (cố ý không tự commit/push).

## Giấy phép

MIT. Dùng tự do trong công ty.
