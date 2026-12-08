# Đóng góp vào IAP

Tác giả và reviewer đọc [luật RiseOn revision 1](https://github.com/riseongamestudio/upm/blob/ef3d591f077bd551245b05a5280f68e181bde0c5/CONTRIBUTING.md). Người bảo trì pin launcher, lint và release tại cùng SHA `03ec0b0559f2f6798a8b960cd391ce519b5f9226`; chỉ cập nhật SHA và digest sau khi review diff tooling.

Tác giả dùng Python 3.11+, gọi `python tools/riseon.py bootstrap`, rồi cài requirements ở đường dẫn lệnh trả về. Launcher kiểm SHA/digest trước khi chạy; người có clone UPM đúng revision có thể dùng `--tooling-root <clone-upm>`. Người tích hợp kiểm bootstrap từ bản chép mới không có cache và kiểm pin có trên remote trước khi nghiệm thu CI.

```text
python tools/riseon.py check --all --worktree --repository riseongamestudio/IAP
python tools/riseon.py check --all --ref HEAD --repository riseongamestudio/IAP
```

Tác giả ghi hành vi và migration trong `[Unreleased]`, kiểm link, dependency, bytes C# BOM/CRLF/không newline cuối và giữ GUID hiện có. Reviewer kiểm log Unity không Odin và có Odin Editor/Android/iOS trên [sandbox mới](https://github.com/riseongamestudio/upm/blob/ef3d591f077bd551245b05a5280f68e181bde0c5/docs/sandbox.md); người sửa UI/native bổ sung ảnh, thao tác hoặc build/thiết bị đúng mục tiêu. Lint không thay các phép kiểm này.

Người phát hành làm theo [quy trình release](https://github.com/riseongamestudio/upm/blob/ef3d591f077bd551245b05a5280f68e181bde0c5/docs/standards/release.md); commit code trước, kiểm closure dependency và dùng dry-run trước thao tác remote được chủ dự án cho phép. Workflow lint chỉ đọc repo, không nhận secret. Archive loại launcher, workflow và cấu hình tooling bằng export-ignore.
