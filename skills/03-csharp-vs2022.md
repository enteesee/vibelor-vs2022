# 03 — C# / .NET / Visual Studio 2022 (đúng framework, đúng thread)

Lỗi tốn token nhất của model yếu: viết C# hiện đại cho project net48,
bịa API, deadlock UI thread. Skill này chặn 3 lỗi đó trước khi viết.

## 0. Bước bắt buộc trước khi viết bất kỳ dòng C# nào
1. Đọc `.csproj` của project đích (search/read): ghi ra 4 thứ —
   target framework, kiểu project (SDK-style hay cũ), LangVersion,
   package/reference sẵn có. Chưa đọc thì chưa viết.
2. Đọc 1 file cùng project, cùng loại (form/viewmodel/service) để bắt
   chước namespace, style đặt tên, cách xử lý lỗi, mức C# đang dùng.
3. `search_text` API/hàm định dùng: repo đã dùng ở đâu chưa? Đã dùng =
   chắc chắn tồn tại ở framework này. Chưa từng dùng = nghi ngờ, kiểm tra kỹ.

## 1. Bảng framework — API nào được dùng
- `net48` (.NET Framework 4.8, VS extension/WPF/WinForms cũ):
  C# tối đa 7.3 mặc định. KHÔNG có: record, init-only, top-level statements,
  `Span<T>` đầy đủ (cần package), `System.Text.Json` sẵn (cần package),
  `HttpClient` có nhưng chú ý dispose/socket. Dùng Newtonsoft.Json nếu repo đã có.
  Chuỗi nội suy `$"..."`, `?.`, `out var`, pattern matching cơ bản: dùng được.
- `netstandard2.0` (thư viện dùng chung): API bị giới hạn nhất.
  Không WPF/WinForms, không `System.Text.Json` sẵn, async có nhưng
  không có `IAsyncEnumerable`. Viết cho netstandard thì tự hỏi từng API.
- `net6.0`/`net7.0`/`net8.0` (SDK-style): C# 10-12, record, nullable,
  file-scoped namespace, `System.Text.Json` sẵn. Nhưng chỉ dùng khi
  .csproj ghi đúng vậy; không suy từ việc máy có cài .NET 8.
- Multi-target (`net48;net8.0`): code phải biên dịch được ở CẢ HAI.
  Khác biệt API bọc bằng `#if NET48` / `#if NET8_0_OR_GREATER`, ghi rõ lý do.
- Quy tắc vàng: nghi ngờ API có tồn tại không -> search trong repo;
  không thấy -> chọn API cũ/chắc chắn hơn, hoặc hỏi. Không bịa rồi build thử
  nhiều vòng tốn token.

## 2. Kiểu project — sửa .csproj cho đúng hệ
- SDK-style (`<Project Sdk="Microsoft.NET.Sdk">`): file .cs tự được include,
  thêm file mới không cần khai báo. Package qua `<PackageReference>`.
- Project cũ (non-SDK, net48): mỗi file .cs phải có `<Compile Include="...">`
  trong .csproj, nếu không file nằm đó mà không biên dịch. Thêm file mới
  vào project cũ = thêm cả mục Compile, kiểm tra bằng build.
- XAML/WPF project cũ: Page/ApplicationDefinition trong .csproj tương tự.
- Không tự ý chuyển đổi kiểu project, đổi TargetFramework, thêm
  `<LangVersion>latest</LangVersion>` để "dùng cú pháp mới cho sướng".
- Thêm package: nêu tên + version tương thích framework đích + lý do,
  chờ đồng ý. Ưu tiên thư viện chuẩn. Package cho net48 phải hỗ trợ net48.
- Không sửa tay `packages.config`/`obj/*.json`; restore là việc của VS/MSBuild.

## 3. Async/await — luật không deadlock
- CẤM `.Result`, `.Wait()`, `.GetAwaiter().GetResult()` trên UI thread
  và trong code thư viện gọi từ UI. Đây là nguyên nhân treo form kinh điển.
- Hàm bất đồng bộ: đặt tên hậu tố `Async`, trả `Task`/`Task<T>`,
  `await` xuyên suốt từ handler sự kiện xuống. Handler sự kiện là nơi
  duy nhất được `async void` (và phải bọc try/catch bên trong).
- Thư viện (không đụng UI): `await ...ConfigureAwait(false)`.
  Code UI sau await cần chạm control: KHÔNG ConfigureAwait(false).
- Hủy bỏ: nhận `CancellationToken` cho việc dài (mạng, file, vòng lặp),
  kiểm tra `ThrowIfCancellationRequested`, truyền token xuống hàm con.
- Không `Task.Run` bọc việc vốn đã async (I/O); Task.Run chỉ cho việc
  CPU nặng cần rời UI thread. Không `async` mà không `await` (cảnh báo CS1998).
- Fire-and-forget phải có chủ đích: ghi rõ, bọc try/catch, không để
  exception nuốt mất hoặc crash tiến trình không rõ nguồn.

## 4. Threading UI — WPF và WinForms
- Mọi chạm control phải ở UI thread. Từ thread nền:
  WPF `Dispatcher.Invoke/BeginInvoke`, WinForms `control.Invoke/BeginInvoke`
  (kiểm tra `InvokeRequired` nếu code dùng chung 2 ngữ cảnh).
- Việc nặng (đọc file lớn, xử lý ảnh, gọi API) không chạy trên UI thread:
  form đơ, Windows báo "Not Responding". Đưa nền + báo tiến trình về UI.
- Cập nhật tiến trình: throttle (không Invoke mỗi vòng lặp nghìn lần/giây),
  cập nhật theo % thay đổi hoặc theo thời gian.
- WPF binding: ViewModel triển khai `INotifyPropertyChanged`, raise đúng
  tên thuộc tính; collection thay đổi dùng `ObservableCollection`.
  Binding sai tên không báo lỗi biên dịch — kiểm tra tên bằng mắt/search.
- WinForms: đăng ký sự kiện trong Designer/code nhất quán với file hiện có;
  không sửa tay file `.Designer.cs` trừ khi hiểu rõ, ưu tiên sửa code-behind.
- Đóng form giữa lúc việc nền chạy: hủy token, kiểm tra control đã dispose
  trước khi Invoke, tránh ObjectDisposedException.

## 5. VS2022 extension (VSSDK) — nếu project là extension
- Package kế thừa `AsyncPackage`, khởi tạo bất đồng bộ, không chặn UI thread
  lúc load. Chuyển UI thread bằng `JoinableTaskFactory.SwitchToMainThreadAsync`.
- Truy cập dịch vụ VS (DTE, ITextView...) theo pattern sẵn có trong repo;
  nhiều API bắt buộc UI thread, gọi sai thread là exception khó hiểu.
- Không giữ reference tới editor/document lâu hơn vòng đời của nó.
- Sửa `.vsct`/manifest: GUID, ID lệnh phải khớp code đăng ký; đổi một nơi
  kiểm tra nơi kia bằng search_text. Build trong VS thật mới chứng minh được;
  build command-line xanh chưa đủ cho menu/command hiển thị.
- net48 + VSSDK 17.x là chuẩn VS2022; không nâng framework cho extension.

## 6. C# căn bản model yếu hay sai
- Null: kiểm tra đầu vào public method; `?.` và `??` dùng có chủ đích,
  không rải để che lỗi logic. Nullable enable (net6+): tôn trọng cảnh báo,
  không tắt bằng `!` tràn lan.
- Chuỗi: so sánh không phân biệt hoa thường dùng
  `StringComparison.OrdinalIgnoreCase`; nối chuỗi trong vòng lặp dùng
  `StringBuilder`; parse số/ngày ghi rõ CultureInfo (mục 8).
- Collection: không sửa collection đang duyệt; `Count` vs `Any()`;
  LINQ chỉ dùng khi repo đã dùng và framework hỗ trợ (net48 có LINQ đầy đủ).
- Dispose: `using` cho stream, HttpClient dùng chung 1 instance tĩnh
  (không tạo mới mỗi request), sự kiện đăng ký phải gỡ khi đối tượng chết
  nếu vòng đời lệch nhau (rò rỉ bộ nhớ, gọi handler 2 lần).
- Exception: bắt loại cụ thể, kèm ngữ cảnh (file nào, giá trị nào);
  không `catch (Exception)` rồi im lặng; không dùng exception cho luồng thường.
- Số: `int` tràn khi tính kích thước file/ảnh lớn -> `long`;
  chia số nguyên mất phần thập phân; tiền dùng `decimal`, không `double`.
- Ngày giờ: lưu UTC, hiển thị local; `DateTime.Now` vs `UtcNow` chọn có ý thức.

## 7. Cấu trúc code theo repo, không phát minh kiến trúc
- Thêm tính năng: tìm lớp tương tự nhất, sao chép cấu trúc của nó
  (tên file, namespace, cách đăng ký DI/sự kiện) rồi sửa nội dung.
- Logic nghiệp vụ tách khỏi form/control nếu repo đã tách; nếu repo viết
  thẳng trong code-behind, theo repo — không tự dựng MVVM/DI mới một mình.
- Hàm dài >60 dòng hoặc lồng >3 cấp: tách hàm con đặt tên rõ,
  nhưng chỉ trong phạm vi việc đang làm (skill 05 nếu refactor riêng).
- Hằng số cấu hình (đường dẫn, ngưỡng, timeout): theo cơ chế sẵn có
  (App.config, settings, hằng số có tên), không hardcode rải rác.
- Comment giải thích "vì sao", không dịch lại code. Comment tiếng Việt
  hay Anh theo file xung quanh.

## 8. Dữ liệu, file, cấu hình trên Windows
- Đường dẫn: `Path.Combine`, không nối chuỗi bằng `\`. Phân biệt đường dẫn
  tương đối theo thư mục làm việc vs thư mục exe (`AppDomain.CurrentDomain.BaseDirectory`).
- Encoding: đọc/ghi text ghi rõ UTF-8; file tiếng Việt từ Excel/legacy
  có thể là ANSI/UTF-8 BOM — kiểm tra dữ liệu mẫu thật trước khi parse.
- CSV/Excel: dấu phân cách và dấu thập phân theo culture máy người dùng
  (Việt Nam: `;` và `,`), parse bằng InvariantCulture chỉ khi định dạng máy.
- JSON: dùng thư viện repo đã có (Newtonsoft cho net48 thường gặp);
  không trộn 2 thư viện JSON trong cùng project.
- Ghi file: ghi tạm rồi thay thế nếu file quan trọng; xử lý file đang bị
  khóa (Excel đang mở) bằng thông báo rõ, không crash.
- Không ghi vào thư mục cài đặt (Program Files) lúc chạy; dữ liệu người dùng
  để AppData/thư mục cấu hình sẵn có của app.

## 9. Build và kiểm chứng trong VS2022
- Sau mỗi lát sửa: `build_solution` đúng target + configuration đang xét.
  Lỗi platform (x86/x64/AnyCPU) phải khớp thư viện native nếu có.
- Cảnh báo mới (CSxxxx warning) do code mình: sửa, không để tích lũy;
  cảnh báo cũ ghi nhận là cũ bằng bằng chứng.
- `get_diagnostics` để xem Error List khi cần đối chiếu với VS đang mở.
- Chạy thử UI thật là bước người dùng/máy thật: nêu rõ chưa kiểm chứng
  nếu chỉ build xanh. Không khẳng định form hiển thị đúng khi chưa chạy.
- Release khác Debug: `#if DEBUG`, tối ưu hóa, file đóng gói thiếu —
  việc liên quan đóng gói phải build Release kiểm chứng.

## 10. Ngân sách token + cấm bịa (riêng C#)
- Không dán cả file .csproj/XAML dài vào trả lời; trích đúng dòng liên quan.
- Không bịa tên package/version: chưa chắc version tồn tại/tương thích
  thì ghi `[CHƯA KIỂM CHỨNG VERSION]`, đề xuất kiểm tra NuGet.
- Không bịa API VSSDK/WPF: chỉ dùng API đã thấy trong repo hoặc rất chắc.
- Mỗi việc: đọc .csproj 1 lần, file mẫu 1 lần, rồi viết. Đọc lan man
  nhiều file không liên quan là đốt token của người dùng.

## 11. Checklist trước khi báo xong
```
[ ] Đã đọc .csproj: framework/LangVersion/package khớp code vừa viết
[ ] Không .Result/.Wait() trên UI thread; async xuyên suốt
[ ] Chạm UI đúng thread; việc nặng ở nền
[ ] File mới đã vào project (project cũ: có Compile Include)
[ ] build_solution đạt, không cảnh báo mới do mình
[ ] run_tests (nếu có) hoặc cách kiểm chứng tay đã nêu
[ ] Phần chưa chạy thật đã ghi rõ, không khẳng định quá bằng chứng
```
