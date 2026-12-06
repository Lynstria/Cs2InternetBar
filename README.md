# CS2 InternetBar Optimizer (CIBO)

Công cụ tự động thiết lập và tối ưu Windows 10/11 cho Counter-Strike 2. Chạy thuần PowerShell + C# 5.0 biên dịch trực tiếp trên RAM qua `Add-Type` — **không Python, không venv, không tải file zip/exe**.

## Tính năng chính

- **Zero-dependency**: Dùng sẵn PowerShell 5.1+ và .NET Framework 4.x tích hợp trên Windows 10/11.
- **Tìm đường dẫn CS2 tự động**: Quét Registry, Steam `libraryfolders.vdf`, tiến trình đang chạy, shortcut, đường dẫn phổ biến và hộp thoại chọn thư mục.
- **DPI Override**: Ghi `~ HIGHDPIAWARE` vào Registry cho `cs2.exe`.
- **Đồng bộ `autoexec.cfg`**: Triển khai `CS2/Config/autoexec.cfg` vào thư mục `cfg` của CS2.
- **Tối ưu hệ thống**: Tinh chỉnh Power Plan, CPU, TCP/Network, Input Lag, GPU Priority và tắt dịch vụ nền không cần thiết.

## Cách chạy

Mở **PowerShell (Run as Administrator)** và chạy một trong hai cách:

**Chạy trực tiếp từ GitHub (RAM):**
```powershell
irm https://raw.githubusercontent.com/Lynstria/Cs2InternetBar/main/Main.ps1 | iex
```

**Chạy cục bộ kèm cờ CLI:**
```powershell
.\Main.ps1 --non-interactive
```

## Cờ CLI

| Cờ | Mô tả |
| --- | --- |
| `--cs2-path <path>` | Chỉ định thủ công thư mục cài đặt CS2 |
| `--skip-config` | Bỏ qua triển khai `autoexec.cfg` |
| `--non-interactive` | Chạy không hỏi xác nhận tương tác |
| `--no-optimize` | Bỏ qua bước tối ưu Windows |
| `--disable-security` | Tắt Windows Defender, SmartScreen và Firewall (tùy chọn) |
| `--online` | Bắt buộc tải `autoexec.cfg` từ GitHub thay vì dùng file cục bộ |
| `--help` | Hiển thị hướng dẫn sử dụng |

## Cấu trúc

```text
Cs2InternetBar/
├── Main.ps1                  # Entry point, parse CLI, nạp & biên dịch C# 5.0 qua Add-Type
├── src/                      # Mã nguồn C# 5.0 (.NET Framework 4.x)
└── CS2/Config/autoexec.cfg   # Cấu hình CS2 triển khai vào game
```

## License

MIT © 2026 Lynstria
