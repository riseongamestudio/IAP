[← README chính](../../README.md)

## Luồng của pack

1. Dev để `IapSdk.Boot` kết nối cửa hàng qua Bootstrapper (Background mặc định).
   SDK chỉ thử lại lỗi kết nối có `IsRetryable`, với thời gian chờ tăng dần
   (`ExponentialBackOffRetryPolicy` của Unity IAP). Lỗi terminal từ callback trả Failed với nguyên văn Message của SDK trong
   exception kết nối và Retry trên Bootstrapper; task Connect hoàn tất chưa đủ để coi là thành công.
2. Lấy sản phẩm; SDK thử lại lỗi có `IsRetryable` theo backoff, còn lỗi terminal
   được báo qua callback thất bại. Lấy giao dịch của tài khoản sau khi có
   sản phẩm, và một lần sớm hơn, ngay khi lần lấy sản phẩm đầu tiên thất bại: món không
   tiêu hao và gói đăng ký cửa hàng giữ thành sở hữu (`OwnershipChanged` báo). Có câu trả
   lời về giao dịch, kể cả câu trả lời là lỗi, thì `IapSdk.IsReady` thành `true`,
   `IapSdk.WaitUntilReadyAsync` trả về, `IapSdk.Changed` báo. Sản phẩm có thể tới trước
   hoặc sau câu trả lời về giao dịch; khi sản phẩm tới sau thì `Changed` báo lần nữa, nên
   code đọc `IapSdk.Product(...)` cập nhật lại theo `Changed`. Dev có thể đọc Product
   trong callback Changed đầu tiên và đọc Product/Owns ngay khi IsReady true hoặc
   waiter hoàn tất, kể cả khi fake store trả dữ liệu đồng bộ trước task Connect. Giao dịch chưa xác
   nhận mà lần lấy sớm trả về thì chờ tới lần lấy sau khi có sản phẩm mới đi tiếp bước 3:
   chưa có sản phẩm thì Unity IAP không biết loại và giá của nó.
3. Mỗi giao dịch đã trả tiền đi qua kiểm chữ ký Google Play, rồi:
   - Món tiêu hao: mã đã có trong PlayerPrefs thì bỏ qua bước cấp; không thì granter
     `GrantAsync` → pack ghi mã → `IapSdk.Granted`. Rồi pack xác nhận với cửa hàng.
   - Món không tiêu hao, gói đăng ký: pack xác nhận, món thành sở hữu
     (`OwnershipChanged`).

   Trong một phiên, một giao dịch chỉ được xử lý một lần.
4. Cửa hàng xác nhận xong thì `IapSdk.Purchased` báo và, với món tiêu hao, pack xóa mã
   khỏi PlayerPrefs; mỗi giao dịch một lần. Có `com.riseon.analytics` và ô **Link RiseOn
   Iap** ở dòng Purchase của bảng Standard Events trên trang Analytics được tick (mặc
   định) thì doanh thu tự gửi tới các dịch vụ được tick từ đây, game không gọi
   `AnalyticsSdk.LogPurchase`; bỏ tick thì game tự gọi `LogPurchase`. Dev để bridge
   Analytics giữ doanh thu trong phiên tới khi Core và adapter có outcome; xác nhận IAP
   không chờ Consent hoặc Analytics. Dev theo dõi lỗi bridge ở bộ xử lý lỗi UniTask;
   bridge không lưu giao dịch qua phiên hoặc tự retry lời gọi đã lỗi.


Dev tắt domain reload trong Editor vẫn chờ Boot của phiên hiện tại; Connect còn chạy từ phiên đã reset trả Canceled khi SDK hoàn tất và không thay đổi catalog/readiness của phiên mới.

Dev Android dùng Google Play Key dạng RSA SubjectPublicKeyInfo DER/base64. Trang và
build check parse đủ cấu trúc RSA; key bị cắt, sai thuật toán, modulus hoặc exponent
không hợp lệ phải được sửa tại field trước build.

Với cửa hàng Google Play thật, pack chỉ cấp hàng/ghi ownership nếu receipt có chữ ký
hợp lệ và khớp bundle, product ID cửa hàng, purchase token, trạng thái đã mua và
quantity dương của cart. Quantity đọc từ JSON đã ký; khi không có field quantity,
Google dùng một đơn vị. Cart nhiều dòng hoặc quantity không khớp bị từ chối.
Receipt đã ký vẫn không phải câu trả lời trực tuyến về refund/revocation hiện tại;
game đọc ownership theo luồng fetch/Restore của cửa hàng.

Dev chạy `IapSdk.Boot` qua Bootstrapper; mặc định Background và chỉ chờ kết nối, không chờ fetch catalog. Dev chờ Boot thành công rồi chờ `WaitUntilReadyAsync` để mua/restore. Editor dùng fake store. Desktop/WebGL build được, step NotApplicable và PurchaseAsync trả Unsupported; SDK không chạy.

## Khi có lỗi

| Trường hợp | Pack làm gì |
|---|---|
| Không kết nối được cửa hàng lúc mở game | SDK thử lại lỗi IsRetryable theo backoff; lỗi terminal trả Failed giữ Message của SDK, tháo listener và không đánh dấu initialized. Retry gọi Connect lại; API trước Boot nhận lỗi rõ |
| Kết nối được nhưng không có mạng | Sản phẩm trả `Available = false`; SDK thử lại lỗi lấy sản phẩm có `IsRetryable` theo backoff; giao dịch vẫn được lấy từ bản sao trên máy, nên `Owns` và `IsReady` có câu trả lời. Máy iOS dưới 15 (StoreKit 1) chỉ trả giao dịch của sản phẩm đã có, nên ở đó `Owns` chờ tới khi có sản phẩm |
| Cửa hàng không trả giao dịch của tài khoản | Log cảnh báo; `Owns` giữ như trước (`false` lúc mở game), `IsReady` vẫn thành `true`, `Changed` báo. Chưa có sản phẩm thì pack lấy lại cùng lần thử lấy sản phẩm sau; có rồi thì tự lấy lại sau 5 giây, chờ gấp đôi mỗi lần, tối đa một phút, tới khi được |
| Cửa hàng không trả về một số sản phẩm | Log lỗi kèm mã, các sản phẩm khác vẫn bán |
| Chữ ký hoặc nội dung receipt Google Play không khớp | Log lỗi, không cấp, không xác nhận; Google Play tự hoàn tiền sau ba ngày |
| Sản phẩm Consumable không có granter | Log lỗi, không xác nhận; giao dịch quay lại ở lần mở sau |
| Giao dịch của sản phẩm mà cửa hàng không trả về, như sản phẩm đã xóa khỏi danh sách | Log lỗi kèm mã giao dịch khi lấy giao dịch sau khi có sản phẩm, không xác nhận; giao dịch chờ tới khi sản phẩm có lại trong danh sách và trên cửa hàng |
| Granter ném lỗi khi cấp | Log exception, không ghi mã, không xác nhận; giao dịch quay lại ở lần mở sau |
| Cửa hàng không nhận xác nhận | Log cảnh báo; giao dịch quay lại ở lần mở sau, mã trong PlayerPrefs chặn cấp lần hai |
| Hoàn tiền một món không tiêu hao, gói đăng ký hết hạn | Món đang sở hữu trong phiên thì `Owns` thành `false`, `OwnershipChanged` và `Changed` báo: hoàn tiền App Store ngay khi thu hồi, kể cả món mua trong phiên; còn lại ở `RestoreAsync`, với món mua ở phiên trước. Mở lại game thì món không thành sở hữu: `Owns` là `false`, `OwnershipChanged` không báo món đó (`Changed` báo như mọi lần cửa hàng trả lời về giao dịch) |