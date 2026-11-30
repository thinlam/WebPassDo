# 17 — Hướng sửa Dự án & Issues theo chuẩn Business

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | Kết luận ở [16](16-audit-issues-and-project.md); backlog [12](12-redesign-blueprint.md) §6; test [13](13-test-scenarios.md) |

Tài liệu này **chỉ mô tả hướng sửa**; chưa sửa code hay `docs/issues/*`. Mọi đoạn mã bên dưới là minh hoạ ý định, không phải patch đã áp dụng.

## 1. Nguyên tắc sửa

1. **Vá lỗi gây mất tiền/hàng trước, tái cấu trúc sau.** Hotfix (§2) không cần migration, có thể phát hành độc lập.
2. **Mỗi PR gắn BR-ID và TC-ID**; Done = TC xanh, không phải "core xong".
3. **BE trước, FE sau, tương thích ngược**: thêm endpoint/field trước, FE chuyển, rồi mới gỡ cái cũ.
4. **Migration chỉ additive**; riêng đổi index (M3) có script kiểm dữ liệu trước ([12](12-redesign-blueprint.md) §2).
5. **Không sửa docs cũ trong PR nghiệp vụ**; sửa docs ở PR riêng `docs(PASSDO-38)`.

## 2. Wave 0 — Hotfix (không migration)

| # | Sửa gì | Ở đâu | Rule / GAP | Test |
|---|---|---|---|---|
| H1 | Seller gọi `confirm-delivered` ⇒ 403; chỉ Buyer/Admin (Admin kèm `note`). COD `Paid` chỉ khi Buyer/Admin xác nhận | `OrderActionCommands.cs:315-381` | BR-ORD-08, BR-SHP-02 / GAP-01 | TC-ORD-08, TC-SHP-02, TC-PAY-07 |
| H2 | Gỡ nút Seller *Giao thành công*, giữ *Báo giao thất bại* | `frontend/src/pages/OrderDetailPage.tsx:430-433` | BR-ORD-08 | TC-UX-02 |
| H3 | Sửa guard `confirm-payment` | `OrderActionCommands.cs:124` | BR-PAY-04 / GAP-02 | TC-PAY-03, TC-PAY-04 |
| H4 | Thông báo còn thiếu: `UploadPaymentProof` → báo Seller; `ConfirmPayment` → báo Buyer; `FailDelivery` dùng loại riêng thay `OrderCancelled` | `OrderActionCommands.cs:142-161,120-140,434-438`; `NotificationTypes.cs` | BR-PAY-10 / GAP-10 | TC-PAY-11, TC-NTF-01 |
| H5 | Upload ảnh: allowlist phần mở rộng (jpg, jpeg, png, webp, gif), bỏ đuôi do client; `X-Content-Type-Options: nosniff` cho `/uploads` | `LocalFileStorageService.cs:36-37`; `Program.cs:105-109`; `frontend/nginx.conf` | BR-SEC-03, BR-SEC-13 / GAP-21 | TC-SEC-03, TC-SEC-09 |
| H6 | Production từ chối khởi động nếu `Jwt:Key` là giá trị mẫu hoặc < 32 ký tự; bỏ chuỗi kết nối cục bộ khỏi `appsettings.json` | `Program.cs`; `appsettings.json:3,6` | BR-SEC-06 / GAP-18 | TC-SEC-06 |
| H7 | Rate limit tối thiểu cho `/api/auth/*` và `POST /api/orders` | `Program.cs` | BR-SEC-02 | TC-SEC-02 |

Minh hoạ H1 và H3 (ý định):

```csharp
// H3 — BR-PAY-04: tất cả điều kiện phải đúng
if (order.Status != OrderStatus.AwaitingPayment
    || order.PaymentMethod != PaymentMethod.BankTransfer
    || order.Payment?.Status != PaymentStatus.AwaitingConfirmation
    || string.IsNullOrWhiteSpace(order.Payment.ProofImageUrl))
    throw new ConflictException("Người mua chưa gửi minh chứng thanh toán.");

// H1 — BR-ORD-08: Seller không xác nhận Delivered
if (!isBuyer && !IsAdmin())
    throw new ForbiddenException("Chỉ người mua mới có thể xác nhận đã nhận hàng.");
```

Việc đi kèm bắt buộc: sửa test `ProductOrderReservationTests.cs:395` **chưa** ở Wave 0 (vì `Sold` vẫn ở `Delivered` cho đến Wave 1); thêm test mới cho H1/H3.

## 3. Wave 1 — Nền tảng (PASSDO-22, 23, 38)

| Việc | Hướng sửa | File chính |
|---|---|---|
| `OrderStateMachine` + bảng T01–T33 | Tạo lớp trong `PassDo.Application/Orders/`; mỗi handler đổi `ChangeStatus` thành `machine.Apply`; thêm enum `ReturnRequested=11, Returning=12, Disputed=13`, `PaymentStatus.RefundPending=4`; `Returned` hết terminal | `OrderActionCommands.cs`, `OrderStatusTransitions.cs`, `OrderStatus.cs`, `PaymentStatus.cs` |
| `RowVersion` + retry | `Order.RowVersion`, `IsRowVersion()`; bắt `DbUpdateConcurrencyException`; `RestoreStock` idempotent theo trạng thái | `Order.cs`, `OrderConfiguration.cs`, `OrderActionCommands.cs:545-567` |
| History mở rộng + `Idempotency-Key` | Migration M1; middleware/service idempotency | `OrderStatusHistory.cs`, `CreateOrderCommand.cs` |
| Fail-fast secret + làm mới docs | Như H6 và §6 | — |

Exit: TC-SM-01…07, TC-PRD-04 xanh; không còn gán `order.Status` ngoài máy trạng thái.

## 4. Wave 2 — Tiền, sản phẩm, tệp (PASSDO-25, 26, 27, 28)

| Việc | Hướng sửa | Chú ý dữ liệu |
|---|---|---|
| `Sold` chỉ ở `Completed` | Chuyển `product.Status = Sold` từ `ConfirmDelivered` (`:351-355`) sang `Complete` (T19) và các nhánh T20/T29/T31; sửa test `:395` | **Dữ liệu cũ**: đơn đang `Delivered` đã có sản phẩm `Sold` — giữ nguyên, gán `AutoCompleteAt` ở M4 |
| Mở rộng tập "đơn active" | `OrderStatusGroups.ActiveProcessing` thêm `Delivered, ReturnRequested, Returning, Returned, Disputed`; M3 tạo index v2 rồi drop index cũ | **Chạy script kiểm trước**: sản phẩm có > 1 đơn trong tập mới |
| `Quantity = 1` | Validator + FE bỏ ô số lượng (`CheckoutPage.tsx:183-185`, `CreateProductPage.tsx:184`, `EditProductPage.tsx:230`, `ProductDetailPage.tsx:128`) | Dữ liệu có `Quantity > 1` sẵn có: xem OQ-15 |
| Attachment + minh chứng | Endpoint upload riêng, magic bytes, lưu riêng tư, `payment-proof` nhận `attachmentId`, FE chọn tệp thay ô URL (`OrderDetailPage.tsx:358-366`) | Giữ nhận URL nội bộ trong giai đoạn chuyển tiếp |
| Hoàn tiền | PE05–PE07, `refund-proof`, `confirm-refund`, nhãn `RefundPending` (`orderStatus.ts:70-75`) | |
| Huỷ sau xác nhận | `seller-cancel` T12/T14 | |
| Mã đơn an toàn | Sequence DB + bắt trùng, thử lại | `OrderHelpers.cs:146-150` |

Exit: TC-PRD-01…06, TC-PAY-05…09, TC-ORD-06, TC-ORD-10, TC-SEC-03/04 xanh.

## 5. Wave 3–5 — Theo [12](12-redesign-blueprint.md) §4

| Wave | Issue | Điểm cần lưu ý khi sửa so với issue cũ |
|---|---|---|
| 3 (P2) | PASSDO-29, 30, 31 | Backfill hạn ở M4 để lần chạy job đầu **không huỷ hàng loạt** đơn cũ; thông báo theo ma trận N01–N33; FE hai nhãn theo góc nhìn |
| 4 (P3–P5) | PASSDO-32, 33, 34, 35 | PASSDO-21 cũ bị **thay thế**: không thêm trạng thái OrderStatus, không "hold payout", dùng `ShipmentEvent` + `IShippingProvider`; PASSDO-18 cũ bị thay bằng Return + Dispute |
| 5 (P6) | PASSDO-36, 37 | Review hai chiều double-blind; hardening phần còn lại (header, 404 cho người ngoài, PII lộ dần) |

## 6. Sửa các issue hiện có (docs)

Đề xuất thực hiện ở PR riêng `docs(PASSDO-38)`, không trộn code.

| File | Sửa |
|---|---|
| `README.md` (issues) | Đồng bộ cột "Đã làm" với từng file (03, 04 ghi Done); cập nhật ngày audit; thêm link tới `docs/business/` và backlog PASSDO-22…38; thêm cột *BR-ID* |
| `passdo-current-status.md` | Thay bảng PASSDO-04 (đã có `Completed`); cập nhật danh sách migration (thêm `20260729061211`, `20260729092731`); trỏ sang [11](11-gap-analysis-current-vs-target.md) |
| `PASSDO-02` | Thêm ghi chú: Admin thao tác thay phải có lý do + audit (BR-ORD-12) |
| `PASSDO-03` | Mở lại: ghi rõ `Sold` ở `Delivered` là sai (BR-PRD-04), index chưa gồm `Delivered…` (BR-PRD-07), `Quantity` (BR-PRD-01); trỏ PASSDO-25 |
| `PASSDO-04` | Mở lại: bỏ dòng "State machine tập trung ✅"; thêm T01–T33, `Returned` không terminal, RowVersion; trỏ PASSDO-22/23 |
| `PASSDO-05` | Thêm: mã vận đơn bắt buộc, tên/SĐT chỉ cho `SelfDelivery` (BR-SHP-01); trỏ PASSDO-32 |
| `PASSDO-06` | Sửa phần "Luồng hiện có" dùng tên mới; thêm mục thiếu (hoàn tiền, hạn, huỷ sau xác nhận); trỏ PASSDO-27/28/29 |
| `PASSDO-07` | Mở lại: kết quả verify actor `OrderDelivered`; thêm N01–N33, outbox, dedup; trỏ PASSDO-30 |
| `PASSDO-08` | Gắn BR-SEC-02 (rate limit/lockout) và trỏ PASSDO-37 |
| `PASSDO-10` | **Xoá** mục "Đánh dấu đã bán (manual)" (BR-PRD-04); đổi "Available" thành `Active`; chuyển mục "Chặn xoá khi có đơn active" sang đã đạt (BR-PRD-08) |
| `PASSDO-13`, `14` | Viết lại theo [09](09-trust-reputation.md): hai chiều, double-blind, cửa sổ, chỉ số, ngưỡng tối thiểu |
| `PASSDO-15`, `17` | Thêm: dữ liệu minh bạch được snapshot vào đơn (BR-PRD-09); ảnh dùng cơ chế upload an toàn (BR-SEC-03) |
| `PASSDO-18` | Viết lại theo [06](06-return-dispute.md) (Return + Dispute, `resolution`, SLA, evidence bất biến/riêng tư) |
| `PASSDO-19` | Thêm hàng đợi khiếu nại/hoàn tiền quá hạn/minh chứng chờ SLA, `AuditLog`, Admin thay mặt kèm lý do |
| `PASSDO-20` | Bỏ dấu ✅ ở "kiểm tra loại file" và "secret từ env" cho đến khi đạt BR-SEC-03/06; thêm rate limit, header |
| `PASSDO-21` | Viết lại theo [05](05-shipping-delivery.md): bỏ trạng thái OrderStatus thừa (thành `ShipmentEvent`), bỏ "giải ngân", thêm `IShippingProvider`/`SelfDelivery`/webhook idempotent |
| `docs/superpowers/specs/2026-07-29-order-status-design.md` | Đánh dấu "được thay thế bởi ADR-01, ADR-10, ADR-11" |
| `PassDo-Roadmap-Tracker.xlsx` | Cập nhật theo các thay đổi trên (chưa đọc được file này) |

### Mẫu Definition of Done mới cho mọi issue

```text
- [ ] Liệt kê BR-ID áp dụng (docs/business/15)
- [ ] Mỗi BR có TC tự động (docs/business/13), TC đang xanh
- [ ] Không có trạng thái/enum ngoài bảng docs/business/03
- [ ] Migration additive, có script đối soát dữ liệu cũ nếu đổi index/ràng buộc
- [ ] Thông báo theo ma trận N-xx; nhãn VN cả hai góc nhìn
- [ ] Cập nhật README issues + tracker
```

## 7. Kiểm thử cần sửa/bổ sung

| Việc | Test |
|---|---|
| Sửa | `ProductOrderReservationTests.ConfirmDelivered_SetsProductSold_EvenWhenQuantityStillPositive` (`:395`) ⇒ `Reserved` ở `Delivered`, `Sold` ở `Completed` (khi Wave 2) |
| Thêm (Wave 0) | Bảng chân trị `confirm-payment` (TC-PAY-03); Seller `confirm-delivered` ⇒ 403 (TC-ORD-08); thông báo thiếu (TC-PAY-11) |
| Thêm (Wave 1) | TC-SM-01…07 (tham số hoá theo bảng T); đua huỷ/xác nhận (TC-SM-02) |
| Thêm (Wave 2…) | TC-PRD, TC-PAY, TC-SEC theo [13](13-test-scenarios.md) |
| Hồi quy IDOR | TC-SEC-01 chạy trên mọi endpoint mới |

## 8. Rủi ro khi triển khai và cách giảm

| Rủi ro | Giảm thiểu |
|---|---|
| Đơn đang chạy khi bật state machine/timeout | Cờ cấu hình `JobsEnabled=false` ban đầu; backfill hạn ở M4; bật dần, quan sát |
| Đổi index lọc gây lỗi vì dữ liệu cũ | Script đối soát trước; chạy ngoài giờ cao điểm; migration có `Down()` |
| FE cũ gọi API đã siết (Seller `confirm-delivered`) | Phát hành H1 và H2 cùng lúc; thông báo người bán trước |
| Người dùng quen nút cũ | Thêm hướng dẫn trong thông báo/FAQ ([07](07-notification-timeline-ux.md)) |
| Đổi nghĩa `Sold` làm số liệu "đã bán" lệch | Ghi chú trong báo cáo; dữ liệu cũ giữ nguyên |
| Quyết định chưa chốt chặn tiến độ | Dùng mặc định ở [14](14-decision-log.md) §3 và ghi lại |

## 9. Câu hỏi bổ sung cần chốt

| ID | Câu hỏi | Mặc định đề xuất |
|---|---|---|
| OQ-15 | Tin hiện có `Quantity > 1` xử lý thế nào khi áp BR-PRD-01? | Mỗi tin = 1 chiếc (BR-PRD-01). Tin cũ `Quantity > 1`: Seller tách thành các tin riêng hoặc chỉnh về 1 trước ngày bật; trong thời gian chuyển tiếp chỉ chặn tạo đơn mới có `quantity ≠ 1`. Chốt trước PASSDO-25 |
| OQ-16 | Đơn đang `Delivered` cũ (đã có `Sold`) khi bật job: hoàn tất ngay hay chờ cửa sổ? | Gán `AutoCompleteAt = DeliveredAt + ReturnWindowDays`, nếu đã quá hạn thì hoàn tất ở lượt job đầu |
| OQ-17 | PASSDO-21 cũ có còn giá trị làm epic không? | Giữ làm epic tham chiếu, thay nội dung bằng PASSDO-32/35 |

Ghi chú: OQ-15…17 bổ sung vào danh sách ở [14](14-decision-log.md) §3 khi được duyệt.
