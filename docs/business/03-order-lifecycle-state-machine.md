# 03 — Vòng đời đơn hàng & State Machine (tài liệu lõi)

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | `OrderStatus.cs`, `OrderStatusTransitions.cs:5-25`, `OrderActionCommands.cs`, `CreateOrderCommand.cs`, `OrdersController.cs:28-157`, `OrderConfiguration.cs`, `docs/superpowers/specs/2026-07-29-order-status-design.md` |

Mọi giá trị thời gian/timeout chỉ là **tên key** `OrderPolicy:*`; giá trị nằm ở [08](08-timeouts-policy-config.md).

## 1. Nguyên tắc

- Một `OrderStateMachine` duy nhất giữ bảng transition T01–T33 (§4). Mọi handler gọi `machine.Apply(order, action, actor, ctx)`; không handler nào gán `order.Status` trực tiếp. Chuyển ngoài bảng → 409 `ORDER_INVALID_TRANSITION` (BR-ORD-01). `[Hiện trạng ✗]` mỗi handler tự `if` và gán `ChangeStatus` (`OrderActionCommands.cs:493-498`); `OrderStatusTransitions` chỉ là các hàm `IsTerminal/IsActive/...` (`OrderStatusTransitions.cs:7-24`) `[Phase P0]`.
- Transition, history, tác động Product, tác động Payment và outbox thông báo nằm **cùng một transaction / một `SaveChanges`** (BR-SEC-05).
- Seller **không bao giờ** là actor của T15, T16, T17 (BR-ORD-08).

## 2. Enum `OrderStatus`

Lưu dạng chuỗi `nvarchar(50)` (`OrderConfiguration.cs:20`) ⇒ thêm giá trị enum **không cần migration** dữ liệu. Giá trị số chỉ để tham chiếu/serialization.

| Số | Tên | Nhãn | Terminal |
|---|---|---|---|
| 0 | `AwaitingPayment` | `[Hiện trạng]` | Không |
| 1 | `PendingSellerConfirmation` | `[Hiện trạng]` | Không |
| 2 | `Preparing` | `[Hiện trạng]` | Không |
| 3 | `ReadyForShipment` | `[Hiện trạng]` | Không |
| 4 | `Shipping` | `[Hiện trạng]` | Không |
| 5 | `Delivered` | `[Hiện trạng]` | Không |
| 6 | `Cancelled` | `[Hiện trạng]` | **Có** |
| 7 | `DeliveryFailed` | `[Hiện trạng]` | **Có** (hoàn tiền theo PaymentStatus, [04](04-payment-refund.md)) |
| 8 | `Returned` | `[Hiện trạng]` (chưa được code nào set) | **Không** `[Đích]` — phải sang `Refunded` (T30); `[Hiện trạng]` đang coi terminal `OrderStatusTransitions.cs:10`; xem ADR-10 |
| 9 | `Refunded` | `[Hiện trạng]` (chưa được code nào set) | **Có** |
| 10 | `Completed` | `[Hiện trạng]` | **Có** |
| 11 | `ReturnRequested` | `[Đích] [Phase P4]` | Không |
| 12 | `Returning` | `[Đích] [Phase P4]` | Không |
| 13 | `Disputed` | `[Đích] [Phase P4]` | Không |

`PaymentStatus` thêm `RefundPending = 4` (`[Đích] [Phase P1]`), chi tiết ở [04](04-payment-refund.md).

## 3. State diagram

```mermaid
stateDiagram-v2
    [*] --> AwaitingPayment : T01 Buyer tạo đơn chuyển khoản
    [*] --> PendingSellerConfirmation : T02 Buyer tạo đơn COD
    AwaitingPayment --> PendingSellerConfirmation : T03 Seller xác nhận đã nhận tiền
    AwaitingPayment --> Cancelled : T04 Buyer hủy khi chưa gửi minh chứng
    AwaitingPayment --> Cancelled : T05 Seller từ chối đơn
    AwaitingPayment --> Cancelled : T06 System quá hạn thanh toán
    PendingSellerConfirmation --> Preparing : T07 Seller xác nhận đơn
    PendingSellerConfirmation --> Cancelled : T08 Seller từ chối đơn
    PendingSellerConfirmation --> Cancelled : T09 Buyer hủy đơn
    PendingSellerConfirmation --> Cancelled : T10 System quá hạn xác nhận
    Preparing --> ReadyForShipment : T11 Seller đã chuẩn bị hàng
    Preparing --> Cancelled : T12 Seller Admin System hủy
    ReadyForShipment --> Shipping : T13 Seller bàn giao vận chuyển
    ReadyForShipment --> Cancelled : T14 Seller Admin System hủy
    Shipping --> Delivered : T15 Buyer xác nhận đã nhận
    Shipping --> Delivered : T16 Admin xác nhận
    Shipping --> Delivered : T17 Carrier webhook
    Shipping --> DeliveryFailed : T18 Giao thất bại
    Delivered --> Completed : T19 Buyer xác nhận hoàn tất
    Delivered --> Completed : T20 System tự hoàn tất hết cửa sổ trả hàng
    Delivered --> ReturnRequested : T21 Buyer yêu cầu trả hàng
    Delivered --> Disputed : T22 Buyer mở khiếu nại
    ReturnRequested --> Returning : T23 Seller chấp nhận trả
    ReturnRequested --> Disputed : T24 Seller từ chối trả
    ReturnRequested --> Disputed : T25 System Seller không phản hồi
    ReturnRequested --> Delivered : T26 Buyer rút yêu cầu
    Returning --> Returned : T27 Seller xác nhận nhận hàng trả
    Returning --> Disputed : T28 Seller báo vấn đề hoặc System quá hạn xác nhận
    Returning --> Completed : T29 System Buyer không gửi trả đúng hạn
    Returned --> Refunded : T30 Hoàn tiền được xác nhận
    Disputed --> Completed : T31 Admin xử Seller thắng
    Disputed --> Returning : T32 Admin yêu cầu trả hàng và hoàn tiền
    Disputed --> Refunded : T33 Admin xử hoàn tiền không cần trả hàng
    Completed --> [*]
    Cancelled --> [*]
    DeliveryFailed --> [*]
    Refunded --> [*]
```

## 4. Bảng transition

Cột *Notif* tham chiếu `Nxx` ở [07](07-notification-timeline-ux.md). Mọi transition đều ghi `OrderStatusHistory` (§6) và đi qua `OrderStateMachine`. "Reject/Cancel hoàn tiền" = áp dụng BR-PAY-07 ([04](04-payment-refund.md)).

| ID | Từ → Đến | Actor | Endpoint | Guard (ngoài kiểm tra quyền & trạng thái nguồn) | Side effect | Notif |
|---|---|---|---|---|---|---|
| T01 | ∅ → `AwaitingPayment` | Buyer | `POST /api/orders` (`paymentMethod = BankTransfer`) | Sản phẩm `Active`; Buyer ≠ Seller; không có đơn active; Seller có tài khoản ngân hàng; địa chỉ hợp lệ; `Quantity = 1`; `Idempotency-Key` hợp lệ | Product → `Reserved`; tạo Payment `Unpaid`, Shipment; snapshot địa chỉ/ngân hàng/tin; `PaymentDueAt = now + PaymentTimeoutHours` | N01 |
| T02 | ∅ → `PendingSellerConfirmation` | Buyer | `POST /api/orders` (`paymentMethod = CashOnDelivery`) | Như T01, trừ tài khoản ngân hàng; Seller chấp nhận COD | Product → `Reserved`; Payment `Unpaid`; `SellerConfirmDueAt` | N02 |
| T03 | `AwaitingPayment` → `PendingSellerConfirmation` | Seller, Admin | `POST /api/orders/{id}/confirm-payment` | `PaymentMethod = BankTransfer` **và** `Payment.Status = AwaitingConfirmation` **và** có `ProofAttachment` (BR-PAY-04) | Payment → `Paid` (PE03); `ConfirmedAt`; `SellerConfirmDueAt` | N05, N02 |
| T04 | `AwaitingPayment` → `Cancelled` | Buyer | `POST /api/orders/{id}/cancel` | `Payment.Status = Unpaid` (chưa gửi minh chứng) | Product → `Active` | — (Seller chưa được báo, N01 chỉ gửi Buyer) |
| T05 | `AwaitingPayment` → `Cancelled` | Seller, Admin | `POST /api/orders/{id}/reject` | `reasonCode` bắt buộc; `Other` ⇒ `reasonNote` | Product → `Active`; nếu Payment ∈ {`AwaitingConfirmation`, `Paid`} ⇒ `RefundPending` (PE05) | N07 (+N21 nếu hoàn tiền) |
| T06 | `AwaitingPayment` → `Cancelled` | System | job `PaymentTimeoutJob` | `now ≥ PaymentDueAt` **và** `Payment.Status = Unpaid` | Product → `Active` | N09 (Buyer) |
| T07 | `PendingSellerConfirmation` → `Preparing` | Seller, Admin | `POST /api/orders/{id}/confirm` | — | `ConfirmedAt`; `PrepareDueAt` | N06 |
| T08 | `PendingSellerConfirmation` → `Cancelled` | Seller, Admin | `POST /api/orders/{id}/reject` | Như T05 | Product → `Active`; BR-PAY-07 | N07 (+N21) |
| T09 | `PendingSellerConfirmation` → `Cancelled` | Buyer | `POST /api/orders/{id}/cancel` | Bank transfer đã `Paid` thì phải kèm tài khoản nhận hoàn (`refundAccount`) | Product → `Active`; BR-PAY-07 | N08 (+N21) |
| T10 | `PendingSellerConfirmation` → `Cancelled` | System | job `SellerConfirmTimeoutJob` | `now ≥ SellerConfirmDueAt` | Product → `Active`; BR-PAY-07; tính vào chỉ số huỷ của Seller (BR-TRU-04) | N09 (cả hai) |
| T11 | `Preparing` → `ReadyForShipment` | Seller, Admin | `POST /api/orders/{id}/mark-prepared` | — | `PreparedAt`; `HandoverDueAt` | N11 |
| T12 | `Preparing` → `Cancelled` | Seller, Admin, System | `POST /api/orders/{id}/seller-cancel` (Seller/Admin); job `PrepareTimeoutJob` | Seller/Admin: `reasonCode` bắt buộc (BR-ORD-11). System: `now ≥ PrepareDueAt` | Product → `Active`; BR-PAY-07; tính vào chỉ số huỷ Seller | N10 (Seller/Admin), N09 (System) (+N21) |
| T13 | `ReadyForShipment` → `Shipping` | Seller, Admin | `POST /api/orders/{id}/hand-over` | `deliveryCompany` bắt buộc; `trackingCode` bắt buộc trừ `SelfDelivery` (BR-SHP-01) | Shipment: `SellerHandedOverAt`, `PickedUpAt`, ETA; ShipmentEvent `HandedOver`; `ShippingOverdueAt` | N12 |
| T14 | `ReadyForShipment` → `Cancelled` | Seller, Admin, System | `POST /api/orders/{id}/seller-cancel`; job `HandoverTimeoutJob` | Như T12 (hạn `HandoverDueAt`) | Như T12 | N10 / N09 (+N21) |
| T15 | `Shipping` → `Delivered` | **Buyer** | `POST /api/orders/{id}/confirm-delivered` | Actor là Buyer của đơn | `DeliveredAt`; Shipment `DeliveredConfirmedByUserId`; nếu COD ⇒ Payment → `Paid` (PE04); `AutoCompleteAt = DeliveredAt + ReturnWindowDays`; Product giữ `Reserved` | N13 (Seller) |
| T16 | `Shipping` → `Delivered` | Admin | `POST /api/orders/{id}/confirm-delivered` | Admin; `reasonNote` bắt buộc (BR-ORD-12) | Như T15 | N13 (cả hai) |
| T17 | `Shipping` → `Delivered` | Carrier (System) | `POST /api/shipping/webhooks/{provider}` | Chữ ký hợp lệ; sự kiện `Delivered`; mã vận đơn khớp | Như T15 | N13 (cả hai) |
| T18 | `Shipping` → `DeliveryFailed` | Seller, Admin, Carrier | `POST /api/orders/{id}/fail-delivery`; webhook | `reason` bắt buộc; Seller phải kèm ≥ `DeliveryFailEvidenceMin` bằng chứng (BR-SHP-03) | Product → `Active`; BR-PAY-07 | N14 (+N21) |
| T19 | `Delivered` → `Completed` | Buyer (Admin thay mặt) | `POST /api/orders/{id}/complete` | Idempotent nếu đã `Completed` | `CompletedAt`; Product → `Sold`; mở review (BR-TRU-01) | N15 (Seller) |
| T20 | `Delivered` → `Completed` | System | job `AutoCompleteJob` | `now ≥ AutoCompleteAt`; không có ReturnRequest/Dispute | Như T19 | N15 (cả hai) |
| T21 | `Delivered` → `ReturnRequested` | Buyer | `POST /api/orders/{id}/request-return` | `now ≤ DeliveredAt + ReturnWindowDays`; `returnReason` enum; ≥ `ReturnEvidenceMin` bằng chứng; `refundAccount`; chưa từng yêu cầu (BR-RET-07) | Tạo `ReturnRequest`; huỷ `AutoCompleteAt`; `SellerReturnDueAt` | N16 |
| T22 | `Delivered` → `Disputed` | Buyer | `POST /api/orders/{id}/dispute` | `now ≤ DeliveredAt + ReturnWindowDays`; lý do dispute enum; bằng chứng; (dùng khi *không nhận được hàng* / *hàng giả*) | Tạo `Dispute`; huỷ `AutoCompleteAt`; `DisputeResponseDueAt` | N17 |
| T23 | `ReturnRequested` → `Returning` | Seller, Admin | `POST /api/orders/{id}/accept-return` | — | `ReturnShipDueAt = now + ReturnShipDeadlineDays` | N18 |
| T24 | `ReturnRequested` → `Disputed` | Seller | `POST /api/orders/{id}/reject-return` | `reasonNote` bắt buộc | Tạo `Dispute` tự động kèm phản hồi Seller | N17 |
| T25 | `ReturnRequested` → `Disputed` | System | job `ReturnResponseTimeoutJob` | `now ≥ SellerReturnDueAt` | Như T24 (lý do `SellerNoResponse`) | N17 |
| T26 | `ReturnRequested` → `Delivered` | Buyer | `POST /api/orders/{id}/withdraw-return` | Mỗi đơn chỉ rút 1 lần | `AutoCompleteAt = now + ReturnWithdrawGraceHours` | N19 |
| T27 | `Returning` → `Returned` | Seller, Admin | `POST /api/orders/{id}/confirm-return-received` | Có `returnTrackingCode` do Buyer nhập | `ReturnedAt`; Payment `Paid` → `RefundPending` (PE05); `RefundProofDueAt` | N20, N21 |
| T28 | `Returning` → `Disputed` | Seller (báo vấn đề), System | `POST /api/orders/{id}/report-return-issue`; job `ReturnReceiveTimeoutJob` | Seller: `reasonNote` + bằng chứng. System: Buyer đã nhập mã gửi trả và quá `ReturnReceiveConfirmDays` | Tạo `Dispute` | N17 |
| T29 | `Returning` → `Completed` | System | job `ReturnShipTimeoutJob` | `now ≥ ReturnShipDueAt` **và** Buyer chưa nhập mã gửi trả | `CompletedAt`; Product → `Sold`; ghi chú "Hết hạn gửi trả hàng" | N25 |
| T30 | `Returned` → `Refunded` | Buyer (xác nhận), System, Admin | `POST /api/orders/{id}/confirm-refund`; job `RefundConfirmJob` | `Payment.Status = RefundPending` và Seller đã gửi `refundProof`; hoặc quá `RefundConfirmTimeoutDays` | Payment → `Refunded` (PE07); Product → `Hidden` | N23 |
| T31 | `Disputed` → `Completed` | Admin | `POST /api/admin/disputes/{id}/resolve` (`resolution = SellerWins`) | `resolutionNote` bắt buộc | `CompletedAt`; Product → `Sold` | N24 |
| T32 | `Disputed` → `Returning` | Admin | như trên (`resolution = ReturnAndRefund`) | `resolutionNote` | `ReturnShipDueAt` | N24 |
| T33 | `Disputed` → `Refunded` | Admin quyết định; hoàn tất khi Buyer xác nhận / System / Admin | `resolve` (`resolution = RefundOnly`) rồi `confirm-refund` | Payment `RefundPending` → `Refunded` | Product → `Hidden`; Order giữ `Disputed` cho đến khi tiền hoàn xong | N24, N21, N23 |

Ghi chú bảng:
1. **T33 gồm hai bước:** quyết định (Dispute `Open → Resolved`, Order vẫn `Disputed`, Payment → `RefundPending`) rồi hoàn tiền xong mới chuyển `Refunded`.
2. T16 dùng chung endpoint với T15, phân biệt theo actor. Seller gọi endpoint này → 403 `ORDER_FORBIDDEN` (BR-ORD-08).
3. Mọi hủy có tiền đã nhận ở T05, T08, T09, T10, T12, T14, T18 áp dụng BR-PAY-07 (PaymentStatus → `RefundPending`); Order giữ trạng thái `Cancelled`/`DeliveryFailed`.
4. Các job tự động ở [08](08-timeouts-policy-config.md); tất cả idempotent (BR-TMO-02).

## 5. Terminal states và lý do

| State | Lý do là terminal |
|---|---|
| `Completed` | Giao dịch kết thúc, Product `Sold`; chỉ còn review (BR-TRU-01) |
| `Cancelled` | Đơn bị hủy trước khi giao; sản phẩm về `Active`; tiền (nếu có) theo PaymentStatus |
| `DeliveryFailed` | Hàng không tới được Buyer; sản phẩm về `Active`; tiền (nếu có) theo PaymentStatus |
| `Refunded` | Hàng đã/không cần trả và tiền đã hoàn; sản phẩm `Hidden` chờ Seller rà soát |

`Returned` **không terminal** vì còn nghĩa vụ hoàn tiền (T30). Đề xuất khác hiện trạng → ADR-10.

## 6. Status history

`[Hiện trạng]` `OrderStatusHistory(OrderId, OldStatus, NewStatus, ChangedByUserId, ChangedByRole, Note, CreatedAt)` (`OrderStatusHistory.cs:6-16`, `OrderHelpers.cs:177-192`). Chưa có: mã transition, mã hành động, mã lý do, actor `System/Carrier`, thứ tự.

`[Đích] [Phase P0]` thêm cột nullable (migration additive): `TransitionCode` (`T07`), `ActionCode` (`Reject`), `ActorType` (`Buyer|Seller|Admin|System|Carrier`), `ReasonCode`, `Seq` (số thứ tự trong đơn), `MetaJson`.
Quy tắc (BR-ORD-05):
- Ghi cùng transaction với đổi trạng thái; **append-only**, không sửa/xoá.
- Sự kiện không đổi `OrderStatus` (PE01, PE02, PE06…) ghi dòng với `OldStatus = NewStatus` và `ActionCode` riêng (như `UploadPaymentProof` hiện làm, `OrderActionCommands.cs:159`).
- `ChangedByRole` lấy từ JWT (`ICurrentUserService.Role`) hoặc `System`.

## 7. Idempotency (BR-ORD-07)

- **Tạo đơn:** header `Idempotency-Key` (GUID, tùy chọn nhưng FE luôn gửi). Bảng `IdempotencyKeys(UserId, Key, RequestHash, OrderId, CreatedAt)` unique `(UserId, Key)`. Gửi lại cùng key + cùng nội dung ⇒ trả lại đơn cũ (200); cùng key khác nội dung ⇒ 409 `IDEMPOTENCY_CONFLICT`. TTL = `OrderPolicy:IdempotencyKeyTtlHours`.
- **Các action khác:** nếu đơn **đã ở trạng thái đích** của action đó, và dòng history gần nhất có cùng `ActionCode` và cùng `ActorUserId` ⇒ trả 200 với trạng thái hiện tại, **không** lặp side effect (không gửi thông báo, không ghi history, không cộng/trừ tồn). Ngược lại ⇒ 409 `ORDER_INVALID_TRANSITION`.
- `[Hiện trạng]` chỉ `complete` idempotent (`OrderActionCommands.cs:390-393`). Các handler khác trả 409 khi gọi lặp (có thể chấp nhận) nhưng `RestoreStock` không idempotent dưới race (GAP-04).

## 8. Concurrency (BR-ORD-06)

- `[Hiện trạng ✗]` không có `RowVersion`/concurrency token (không tìm thấy trong `PassDo.*`, ngoài migrations): hai request song song cùng đọc `PendingSellerConfirmation` (Buyer `cancel` + Seller `confirm`) đều qua guard, request ghi sau thắng, history có hai dòng mâu thuẫn, `RestoreStock` có thể chạy dù đơn thành `Preparing`.
- `[Đích] [Phase P0]` thêm `Order.RowVersion` (`rowversion`) và `IsRowVersion()`. `OrderStateMachine.Apply` + `SaveChanges` bắt `DbUpdateConcurrencyException`: nạp lại, đánh giá lại guard **một lần**; nếu vẫn xung đột ⇒ 409 `ORDER_CONCURRENT_UPDATE`.
- Tạo đơn: giữ unique index lọc `UX_Orders_OneActivePerProduct` làm chốt cuối (BR-PRD-07).
- Job: nạp theo lô, mỗi đơn xử lý trong transaction riêng, cùng cơ chế row version (BR-TMO-02).

## 9. Nhãn tiếng Việt

`[Hiện trạng]` FE chỉ có một bộ nhãn dùng cho cả hai phía (`frontend/src/lib/orderStatus.ts:11-23`) và thiếu 3 trạng thái mới. `[Đích] [Phase P2]` hai bộ nhãn theo góc nhìn, đặt trong cùng file, hàm `getStatusLabel(status, perspective)`.

| OrderStatus | Buyer thấy | Seller thấy | Tone |
|---|---|---|---|
| `AwaitingPayment` | Chờ bạn thanh toán | Chờ người mua thanh toán | warn |
| `PendingSellerConfirmation` | Chờ người bán xác nhận | Cần bạn xác nhận đơn | warn |
| `Preparing` | Người bán đang chuẩn bị hàng | Cần chuẩn bị hàng | warn |
| `ReadyForShipment` | Chờ bàn giao cho vận chuyển | Cần bàn giao cho đơn vị vận chuyển | warn |
| `Shipping` | Đang giao đến bạn | Đang vận chuyển | info |
| `Delivered` | Đã giao — vui lòng xác nhận | Đã giao — chờ người mua xác nhận | success |
| `Completed` | Hoàn tất | Hoàn tất | success |
| `Cancelled` | Đã hủy | Đã hủy | danger |
| `DeliveryFailed` | Giao hàng thất bại | Giao hàng thất bại | danger |
| `ReturnRequested` | Đã gửi yêu cầu trả hàng | Người mua yêu cầu trả hàng | warn |
| `Returning` | Đang trả hàng cho người bán | Hàng đang được trả về | warn |
| `Returned` | Người bán đã nhận hàng trả | Đã nhận hàng trả — cần hoàn tiền | warn |
| `Refunded` | Đã hoàn tiền | Đã hoàn tiền | danger |
| `Disputed` | Đang khiếu nại — chờ PassDo xử lý | Đang khiếu nại — chờ PassDo xử lý | danger |

Nhãn `PaymentStatus` hai phía ở [04](04-payment-refund.md) §2.

## 10. Flow chi tiết: Seller xác nhận / từ chối đơn (T07, T08)

- **Actor:** Seller (hoặc Admin, BR-ORD-12). **Trigger:** bấm *Xác nhận* hoặc *Từ chối* trên đơn.
- **Precondition:** `Status = PendingSellerConfirmation`; với bank transfer, `Payment.Status = Paid` (đã qua T03).
- **Main flow (T07):** `POST /confirm` → machine kiểm tra → `Status = Preparing`, `ConfirmedAt` → history → outbox N06 → 200 `OrderDetailDto`.
- **Alternative (T08):** `POST /reject` với `reasonCode ∈ {OutOfStock, SoldElsewhere, CannotDeliver, WrongPrice, Other}` (`OrderRejectReason.cs`); `Other` ⇒ `reasonNote` bắt buộc ≤ 500 ký tự (`OrderActionCommands.cs:37-48`) `[Hiện trạng ✓]`. Sản phẩm → `Active`; nếu đã `Paid` ⇒ `RefundPending` (BR-PAY-07).
- **Exception:** Buyer hủy đồng thời → request thứ hai nhận 409 `ORDER_CONCURRENT_UPDATE` hoặc `ORDER_INVALID_TRANSITION`.
- **Postcondition:** `Preparing` hoặc `Cancelled`; sản phẩm tương ứng.
- **Business rules:** BR-ORD-01, BR-ORD-05, BR-ORD-10, BR-PAY-07, BR-PRD-05, BR-NTF-01.
- **Errors:** 403 `ORDER_FORBIDDEN`; 404 `ORDER_NOT_FOUND`; 409 `ORDER_INVALID_TRANSITION`; 400 `VALIDATION_FAILED` ("Vui lòng nhập lý do khi chọn 'Khác'.").

## 11. Flow chi tiết: Buyer hủy đơn (T04, T09)

- **Actor:** Buyer. **Trigger:** *Hủy đơn* trên đơn của mình. `[Hiện trạng ✓]` cho phép ở `AwaitingPayment|PendingSellerConfirmation` (`OrderActionCommands.cs:209-212`).
- **Precondition:** T04: `Payment.Status = Unpaid`. T09: Seller chưa xác nhận.
- **Main flow:** `POST /cancel {reason, refundAccount?}` → machine → `Cancelled`, `CancelledAt`, `CancellationReason` → Product `Active` → (nếu `Paid`) `RefundPending` → history → outbox.
- **Exception:** `Payment.Status = AwaitingConfirmation` ở `AwaitingPayment` ⇒ 409 `PAYMENT_PROOF_PENDING` "Bạn đã gửi minh chứng thanh toán. Vui lòng chờ người bán xử lý hoặc liên hệ hỗ trợ." (tránh Buyer hủy trong khi Seller đã nhận tiền).
- **Postcondition:** `Cancelled`; sản phẩm `Active`.
- **Rules:** BR-ORD-09, BR-PRD-05, BR-PAY-07.

## 12. Flow chi tiết: Hoàn tất đơn (T19, T20)

- **Actor:** Buyer (T19), System (T20). Admin thay mặt có `reasonNote` (BR-ORD-12).
- **Precondition:** `Status = Delivered`; không có ReturnRequest/Dispute đang mở.
- **Trigger:** Buyer bấm *Xác nhận hoàn tất* hoặc job `AutoCompleteJob` khi `now ≥ AutoCompleteAt`.
- **Main flow:** → `Completed`, `CompletedAt` → Product `Sold` → mở review cho cả hai (BR-TRU-01) → outbox N15 + nhắc review N31.
- **Alternative:** Buyer gọi lặp ⇒ 200 idempotent (`[Hiện trạng ✓]` `OrderActionCommands.cs:390-393`).
- **Exception:** `Status ≠ Delivered` ⇒ 409 `ORDER_INVALID_TRANSITION`.
- **Postcondition:** `Completed`; sản phẩm `Sold`.
- **Rules:** BR-ORD-14, BR-ORD-15, BR-PRD-04, BR-TMO-02.

## 13. Danh mục lỗi chuẩn (áp dụng cho toàn bộ endpoint đơn hàng)

`[Hiện trạng]` `ExceptionHandlingMiddleware` ánh xạ `Validation → 400`, `NotFound → 404`, `Unauthorized → 401`, `Forbidden → 403`, `Conflict → 409`, còn lại 500 (`ExceptionHandlingMiddleware.cs:38-66`); thông báo hiện là tiếng Anh, không có mã lỗi. `[Đích] [Phase P0]` thêm trường `code` vào `ApiResponse.Fail` (additive) và thông báo tiếng Việt.

| HTTP | `code` | Thông báo (VN) |
|---|---|---|
| 400 | `VALIDATION_FAILED` | Dữ liệu không hợp lệ. (kèm danh sách lỗi theo trường) |
| 401 | `UNAUTHENTICATED` | Vui lòng đăng nhập để tiếp tục. |
| 403 | `ORDER_FORBIDDEN` | Bạn không có quyền thực hiện thao tác này với đơn hàng. |
| 404 | `ORDER_NOT_FOUND` | Không tìm thấy đơn hàng. |
| 409 | `ORDER_INVALID_TRANSITION` | Đơn hàng đang ở trạng thái “{trạng thái}”, không thể thực hiện thao tác này. |
| 409 | `ORDER_CONCURRENT_UPDATE` | Đơn hàng vừa được cập nhật bởi người khác. Vui lòng tải lại trang. |
| 409 | `IDEMPOTENCY_CONFLICT` | Yêu cầu trùng khóa nhưng khác nội dung. |
| 409 | `PRODUCT_NOT_AVAILABLE` | Sản phẩm không còn khả dụng. |
| 409 | `PRODUCT_HAS_ACTIVE_ORDER` | Sản phẩm đang có đơn hàng khác. |
| 409 | `SELF_PURCHASE` | Bạn không thể mua sản phẩm của chính mình. |
| 409 | `PAYMENT_PROOF_REQUIRED` | Người mua chưa gửi minh chứng thanh toán. |
| 409 | `PAYMENT_PROOF_PENDING` | Bạn đã gửi minh chứng thanh toán. Vui lòng chờ người bán xử lý hoặc liên hệ hỗ trợ. |
| 409 | `PAYMENT_METHOD_NOT_ACCEPTED` | Người bán không chấp nhận phương thức thanh toán này. |
| 409 | `RETURN_WINDOW_EXPIRED` | Đã quá thời hạn yêu cầu trả hàng. |
| 409 | `RETURN_ALREADY_REQUESTED` | Đơn hàng này đã có yêu cầu trả hàng. |
| 409 | `REFUND_NOT_PENDING` | Đơn hàng này không có khoản hoàn tiền đang chờ. |
| 413 | `UPLOAD_TOO_LARGE` | Tệp vượt quá dung lượng cho phép. |
| 415 | `UPLOAD_INVALID_FILE` | Chỉ chấp nhận ảnh JPG, PNG, WEBP. |
| 429 | `RATE_LIMITED` | Bạn thao tác quá nhanh. Vui lòng thử lại sau. |

## 14. Đối chiếu hiện trạng theo transition

| T | Hiện trạng | Tham chiếu |
|---|---|---|
| T01, T02 | Có; thiếu `Idempotency-Key`; `Quantity` > 1 được phép | `CreateOrderCommand.cs:149-151,86` |
| T03 | Có nhưng guard sai (BR-PAY-04) | `OrderActionCommands.cs:120-140` (guard `:124`) |
| T04, T09 | Có (T04 không chặn khi đã gửi minh chứng) | `:205-224` |
| T05, T08 | Có; không có `RefundPending` | `:182-203` |
| T06, T10, T12(System), T14(System), T20, T25, T28(System), T29, T30(System) | **Không có** (không có job nền) | `Program.cs:95-121` |
| T07 | Có | `:163-180` |
| T11 | Có | `:226-248` |
| T12, T14 (Seller/Admin) | **Không có** — Seller kẹt ở `Preparing`/`ReadyForShipment` | — |
| T13 | Có; `DeliveryPersonName/Phone` bắt buộc dù đi hãng | `:250-313`, validator `:60-86` |
| T15 | Có | `:315-381` |
| T16 | Có nhưng không bắt lý do | `:322-325` |
| **Seller → Delivered** | **Đang cho phép** (vi phạm BR-ORD-08) | `:320-325`; FE `OrderDetailPage.tsx:430-433` |
| T17 | Không có | — |
| T18 | Có; không bắt bằng chứng; dùng type `OrderCancelled` | `:421-438` |
| T19 | Có | `:383-419` |
| T21–T33 | **Không có** (và 3 trạng thái chưa có trong enum) | — |
