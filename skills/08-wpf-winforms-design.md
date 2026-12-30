---
id: ui-design
title: Design WPF / WinForms C#
description: WPF/WinForms UI: layout, DPI, theme, MVVM
keywords: giao diện, thiết kế, wpf, winforms, design, ui, ux, layout, theme, mvvm, style, template, datagrid, màn hình, form, responsive, dpi, fluent, accessibility, contrast, spacing, đẹp, xaml, c#
---
# Design WPF/WinForms C# — Đẹp mà dùng được

## Quy trình
1. **Đọc trước khi sửa**: framework/version, theme/resource/màn hình cùng loại, kích thước cửa sổ đích, DPI, chuột/cảm ứng, dữ liệu thật (dài/rỗng/lỗi). Giữ ngôn ngữ thiết kế sẵn có của app; không tự đổi theme toàn cục khi chỉ sửa một màn hình.
2. **Phân cấp thị giác**: tiêu đề -> nội dung chính -> trạng thái -> hành động chính/phụ/nguy hiểm. Một accent chính, nền/chữ trung tính; màu trạng thái luôn kèm chữ/icon (OK/NG/Alarm không chỉ dựa vào màu). Spacing nhịp 4/8 nhất quán, font hệ thống của project (Segoe UI), thang chữ rõ, không nhồi control, nút vận hành đủ lớn.
3. **Đủ trạng thái**: normal/hover/pressed/disabled/focus/selected/loading/empty/error/success. Contrast chữ thường >=4.5:1, chữ lớn/UI >=3:1; focus bàn phím nhìn thấy, Tab order logic, icon-only có tooltip + accessible name, phím tắt không trùng. Không disable cài đặt/lịch sử/thông tin cần xem chỉ vì đang xử lý, trừ hành động thật sự xung đột.
4. **WPF**: `Grid`/`DockPanel`/`StackPanel`/`WrapPanel` đúng việc, cột/hàng Auto/*, `MinWidth`/`MinHeight`; tránh `Canvas`/tọa độ tuyệt đối và Width/Height cứng. `ScrollViewer` đúng chỗ, wrap/trim có chủ đích. Màu/font/spacing/radius gom vào `ResourceDictionary`/`Style`/`ControlTemplate`/`DataTemplate`, không rải hex/margin tùy tiện. Theo MVVM nếu project đã MVVM (binding/`INotifyPropertyChanged`/`ICommand`/validation), code-behind chỉ việc view. Danh sách lớn giữ UI virtualization + container recycling; không bọc list trong `StackPanel`/`ScrollViewer` làm mất virtualization. Việc nặng async ngoài UI thread, cấm `.Result`/`.Wait()`. `Border` không kế thừa `Control`.
5. **WinForms**: `TableLayoutPanel`/`FlowLayoutPanel`/`SplitContainer` + `Dock`/`Anchor`/`AutoSize`; tránh tọa độ tuyệt đối không neo. `MinimumSize`, padding/margin nhất quán, `TabIndex` logic, `AcceptButton`/`CancelButton` hợp lý. High DPI theo framework đích (manifest/`AutoScaleMode` nhất quán giữa form và UserControl), test 100/125/150%. `DataGridView` lớn cân nhắc virtual mode, `DoubleBuffered`, `SuspendLayout`/`BeginUpdate` chống flicker. Custom paint xử lý resize/DPI, `Dispose` font/brush/image tránh rò GDI. Cập nhật UI từ thread nền bằng `Invoke`/`BeginInvoke`.
6. **HMI công nghiệp**: ảnh camera giữ tỉ lệ, overlay không che lỗi; trạng thái + số đo quan trọng không bị cuộn mất; log/bảng không chiếm hết màn hình.

## Kiểm chứng
Render/chụp ở kích thước thật + cửa sổ nhỏ/lớn, DPI 100/125/150%, chữ tiếng Việt dài, dữ liệu rỗng/dài/lỗi, light/dark/high-contrast nếu app hỗ trợ. Chưa xem ảnh thật ghi `[CHƯA KIỂM CHỨNG]`, cấm báo đẹp/xong.
