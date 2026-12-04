[← README chính](../../README.md)

## Fake store

Pack có fake store riêng. Nó chạy trong Editor, trên nền tảng không có cửa hàng, và trong
build bật Fake Store. Sản phẩm mang Title, Description, Price của trang cài đặt, nên
`IapSdk.Product(...)` và shop của game hiện đúng chữ và giá như sẽ thấy trên cửa hàng (giá
kiểu `$0.99`, tiền tệ USD).

Dev đặt UI game trong dải sorting order 0–9999; bảng thanh toán của fake store dùng
sorting order mặc định 32000 trong dải giả lập native/OS 30000–32767. Dev sửa
**Fake Store Order** tại **Project Settings > RiseOn > IAP > Stores** khi cần xếp
panel cùng Canvas/UITK khác. Đây là order của PanelSettings, không phải order của
sheet OS/store thật.

Mỗi lần mua, bảng thanh toán của fake store trượt lên từ đáy màn hình,
vẽ như bảng thanh toán test của cửa hàng mà build mua, bảng mà tester gặp khi mua bằng
tài khoản test: kiểu App Store trên iOS và trong Editor khi build đang chọn là iOS, kiểu
Google Play ở mọi chỗ khác. Bảng theo chế độ tối của máy trên Android và iOS, luôn sáng
trên nền tảng khác; trong Editor theo giao diện tối hay sáng của Editor. Muốn xem kiểu
App Store trong Editor thì chuyển build target sang iOS; muốn xem bảng tối hay sáng thì
đổi Editor Theme trong Preferences. Icon trên bảng Google Play là **Default Icon** trong
Player Settings khi chạy trong Editor; trong build, hoặc khi Default Icon để trống (kể
cả khi game chỉ đặt icon riêng cho Android hay iOS), là chữ cái đầu tên game.

Trên bảng Google Play, dòng phương thức thanh toán mở trang **Payment methods** với bốn
thẻ test; thẻ chọn ở đó quyết định kết quả khi bấm **1-tap buy** (gói đăng ký:
**Subscribe**):

| Thẻ | `PurchaseAsync` trả về |
|---|---|
| **Test card, always approves** (chọn sẵn mỗi lần mở bảng) | `Purchased`, sau khi granter cấp đồ (món tiêu hao) và pack xác nhận |
| **Test card, always declines** | `Failed` |
| **Slow test card, approves after a few seconds** | `Deferred`; 8 giây sau giao dịch được duyệt và đi như mọi giao dịch tới ngoài `PurchaseAsync`: granter cấp đồ rồi `IapSdk.Granted` báo (món tiêu hao), hay món thành sở hữu và `IapSdk.OwnershipChanged` báo (món không tiêu hao, gói đăng ký); game cập nhật UI theo hai event đó |
| **Slow test card, declines after a few seconds** | `Deferred`; 8 giây sau giao dịch bị từ chối, không event nào báo |

Thẻ chậm trên Google Play thật chờ vài phút; ở fake store chỉ 8 giây. Trang thật còn thẻ
**Test card, approves then charges back**; fake store không có thẻ này. Muốn thử hoàn
tiền một món không tiêu hao hay gói đăng ký thì mua bằng thẻ đó với tài khoản test trên
Google Play thật rồi mở lại game: `IapSdk.Owns` của món là `false`. `RestoreAsync` trong
phiên đã mua không gỡ món đó.

Bảng App Store: bấm **Buy** (gói đăng ký: **Subscribe**) là mua (`Purchased`). Từ chối
và Ask to Buy nằm trên dải nền tối **Fake Store:** ngay phía trên bảng:

| Nút trên dải | `PurchaseAsync` trả về |
|---|---|
| **Decline** | `Failed` |
| **Ask to Buy: yes** | `Deferred`; 8 giây sau được duyệt, như thẻ chậm được duyệt ở trên |
| **Ask to Buy: no** | `Deferred`; 8 giây sau bị từ chối, như thẻ chậm bị từ chối ở trên |

Chạm ra ngoài bảng, hay nút X (App Store luôn có; Google Play chỉ khi màn hình nằm
ngang), trả `Canceled` và bảng trượt xuống ngay. Các lựa chọn khác hiện kết quả một lúc
rồi trượt xuống. Pack nhận câu trả lời lúc bảng bắt đầu trượt xuống; với `Purchased`,
`PurchaseAsync` còn chờ granter cấp và lưu xong mới trả về. Trong 8 giây một giao dịch
hoãn chờ trả lời, mua lại đúng món đó trả `Failed` ngay, không mở bảng.

Bảng và 8 giây chờ của giao dịch hoãn tính theo thời gian thực, không theo
`Time.timeScale`, nên vẫn chạy đúng hạn khi game dừng thời gian dưới shop. Tester dùng bảng **UI Toolkit / UIDocument**: scene không có EventSystem vẫn dùng
được default event system của UITK. Dev dùng chung uGUI phải cấu hình EventSystem/module
đúng Input Handling của project; pack không thêm hay sửa EventSystem. Bảng nhận pointer,
Tab, phím điều hướng, Submit và Cancel; game tự gate raw gameplay input khi mua.
Bảng cập nhật màu khi theme nền tảng/Editor đổi lúc đang mở, giữ thẻ và kết quả đang chờ.

Dev dùng giao diện fake để kiểm thử; settings không có View Prefab cho simulation.
Người chơi thanh toán qua sheet thật của store/OS, do store quyết định giao diện.

Món không tiêu hao và gói đăng ký đã mua chỉ còn trong phiên chơi đó: mở lại game là
mất, `IapSdk.Owns` thành `false`. Restore trong cùng phiên trả lại chúng ở dạng đã xác
nhận.