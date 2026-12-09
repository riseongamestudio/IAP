# RiseOn.Iap

Game mua trong app qua Unity IAP 5 và `IapSdk`. Dev khai catalog trong Project
Settings > RiseOn > IAP, chọn `IIapGranter` để cấp và lưu món tiêu hao. Game đọc
quyền sở hữu món không tiêu hao và gói đăng ký từ cửa hàng qua `Owns` và
`OwnershipChanged`. Namespace `RiseOn.Iap`, package `com.riseon.iap`.

## Mục lục

- [Yêu cầu](#yêu-cầu)
- [Cài đặt](#cài-đặt)
- [Tổng quan](#tổng-quan)
- [Hướng dẫn nhanh](#hướng-dẫn-nhanh)
- [Thành phần](#thành-phần)
- [Lịch sử thay đổi](#lịch-sử-thay-đổi)
- [Giấy phép](#giấy-phép)

## Yêu cầu

| Phụ thuộc | Cách có | Dùng cho |
|---|---|---|
| `com.riseon.bootstrapper` 4.0.0 | Tự cài theo `package.json` | Dev cấu hình và theo dõi các BootStep |
| Unity 6000.3 | | Bản đang dùng để phát triển |
| [Odin Inspector](https://odininspector.com) | Cài tay từ Asset Store | Các mục của trang cài đặt |
| `com.unity.purchasing` 5.4.3 | Tự cài theo `package.json` | Unity IAP 5 |
| `com.unity.modules.uielements` 1.0.0 | Module đi kèm Unity, khai trong `package.json` | Sheet Fake Store bằng UI Toolkit/UIDocument |
| `com.riseon.utils` 6.1.0 | Tự cài theo `package.json` | Các mục của trang cài đặt |
| `com.cysharp.unitask` 2.5.11 | Tự cài theo `package.json`, từ OpenUPM | Các hàm `async` |

"Tự cài" là Package Manager tự lấy theo version từ Unity Registry và các registry khai
trong manifest, cả khi cài pack bằng git URL. Odin không có trên UPM nên phải cài vào
project trước. Thiếu Odin thì project báo một lỗi từ `RiseOn.Iap.Requirements`.

## Cài đặt

**Registry RiseOn** (khuyên dùng): thêm registry RiseOn với scope `com.riseon`, và
OpenUPM với scope `com.cysharp`, vào `Packages/manifest.json`, rồi thêm package:

<!-- riseon:self-install -->
```json
{
  "scopedRegistries": [
    {
      "name": "RiseOn",
      "url": "https://upm.riseongamestudio.com",
      "scopes": ["com.riseon"]
    },
    {
      "name": "OpenUPM",
      "url": "https://package.openupm.com",
      "scopes": ["com.cysharp"]
    }
  ],
  "dependencies": {
    "com.riseon.iap": "6.0.1"
  }
}
```
<!-- /riseon:self-install -->

**Git URL**: phụ thuộc vẫn lấy theo version từ registry, nên manifest cần OpenUPM như ví
dụ trên; `com.riseon.utils` lấy từ registry RiseOn, hoặc cài bằng git URL trước. Rồi
*Package Manager → + → Add package from git URL*:

```
https://github.com/riseongamestudio/IAP.git
```

**Thư mục local**: `"com.riseon.iap": "file:D:/path/to/IAP"`.


## Tổng quan

Dev để Bootstrapper chạy `IapSdk.Boot` (Background mặc định). Step chỉ chờ kết nối SDK; fetch sản phẩm và quyền sở hữu tiếp tục chạy nền. Game chờ outcome của `IapSdk.Boot.WhenReady()`, sau đó chờ `WaitUntilReadyAsync` trước khi mua/restore. API gọi trước Boot hoặc catalog chưa ready nhận lỗi rõ. Step Failed giữ exception gốc và action Retry; SDK Connect không có API hủy nên attempt chờ SDK trả lời, không tạo thêm kết nối song song.

Dev build desktop/WebGL không cần cấu hình cửa hàng mobile; step trả NotApplicable, ghi một lỗi khi khởi tạo và không gọi SDK. `PurchaseAsync` trả Unsupported. Editor chạy fake store qua cùng BootStep.

Món tiêu hao được granter cấp và lưu trước khi gửi xác nhận. `PurchaseAsync` trả
`Purchased` khi đã cấp/lưu hoặc ghi quyền sở hữu và đã gửi xác nhận;
`IapSdk.Purchased` báo callback xác nhận thành công của cửa hàng.

## Hướng dẫn nhanh

1. Dev mở **RiseOn > IAP**, thêm sản phẩm, nhập Google Play Key và Apple Prefix theo
   cửa hàng, rồi chọn granter cho mỗi Consumable.
2. Dev bấm **Apply product names** để ghi catalog; khi đổi tên enum đang được script dùng, chọn
   **Preview product usages**, xem đường dẫn, rồi **Refactor usages + names**.
3. Game chờ Boot và catalog ready rồi gọi mua và đọc giá như sau:

```csharp
var product = IapSdk.Product(IapProductId.Gems);
if (product.Available) {
    var result = await IapSdk.PurchaseAsync(IapProductId.Gems);
}
```

Dev viết granter theo [hướng dẫn giao dịch](Runtime/Purchases/README.md), kiểm thử
bằng [fake store](Runtime/FakeStore/README.md), và đặt nút Restore của App Store gọi
`IapSdk.RestoreAsync()`.

Dev bấm **Create IAP settings** để tạo asset tại `Assets/RiseOn/IAP/Resources/RiseOnIapSettings.asset`. Catalog có kiểu được sinh tại `Assets/RiseOn/IAP/Generated/` khi Apply.

## Thành phần

| Thành phần | Dev đọc khi cần |
|---|---|
| [Catalog](Runtime/Catalog/README.md) | Khai sản phẩm, key, Apply/Revert và preview refactor |
| [Giao dịch và granter](Runtime/Purchases/README.md) | Cấp/lưu món tiêu hao, gọi mua và nghe event |
| [SDK](Runtime/Sdk/README.md) | Thời điểm khởi động, receipt, readiness và đường lỗi |
| [Fake store](Runtime/FakeStore/README.md) | Thử mua, delayed approval và quyền sở hữu mà không thanh toán |

Dev kiểm thử giao diện Fake Store bằng UI Toolkit, không cần EventSystem trong scene.
Dev chỉnh **Fake Store Order** trong mục **Stores** của settings IAP (mặc định `32000`).
Dev dùng uGUI cùng UITK cấu hình input module của game theo backend đang bật;
pack không tạo EventSystem. Module `com.unity.modules.uielements` đi kèm Unity 6.
Tester đổi theme nền tảng/Editor để kiểm cả light/dark. Sheet thanh toán thật do store sở hữu.

Người bảo trì kiểm bản này cùng Utils 6.0.0; project kiểm phát hành cài Utils từ registry RiseOn theo bảng dependency. Người viết test dùng assembly `RiseOn.Utils.TestSupport` để bảo vệ file/meta và dọn folder do test tạo.

## Lịch sử thay đổi

Dev nâng cấp pack đọc [CHANGELOG](CHANGELOG.md), gồm hướng dẫn API và thời điểm khởi động.

## Profile khởi động

Dev cấu hình bật/tắt, chặn/nền, predecessor, weight, text, action lỗi và ngưỡng chậm trong **Project Settings > RiseOn > Bootstrapper**, theo từng profile. Pack chỉ khai `CreateDefaults()` và dependency bắt buộc; settings nghiệp vụ vẫn thuộc pack này.

Auto mặc định kích hoạt boot một lần từ scene đầu tiên (scene chưa gán dùng Default). Dev muốn kích hoạt chủ động tắt Auto và gọi `BootSdk.Start(BootProfiles.Gameplay)` sau khi Apply profile keys; hàm trả ngay cùng `BootRun` khi gọi lại cùng profile. Dev `await BootSdk.Completed` để chờ bước chặn hoặc gọi `WhenReady()` trên BootStep tương ứng của pack để đọc kết quả bước. Chờ trước kích hoạt hoặc bước bị tắt báo lỗi rõ; profile khác sau kích hoạt bị từ chối. Dev đọc Snapshot/Report để xem cả bước nền.

## Giấy phép

[MIT](LICENSE.md).
