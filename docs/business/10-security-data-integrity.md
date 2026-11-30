# 10 — Bảo mật & Toàn vẹn dữ liệu giao dịch

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | `OrdersController.cs:16-19`, `GetOrderByIdQuery.cs:42-56`, `OrderActionCommands.cs:569-590`, `Program.cs:67-121`, `LocalFileStorageService.cs:23-51`, `UploadProductImageCommand.cs:22-38`, `ProductsController.cs:150`, `frontend/nginx.conf`, `appsettings.json:1-10`, `.gitignore:34`, `docker-compose.yml:38-40` |

Phạm vi: các biện pháp **ảnh hưởng đến nghiệp vụ giao dịch**. Không thay thế đánh giá bảo mật toàn hệ thống (Auth, OAuth… thuộc PASSDO-08/20).

## 1. Phân quyền theo đối tượng (authz / IDOR)

| Rule | Nội dung | Nhãn |
|---|---|---|
| BR-SEC-01 | Mọi thao tác/đọc trên đơn kiểm tra quan hệ với **đối tượng**: Buyer, Seller hoặc Admin của đơn; không dựa chỉ vào `[Authorize]`. Danh sách chỉ trả đơn của chính người dùng. Non-participant đọc đơn ⇒ **404** (không lộ sự tồn tại); non-participant thao tác ⇒ 403. | `[Hiện trạng]` ✓ phân quyền đủ: `[Authorize]` cấp controller, handler gọi `EnsureBuyer/EnsureSellerOrAdmin` (`OrderActionCommands.cs:571-585`), danh sách lọc theo user (`GetMySalesQuery.cs:39`); ✗ non-participant nhận **403** (`GetOrderByIdQuery.cs:47-50`) — rủi ro thấp vì id là GUID; `[Đích] [Phase P6]` |
| BR-SEC-08 | Seller chỉ thấy SĐT và địa chỉ giao đầy đủ của Buyer từ khi đơn `Preparing` trở đi (đã cam kết); trước đó chỉ thấy tỉnh/thành. Buyer chỉ thấy SĐT Seller sau T03/T02. Evidence/minh chứng chỉ hai bên + Admin. | `[Hiện trạng ✗]` luôn trả đủ liên hệ cho mọi bên tham gia (`OrderMapper.cs:114-148`, gọi với `includeSensitiveContact: true`); OQ-13; `[Đích] [Phase P6]` |
| BR-SEC-09 | Endpoint Admin (`/api/admin/*`) dùng policy `Admin` riêng; Admin thao tác thay mặt Buyer/Seller phải kèm lý do (BR-ORD-12). | `[Hiện trạng]` Admin dùng cùng endpoint, hợp lệ bằng `IsAdmin()` không lý do (`OrderActionCommands.cs:569-585`) |

Kiểm tra hồi quy IDOR (đưa vào [13](13-test-scenarios.md)): user thứ ba gọi từng endpoint của [12](12-redesign-blueprint.md) §3 với `id` đơn của người khác ⇒ 403/404, không rò dữ liệu.

## 2. Concurrency & Transaction

| Rule | Nội dung | Nhãn |
|---|---|---|
| BR-ORD-06 | `Orders.RowVersion`; xung đột ⇒ nạp lại, đánh giá lại guard một lần, vẫn xung đột ⇒ 409 `ORDER_CONCURRENT_UPDATE`. | `[Hiện trạng ✗]` `[Phase P0]` ([03](03-order-lifecycle-state-machine.md) §8) |
| BR-SEC-05 | Một transition = **một transaction**: đổi `Order.Status` + `OrderStatusHistory` + `Product` + `OrderPayment` + `Notification (outbox)` + audit. Không `SaveChanges` thứ hai cho cùng action. | `[Hiện trạng ✗]` handler lưu đơn rồi `NotifyAsync` tự `SaveChanges` thứ hai (`OrderActionCommands.cs:461-467`, `NotificationService.cs:40-41`) ⇒ có thể đã đổi trạng thái nhưng trả 500 vì thông báo lỗi |
| BR-PRD-07 | Unique index lọc chặn hai đơn active/sản phẩm (đua tạo đơn). | `[Hiện trạng ✓]` cho 5 trạng thái đầu; mở rộng ở P1 |
| BR-ORD-13 | `OrderCode` duy nhất, sinh an toàn song song, khó đoán tuần tự. | `[Hiện trạng ✗]` `DH` + số ngẫu nhiên 1–999999 (`OrderHelpers.cs:146-150`), kiểm tra tồn tại bằng truy vấn trước khi chèn (`CreateOrderCommand.cs:157-161`) ⇒ đua → vi phạm `OrderCode` unique ⇒ 500; không gian 10⁶ nhỏ. `[Đích]` sinh từ sequence DB + checksum, hoặc ngày + chuỗi ngẫu nhiên 8 ký tự, bắt lỗi unique và thử lại |
| BR-SEC-10 | Tiền dùng `decimal(18,2)`; không tính tiền ở client; mọi số liệu `GrandTotal/ShippingFee` do server tính. | `[Hiện trạng ✓]` `OrderConfiguration.cs:15-18`, `CreateOrderCommand.cs:140-147` |
| BR-SEC-11 | Xoá mềm (`IsDeleted`) + query filter; dữ liệu giao dịch (Order, History, Payment, Evidence, AuditLog) **không xoá cứng**. | `[Hiện trạng ✓]` `OrderConfiguration.cs:69`; `[Đích]` giữ cho entity mới |

## 3. Idempotency & chống lặp

Xem [03](03-order-lifecycle-state-machine.md) §7 (BR-ORD-07). Bổ sung: webhook hãng idempotent theo `(Provider, ExternalEventId)` ([05](05-shipping-delivery.md) §3); job idempotent (BR-TMO-02).

## 4. Tệp tải lên (minh chứng, evidence)

`[Hiện trạng ✗]` và rủi ro quan trọng:
- Chỉ validate `Content-Type` do **client khai báo** (`UploadProductImageCommand.cs:22-38`); phần mở rộng lưu lại là phần mở rộng **do client đặt** trong tên tệp (`LocalFileStorageService.cs:36-37`). Tệp `x.html`/`x.svg` gửi kèm `Content-Type: image/png` vẫn được lưu và phục vụ qua `UseStaticFiles` với MIME theo phần mở rộng (`Program.cs:105-109`).
- Thư mục `uploads` được nginx proxy ra **cùng origin với ứng dụng** (`frontend/nginx.conf` `location /uploads/`) ⇒ HTML/SVG chứa script có thể chạy trong origin của web (XSS lưu trữ), đánh cắp token nếu token lưu ở trình duyệt (GAP-21; nơi lưu token ở FE: Chưa xác minh, kiểm `frontend/src/utils/api.ts`).
- Mọi tệp ở `/uploads` **công khai** theo URL; không có kiểm soát truy cập. Chấp nhận được cho ảnh sản phẩm, **không** chấp nhận cho minh chứng thanh toán/khiếu nại (chứa số tài khoản, thông tin cá nhân).
- Minh chứng thanh toán là chuỗi URL tuỳ ý (BR-PAY-03 ✗): có thể trỏ ra trang ngoài (theo dõi IP của Seller/Admin khi xem, hoặc nội dung độc hại).

`[Đích] [Phase P1]` — thực thể `Attachment(Id, OrderId, UploaderId, Kind, ContentType, SizeBytes, StoragePath, Sha256, CreatedAt)`:

| Rule | Nội dung |
|---|---|
| BR-SEC-03 | Upload qua endpoint riêng `POST /api/orders/{id}/attachments?kind=` (multipart). Kiểm tra: (1) danh sách cho phép MIME **và** kiểm **magic bytes**; (2) tạo lại phần mở rộng từ MIME đã xác minh, bỏ tên gốc; (3) giới hạn dung lượng (`ProofMaxSizeMB`, `EvidenceMaxSizeMB`, `EvidenceMaxVideoSizeMB`) và số tệp (`EvidenceMaxFiles`); (4) tên lưu là GUID; (5) quét/chuẩn hoá ảnh (loại EXIF vị trí) nếu có thể. |
| BR-SEC-12 | Tệp thuộc đơn (minh chứng thanh toán, hoàn tiền, trả hàng, khiếu nại, giao thất bại) lưu **ngoài** thư mục công khai; chỉ tải qua `GET /api/attachments/{id}` sau khi kiểm quyền (Buyer/Seller/Admin của đơn); trả kèm `Content-Disposition: inline` cho ảnh, `X-Content-Type-Options: nosniff`, `Content-Security-Policy: sandbox`; không dùng URL công khai. |
| BR-SEC-13 | Phục vụ `/uploads` công khai (ảnh sản phẩm): thêm `X-Content-Type-Options: nosniff`, chặn phần mở rộng ngoài danh sách (jpg, jpeg, png, webp), ưu tiên phục vụ từ origin/domain riêng. |
| BR-PAY-03 | Minh chứng thanh toán = attachment do Buyer tải (không nhận URL ngoài). |

## 5. Giới hạn tần suất (rate limit)

| Rule | Nội dung | Nhãn |
|---|---|---|
| BR-SEC-02 | Giới hạn theo user/IP: `POST /api/auth/*` (đăng nhập, đăng ký, refresh, đổi mật khẩu), `POST /api/orders` (tạo đơn, theo user), upload (`/attachments`, ảnh sản phẩm), `POST /api/orders/{id}/*` hành động, gửi chat. Vượt ⇒ 429 `RATE_LIMITED` kèm `Retry-After`. Ngưỡng cụ thể là cấu hình vận hành (không thuộc OrderPolicy). | `[Hiện trạng ✗]` không có `AddRateLimiter` (`Program.cs`), nginx không có `limit_req` (`frontend/nginx.conf`); chỉ có `client_max_body_size 12m` |

## 6. Audit log

| Rule | Nội dung | Nhãn |
|---|---|---|
| BR-SEC-04 | `AuditLog(Id, At, ActorUserId, ActorType, Action, EntityType, EntityId, Before, After, Reason, Ip, UserAgent, CorrelationId)` **append-only**. Ghi: mọi transition (liên kết `OrderStatusHistory.Seq`), mọi hành động Admin (resolve dispute, ẩn review, force/thay mặt), đổi cấu hình `OrderPolicy`, xem minh chứng bởi Admin, đăng nhập thất bại lặp. | `[Hiện trạng ✗]` chưa có `AuditLog` (`docs/issues/passdo-current-status.md`); `OrderStatusHistory` chỉ ghi `ChangedByRole` |
| BR-ORD-12 | Admin thao tác thay Buyer/Seller bắt buộc `reasonNote`; history `ActorType = Admin`; audit đủ. | `[Hiện trạng ✗]` `[Phase P5]` |

## 7. Bí mật & cấu hình

| Rule | Nội dung | Nhãn |
|---|---|---|
| BR-SEC-06 | Không commit bí mật; môi trường production **bắt buộc** ghi đè `Jwt:Key`, chuỗi kết nối, `Google:ClientId`; ứng dụng từ chối khởi động nếu `Jwt:Key` còn là giá trị mẫu. | `[Hiện trạng]` `appsettings.json` chứa `Jwt:Key = "replace-with-a-long-secure-key-at-least-32-chars"` và chuỗi kết nối máy cục bộ (`appsettings.json:3,6`); Docker lấy `Jwt__Key` từ `${JWT_KEY}` (`docker-compose.yml:38`); tệp `client_secret_*.json` ở gốc repo bị `.gitignore` (`.gitignore:34`) nhưng đang nằm trên đĩa; production có override hay không: Chưa xác minh (`.env`, VPS — `docs/DEPLOY_VPS.md`) |
| BR-SEC-07 | Số tài khoản ngân hàng che khi người xem không phải bên tham gia. | `[Hiện trạng ✓]` `OrderMapper.MaskAccountNumber`, `GetOrderByIdQuery.cs:52-56` |
| BR-SEC-14 | Header bảo mật ở nginx/API: `X-Content-Type-Options`, `X-Frame-Options`/`frame-ancestors`, `Referrer-Policy`, HSTS (khi HTTPS). Swagger tắt ở production (`Swagger:Enabled=false`) — nginx hiện vẫn proxy `/swagger/` (`nginx.conf`). | `[Hiện trạng ✗]` `[Phase P6]` |

## 8. Logging & dữ liệu nhạy cảm

- Không log số tài khoản đầy đủ, SĐT, nội dung minh chứng; log mã đơn + id.
- `[Hiện trạng]` `ExceptionHandlingMiddleware` chỉ lộ `exception.Message` ở Development (`:60-66`) ✓.
- Gắn `CorrelationId` cho mỗi request để truy vết transition ↔ audit ↔ thông báo.
