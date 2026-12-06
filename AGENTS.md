# Làm việc với CMD BOX GUI

- Đây là ứng dụng desktop WPF cho Windows. Mở `CMD_BOX_GUI.slnx` từ thư mục gốc. Project đích dùng .NET 10 và target `net10.0-windows10.0.19041.0`.
- Đọc [bản đồ mã nguồn và quy trình kiểm tra](CMD_BOX_GUI/docs/DEVELOPMENT.md) trước khi sửa luồng core. Xem [danh sách tính năng](CMD_BOX_GUI/docs/FEATURES.md) để hiểu hành vi người dùng.
- Lần theo sự kiện trong `UI/Views/*View.xaml.cs`, rồi đến `Services/` và `Core/`. `MainWindow.xaml.cs` quản lý điều hướng, workspace và log.
- Giữ hợp đồng mã thoát và cancellation của `ProcessRunner`. Callback đọc output chạy ngoài UI thread. Dùng dispatcher khi cập nhật control WPF.
- Kiểm tra từ thư mục gốc với `dotnet build CMD_BOX_GUI.slnx` và `git diff --check`. Dùng tệp mẫu cho media và máy ảo cho các thao tác dọn hệ thống hoặc thay đổi dịch vụ.
