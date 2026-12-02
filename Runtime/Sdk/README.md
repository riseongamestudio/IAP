[← README chính](../../README.md)

## Luồng của pack

1. Sau khi scene đầu tải xong (sau `Awake` và `OnEnable` của scene): kết nối cửa hàng.
   SDK chỉ thử lại lỗi kết nối có `IsRetryable`, với thời gian chờ tăng dần
   (`ExponentialBackOffRetryPolicy` của Unity IAP). Lỗi terminal được log; pack
   không bảo đảm tự kết nối lại sau lỗi đó.
2. Lấy sản phẩm; SDK thử lại lỗi có `IsRetryable` theo backoff, còn lỗi terminal
   được báo qua callback thất bại. Lấy giao dịch của tài khoản sau khi có
   sản phẩm, và một lần sớm hơn, ngay khi lần lấy sản phẩm đầu tiên thất bại: món không
   tiêu hao và gói đăng ký cửa hàng giữ thành sở hữu (`OwnershipChanged` báo). Có câu trả
   lời về giao dịch, kể cả câu trả lời là lỗi, thì `IapSdk.IsReady` thành `true`,
   `IapSdk.WaitUntilReadyAsync` trả về, `IapSdk.Changed` báo. Sản phẩm có thể tới trước
   hoặc sau câu trả lời về giao dịch; khi sản phẩm tới sau thì `Changed` báo lần nữa, nên
   code đọc `IapSdk.Product(...)` cập nhật lại theo `Changed`. Giao dịch chưa xác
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
   `AnalyticsSdk.LogPurchase`; bỏ tick thì game tự gọi `LogPurchase`.


Dev Android dùng Google Play Key dạng RSA SubjectPublicKeyInfo DER/base64. Trang và
build check parse đủ cấu trúc RSA; key bị cắt, sai thuật toán, modulus hoặc exponent
không hợp lệ phải được sửa tại field trước build.

Với cửa hàng Google Play thật, pack chỉ cấp hàng/ghi ownership nếu receipt có chữ ký
hợp lệ và khớp bundle, product ID cửa hàng, purchase token, trạng thái đã mua và
quantity dương của cart. Quantity đọc từ JSON đã ký; khi không có field quantity,
Google dùng một đơn vị. Cart nhiều dòng hoặc quantity không khớp bị từ chối.
Receipt đã ký vẫn không phải câu trả lời trực tuyến về refund/revocation hiện tại;
game đọc ownership theo luồng fetch/Restore của cửa hàng.

Dev chỉ build cho Android, iOS, Windows/macOS/Linux standalone và WebGL. Editor luôn
thử bằng fake store; standalone/WebGL dùng fake store khi Unity không có store gốc.

## Khi có lỗi

| Trường hợp | Pack làm gì |
|---|---|
| Không kết nối được cửa hàng lúc mở game | SDK thử lại lỗi có `IsRetryable` theo backoff. Lỗi terminal được log, không có bảo đảm tự phục hồi. Khi chưa có câu trả lời về giao dịch, sản phẩm trả `Available = false`, `Owns` trả `false`, `IsReady` giữ `false` và `WaitUntilReadyAsync` tiếp tục chờ. Dev giữ gate readiness, đọc lỗi Console/SDK và sửa cấu hình hoặc nguyên nhân kết nối; game cập nhật ownership khi cửa hàng trả giao dịch |
| Kết nối được nhưng không có mạng | Sản phẩm trả `Available = false`; SDK thử lại lỗi lấy sản phẩm có `IsRetryable` theo backoff; giao dịch vẫn được lấy từ bản sao trên máy, nên `Owns` và `IsReady` có câu trả lời. Máy iOS dưới 15 (StoreKit 1) chỉ trả giao dịch của sản phẩm đã có, nên ở đó `Owns` chờ tới khi có sản phẩm |
| Cửa hàng không trả giao dịch của tài khoản | Log cảnh báo; `Owns` giữ như trước (`false` lúc mở game), `IsReady` vẫn thành `true`, `Changed` báo. Chưa có sản phẩm thì pack lấy lại cùng lần thử lấy sản phẩm sau; có rồi thì tự lấy lại sau 5 giây, chờ gấp đôi mỗi lần, tối đa một phút, tới khi được |
| Cửa hàng không trả về một số sản phẩm | Log lỗi kèm mã, các sản phẩm khác vẫn bán |
| Chữ ký hoặc nội dung receipt Google Play không khớp | Log lỗi, không cấp, không xác nhận; Google Play tự hoàn tiền sau ba ngày |
| Sản phẩm Consumable không có granter | Log lỗi, không xác nhận; giao dịch quay lại ở lần mở sau |
| Giao dịch của sản phẩm mà cửa hàng không trả về, như sản phẩm đã xóa khỏi danh sách | Log lỗi kèm mã giao dịch khi lấy giao dịch sau khi có sản phẩm, không xác nhận; giao dịch chờ tới khi sản phẩm có lại trong danh sách và trên cửa hàng |
| Granter ném lỗi khi cấp | Log exception, không ghi mã, không xác nhận; giao dịch quay lại ở lần mở sau |
| Cửa hàng không nhận xác nhận | Log cảnh báo; giao dịch quay lại ở lần mở sau, mã trong PlayerPrefs chặn cấp lần hai |
| Hoàn tiền một món không tiêu hao, gói đăng ký hết hạn | Món đang sở hữu trong phiên thì `Owns` thành `false`, `OwnershipChanged` và `Changed` báo: hoàn tiền App Store ngay khi thu hồi, kể cả món mua trong phiên; còn lại ở `RestoreAsync`, với món mua ở phiên trước. Mở lại game thì món không thành sở hữu: `Owns` là `false`, `OwnershipChanged` không báo món đó (`Changed` báo như mọi lần cửa hàng trả lời về giao dịch) |