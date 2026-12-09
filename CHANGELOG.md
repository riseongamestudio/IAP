# Lịch sử thay đổi

Mọi thay đổi đáng kể của `com.riseon.iap` được ghi ở đây. Định dạng theo
[Keep a Changelog](https://keepachangelog.com/vi/1.1.0/), đánh số theo
[Semantic Versioning](https://semver.org/lang/vi/).

## [Unreleased]

## [6.0.1] - 2026-12-09

- Dev dùng theme control chung của Utils cho toàn bộ control con trong view giả lập, kể cả thanh cuộn khi nội dung tràn.

## [6.0.0] - 2026-12-08


### Thay đổi

- Dev cấu hình lịch boot theo profile của Bootstrapper 4.0.0; pack khai mặc định qua `CreateDefaults()` và giữ cấu hình nghiệp vụ riêng.
- Consumer nhận lỗi rõ khi chờ trước kích hoạt hoặc khi profile tắt step; dependency RiseOn khớp các version đã kiểm trong sandbox local.

## [5.1.1] - 2026-12-08

### Sửa

- Người bảo trì kiểm fade theo từng delta thời gian thực và lưu frame trace; test bước thời gian xác nhận cả hai nửa fade cùng frame dài vượt toàn bộ chuyển trang.

- Người bảo trì chạy fake-store tests trong consumer nhiều pack giữ Canvas/EventSystem đã có của game; fixture chỉ dọn object do nó tạo.

- Người bảo trì dùng Utils 6.0.0 cho helper test và điều phối rename dùng chung; không còn bản sao FileGuard hoặc compiler runner trong pack.

## [5.1.0] - 2026-12-08

### Thêm

- Tester Fake Store nghe clip tự tổng hợp theo kiểu App Store/Google Play và nhận haptic hệ thống success/error đúng frame trang kết quả bắt đầu hiện; huỷ/pending và callback giao dịch muộn không phát nhầm kết quả.
- Tester Android/iOS dùng feedback native độc lập Audio/Vibration và volume/mute/pause của game, tuân theo silent/ringer và touch feedback hệ thống. Bảng nạp sẵn âm/generator trước lần bấm đầu; Editor dùng AudioSource riêng, bỏ qua listener volume/pause, không rung. Không thêm toggle hay dependency pack; dev nhận module Unity Audio/Android JNI cùng package.

## [5.0.1] - 2026-12-07

### Thay đổi

- Developer cài Bootstrapper 3.0.1 và Utils 5.1.3 theo bảng README; Utils 5.1.3 chạy phân tích CodeRename của nút Apply trong thời hạn.
- Developer có Boot Failed kèm Retry thấy lỗi kết nối đúng một lần; người gọi `WaitUntilReadyAsync` vẫn nhận exception.

## [5.0.0] - 2026-12-06

- Dev tắt domain reload vẫn giữ phiên IAP mới độc lập khi Connect của phiên cũ trả callback sau reset; attempt cũ trả Canceled và không sửa listener/readiness của phiên mới.
- Dev nhận Boot Failed giữ Message của SDK khi Connect hoàn tất sau callback thất bại terminal; Retry thực sự kết nối lại, lỗi retryable vẫn theo backoff của Unity IAP.
- Dev đọc Product trong Changed, hoặc Product/Owns ngay khi IsReady/waiter hoàn tất, kể cả fetch đồng bộ; trạng thái API được chốt trong callback Connected trước fetch, Boot vẫn chỉ chờ kết nối.
- Dev vẫn Revert/Discard catalog có tên trùng, rỗng hoặc sai định dạng; Apply/refactor bị chặn riêng khi validation lỗi. Rời trang cho Discard/Keep, khôi phục snapshot độc lập mà không sửa scripts/store settings.

- Dev dùng `IapSdk.Boot` (Background) thay AfterSceneLoad; step chỉ chờ Connect, game chờ catalog trước mua/restore. Desktop/WebGL trả NotApplicable/Unsupported và không chạy SDK.
- Dev build desktop/WebGL mà không cấu hình mobile; mỗi pack ghi một lỗi tại khởi tạo, không chặn prebuild và không gọi SDK native.
- Dev tạo settings bằng nút tại `Assets/RiseOn/IAP/Resources/`; dev tự chuyển asset cũ từ `Assets/RiseOn/Resources/` bằng Project window, giữ `.meta`. Mở trang không tạo hoặc di chuyển asset.
- Dev bấm Apply product names chỉ ghi tên/catalog; Preview xem usages và Refactor sửa source riêng. Revert product edits chỉ khôi phục authoring chưa Apply; rời trang có hộp Apply/Discard nói đúng phạm vi. Dev chuyển additionalfile cũ vào `Assets/RiseOn/IAP/Generated/` trước khi Apply để không có hai catalog; tool không tự chuyển.
- Dev Revert nhiều lần nhận snapshot product/granter độc lập; sửa granter sau Revert không làm đổi baseline và Revert không thay store settings.
- Tester kiểm selected/close/success/decline/pending bằng icon vector cân tâm trên cả hai store và light/dark; caption tách riêng, semantics/focus/animation giữ nguyên.
- Dev cài `com.riseon.utils` tối thiểu 5.1.1, `com.riseon.bootstrapper` tối thiểu 3.0.0.


## [4.1.2] - 2026-12-05

### Đổi

- Người bảo trì đọc điều hướng focus Fake Store ngay trong overload `Show` sở hữu các callback; bộ lọc dùng `is not` với enum. Tester giữ thứ tự focus, phím Tab/navigation và các guard khi chuyển trang hoặc hiển thị kết quả.

## [4.1.1] - 2026-12-05

### Đổi

- Dev cài Utils Core 4.1.0 từ registry RiseOn; API mua hàng và dữ liệu catalog giữ nguyên.

## [4.1.0] - 2026-12-05

### Sửa

- Dev import package vào project mới tải đúng theme Fake Store từ Resources; metadata thư mục giữ GUID và có newline cuối YAML.
- Tester chuyển trang mua hàng/phương thức thanh toán/kết quả bằng fade unscaled; panel và host giữ nguyên, chặn Submit trong chuyển tiếp.
- Dev đọc bảng yêu cầu UI Toolkit qua module com.unity.modules.uielements; API mua hàng và dữ liệu catalog giữ nguyên.


## [4.0.2] - 2026-12-05

### Đổi

- Tester dùng Fake Store qua UI Toolkit/UIDocument; pack không tạo hay sửa EventSystem.
  Bảng giữ lựa chọn thẻ, kết quả mua/hủy/từ chối/hoãn, thời gian chờ và callback khi bắt
  đầu đóng. Sheet thật của store, receipt, ownership và granter giữ nguyên.
- Dev sửa **Fake Store Order** tại Project Settings > RiseOn > IAP > Stores;
  mặc định `32000` đặt trên PanelSettings, theo dải giả lập native của dự án.
- Tester đổi light/dark khi bảng đang mở: màu cập nhật theo Editor skin hoặc
  Android uiMode/iOS appearance, giữ thẻ và trạng thái kết quả.
- Dev dùng module UI Toolkit tích hợp của Unity; assembly IAP không tham chiếu trực tiếp
  uGUI hay Input System. Unity IAP vẫn quản lý dependency của SDK.

### Nâng cấp

- Dev giữ nguyên catalog và lời gọi IapSdk/IIapGranter; không cần chuyển dữ liệu hay sửa API.
  Nếu game có EventSystem uGUI, dev chọn input module/actions phù hợp với Active Input
  Handling. Game tự gate raw gameplay input khi mở mua hàng. Tester dùng UITK khi viết
  automation cho Fake Store thay vì tìm Canvas/Button uGUI.
- Dev muốn đổi lớp hiển thị sửa Fake Store Order; asset cũ nhận mặc định `32000`.
  Fake Store là simulation nên không có View Prefab; sheet store thật theo SDK/OS.

## [4.0.1] - 2026-12-04

### Sửa

- Tester dùng fake store nhận bảng thanh toán ở sorting order 32000 trong dải giả lập
  native/OS. Dev đặt UI game trong dải 0–9999 để bảng thanh toán hiển thị phía trên.

### Đổi

- Dev nâng dependency Utils Core tối thiểu lên 4.0.2; project thử dùng source local
  trỏ `file:` tới Utils Core local. API IAP và dữ liệu catalog giữ nguyên.

## [4.0.0] - 2026-12-03

### Sửa

- Người bảo trì dùng cùng revision tooling cho launcher, lint và release; validator kiểm meta/GUID ở gốc plugin `.androidlib`.

### Đồng bộ chung

- Người bảo trì dùng launcher, checklist và workflow lint/release cùng revision UPM có kiểm SHA/digest. Dev chạy `python tools/riseon.py check` theo CONTRIBUTING; repo nguồn giữ tooling ngoài archive package.

- Người dùng tra repository nguồn từ metadata package và cài đúng version của manifest trong ví dụ README. Người bảo trì kiểm bytes C# trong worktree, Git blob và archive trước khi phát hành; version giữ nguyên tới bước phát hành.

### Đổi

- Game nhận bootstrap IAP ở `AfterSceneLoad`, sau `Awake`/`OnEnable` của scene đầu.
  Dev đăng ký event/chờ readiness từ `Awake`; chỉ mua khi sản phẩm Available.
- Thu API `IapProduct.Value/Currency/Description`, `IapOrder.Type/TransactionId`
  và `IapPurchase.TransactionId` vào nội bộ hoặc bỏ dữ liệu không dùng. Dev lấy
  revenue qua `IapSdk.Purchased` (`IapPurchase.Value/Currency/OrderId`); granter
  tiếp tục dùng `Product`, `ProductId`, `Quantity`, `Requested`.
- Pack cần Utils Core tối thiểu **3.0.0**. Dev dùng source local trỏ Utils local
  qua `file:` trong project thử cho tới khi dependency được phát hành.
- Dev chủ động Preview Refactor để xem allowlist script, rồi Refactor and Apply
  trước khi sinh enum mới. Apply chỉ ghi catalog; import chỉ báo pending, giữ
  nguyên script và số serialize. Refactor dùng symbol qua API Utils mới.
- Dev đọc hướng dẫn chi tiết trong Catalog, Purchases, Sdk và FakeStore; các file
  runtime chuyển theo khái niệm, giữ GUID và field key serialize.

### Sửa

- Fake sheet chuyển EventSystem tự tạo cho sheet kế tiếp trước khi sheet cũ bị hủy,
  giữ input khi mua liên tiếp và giải phóng input owner khi sheet cuối đóng.
- Trang và build check parse đủ RSA/SPKI thay vì chỉ byte đầu; `MA==` bị chặn.
- Google Play receipt chỉ được cấp/ghi ownership khi dữ liệu đã ký khớp product,
  purchase token, trạng thái đã mua, bundle và quantity dương của cart.
- Dev Alt+click mũi tên hoặc tiêu đề product/Fake Store để gập/mở mọi property con.
- XML `PurchaseAsync` và `IapResult.Purchased` mô tả đúng thời điểm đã gửi xác nhận;
  chỉ event Purchased theo callback xác nhận của cửa hàng.
- Editor dùng internal field và nameof cho serialized paths/callback; const
  PascalCase, XML từng ý và comment mẫu tiếng Anh.
- Helper riêng của một owner trong runtime, drawer và generator nằm trong hàm
  sử dụng, nhận context tường minh; DLL generator được build từ source tương ứng.
- Editor biên dịch nhánh Android của giao diện fake store; lựa chọn input module
  giữ compile guard cho dependency tùy chọn, comment dùng chính tả Mỹ.
- Dev giữ gate readiness khi lỗi kết nối, đọc Console/SDK để sửa nguyên nhân;
  hướng dẫn phân biệt lỗi retryable theo backoff và lỗi terminal được log.

## [3.0.0] - 2026-11-26

### Đổi

- Không còn lớp manager: `IapManagerBase` bị bỏ, cùng mục Manager của trang settings,
  `IapSdk.GetManager<T>()` và `Ins` của lớp manager. Mỗi sản phẩm Consumable có ô
  **Granter** trên trang: một lớp `[Serializable]` của game cài `IIapGranter`, hàm
  `GrantAsync(IapOrder order)` cộng đồ và lưu xong rồi mới trả về, tự chờ save của game.
  Hàm là `protected internal`, nên lớp cài nó kiểu explicit
  (`UniTask IIapGranter.GrantAsync(IapOrder order)`). Thiếu granter, hoặc granter nằm
  trong assembly chỉ cho Editor, thì trang báo đỏ và build dừng.
- Pack tự giữ mã giao dịch đã cấp trong PlayerPrefs, tới khi cửa hàng xác nhận, để giao
  dịch cửa hàng trả lại không được cấp hai lần; save của game không còn lưu mã giao dịch.
- Món không tiêu hao và gói đăng ký không còn đi qua bước cấp: pack xác nhận, cửa hàng
  giữ quyền sở hữu. Game đọc `IapSdk.Owns` và nghe event mới `IapSdk.OwnershipChanged`
  (mua, Restore, lần cửa hàng trả lời lúc mở game, hoàn tiền, hết hạn), thay vì lưu
  quyền vào save.
- Game gọi thẳng `IapSdk.PurchaseAsync`, `IapSdk.Product`, `IapSdk.Owns`,
  `IapSdk.IsPurchasing`, `IapSdk.RestoreAsync` và nghe event của `IapSdk`.
- Hook `OnGranted` thành event `IapSdk.Granted`, chỉ cho món tiêu hao. Các hook
  `OnAttached`, `OnChanged`, `OnPurchased` và event `Changed`, `Purchased` trên manager bị
  bỏ; nghe `IapSdk.Changed`, `IapSdk.Purchased`.
- Bỏ `placement`: `PurchaseAsync` chỉ nhận sản phẩm, `IapOrder` không còn `Placement`.
- Trang settings: mỗi sản phẩm của mục Products là một dòng, mã ở cột nhãn (không còn
  nhãn **Id**), loại ở cột giá trị. Mũi tên đầu dòng mở ra dưới dòng ô **Granter** của
  sản phẩm Consumable cùng field của granter, rồi dòng **Fake Store** có mũi tên riêng,
  mở ra Title, Price, Description mà fake store trả về. Dữ liệu trong asset giữ nguyên.
- `IapSdk.IsReady` thành `true` khi cửa hàng trả lời về giao dịch của tài khoản. Có mạng
  thì lúc đó sản phẩm đã có, như trước; khi lấy sản phẩm thất bại thì giao dịch được lấy
  sớm (xem Sửa), nên `IsReady` có thể thành `true` trước khi có sản phẩm. Code đọc
  `IapSdk.Product(...)` sau `WaitUntilReadyAsync` thì cập nhật lại khi `IapSdk.Changed`
  báo.
- Bảng thanh toán của fake store vẽ như bảng thanh toán test của cửa hàng: kiểu App Store
  trên iOS và trong Editor khi build đang chọn là iOS, kiểu Google Play ở mọi chỗ khác,
  theo chế độ tối của máy trên Android và iOS (trong Editor theo giao diện của Editor);
  bảng Google Play có Default Icon của game trong Editor, chữ cái đầu tên game trong
  build. Kết quả mua chọn như trên cửa hàng test thật: Google Play qua bốn thẻ test ở
  trang Payment methods; App Store qua **Buy**, thêm dải **Fake Store** (Decline, Ask to
  Buy). Nút **Cancel** và **Buy for …** bỏ: hủy bằng chạm ra ngoài bảng hoặc nút X (App
  Store; Google Play khi màn hình nằm ngang). Nút **Deferred (Ask to Buy)** cũ trả
  `Deferred` rồi không bao giờ xong; giờ giao dịch hoãn được duyệt hay từ chối 8 giây sau,
  để thử luồng giao dịch tới ngoài `PurchaseAsync`. Trong lúc chờ, mua lại đúng món đó trả
  `Failed` ngay, không mở bảng.
- Phụ thuộc RiseOn lên bản phát hành cùng đợt: `com.riseon.utils` 2.0.0.

### Sửa

- Mở game khi không có mạng: Unity IAP lấy lại sản phẩm mãi mà không báo lỗi, nên giao
  dịch không bao giờ được lấy và người đã mua mất quyền sở hữu cả phiên. Giờ giao dịch
  được lấy thêm một lần ngay khi lần lấy sản phẩm đầu tiên thất bại, từ bản sao trên máy
  của cửa hàng; giao dịch chưa xác nhận trong lần đó chờ tới khi có sản phẩm.
- Lấy giao dịch của tài khoản thất bại: trước đây pack không lấy lại nữa. Giờ chưa có sản
  phẩm thì lấy lại cùng lần thử lấy sản phẩm sau; có rồi thì tự lấy lại sau 5 giây, chờ
  gấp đôi mỗi lần, tối đa một phút. `IapSdk.Changed` cũng báo khi lần lấy thất bại.
- Giao dịch của sản phẩm mà cửa hàng không trả về (như sản phẩm đã xóa khỏi danh sách)
  trước đây nằm im không log; giờ pack log lỗi kèm mã giao dịch ở lần lấy giao dịch sau
  khi có sản phẩm.

### Nâng cấp từ 2.0.0

1. Với mỗi sản phẩm Consumable, chuyển phần cộng đồ trong `GrantAsync` của lớp manager
   sang một lớp `[Serializable]` cài `IIapGranter` (xem README, mục Viết granter), cả
   phần chờ save load xong mà `WaitUntilCanGrantAsync` làm trước đây, rồi chọn lớp đó ở ô
   **Granter** của sản phẩm trên trang.
2. Xóa lớp manager, `IsGranted`, `ForgetAsync` và tập mã giao dịch trong save của game.
3. Món không tiêu hao, gói đăng ký: thay chỗ đọc quyền từ save bằng `IapSdk.Owns` và
   `IapSdk.OwnershipChanged`.
4. Đổi lời gọi qua manager sang `IapSdk` (`PurchaseAsync` không còn tham số `placement`),
   và handler của các hook sang event của `IapSdk`.

Giao dịch món tiêu hao mà bản 2.0.0 đã cấp nhưng cửa hàng chưa xác nhận lúc nâng cấp sẽ
được cấp thêm một lần: bản mới không đọc tập mã trong save cũ. Người chơi được thêm,
không mất.

## [2.0.0] - 2026-11-20

### Đổi

- `IapResult.Cancelled` đổi thành `Canceled`, theo chính tả Anh-Mỹ của các pack RiseOn.
  Code so kết quả mua với giá trị này thì đổi theo.
- Cần Unity 6000.3, bản đang dùng để phát triển, thay cho 6000.0 chưa từng được thử:
  `package.json` ghi `unity`, nên Package Manager không cài pack vào project Unity cũ
  hơn.
- Phụ thuộc RiseOn lên bản phát hành cùng đợt: `com.riseon.utils` 1.0.18.

## [1.0.1] - 2026-11-20

### Sửa

- Project chưa có Odin Inspector: mọi assembly của pack dùng Odin được bỏ qua, và chỉ còn một lỗi
  nói pack cần Odin; trước đó project báo thêm hàng loạt lỗi compile khó hiểu.

## [1.0.0] - 2026-11-20

Bản đầu tiên.
