# 04 — Thanh toán & Hoàn tiền

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | `PaymentStatus.cs`, `PaymentMethod.cs`, `OrderPayment.cs`, `OrderActionCommands.cs:120-161,340-349`, `CreateOrderCommand.cs:97-106,215-223`, `OrderMapper.cs` (Payment/Bank snapshot), `OrdersController.cs:80-92`, `frontend/src/pages/OrderDetailPage.tsx:356-374` |

## 1. Phương thức & mô hình tiền

| Phương thức | Khi tạo đơn | Khi nào `Paid` |
|---|---|---|
| `BankTransfer` | Order `AwaitingPayment`, Payment `Unpaid` (BR-PAY-01) | Seller xác nhận đã nhận tiền (T03) |
| `CashOnDelivery` | Order `PendingSellerConfirmation`, Payment `Unpaid` (BR-PAY-01) | Khi đơn `Delivered` (T15/T16/T17, BR-PAY-05) |

- Người bán chọn phương thức chấp nhận (`AcceptedPaymentOption`), `[Hiện trạng ✓]` `CreateOrderCommand.cs:97-101`.
- **PassDo không giữ tiền** (BR-PAY-09, ADR-02): Buyer chuyển trực tiếp vào tài khoản Seller. Hệ quả và rủi ro ở §6.
- Số tiền thanh toán = `GrandTotal` do server tính (BR-PAY-06, BR-ORD-02) `[Hiện trạng ✓]` `CreateOrderCommand.cs:140-147,215-219`.
- Nội dung chuyển khoản `PASSDO {OrderCode}` (BR-PAY-02) `[Hiện trạng ✓]` `:220-222`.
- Snapshot tài khoản ngân hàng Seller vào đơn (BR-ORD-04) `[Hiện trạng ✓]` `:199-202`; Buyer chỉ thấy số tài khoản đầy đủ nếu là bên tham gia (`OrderMapper.cs`, `GetOrderByIdQuery.cs:52-56`).

## 2. `PaymentStatus`

| Số | Tên | Nhãn Buyer | Nhãn Seller | Nhãn |
|---|---|---|---|---|
| 0 | `Unpaid` | Chưa thanh toán | Chưa thanh toán | `[Hiện trạng]` |
| 1 | `AwaitingConfirmation` | Chờ người bán xác nhận tiền | Cần xác nhận đã nhận tiền | `[Hiện trạng]` |
| 2 | `Paid` | Đã thanh toán | Đã nhận tiền | `[Hiện trạng]` |
| 3 | `Refunded` | Đã hoàn tiền | Đã hoàn tiền | `[Hiện trạng]` (chưa code nào set) |
| 4 | `RefundPending` | Chờ hoàn tiền | Cần hoàn tiền cho người mua | `[Đích] [Phase P1]` |

`[Hiện trạng]` FE chỉ có 4 nhãn một phía, thiếu `RefundPending` (`frontend/src/lib/orderStatus.ts:70-75`).

```mermaid
stateDiagram-v2
    [*] --> Unpaid : Tạo đơn
    Unpaid --> AwaitingConfirmation : PE01 Buyer gửi minh chứng
    AwaitingConfirmation --> Unpaid : PE02 Seller từ chối minh chứng
    AwaitingConfirmation --> Paid : PE03 Seller xác nhận đã nhận tiền
    Unpaid --> Paid : PE04 COD khi Delivered
    AwaitingConfirmation --> RefundPending : PE05 Đơn bị hủy hoặc từ chối
    Paid --> RefundPending : PE05 Hủy, giao thất bại, trả hàng, khiếu nại
    RefundPending --> RefundPending : PE06 Seller gửi minh chứng hoàn tiền
    RefundPending --> Refunded : PE07 Hoàn tiền được xác nhận
    Refunded --> [*]
```

## 3. Payment events

| ID | Từ → Đến | Actor | Endpoint | Guard | Order status | Notif |
|---|---|---|---|---|---|---|
| PE01 | `Unpaid` → `AwaitingConfirmation` | Buyer | `POST /api/orders/{id}/payment-proof` `{attachmentId}` | Order `AwaitingPayment`; `BankTransfer`; attachment thuộc đơn, loại `PaymentProof`, do chính Buyer tải; chưa quá `PaymentDueAt` | Giữ `AwaitingPayment` | N03 |
| PE02 | `AwaitingConfirmation` → `Unpaid` | Seller, Admin | `POST /api/orders/{id}/reject-payment-proof` `{reasonCode, reasonNote?}` | Order `AwaitingPayment`; số lần từ chối < `ProofMaxAttempts` | Giữ `AwaitingPayment`; `PaymentDueAt` **không** gia hạn | N04 |
| PE03 | `AwaitingConfirmation` → `Paid` | Seller, Admin | `POST /api/orders/{id}/confirm-payment` | BR-PAY-04 | T03 | N05, N02 |
| PE04 | `Unpaid` → `Paid` | Buyer / Admin / Carrier | trong T15, T16, T17 | `PaymentMethod = CashOnDelivery` | T15/T16/T17 | — |
| PE05 | `AwaitingConfirmation`/`Paid` → `RefundPending` | System (trong transition) | trong T05, T08, T09, T10, T12, T14, T18, T27, T33 | BR-PAY-07 | theo transition | N21 |
| PE06 | `RefundPending` (+ `RefundProof`) | Seller | `POST /api/orders/{id}/refund-proof` `{attachmentId}` | Payment `RefundPending`; Seller của đơn | Không đổi | N22 |
| PE07 | `RefundPending` → `Refunded` | Buyer, System, Admin | `POST /api/orders/{id}/confirm-refund`; job `RefundConfirmJob` | Payment `RefundPending`; đã có `RefundProof` (Buyer/Admin) hoặc quá `RefundConfirmTimeoutDays` kể từ `RefundProof` (System) | T30/T33 nếu đang trong luồng trả hàng/khiếu nại; ngược lại giữ nguyên `Cancelled`/`DeliveryFailed` | N23 |

## 4. Quy tắc

| Rule | Nội dung | Nhãn |
|---|---|---|
| BR-PAY-01 | `BankTransfer` ⇒ Order `AwaitingPayment` + Payment `Unpaid`; `CashOnDelivery` ⇒ Order `PendingSellerConfirmation` + Payment `Unpaid`. | `[Hiện trạng ✓]` `CreateOrderCommand.cs:149-155` |
| BR-PAY-02 | Nội dung chuyển khoản `PASSDO {OrderCode}`. | `[Hiện trạng ✓]` |
| BR-PAY-03 | Minh chứng là **tệp ảnh do Buyer tải lên PassDo** (attachment), không phải URL tự do; JPG/PNG/WEBP, ≤ `ProofMaxSizeMB`. | `[Hiện trạng ✗]` API nhận chuỗi URL ≤ 500 ký tự (`UploadPaymentProofCommandValidator` `OrderActionCommands.cs:55-58`), FE là ô nhập URL (`OrderDetailPage.tsx:358-366`), không có endpoint upload minh chứng; `[Đích] [Phase P1]` |
| BR-PAY-04 | `confirm-payment` chỉ hợp lệ khi **đồng thời**: Order `AwaitingPayment`, `PaymentMethod = BankTransfer`, `Payment.Status = AwaitingConfirmation`, có minh chứng. | `[Hiện trạng ✗]` guard dùng `&&` nên chỉ bị chặn khi **cả hai** sai (`OrderActionCommands.cs:124`) — xem §5; `[Đích] [Phase P0]` |
| BR-PAY-05 | COD: `Paid` khi đơn `Delivered`, do Buyer xác nhận (hoặc Admin/Carrier); **không** do Seller. | `[Hiện trạng]` đang đặt `Paid` ở `ConfirmDelivered` kể cả khi Seller bấm (`:340-349`); `[Đích] [Phase P1]` |
| BR-PAY-06 | `Payment.Amount = Order.GrandTotal`, bất biến sau khi tạo. | `[Hiện trạng ✓]` |
| BR-PAY-07 | Đơn bị hủy/từ chối/giao thất bại/trả hàng/khiếu nại-hoàn tiền mà Payment đã `AwaitingConfirmation` hoặc `Paid` ⇒ Payment → `RefundPending`; Buyer cung cấp tài khoản nhận hoàn. | `[Hiện trạng ✗]` không có trạng thái/luồng hoàn tiền; `Refunded` không bao giờ được set; `[Đích] [Phase P1]` |
| BR-PAY-08 | Hoàn tiền do Seller chuyển khoản lại, upload `RefundProof`; Buyer xác nhận hoặc tự xác nhận sau `RefundConfirmTimeoutDays`; Seller quá hạn `RefundProofDueDays` ⇒ leo thang Admin (N29, N32). | `[Đích] [Phase P1/P4]` |
| BR-PAY-09 | PassDo không giữ tiền (không escrow); trách nhiệm tiền ở Buyer↔Seller, PassDo ghi nhận và điều phối. | `[Đích]` ADR-02 |
| BR-PAY-10 | Seller được báo khi có minh chứng mới (N03); Buyer được báo khi tiền được xác nhận/minh chứng bị từ chối (N05, N04). | `[Hiện trạng ✗]` `UploadPaymentProof` và `ConfirmPayment` không gửi thông báo nào (`OrderActionCommands.cs:120-161`); `[Phase P2]` |
| BR-PAY-11 | Seller từ chối minh chứng (PE02) tối đa `ProofMaxAttempts` lần; quá số lần ⇒ chỉ còn hủy/Admin. | `[Đích] [Phase P1]` |

## 5. Kiểm tra guard `confirm-payment` (BR-PAY-04) — kết luận: **sai**

Mã hiện tại (`OrderActionCommands.cs:124-127`):

```csharp
if (order.Status != OrderStatus.AwaitingPayment && order.PaymentStatus != PaymentStatus.AwaitingConfirmation)
    throw new ConflictException("Order is not awaiting payment confirmation.");
```

Ném lỗi chỉ khi **cả hai** điều kiện sai. Bảng chân trị cho đơn bank transfer:

| `Status` | `PaymentStatus` | Mong đợi | Thực tế |
|---|---|---|---|
| `AwaitingPayment` | `Unpaid` (Buyer **chưa** gửi minh chứng) | 409 | **Cho qua** → `Paid`, sang `PendingSellerConfirmation` |
| `AwaitingPayment` | `AwaitingConfirmation` | cho qua | cho qua |
| `PendingSellerConfirmation` (hoặc trạng thái khác) | `AwaitingConfirmation` | 409 | cho qua (nếu từng xảy ra) |
| `PendingSellerConfirmation` | `Paid` | 409 | 409 |

Hệ quả: (a) Seller/Admin có thể "xác nhận" khi chưa có minh chứng, tức bỏ qua chứng cứ giao dịch; (b) guard cũng không kiểm tra `PaymentMethod`, `ProofImageUrl`; (c) UI chỉ hiện nút khi có `AwaitingConfirmation` (`OrderDetailPage.tsx:392`) nên lỗi chỉ lộ qua gọi API trực tiếp. Không thấy unit test cho `ConfirmPaymentCommand` (grep `backend/tests/**/*.cs` `Chưa xác minh` đầy đủ) `[Hiện trạng ✗]`.

Guard đích: `Status == AwaitingPayment && PaymentMethod == BankTransfer && Payment.Status == AwaitingConfirmation && Payment.ProofAttachmentId != null`; sai bất kỳ ⇒ 409 `PAYMENT_PROOF_REQUIRED` hoặc `ORDER_INVALID_TRANSITION`.

## 6. Sequence diagram

### 6.1. Chuyển khoản — luồng thành công

```mermaid
sequenceDiagram
    autonumber
    participant B as Buyer
    participant API as PassDo API
    participant S as Seller
    B->>API: POST /orders (BankTransfer) + Idempotency-Key
    API-->>B: 200 Order AwaitingPayment, hạn thanh toán, STK Seller, nội dung CK
    API-->>B: N01 hướng dẫn thanh toán
    B->>B: Chuyển khoản qua ngân hàng
    B->>API: POST /orders/id/attachments (ảnh biên lai)
    API-->>B: attachmentId
    B->>API: POST /orders/id/payment-proof (attachmentId)
    API-->>S: N03 có minh chứng cần xác nhận
    S->>API: POST /orders/id/confirm-payment
    API->>API: Guard BR-PAY-04, T03, Payment Paid, outbox
    API-->>B: N05 đã xác nhận thanh toán
    API-->>S: N02 đơn cần xác nhận
```

### 6.2. Hoàn tiền sau trả hàng

```mermaid
sequenceDiagram
    autonumber
    participant B as Buyer
    participant API as PassDo API
    participant S as Seller
    S->>API: POST /orders/id/confirm-return-received (T27)
    API->>API: Order Returned, Payment RefundPending (PE05)
    API-->>S: N21 cần hoàn tiền trong RefundProofDueDays
    API-->>B: N20 + N21 chờ hoàn tiền
    S->>S: Chuyển khoản hoàn tiền vào refundAccount của Buyer
    S->>API: POST /orders/id/refund-proof (attachmentId) (PE06)
    API-->>B: N22 người bán đã hoàn tiền
    alt Buyer xác nhận
        B->>API: POST /orders/id/confirm-refund
    else Buyer im lặng quá RefundConfirmTimeoutDays
        API->>API: RefundConfirmJob
    end
    API->>API: T30 Order Refunded, Payment Refunded (PE07), Product Hidden
    API-->>B: N23
    API-->>S: N23
```

## 7. Flow chi tiết: Seller xác nhận tiền (T03/PE03)

- **Actor:** Seller (Admin ngoại lệ). **Trigger:** bấm *Đã nhận tiền* sau khi xem minh chứng.
- **Precondition:** BR-PAY-04.
- **Main flow:** guard → `Payment.Status = Paid`, `ConfirmedAt`, `ConfirmedByUserId`, `Note` → `Order.Status = PendingSellerConfirmation` → history `T03` → outbox N05 (Buyer), N02 (Seller) → 200.
- **Alternative:** Seller không thấy tiền → PE02 `reject-payment-proof` (lý do: `AmountMismatch | NotReceived | Unreadable | Other`) → Buyer nhận N04 và gửi lại.
- **Exception:** Seller im lặng quá `SellerPaymentConfirmSlaHours` ⇒ nhắc Seller (N26) rồi leo thang Admin (N32); **không** tự chuyển trạng thái (OQ-05).
- **Postcondition:** Payment `Paid`; Order `PendingSellerConfirmation`.
- **Rules:** BR-PAY-03/04/10/11, BR-ORD-05.
- **Errors:** 409 `PAYMENT_PROOF_REQUIRED` "Người mua chưa gửi minh chứng thanh toán."; 409 `ORDER_INVALID_TRANSITION`; 403 `ORDER_FORBIDDEN`.

## 8. Rủi ro của mô hình P2P và phương án thay thế

| Rủi ro | Mô tả | Giảm thiểu hiện tại/đích |
|---|---|---|
| Buyer giả biên lai | Ảnh sửa/không có tiền; Seller sai lầm bấm xác nhận | Seller đối chiếu sao kê; PassDo cảnh báo "chỉ xác nhận khi tiền đã vào tài khoản" (UX [07](07-notification-timeline-ux.md)) |
| Seller nhận tiền rồi không giao | Buyer mất tiền | Timeout T12/T14 + RefundPending + chỉ số huỷ Seller ([09](09-trust-reputation.md)); **không có đảm bảo tiền** |
| Seller không hoàn tiền | RefundPending kéo dài | Leo thang Admin; ảnh hưởng uy tín; khoá tài khoản (ngoài phạm vi) |
| Tranh chấp "đã chuyển/chưa nhận" | Không có nguồn xác minh độc lập | Evidence + Admin phán quyết; phương án tự đối soát bên dưới |

| Phương án | Ưu | Nhược | Khuyến nghị |
|---|---|---|---|
| A. P2P + minh chứng (đề xuất P1) | Không phí, không pháp lý bảo quản tiền | Rủi ro ở trên | **Chọn cho P0–P4** |
| B. Cổng thanh toán có giữ tiền (VNPay/MoMo/PayOS) | Escrow thật, hoàn tiền tự động | Phí, KYC Seller, tích hợp lớn, vấn đề pháp lý ví/trung gian | Cân nhắc sau P6 |
| C. Tự động đối soát chuyển khoản (webhook ngân hàng kiểu SePay/Casso) + tài khoản PassDo | T03 tự động, hết vai trò xác nhận thủ công | Vẫn là nhận tiền hộ ⇒ cần xem pháp lý | Nghiên cứu sau P4 |
| D. Chỉ COD cho đơn giá trị cao | Buyer không rủi ro tiền trước | Seller rủi ro giao rồi bị bom; shipper thu hộ cần hãng | Tuỳ chọn cấu hình theo Seller |

Quyết định: ADR-02; câu hỏi OQ-03.
