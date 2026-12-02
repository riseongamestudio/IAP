[← README chính](../../README.md)

## Cài đặt của project

Dev mở bằng menu **RiseOn > IAP**, hoặc Edit > Project Settings > RiseOn > IAP. Trang
này lưu vào `Assets/RiseOn/Resources/RiseOnIapSettings.asset` và
`Assets/RiseOn/IAP/Products.RiseOnIapGenerator.additionalfile` (file generator đọc để
sinh `IapProductId`). Inspector của asset chỉ có nút mở trang này.

| Mục | Ý nghĩa |
|---|---|
| Stores: Apple Prefix | Ghép trước mọi mã trên App Store, nơi mã sản phẩm không trùng giữa các app của một team. Trống khi mã App Store giống danh sách |
| Stores: Google Play Key | Play Console > Monetize with Play > Monetization setup > Licensing, chuỗi base64. Pack dùng nó kiểm chữ ký mọi giao dịch Google Play; App Store tự kiểm trên máy (StoreKit 2) |
| Stores: Fake Store | Build mua từ fake store của pack (xem [Fake store](../FakeStore/README.md)): không trừ tiền, không kiểm biên lai, để thử trước khi sản phẩm có trên cửa hàng. Editor luôn dùng fake store, ô tick hay không |
| Products | Mỗi sản phẩm một dòng: ở cột nhãn là mã sản phẩm như trên Play Console (rê chuột lên ô để xem tên trong `IapProductId`), ở cột giá trị là loại: Consumable, Non-Consumable, Subscription. Mũi tên đầu dòng mở ra dưới dòng: **Granter** (chỉ Consumable), chọn lớp cài `IIapGranter` (xem [Viết granter](../Purchases/README.md#viết-granter)), field của nó ngay dưới; rồi dòng **Fake Store** có mũi tên riêng, mở ra **Title**, **Price** (đô la Mỹ), **Description** mà fake store trả về, Title trống thì lấy mã. Cửa hàng thật trả dữ liệu của nó, không đọc các ô này. Đổi loại khỏi Consumable thì granter đã chọn vẫn giữ trong asset nhưng pack bỏ qua, đổi lại thì nó quay lại. Nút **+** trên thanh thêm sản phẩm (giá fake store 0.99), **×** xóa sản phẩm, kéo tay nắm để đổi thứ tự |

Sửa trên trang ghi thẳng vào asset; Ctrl+Z hoàn tác như mọi chỗ khác của Unity. Ghi
file sản phẩm thì Unity compile lại, nên khi danh sách khác file, trang báo vàng kèm
hai nút:

- **Apply**: ghi catalog và cấp số cho sản phẩm chưa có số; dev tự sửa các tên enum
  trong script nếu chọn thao tác này sau khi đổi tên sản phẩm.
- **Preview Refactor**: dev xem danh sách member và đường dẫn script sẽ được sửa;
  bước này chưa ghi script. Pack tìm đúng symbol `IapProductId`, gồm alias, `using
  static` và XML cref; chuỗi, comment và type cùng tên được giữ.
- **Refactor and Apply**: dev áp dụng danh sách đã xem, rồi ghi catalog trong cùng
  một lần refresh. Nếu script hoặc catalog đổi sau preview, dev phải preview lại.
- **Revert**: dev đưa danh sách về lần cuối trang thấy nó khớp file; Ctrl+Z lấy lại
  được. Nút mờ nếu máy chưa có bản lưu trong `Library/`, hoặc file đổi qua pull/merge.

Rời trang lúc còn báo vàng thì dev chọn **Apply** hoặc **Discard**; nếu không có bản
Revert thì chọn **Apply** hoặc **Later**. Apply khi rời trang chỉ ghi catalog. Dev cần
refactor script thì quay lại trang, chọn Preview Refactor trước khi Apply. Recompile
vì việc khác giữ catalog ở trạng thái chờ.

Dev nhận catalog qua pull/merge/import sẽ thấy cảnh báo pending và mở trang để chọn
thao tác. Import giữ nguyên script, file sản phẩm và số serialize trong asset.

File sản phẩm có dòng đọc không được, thường do conflict khi merge, thì compile báo lỗi
`RISEONIAP002`: mở trang Project Settings > RiseOn > IAP, bấm **Apply** để ghi lại.

Trang báo đỏ (lỗi gắn với một dòng có nút **Edit** đưa tới dòng đó) và build dừng khi:

| Trường hợp | Nền tảng |
|---|---|
| Asset nằm ngoài thư mục Resources; nút **Move it** chuyển vào | Mọi nền tảng |
| Sản phẩm Consumable chưa có granter, hoặc granter nằm trong assembly chỉ cho Editor (Play mode chạy được, bản build không có) | Mọi nền tảng |
| Mã sản phẩm trống, trùng, hoặc sai luật Google Play: 1 đến 40 ký tự chữ thường, số, `_`, `.`, bắt đầu bằng chữ hoặc số, không dùng `android.test` | Mọi nền tảng |
| Hai mã thành cùng một tên trong `IapProductId` | Mọi nền tảng |
| Hai sản phẩm cùng số (hai nhánh merge trúng cùng số ngẫu nhiên). Dev xóa sản phẩm mà field enum đã lưu không trỏ tới rồi thêm lại để có số mới | Mọi nền tảng |
| File sản phẩm chưa theo asset: trang còn mở, đã chọn Later, hoặc Unity tắt trước khi ghi. Bấm **Apply** hoặc **Revert**; trên trang lỗi này chỉ báo vàng | Mọi nền tảng |
| Apple Prefix có ký tự ngoài chữ, số, `_`, `.`, `-`, hoặc prefix cộng mã dài quá 100 ký tự | iOS |
| Google Play Key trống hoặc không phải khóa base64 của Play Console (khi Fake Store tắt và có sản phẩm) | Android |

Trang báo vàng, build chỉ log cảnh báo, khi:

| Trường hợp | Dev làm gì |
|---|---|
| Fake Store bật | Tắt trước khi phát hành (nút **Turn off** trên hộp báo). Build thử trước khi sản phẩm có trên cửa hàng cần fake store, nên build không dừng |