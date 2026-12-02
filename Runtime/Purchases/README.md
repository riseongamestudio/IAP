[← README chính](../../README.md)

## Viết granter

Mỗi sản phẩm Consumable trên trang có ô **Granter**: một lớp của game cài `IIapGranter`,
chọn theo tên lớp ngay trên trang, kèm field của nó (ví dụ số gems một gói). Một lớp
dùng được cho nhiều sản phẩm, mỗi sản phẩm một instance với số riêng. Sản phẩm
Non-Consumable và Subscription không có ô này: cửa hàng giữ quyền sở hữu, game đọc
`IapSdk.Owns` (xem [Gọi từ game](#gọi-từ-game)).

Lớp là `[Serializable]`, có constructor rỗng, nằm trong assembly vào build (không phải
thư mục `Editor`). Hàm `GrantAsync` là `protected internal`: chỉ pack gọi được, code
khác của game không gọi được, kể cả khi ép kiểu về `IIapGranter`, nên lớp cài nó kiểu
explicit. Namespace của pack là `RiseOn.Iap`:

```csharp
using System;
using Cysharp.Threading.Tasks;
using RiseOn.Iap;
using Sirenix.OdinInspector;
using UnityEngine;

[Serializable]
public sealed class GemsGranter : IIapGranter {
    [SerializeField, MinValue(1)]
    private int gems = 100;

    async UniTask IIapGranter.GrantAsync(IapOrder order) {
        await Save.WaitUntilLoadedAsync();    // A redelivered purchase can arrive before the save loads
        Save.Gems += gems * order.Quantity;
        await Save.WriteAsync();              // Return only after the save completes
    }
}
```

Field serialize của granter hiện dưới ô Granter trên trang, do Odin vẽ. Giới hạn giá trị
bằng `[MinValue]` của Odin, không dùng `[Min]` của Unity: `[Min]` khiến Odin để drawer
của Unity vẽ field, lệch khỏi cột nhãn của trang.

`GrantAsync` phải:

- **Tự chờ những gì nó đọc**, save của game trước hết: giao dịch chưa xác nhận của lần
  trước tới bất cứ lúc nào sau khi mở game, có thể trước khi save load xong.
- **Cộng đồ và lưu xong rồi mới trả về.** Sau khi nó trả về, pack ghi mã giao dịch vào
  PlayerPrefs rồi xác nhận với cửa hàng. Đồ chưa lưu mà game crash thì mất, vì cửa hàng
  không trả lại giao dịch đã xác nhận.
- **Ném lỗi khi không cấp được, và chỉ khi đó.** Pack không ghi mã, không xác nhận; giao
  dịch quay lại ở lần mở sau và granter chạy lần nữa. Nên đã lưu xong thì không được ném
  nữa, kể cả lỗi từ event của game chạy trong lúc lưu (như event báo save đã ghi): ném
  lúc đó thì đồ được cấp thêm lần nữa ở lần mở sau. Event như vậy bắt lỗi từng handler,
  như `SaveManager` của project mẫu.

Pack giữ mã giao dịch đã cấp trong PlayerPrefs, key `RiseOn.Iap.GrantedTransactions`,
từ lúc granter lưu xong tới lúc cửa hàng xác nhận. Cửa hàng trả lại một giao dịch đã có mã
(crash trước khi xác nhận, xác nhận lỗi mạng) thì pack chỉ xác nhận, không gọi granter lần
hai. Game không xóa key này: nút reset tiến trình gọi `PlayerPrefs.DeleteAll()` thì giao
dịch đang chờ xác nhận sẽ được cấp lần nữa, nên xóa từng key của game thay vì
`DeleteAll`. Game crash đúng lúc giữa lần lưu của
granter và lần ghi mã (vài mili giây) thì lần mở sau đồ được cấp lại: người chơi được
thêm, không bao giờ mất.

## Gọi từ game

Game mua hàng và đọc sản phẩm qua `IapSdk`:

```csharp
var result = await IapSdk.PurchaseAsync(IapProductId.Gems);
var price  = IapSdk.Product(IapProductId.Gems).Price;   // "$0.99", empty until the store answers
var noAds  = IapSdk.Owns(IapProductId.NoAds);           // Throws for consumables
```

`IapProductId` là enum pack sinh từ danh sách sản phẩm: `no_ads` thành
`IapProductId.NoAds`. Mỗi sản phẩm mang một số ngẫu nhiên cố định, nên field enum đã
lưu trong scene, prefab vẫn trỏ đúng sản phẩm khi sản phẩm khác đổi tên hay bị xóa.

`PurchaseAsync` trả về:

| Kết quả | Nghĩa |
|---|---|
| `Purchased` | Món tiêu hao: granter đã cấp và lưu. Món không tiêu hao, gói đăng ký: đã thành sở hữu. Giao dịch đã gửi xác nhận |
| `Canceled` | Người chơi đóng bảng thanh toán |
| `Deferred` | Chờ duyệt (Ask to Buy, thanh toán chậm). Khi được duyệt, có thể ở phiên sau, giao dịch đi như mọi giao dịch khác |
| `Failed` | Cửa hàng chưa trả về sản phẩm, thanh toán lỗi, chữ ký sai, hoặc granter ném lỗi; Console có lý do |

`PurchaseAsync` ném lỗi khi sản phẩm không có trong danh sách, khi sản phẩm Consumable
chưa có granter, hoặc khi đang có giao dịch khác chạy. `IapSdk.IsPurchasing` cho biết
điều cuối, dùng để khóa nút mua.

**Quyền sở hữu** (Non-Consumable, Subscription) do cửa hàng giữ, nên game không lưu nó.
Google Play và StoreKit 2 (iOS 15 trở lên) trả lời từ bản sao trên máy, nên thường không
cần mạng: pack lấy giao dịch sau khi có sản phẩm, và lấy sớm một lần ngay khi lần lấy sản
phẩm đầu tiên thất bại.
`IapSdk.Owns` là `false` tới khi cửa hàng trả lời, một lúc sau khi mở game.
`IapSdk.OwnershipChanged` báo mỗi lần quyền đổi: mua, Restore, lần cửa hàng trả lời lúc mở
game, hoàn tiền, gói đăng ký hết hạn. Code bắt đầu nghe muộn thì đọc `Owns` một lần lúc
bắt đầu nghe. Ví dụ với `DefaultAdsManager` của `com.riseon.ads` (`using RiseOn.Ads;`):

```csharp
DefaultAdsManager.Ins.SetAdsRemoved(IapSdk.Owns(IapProductId.NoAds));
IapSdk.OwnershipChanged += (product, owned) => {
    if (product is IapProductId.NoAds) DefaultAdsManager.Ins.SetAdsRemoved(owned);
};
```

Trước câu trả lời đầu tiên đó, ad vẫn hiện với người đã mua remove-ads: banner tự hiện
và ad lúc mở game không chờ IAP. Game muốn tránh thì chờ `IapSdk.WaitUntilReadyAsync()`
trước khi bật banner hay hiện ad mở game. Nếu khởi tạo cửa hàng không hoàn tất, dev
điều tra lỗi kết nối/SDK trong Console; game giữ trạng thái chờ readiness.

Món mua trong phiên giữ sở hữu tới hết phiên, kể cả khi lần lấy giao dịch sau không còn
nó; chỉ App Store thu hồi (hoàn tiền) mới lấy lại ngay. Gói đăng ký test của Google Play
gia hạn vài phút một lần, nên muốn thấy nó hết hạn thì mở lại game.

App Store bắt có nút Restore: gọi `IapSdk.RestoreAsync()`. Pack hỏi lại cửa hàng các giao
dịch của tài khoản: món cửa hàng còn giữ thành sở hữu, món mua ở phiên trước mà cửa hàng
không còn giữ (hoàn tiền, hết hạn) thôi sở hữu.

Event của `IapSdk`, gọi trên thread của Unity. Một handler ném lỗi chỉ được log, các
handler khác vẫn chạy:

| Event | Khi nào |
|---|---|
| `Changed` | Sản phẩm hay quyền sở hữu có thể đã đổi: cửa hàng trả về sản phẩm, trả lời (hay không trả lời được) về giao dịch, một món không tiêu hao hay gói đăng ký được mua, một quyền hết. Mua món tiêu hao không báo event này; nghe `Granted` |
| `Granted` | Granter vừa cấp và lưu đồ của một `IapOrder` |
| `OwnershipChanged` | Một món không tiêu hao hay gói đăng ký thành sở hữu hoặc hết sở hữu |
| `Purchased` | Cửa hàng xác nhận một giao dịch của phiên này, mỗi giao dịch một lần, kèm giá và tiền tệ |