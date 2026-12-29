---
id: csharp-vs2022
title: C# / .NET / Visual Studio 2022
description: C#/.NET/WPF/VS2022 đúng framework & UI thread
keywords: c#, csharp, .net, net48, netstandard, wpf, winforms, asp.net, xaml, nuget, visual studio, vs2022, vsix, vsct, msbuild, dispatcher
---
# C# / .NET / Visual Studio 2022

## Quy trình bắt buộc
1. **Đọc `.csproj` trước khi viết C#**: xác nhận 4 thứ — `TargetFramework`, kiểu project (SDK-style hay cũ), `LangVersion`, package/reference sẵn có.
2. **Đọc 1 file cùng loại trong repo**: theo đúng namespace, style, cách xử lý lỗi và API đã chứng minh chạy được.
3. **Kiểm tra API trước khi dùng**: nghi ngờ API có ở framework đích không -> `search_text` trong repo; không chắc thì chọn API chuẩn cũ hơn, không bịa.
4. **Build kiểm chứng sau mỗi lát**: `build_solution` đúng target/configuration; không để phát sinh cảnh báo mới.

## Bẫy lỗi thường gặp
- **Lệch framework**:
  - `net48` (C# 7.3 mặc định): KHÔNG dùng `record`, `init`, file-scoped namespace, `using var`, index `^1`, `System.Text.Json` (dùng `Newtonsoft.Json` nếu repo có).
  - `netstandard2.0`: không WPF/WinForms, không `IAsyncEnumerable`; kiểm tra kỹ từng API.
  - Project non-SDK cũ: thêm file `.cs`/`.xaml` mới bắt buộc khai báo `<Compile Include>`/`<Page>` trong `.csproj`.
- **Deadlock & UI thread**:
  - CẤM `.Result`, `.Wait()`, `.GetAwaiter().GetResult()` trên UI thread hoặc thư viện gọi từ UI.
  - Thư viện dùng `ConfigureAwait(false)`; code UI sau `await` KHÔNG dùng.
  - Chạm control WPF/WinForms từ luồng nền phải qua `Dispatcher`/`Invoke`; kiểm tra `IsClosed`/`IsDisposed` trước khi gọi.
- **WPF & VSSDK**:
  - `Border`/`Panel` không kế thừa `Control`: gán resource phải dùng `Border.BackgroundProperty`/`Border.BorderBrushProperty`, không dùng `Control.*`.
  - Extension VS2022: `AsyncPackage` + `JoinableTaskFactory.SwitchToMainThreadAsync`; không gọi DTE ngoài UI thread; đổi ID/GUID `.vsct` phải khớp C#.
- **Windows I/O & tài nguyên**: dùng `Path.Combine`, `CultureInfo.InvariantCulture` cho số/config, `using` cho `IDisposable`, gỡ event handler khi view đóng.

## Kiểm chứng
- `build_solution` đạt (0 lỗi, không cảnh báo mới) + `run_tests` (nếu có).
- Giao diện WPF/WinForms và menu `.vsct` chỉ kiểm chứng đủ trên Windows/VS2022 thật — ghi rõ giới hạn nếu chỉ build CLI.
