# 12 — Blueprint thiết kế lại: Tác động, API Contract, Lộ trình, Backlog


| Mục              | Giá trị                                                                                                                                                                                                                               |
| ---------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Version          | 0.1                                                                                                                                                                                                                                   |
| Ngày             | 2026-11-19                                                                                                                                                                                                                            |
| Trạng thái       | Draft                                                                                                                                                                                                                                 |
| Owner            | BA/SA                                                                                                                                                                                                                                 |
| Nguồn tham chiếu | [03](03-order-lifecycle-state-machine.md)–[11](11-gap-analysis-current-vs-target.md); `OrdersController.cs`; `backend/src/PassDo.Infrastructure/Persistence/Migrations/` (9 migration, mới nhất `20260729092731_RenameOrderStatuses`) |


Nguyên tắc triển khai: **migration chỉ additive** (cột nullable/bảng mới/index mới; không sửa, không xoá migration cũ); enum lưu chuỗi nên thêm giá trị enum không cần migration dữ liệu; mọi thay đổi API tương thích ngược (thêm field/endpoint) cho tới khi FE chuyển xong.

## 1. Tác động theo module


| Module             | Backend                                                                                                          | Frontend                                              | Database                                                       | API                                                                         |
| ------------------ | ---------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------- | -------------------------------------------------------------- | --------------------------------------------------------------------------- |
| **State machine**  | `OrderStateMachine` (Application) giữ bảng T01–T33; handler chỉ gọi `Apply`; `OrderStatusTransitions` giữ helper | Không gọi trực tiếp; dùng `allowedActions` từ server  | `Orders.RowVersion`; history mở rộng                           | Lỗi chuẩn có `code`                                                         |
| **Product sync**   | Product → `Sold` ở `Completed`; `Quantity = 1`; `ActiveProcessing` mở rộng; sinh `OrderCode` an toàn             | Ẩn chọn số lượng                                      | Index lọc mới (UX…\_v2)                                        | `quantity` chỉ nhận 1                                                       |
| **Payment**        | Sửa guard T03; `reject-payment-proof`; `RefundPending`; refund endpoints                                         | Tải ảnh minh chứng; khối hoàn tiền; nhãn 5 trạng thái | `OrderPayments` + cột proof/refund; `Attachments`              | `/attachments`, `/reject-payment-proof`, `/refund-proof`, `/confirm-refund` |
| **Shipping**       | `IShippingProvider`; `ShipmentEvent`; quyền Delivered                                                            | Bỏ nút Seller *Giao thành công*; form hand-over mới   | `ShipmentEvents`; `OrderShipments.Provider*`                   | webhook, `fail-delivery` kèm evidence                                       |
| **Return/Dispute** | Entity + handler T21–T33                                                                                         | Màn yêu cầu trả, khiếu nại, evidence                  | `ReturnRequests`, `Disputes`, `DisputeEvidences`; snapshot tin | `/request-return`… `/dispute`, admin                                        |
| **Notification**   | Outbox + dispatcher; ma trận N01–N33; dedup                                                                      | Chuông giữ nguyên; nội dung 5W                        | `Notifications` + `OrderId, EventCode, DedupKey, PublishedAt`  | `GET /orders/{id}/timeline`                                                 |
| **Timeouts**       | `OrderPolicyOptions`; `BackgroundService` các job                                                                | Hiển thị hạn chót, đếm ngược                          | Cột `*DueAt`                                                   | —                                                                           |
| **Trust**          | Review, Reputation                                                                                               | Đánh giá, hồ sơ uy tín                                | `Reviews`, `UserReputations`                                   | `/reviews`, `/users/{id}/reputation`                                        |
| **Security**       | Rate limit, magic bytes, audit, fail-fast secret                                                                 | Gửi `Idempotency-Key`; xử lý 429                      | `Attachments`, `AuditLogs`                                     | header chuẩn                                                                |


## 2. Kế hoạch migration (additive)


| Mã  | Phase | Nội dung                                                                                                                                                                                                                                                      | Ghi chú rủi ro                                                                                                                                                                                                                                                   |
| --- | ----- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| M1  | P0    | `Orders.RowVersion rowversion`; `OrderStatusHistories` + `TransitionCode, ActionCode, ActorType, ReasonCode, Seq, MetaJson` (nullable); bảng `IdempotencyKeys(UserId, Key, RequestHash, OrderId, CreatedAt)` unique `(UserId, Key)`                           | `Seq` backfill theo `CreatedAt`                                                                                                                                                                                                                                  |
| M2  | P1    | `OrderPayments` + `ProofAttachmentId, ProofSubmittedAt, ProofAttempts, RefundProofAttachmentId, RefundProofDueAt, RefundProofSentAt, RefundBankName, RefundAccountNumber, RefundAccountHolder`; bảng `Attachments`                                            | Thêm `PaymentStatus.RefundPending` (chuỗi, không cần migration)                                                                                                                                                                                                  |
| M3  | P1    | Tạo index lọc mới `UX_Orders_OneActivePerProduct_v2` gồm `AwaitingPayment, PendingSellerConfirmation, Preparing, ReadyForShipment, Shipping, Delivered, ReturnRequested, Returning, Returned, Disputed`; sau đó drop index cũ `UX_Orders_OneActivePerProduct` | **Kiểm tra dữ liệu trước**: không có sản phẩm nào có &gt; 1 đơn trong tập mới (ví dụ một đơn `Delivered` cũ + một đơn mới). Script đối soát chạy trước khi áp migration                                                                                          |
| M4  | P2    | `Orders` + `PaymentDueAt, SellerConfirmDueAt, PrepareDueAt, HandoverDueAt, AutoCompleteAt`; `Notifications` + `OrderId, EventCode, DedupKey, PublishedAt` + unique lọc `(UserId, DedupKey)`; index `Status + *DueAt`                                          | **Backfill**: đơn `Delivered` hiện có ⇒ `AutoCompleteAt = DeliveredAt + ReturnWindowDays` (sản phẩm đã `Sold` từ trước, giữ nguyên); đơn đang `AwaitingPayment`/`PendingSellerConfirmation` ⇒ đặt hạn = `now + timeout` để không huỷ hàng loạt ngay lần chạy đầu |
| M5  | P3    | `OrderShipments` + `Provider, ProviderShipmentId`; bảng `ShipmentEvents` unique `(Provider, ExternalEventId)`                                                                                                                                                 |                                                                                                                                                                                                                                                                  |
| M6  | P4    | `ReturnRequests`, `Disputes`, `DisputeEvidences`; `OrderItems` + `DescriptionSnapshot, ConditionSnapshot, ImageUrlsSnapshot`                                                                                                                                  | Đơn cũ không có snapshot (nullable)                                                                                                                                                                                                                              |
| M7  | P5    | `AuditLogs`                                                                                                                                                                                                                                                   |                                                                                                                                                                                                                                                                  |
| M8  | P6    | `Reviews`, `UserReputations`                                                                                                                                                                                                                                  |                                                                                                                                                                                                                                                                  |


Rollback: mỗi migration có `Down()` chỉ drop phần thêm; không chạm dữ liệu cũ.

## 3. API Contract

Quy ước chung: base `/api`, JWT bắt buộc (trừ webhook, đọc công khai). Response `ApiResponse<T>{success, message, data, errors?, code?}` (`code` mới, additive). Thao tác ghi trên đơn trả `OrderDetailDto` mới nhất. Mọi thao tác ghi trên đơn đều có thể trả: `401 UNAUTHENTICATED`, `403 ORDER_FORBIDDEN`, `404 ORDER_NOT_FOUND`, `409 ORDER_INVALID_TRANSITION`, `409 ORDER_CONCURRENT_UPDATE`, `429 RATE_LIMITED` (bảng lỗi chuẩn: [03](03-order-lifecycle-state-machine.md) §13); các dòng dưới chỉ liệt kê **lỗi riêng**. `Order` = trạng thái đơn cho phép, `Pay` = PaymentStatus cho phép.

### 3.1. Đã có (giữ route, thay đổi ghi chú)


|                                                 | địa chỉ thuộc Buyer; `deliverySpeed` ∈ cho phép của tin; `paymentMethod` ∈ Seller chấp nhận; Seller có TK ngân hàng nếu bank transfer | sản phẩm `Active`                                                                                                                                          | 400 `VALIDATION_FAILED`; 404 `PRODUCT_NOT_FOUND`/`ADDRESS_NOT_FOUND`; 409 `SELF_PURCHASE`, `PRODUCT_NOT_AVAILABLE`, `PRODUCT_HAS_ACTIVE_ORDER`, `PAYMENT_METHOD_NOT_ACCEPTED`, `IDEMPOTENCY_CONFLICT` | Method + Route                                                       | Actor                                                                          | Request | Validation | Order/Pay cho phép | Lỗi riêng |
| ----------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------- | ------------------------------------------------------------------------------ | ------- | ---------- | ------------------ | --------- |
| `POST /orders/preview`                          | Buyer                                                                                                                                 | `{productId, quantity, shippingAddressId, deliverySpeed, paymentMethod}`                                                                                   | `quantity = 1`                                                                                                                                                                                        | sản phẩm `Active`                                                    | 400, 409 `PRODUCT_NOT_AVAILABLE`                                               |         |            |                    |           |
| `POST /orders` (T01/T02)                        | Buyer                                                                                                                                 | `{productId, quantity=1, shippingAddressId, deliverySpeed, paymentMethod, note ≤ 1000}`; header `Idempotency-Key`                                          |                                                                                                                                                                                                       |                                                                      |                                                                                |         |            |                    |           |
| `GET /orders/my-purchases`, `/my-sales`         | Buyer / Seller                                                                                                                        | `page`, `pageSize ≤ 100`, `status?`, `needsAction?` (mới)                                                                                                  | `status` ∈ `OrderStatus`                                                                                                                                                                              | —                                                                    | 400                                                                            |         |            |                    |           |
| `GET /orders/{id}`                              | Buyer, Seller, Admin                                                                                                                  | —                                                                                                                                                          | —                                                                                                                                                                                                     | mọi                                                                  | `403` (đích: `404` cho người ngoài, BR-SEC-01)                                 |         |            |                    |           |
| `POST /orders/{id}/payment-proof` (PE01)        | Buyer                                                                                                                                 | `{attachmentId}` (chuyển tiếp: `{proofImageUrl}` chỉ nhận URL nội bộ `/api/attachments/...`; gỡ khi hết P1)                                                | attachment loại `PaymentProof`, do Buyer tải, thuộc đơn                                                                                                                                               | `AwaitingPayment` + `Unpaid`; `BankTransfer`                         | 409 `PAYMENT_PROOF_NOT_ALLOWED` "Đơn này không thể gửi minh chứng thanh toán." |         |            |                    |           |
| `POST /orders/{id}/confirm-payment` (T03)       | Seller, Admin                                                                                                                         | `{note?}`                                                                                                                                                  | Admin: note bắt buộc                                                                                                                                                                                  | `AwaitingPayment` + `AwaitingConfirmation`; `BankTransfer`; có proof | 409 `PAYMENT_PROOF_REQUIRED`                                                   |         |            |                    |           |
| `POST /orders/{id}/confirm` (T07)               | Seller, Admin                                                                                                                         | `{note?}`                                                                                                                                                  | —                                                                                                                                                                                                     | `PendingSellerConfirmation`                                          | —                                                                              |         |            |                    |           |
| `POST /orders/{id}/reject` (T05, T08)           | Seller, Admin                                                                                                                         | `{reasonCode, reasonNote?}`                                                                                                                                | `reasonCode ∈ OrderRejectReason`; `Other` ⇒ `reasonNote` bắt buộc, ≤ 500                                                                                                                              | `AwaitingPayment`, `PendingSellerConfirmation`                       | 400 "Vui lòng nhập lý do khi chọn 'Khác'."                                     |         |            |                    |           |
| `POST /orders/{id}/cancel` (T04, T09)           | Buyer                                                                                                                                 | `{reason? ≤ 1000, refundAccount?}`                                                                                                                         | `refundAccount` bắt buộc nếu `Pay = Paid`                                                                                                                                                             | `AwaitingPayment` (`Unpaid`), `PendingSellerConfirmation`            | 409 `PAYMENT_PROOF_PENDING`                                                    |         |            |                    |           |
| `POST /orders/{id}/mark-prepared` (T11)         | Seller, Admin                                                                                                                         | —                                                                                                                                                          | —                                                                                                                                                                                                     | `Preparing`                                                          | —                                                                              |         |            |                    |           |
| `POST /orders/{id}/hand-over` (T13)             | Seller, Admin                                                                                                                         | `{deliveryCompany, trackingCode?, deliveryPersonName?, deliveryPersonPhone?, vehicleNumber?, deliveryNote?, estimatedDeliveryFrom?, estimatedDeliveryTo?}` | BR-SHP-01                                                                                                                                                                                             | `ReadyForShipment`                                                   | 400 "Vui lòng nhập mã vận đơn."                                                |         |            |                    |           |
| `POST /orders/{id}/confirm-delivered` (T15/T16) | **Buyer**, Admin                                                                                                                      | `{note?}`                                                                                                                                                  | Admin: note bắt buộc                                                                                                                                                                                  | `Shipping`                                                           | 403 khi Seller: "Chỉ người mua mới có thể xác nhận đã nhận hàng."              |         |            |                    |           |
| `POST /orders/{id}/fail-delivery` (T18)         | Seller, Admin                                                                                                                         | `{reason ≤ 1000, attachmentIds[]}`                                                                                                                         | Seller: ≥ `DeliveryFailEvidenceMin` evidence                                                                                                                                                          | `Shipping`                                                           | 400 thiếu bằng chứng                                                           |         |            |                    |           |
| `POST /orders/{id}/complete` (T19)              | Buyer (Admin thay mặt)                                                                                                                | —                                                                                                                                                          | Admin: note                                                                                                                                                                                           | `Delivered`; idempotent nếu `Completed`                              | —                                                                              |         |            |                    |           |


### 3.2. Mới


| Method + Route                                    | Actor                   | Request                                                                                                                                                          | Validation                                                                                                                                  | Order/Pay cho phép                         | Lỗi riêng                                                                                   |
| ------------------------------------------------- | ----------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------ | ------------------------------------------------------------------------------------------- |
| `GET /orders/{id}/timeline`                       | Buyer, Seller, Admin    | —                                                                                                                                                                | —                                                                                                                                           | mọi                                        | —                                                                                           |
| `POST /orders/{id}/attachments` (multipart)       | Buyer, Seller, Admin    | `kind ∈ PaymentProof, RefundProof, ReturnEvidence, DeliveryFailEvidence, DisputeEvidence` + `file`                                                               | BR-SEC-03; quyền theo `kind` (Buyer: PaymentProof/ReturnEvidence/DisputeEvidence; Seller: RefundProof/DeliveryFailEvidence/DisputeEvidence) | tuỳ `kind`                                 | 413 `UPLOAD_TOO_LARGE`, 415 `UPLOAD_INVALID_FILE`                                           |
| `GET /attachments/{id}`                           | Bên tham gia đơn, Admin | —                                                                                                                                                                | BR-SEC-12                                                                                                                                   | —                                          | 404                                                                                         |
| `POST /orders/{id}/reject-payment-proof` (PE02)   | Seller, Admin           | `{reasonCode ∈ AmountMismatch, NotReceived, Unreadable, Other; reasonNote?}`                                                                                     | `Other` ⇒ note; `ProofAttempts < ProofMaxAttempts`                                                                                          | `AwaitingPayment` + `AwaitingConfirmation` | 409 `PROOF_ATTEMPTS_EXCEEDED` "Đã quá số lần yêu cầu gửi lại minh chứng."                   |
| `POST /orders/{id}/seller-cancel` (T12, T14)      | Seller, Admin           | `{reasonCode ∈ OutOfStock, SoldElsewhere, ItemDamaged, CannotDeliver, BuyerUnreachable, Other; reasonNote?}`                                                     | `Other` ⇒ note; Admin: note                                                                                                                 | `Preparing`, `ReadyForShipment`            | —                                                                                           |
| `POST /orders/{id}/request-return` (T21)          | Buyer                   | `{reasonCode ∈ NotAsDescribed, Damaged, Counterfeit, WrongItem, Other; reasonNote ≤ 1000; evidenceIds[]; refundAccount{bankName, accountNumber, accountHolder}}` | BR-RET-02                                                                                                                                   | `Delivered`, trong cửa sổ                  | 409 `RETURN_WINDOW_EXPIRED`, `RETURN_ALREADY_REQUESTED`                                     |
| `POST /orders/{id}/withdraw-return` (T26)         | Buyer                   | —                                                                                                                                                                | chưa rút lần nào                                                                                                                            | `ReturnRequested`                          | 409 `RETURN_ALREADY_WITHDRAWN`                                                              |
| `POST /orders/{id}/accept-return` (T23)           | Seller, Admin           | `{note?}`                                                                                                                                                        | —                                                                                                                                           | `ReturnRequested`                          | —                                                                                           |
| `POST /orders/{id}/reject-return` (T24)           | Seller                  | `{reasonNote ≤ 1000}`                                                                                                                                            | note bắt buộc                                                                                                                               | `ReturnRequested`                          | —                                                                                           |
| `POST /orders/{id}/return-shipment`               | Buyer                   | `{carrier, trackingCode}`                                                                                                                                        | bắt buộc cả hai                                                                                                                             | `Returning`                                | 400 "Vui lòng nhập mã vận đơn trả hàng."                                                    |
| `POST /orders/{id}/confirm-return-received` (T27) | Seller, Admin           | `{note?}`                                                                                                                                                        | có `return-shipment`                                                                                                                        | `Returning`                                | 409 `RETURN_SHIPMENT_MISSING` "Người mua chưa nhập mã vận đơn trả hàng."                    |
| `POST /orders/{id}/report-return-issue` (T28)     | Seller                  | `{reasonNote; evidenceIds[]}`                                                                                                                                    | ≥ 1 evidence                                                                                                                                | `Returning`                                | —                                                                                           |
| `POST /orders/{id}/dispute` (T22)                 | Buyer                   | `{reasonCode ∈ NotReceived, NotAsDescribed, Damaged, Counterfeit, WrongItem, Other; reasonNote; evidenceIds[]}`                                                  | trong cửa sổ                                                                                                                                | `Delivered`                                | 409 `RETURN_WINDOW_EXPIRED`                                                                 |
| `POST /orders/{id}/disputes/{disputeId}/evidence` | Buyer, Seller           | `{kind ∈ Image, Video, Text, Tracking; attachmentId?; text?}`                                                                                                    | BR-DSP-02                                                                                                                                   | `Disputed`, Dispute chưa `Resolved`        | 409 `DISPUTE_NOT_OPEN`; 409 `EVIDENCE_LIMIT_REACHED`                                        |
| `POST /orders/{id}/refund-proof` (PE06)           | Seller                  | `{attachmentId}`                                                                                                                                                 | `kind = RefundProof`                                                                                                                        | `Pay = RefundPending`                      | 409 `REFUND_NOT_PENDING`                                                                    |
| `POST /orders/{id}/confirm-refund` (PE07/T30)     | Buyer, Admin            | `{note?}`                                                                                                                                                        | có `RefundProof` (Buyer)                                                                                                                    | `Pay = RefundPending`                      | 409 `REFUND_NOT_PENDING`, `REFUND_PROOF_MISSING` "Người bán chưa gửi minh chứng hoàn tiền." |
| `POST /shipping/webhooks/{provider}` (T17, T18)   | Carrier                 | payload hãng                                                                                                                                                     | Chữ ký hợp lệ; idempotent `(Provider, ExternalEventId)`                                                                                     | `Shipping`                                 | 401 chữ ký sai; luôn 200 với sự kiện bị bỏ qua                                              |
| `GET /admin/disputes`, `GET /admin/disputes/{id}` | Admin                   | query `status`, `page`                                                                                                                                           | —                                                                                                                                           | —                                          | 403                                                                                         |
| `POST /admin/disputes/{id}/resolve` (T31–T33)     | Admin                   | `{resolution ∈ SellerWins, ReturnAndRefund, RefundOnly; resolutionNote}`                                                                                         | note bắt buộc                                                                                                                               | Dispute `Open/UnderReview`                 | 409 `DISPUTE_NOT_OPEN`                                                                      |
| Review/uy tín                                     | —                       | xem [09](09-trust-reputation.md) §6                                                                                                                              |                                                                                                                                             |                                            |                                                                                             |


### 3.3. DTO bổ sung (additive) trên `OrderDetailDto`


| Field                             | Mô tả                                                                                                                                             |
| --------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------- |
| `viewerRole`                      | `Buyer | Seller | Admin` — góc nhìn người gọi                                                                                                     |
| `allowedActions[]`                | Mã hành động người gọi được thực hiện *ngay bây giờ* (ví dụ `Confirm`, `Reject`, `Cancel`, `RequestReturn`); FE **không** tự suy ra từ trạng thái |
| `nextAction`                      | `{code, title, deadline}` cho khối *Việc cần làm* ([07](07-notification-timeline-ux.md) §5)                                                       |
| `deadlines`                       | `paymentDueAt, sellerConfirmDueAt, prepareDueAt, handoverDueAt, autoCompleteAt, sellerReturnDueAt, returnShipDueAt, refundProofDueAt`             |
| `payment.proof`, `payment.refund` | `{attachmentId, status, dueAt, account(đã che)}`                                                                                                  |
| `returnRequest`, `dispute`        | Trạng thái và evidence được phép xem                                                                                                              |
| `rowVersion`                      | Mã mờ (opaque) dùng làm `ETag` nếu FE muốn gửi `If-Match` (tuỳ chọn; mặc định server tự xử lý)                                                    |


## 4. Lộ trình P0–P6


| Phase                                     | Mục tiêu                                                                    | Issue                 | Exit criteria                                                                                                                                            |
| ----------------------------------------- | --------------------------------------------------------------------------- | --------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **P0** Nền tảng &amp; vá lỗi nghiêm trọng | State machine duy nhất, concurrency, vá GAP-01/02, bí mật                   | PASSDO-22, 23, 24, 38 | Mọi transition qua `OrderStateMachine`; Seller `confirm-delivered` ⇒ 403; guard BR-PAY-04 có test; `RowVersion` bật; test đua huỷ/xác nhận xanh          |
| **P1** Tiền, sản phẩm, tệp                | Đồng bộ Product↔Order, minh chứng an toàn, hoàn tiền, thoát đơn đã xác nhận | PASSDO-25, 26, 27, 28 | `Sold` chỉ ở `Completed`; index mở rộng đã áp; upload minh chứng riêng tư; `RefundPending→Refunded` chạy; Seller huỷ được ở `Preparing/ReadyForShipment` |
| **P2** Hạn chót, thông báo, UX            | Không còn đơn treo; thông báo đầy đủ; timeline hai góc nhìn                 | PASSDO-29, 30, 31     | Job idempotent chạy ổn ≥ 1 tuần staging; ma trận N01–N33 đúng; FE hiển thị next action và nhãn theo góc nhìn                                             |
| **P3** Vận chuyển                         | `ShipmentEvent`, provider interface, hand-over mới                          | PASSDO-32             | Timeline hiển thị hành trình; evidence bắt buộc khi báo thất bại                                                                                         |
| **P4** Trả hàng &amp; khiếu nại           | T21–T33, snapshot tin                                                       | PASSDO-33             | Toàn bộ luồng chạy end-to-end; Admin xử được qua API                                                                                                     |
| **P5** Admin &amp; Carrier                | Console Admin, audit log, webhook hãng                                      | PASSDO-34, 35         | Admin xử khiếu nại/hoàn tiền trên UI; webhook idempotent, chữ ký kiểm tra                                                                                |
| **P6** Uy tín &amp; hardening             | Review, uy tín, rate limit, header, PII                                     | PASSDO-36, 37         | Review double-blind; chỉ số uy tín; 429 hoạt động; PII lộ dần                                                                                            |


## 5. Gợi ý đặt tên

- Branch: `feature/PASSDO-22-order-state-machine`, `fix/PASSDO-24-confirm-payment-guard` (khớp lịch sử: branch `Developer`, PR vào `main`, commit `feat(PASSDO-06): …`).
- Commit: `feat(PASSDO-22): add OrderStateMachine with transition table T01-T33`; `fix(PASSDO-24): reject confirm-delivered from seller`; `refactor(PASSDO-22): route order handlers through state machine`; `test(PASSDO-24): cover BR-PAY-04 truth table`; `feat(PASSDO-23): add Order.RowVersion migration`; `docs(PASSDO-xx): …`.
- Mỗi issue một PR; migration luôn nằm trong PR của chính issue đó.

## 6. Backlog (PASSDO-22 trở đi)

Các ID PASSDO-01…21 đã dùng cho roadmap cũ (`docs/issues/`); backlog này đánh số tiếp. Quan hệ với issue cũ nêu ở *Context*.

### PASSDO-22 — OrderStateMachine &amp; bảng transition (P0)

- **Context:** GAP-05. Handler tự `if`; `OrderStatusTransitions` chỉ helper. Thay thế phần "không viết lại IStateMachine" của `docs/superpowers/specs/2026-07-29-order-status-design.md`.
- **Scope:** Thêm 3 trạng thái enum (`ReturnRequested=11, Returning=12, Disputed=13`) + `PaymentStatus.RefundPending=4`; cài `OrderStateMachine` với T01–T33 (T21–T33 đăng ký nhưng ẩn sau cờ cho tới P4); chuyển mọi handler hiện có sang `Apply`; `Returned` thành non-terminal.
- **Business Rules:** BR-ORD-01, BR-ORD-05, BR-ORD-14, BR-ORD-08.
- **BE:** `OrderStateMachine`, `TransitionContext`, `TransitionResult`; lỗi `ORDER_INVALID_TRANSITION` kèm `code`; handler sử dụng; cập nhật `IsTerminal/IsProductReserving`.
- **FE:** Cập nhật union `OrderStatus` và nhãn ([03](03-order-lifecycle-state-machine.md) §9); chưa đổi UI.
- **DB:** Không (enum lưu chuỗi).
- **Acceptance Criteria:** (1) Mọi cặp (from,to) ngoài bảng ⇒ 409; (2) không còn gán `order.Status` ngoài máy trạng thái; (3) test hiện có xanh (trừ test được sửa ở PASSDO-24/25); (4) `Returned` không terminal.
- **Test Cases:** TC-SM-01, TC-SM-03, TC-SM-05.
- **Out of Scope:** Handler T21–T33 (P4), job (P2).

### PASSDO-23 — Concurrency, transaction, idempotency, history mở rộng (P0)

- **Context:** GAP-04, GAP-16.
- **Scope:** `Orders.RowVersion`; retry một lần khi `DbUpdateConcurrencyException`; `Idempotency-Key` cho `POST /orders`; mở rộng `OrderStatusHistory`; gom thông báo vào cùng transaction (tối thiểu: bắt lỗi thông báo, không trả 500) — outbox đầy đủ ở PASSDO-30.
- **Business Rules:** BR-ORD-05, BR-ORD-06, BR-ORD-07, BR-SEC-05, BR-PRD-05.
- **BE:** cấu hình `IsRowVersion`; `IdempotencyService`; `RestoreStock` idempotent theo trạng thái; middleware ánh xạ `ORDER_CONCURRENT_UPDATE`.
- **FE:** Gửi `Idempotency-Key` khi tạo đơn; xử lý 409 bằng tải lại đơn + toast.
- **DB:** M1.
- **Acceptance Criteria:** (1) Hai request song song huỷ + xác nhận: đúng một thành công, `Quantity` không cộng đôi; (2) gửi lại tạo đơn cùng key trả đơn cũ; (3) history có `TransitionCode/ActorType/Seq`.
- **Test Cases:** TC-SM-02, TC-SM-04, TC-SM-05, TC-SM-06, TC-PRD-04, TC-SEC-08.
- **Out of Scope:** Outbox đầy đủ, job.

### PASSDO-24 — Vá guard confirm-payment và quyền Delivered (P0)

- **Context:** GAP-01, GAP-02, GAP-24.
- **Scope:** Sửa guard theo BR-PAY-04; Seller gọi `confirm-delivered` ⇒ 403; Admin phải có `note`; gỡ nút Seller *Giao thành công* trên FE; sửa test sai.
- **Business Rules:** BR-PAY-04, BR-ORD-08, BR-SHP-02, BR-ORD-12.
- **BE:** `ConfirmPaymentCommand` guard đủ 4 điều kiện; `ConfirmDeliveredCommand` loại Seller. Việc chuyển `Sold` từ `Delivered` sang `Completed` **không** làm ở đây mà ở PASSDO-25 (đi cùng migration index).
- **FE:** Xoá nút `OrderDetailPage.tsx:430-433`; Seller chỉ còn *Báo giao thất bại*.
- **DB:** Không.
- **Acceptance Criteria:** (1) bảng chân trị [04](04-payment-refund.md) §5 đạt; (2) Seller `confirm-delivered` ⇒ 403 `ORDER_FORBIDDEN`; (3) Buyer/Admin vẫn xác nhận được.
- **Test Cases:** TC-PAY-03, TC-PAY-04, TC-ORD-08, TC-SHP-02, TC-ORD-07, TC-UX-02.
- **Out of Scope:** Carrier webhook (T17).

### PASSDO-25 — Đồng bộ Product ↔ Order, Quantity = 1, OrderCode (P1)

- **Context:** GAP-03, GAP-13, GAP-14.
- **Scope:** `Sold` chỉ ở T19/T20/T29/T31; `Quantity` chỉ 1; `ActiveProcessing` + unique index mở rộng (kiểm dữ liệu trước); sinh `OrderCode` an toàn; sửa test `ConfirmDelivered_SetsProductSold…`.
- **Business Rules:** BR-PRD-01…05, BR-PRD-07, BR-PRD-08, BR-ORD-13.
- **BE:** Sửa `ConfirmDelivered`/`Complete`; `ProductStatus` đồng bộ trong máy trạng thái; `OrderCode` sinh từ sequence + thử lại khi trùng; mở rộng `ActiveProcessing` dùng ở Create/Update/Delete/GetProductById.
- **FE:** Ẩn chọn số lượng; hiển thị "Đang được giữ" cho sản phẩm `Reserved`.
- **DB:** M3 (index v2), sequence OrderCode.
- **Acceptance Criteria:** (1) Sản phẩm vẫn `Reserved` sau `Delivered`; (2) `Sold` sau `Completed`; (3) `quantity = 2` ⇒ 400; (4) không tạo được đơn thứ hai khi đơn trước `Delivered`; (5) 1000 đơn song song không trùng mã.
- **Test Cases:** TC-PRD-01, TC-PRD-02, TC-PRD-03, TC-PRD-05, TC-PRD-06, TC-ORD-10.
- **Out of Scope:** Snapshot tin (P4).

### PASSDO-26 — Attachment an toàn và luồng minh chứng thanh toán (P1)

- **Context:** GAP-09, GAP-21.
- **Scope:** Entity/endpoint `Attachment`; kiểm magic bytes, đặt lại phần mở rộng, lưu riêng tư, tải qua API có kiểm quyền; `payment-proof` nhận `attachmentId`; `reject-payment-proof` (PE02); FE tải ảnh minh chứng; áp BR-SEC-13 cho ảnh sản phẩm.
- **Business Rules:** BR-PAY-03, BR-PAY-11, BR-SEC-03, BR-SEC-12, BR-SEC-13.
- **BE:** `AttachmentService`, `UploadAttachmentCommand`, `GetAttachmentQuery`, validator; nginx chặn thực thi ở `/uploads`.
- **FE:** Thay ô URL bằng chọn tệp + xem trước; hiển thị minh chứng cho Seller; nút *Từ chối minh chứng*.
- **DB:** M2 (một phần).
- **Acceptance Criteria:** (1) tải `.html` giả `image/png` ⇒ 415; (2) người ngoài đơn gọi `GET /attachments/{id}` ⇒ 404; (3) Seller từ chối tối đa `ProofMaxAttempts` lần.
- **Test Cases:** TC-PAY-05, TC-PAY-06, TC-SEC-03, TC-SEC-04.
- **Out of Scope:** Quét virus, CDN.

### PASSDO-27 — Theo dõi hoàn tiền (RefundPending) (P1)

- **Context:** GAP-07.
- **Scope:** PE05–PE07; áp BR-PAY-07 vào T05, T08, T09, T10, T12, T14, T18; `refund-proof`, `confirm-refund`; FE khối hoàn tiền; nhãn `RefundPending`.
- **Business Rules:** BR-PAY-07, BR-PAY-08, BR-PAY-10.
- **BE:** `PaymentRefundService`; endpoint; (job tự xác nhận ở PASSDO-29).
- **FE:** Buyer nhập TK nhận hoàn khi huỷ đơn đã trả; Seller tải minh chứng hoàn; Buyer xác nhận.
- **DB:** M2 (phần refund).
- **Acceptance Criteria:** (1) huỷ đơn đã `Paid` ⇒ `RefundPending`; (2) Seller gửi proof ⇒ Buyer xác nhận ⇒ `Refunded`; (3) đơn COD chưa trả không sinh hoàn tiền.
- **Test Cases:** TC-PAY-08, TC-PAY-09, TC-PAY-11.
- **Out of Scope:** Hoàn tiền tự động qua ngân hàng.

### PASSDO-28 — Seller/Admin huỷ đơn sau khi xác nhận (P1)

- **Context:** GAP-11.
- **Scope:** `POST /seller-cancel` T12/T14 (người thao tác), reasonCode enum; ghi nhận vào chỉ số huỷ; Admin phải có note.
- **Business Rules:** BR-ORD-11, BR-ORD-12, BR-PRD-05, BR-PAY-07.
- **BE/FE/DB:** BE handler; FE nút *Huỷ đơn* kèm chọn lý do ở `Preparing/ReadyForShipment`; DB không.
- **Acceptance Criteria:** (1) Seller huỷ được ở hai trạng thái; (2) Buyer không huỷ được (409); (3) sản phẩm `Active`; (4) hoàn tiền nếu đã trả.
- **Test Cases:** TC-ORD-06, TC-ORD-04.
- **Out of Scope:** Buyer yêu cầu huỷ sau xác nhận (OQ-11).

### PASSDO-29 — OrderPolicy &amp; job nền (P2)

- **Context:** GAP-06. Bổ sung phần "Auto-complete deferred".
- **Scope:** `OrderPolicyOptions`; cột `*DueAt`; các job ở [08](08-timeouts-policy-config.md) §3 trừ job trả hàng/khiếu nại (chỉ đăng ký khi P4); khoá `sp_getapplock`.
- **Business Rules:** BR-TMO-01…07, BR-SHP-08, BR-ORD-14, BR-PAY-08.
- **BE:** `BackgroundService` + từng job gọi `OrderStateMachine` với actor System.
- **FE:** Hiển thị hạn chót (dùng `deadlines`); đếm ngược.
- **DB:** M4 (cột hạn + backfill).
- **Acceptance Criteria:** (1) đơn quá hạn bị huỷ đúng một lần dù chạy 2 instance; (2) job chạy lại không đổi kết quả; (3) đổi cấu hình không đổi hạn đơn đang chạy; (4) Seller vừa xác nhận sát hạn không bị huỷ.
- **Test Cases:** TC-TMO-01…TC-TMO-09, TC-PAY-10, TC-SHP-07.
- **Out of Scope:** Job trả hàng (P4).

### PASSDO-30 — Outbox thông báo &amp; ma trận N01–N33 (P2)

- **Context:** GAP-10; mở rộng PASSDO-07.
- **Scope:** Loại thông báo mới; nội dung 5W; outbox cùng transaction; dispatcher; dedup; lỗi gửi không ảnh hưởng action; nhắc N26–N33 (phần không thuộc P4/P6).
- **Business Rules:** BR-NTF-01…05, BR-NTF-07, BR-PAY-10.
- **BE:** `NotificationFactory`, outbox, `NotificationDispatcher`; thay các `NotifyBuyer/NotifySeller`.
- **FE:** Chuông hiển thị loại mới; deep link đúng.
- **DB:** M4 (phần Notifications).
- **Acceptance Criteria:** (1) mỗi transition sinh đúng thông báo ma trận; (2) action thành công dù SignalR lỗi; (3) chạy lại không sinh trùng.
- **Test Cases:** TC-NTF-01…TC-NTF-05, TC-NTF-07, TC-PAY-11.
- **Out of Scope:** Email/push.

### PASSDO-31 — Timeline, nhãn theo góc nhìn, next action (P2)

- **Context:** GAP-17.
- **Scope:** `GET /timeline`; `viewerRole/allowedActions/nextAction/deadlines`; FE nhãn hai góc nhìn; khối *Việc cần làm*; trạng thái loading/empty/error; tách ô ghi chú theo hành động.
- **Business Rules:** BR-NTF-06, BR-ORD-01.
- **BE:** `GetOrderTimelineQuery`; `AllowedActionsResolver` dùng bảng máy trạng thái.
- **FE:** `getStatusLabel(status, perspective)`; trang đơn theo wireframe [07](07-notification-timeline-ux.md) §6–7.
- **DB:** Không.
- **Acceptance Criteria:** (1) mỗi trạng thái có nhãn Buyer và Seller; (2) nút hiển thị đúng theo `allowedActions`; (3) 409 ⇒ tự tải lại.
- **Test Cases:** TC-NTF-06, TC-UX-01, TC-UX-03, TC-UX-04, TC-UX-05.
- **Out of Scope:** Thiết kế lại toàn bộ giao diện.

### PASSDO-32 — ShipmentEvent &amp; IShippingProvider (P3)

- **Context:** GAP-12, GAP-23; mở rộng PASSDO-05.
- **Scope:** `ShipmentEvent`, provider `Manual`/`SelfDelivery`, hand-over theo BR-SHP-01, evidence khi báo thất bại, danh sách hãng cấu hình.
- **Business Rules:** BR-SHP-01, BR-SHP-03, BR-SHP-05, BR-SHP-06, BR-SHP-09.
- **BE/FE/DB:** `IShippingProvider`, `ManualShippingProvider`; FE form mới; M5.
- **Acceptance Criteria:** (1) hand-over `SelfDelivery` bắt tên + SĐT, hãng khác bắt mã vận đơn; (2) mỗi sự kiện hành trình xuất hiện trong timeline; (3) báo thất bại thiếu bằng chứng ⇒ 400.
- **Test Cases:** TC-SHP-01, TC-SHP-03, TC-SHP-04, TC-SHP-06.
- **Out of Scope:** Gọi API hãng thật (PASSDO-35).

### PASSDO-33 — Trả hàng &amp; Khiếu nại (P4)

- **Context:** GAP-08, GAP-19; hiện thực hoá `docs/issues/PASSDO-18-disputes.md`.
- **Scope:** T21–T33; `ReturnRequest`, `Dispute`, `DisputeEvidence`; snapshot tin; job trả hàng; FE màn yêu cầu trả/khiếu nại/evidence.
- **Business Rules:** BR-RET-01…09, BR-DSP-01…06, BR-PRD-06, BR-PRD-09, BR-ORD-15.
- **BE/FE/DB:** handler + endpoint ở §3.2; FE các màn; M6.
- **Acceptance Criteria:** các kịch bản TC-RET-*, TC-DSP-* xanh; sản phẩm `Hidden` sau `Refunded`; không auto-complete khi đang trả/khiếu nại.
- **Test Cases:** TC-RET-01…TC-RET-11, TC-DSP-01…TC-DSP-07, TC-PRD-07, TC-PRD-08.
- **Out of Scope:** Hoàn một phần, khiếu nại sau `Completed`, đổi hàng.

### PASSDO-34 — Admin console &amp; Audit log (P5)

- **Context:** GAP-15; mở rộng PASSDO-19 (hiện chỉ có Categories).
- **Scope:** Hàng đợi khiếu nại, hoàn tiền quá hạn, minh chứng chờ quá SLA; `AuditLog`; Admin thay mặt kèm lý do; duyệt tin (`PendingReview`).
- **Business Rules:** BR-SEC-04, BR-SEC-09, BR-ORD-12, BR-DSP-04, BR-DSP-05.
- **BE/FE/DB:** `/admin/*`, `AuditLog` ghi trong transaction; M7.
- **Acceptance Criteria:** mọi hành động Admin có dòng audit; resolve khiếu nại từ UI.
- **Test Cases:** TC-SEC-05, TC-DSP-06, TC-DSP-07, TC-ORD-07.
- **Out of Scope:** Phân quyền Admin theo cấp.

### PASSDO-35 — Tích hợp hãng vận chuyển &amp; webhook (P5)

- **Context:** Mở rộng PASSDO-21.
- **Scope:** Provider thật (ví dụ GHN/GHTK) cài `IShippingProvider`; webhook an toàn; T17; đối soát `GetTracking`.
- **Business Rules:** BR-SHP-02, BR-SHP-05, BR-SHP-06.
- **BE/FE/DB:** provider + endpoint webhook; FE hiển thị tracking; cột `Provider*` (M5).
- **Acceptance Criteria:** webhook sai chữ ký ⇒ 401; lặp sự kiện không đổi trạng thái hai lần; `Delivered` từ hãng ⇒ T17.
- **Test Cases:** TC-SHP-02, TC-SHP-04, TC-SHP-05.
- **Out of Scope:** Tạo vận đơn tự động hàng loạt, thu hộ COD.

### PASSDO-36 — Đánh giá &amp; Uy tín (P6)

- **Context:** Hiện thực hoá PASSDO-13, PASSDO-14.
- **Scope:** [09](09-trust-reputation.md) toàn bộ; thông báo N31.
- **Business Rules:** BR-TRU-01…08.
- **BE/FE/DB:** `Review`, `UserReputation`; trang hồ sơ người bán; M8.
- **Acceptance Criteria:** double-blind; ngưỡng `ReputationMinOrders`; ẩn review có audit.
- **Test Cases:** TC-TRU-01…TC-TRU-07.
- **Out of Scope:** Xếp hạng tìm kiếm theo uy tín.

### PASSDO-37 — Hardening bảo mật (P6)

- **Context:** GAP-18, GAP-22; mở rộng PASSDO-20.
- **Scope:** Rate limit; header bảo mật; 404 cho người ngoài đơn; PII lộ dần; chặn `/swagger/` ở production.
- **Business Rules:** BR-SEC-01, BR-SEC-02, BR-SEC-08, BR-SEC-14.
- **BE/FE/DB:** rate limiter + nginx; `OrderMapper` theo trạng thái; DB không.
- **Acceptance Criteria:** vượt ngưỡng ⇒ 429 + `Retry-After`; Seller không thấy SĐT Buyer ở `AwaitingPayment`.
- **Test Cases:** TC-SEC-01, TC-SEC-02, TC-SEC-07, TC-SEC-09.
- **Out of Scope:** WAF, pentest.

### PASSDO-38 — Fail-fast bí mật &amp; làm mới docs cũ (P0)

- **Context:** GAP-18 (phần bí mật), GAP-25.
- **Scope:** Ứng dụng từ chối khởi động ở môi trường Production nếu `Jwt:Key` còn giá trị mẫu/ngắn hơn 32 ký tự; xoá chuỗi kết nối cá nhân khỏi `appsettings.json`; cập nhật docs cũ theo [11](11-gap-analysis-current-vs-target.md) §3.
- **Business Rules:** BR-SEC-06.
- **BE/FE/DB:** Cấu hình/validate options; docs; DB không.
- **Acceptance Criteria:** Production với key mẫu ⇒ thoát có thông báo rõ; Development không ảnh hưởng.
- **Test Cases:** TC-SEC-06.
- **Out of Scope:** Quản lý bí mật bằng vault.