# 06 — Trả hàng & Khiếu nại

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | Nguyên tắc thiết kế (`ReturnRequested(11)`, `Returning(12)`, `Disputed(13)`); `docs/issues/PASSDO-18-disputes.md` (kế hoạch, chưa làm); `OrderStatus.cs` (chỉ có `Returned`, `Refunded`, không code nào set); [03](03-order-lifecycle-state-machine.md) T21–T33 |

`[Hiện trạng ✗]` toàn bộ luồng này **chưa tồn tại**: không có endpoint, entity `Return/Dispute`, ba trạng thái mới, UI. `Returned`/`Refunded` có trong enum nhưng không handler nào set (grep `OrderStatus.Returned|Refunded` chỉ gặp `OrderStatusTransitions.cs`). Mọi mục dưới là `[Đích] [Phase P4]`; Admin console thuộc `[Phase P5]`.

## 1. Phân biệt Return và Dispute

| | Return (T21) | Dispute (T22) |
|---|---|---|
| Mục đích | Buyer muốn trả hàng lấy lại tiền, cần Seller đồng ý | Buyer khiếu nại để Admin phán quyết ngay |
| Lý do dùng | `NotAsDescribed, Damaged, Counterfeit, WrongItem, Other` | `NotReceived, NotAsDescribed, Damaged, Counterfeit, WrongItem, Other` |
| Hàng đi đâu | Buyer gửi trả Seller | Admin quyết định |
| Nếu Seller từ chối | Tự động thành Dispute (T24/T25) | — |

- **Không có "đổi ý"**: trả hàng chỉ cho lỗi hàng/giao sai (OQ-02).
- Thời hạn: cả T21 và T22 chỉ trong `ReturnWindowDays` kể từ `DeliveredAt` (BR-RET-01). Hết hạn ⇒ T20 tự hoàn tất; khiếu nại sau đó ngoài phạm vi (OQ-09).

## 2. Mô hình dữ liệu mục tiêu (additive)

```mermaid
erDiagram
    ORDER ||--o| RETURN_REQUEST : has
    ORDER ||--o{ DISPUTE : has
    DISPUTE ||--o{ DISPUTE_EVIDENCE : has
    RETURN_REQUEST ||--o{ ATTACHMENT : evidence
    RETURN_REQUEST {
        guid Id PK
        guid OrderId FK
        string ReasonCode
        string ReasonNote
        string Status "Requested|Accepted|Rejected|Withdrawn|Shipped|Received|Expired"
        datetime RequestedAt
        datetime SellerDueAt
        string ReturnCarrier
        string ReturnTrackingCode
        datetime ReturnShippedAt
        datetime ReturnShipDueAt
        string RefundBankName
        string RefundAccountNumber
        string RefundAccountHolder
        bool Withdrawn
    }
    DISPUTE {
        guid Id PK
        guid OrderId FK
        string OpenedByType "Buyer|Seller|System"
        string ReasonCode
        string Status "Open|UnderReview|Resolved"
        string Resolution "SellerWins|ReturnAndRefund|RefundOnly"
        string ResolutionNote
        guid ResolvedByAdminId
        datetime ResponseDueAt
        datetime ResolveDueAt
    }
    DISPUTE_EVIDENCE {
        guid Id PK
        guid DisputeId FK
        guid SubmittedByUserId
        string Role "Buyer|Seller|Admin"
        string Kind "Image|Video|Text|Tracking"
        guid AttachmentId
        string Text
    }
```

`Attachment` dùng chung ([10](10-security-data-integrity.md) §4). Tất cả nullable/mới, không đụng bảng cũ ngoài cột bổ sung ở [12](12-redesign-blueprint.md).

## 3. Quy tắc

| Rule | Nội dung |
|---|---|
| BR-RET-01 | Yêu cầu trả/khiếu nại chỉ khi `Delivered` và `now ≤ DeliveredAt + ReturnWindowDays`; ngoài ra 409 `RETURN_WINDOW_EXPIRED`. |
| BR-RET-02 | Yêu cầu trả phải có `reasonCode` (enum), `reasonNote` ≤ 1000 ký tự, ≥ `ReturnEvidenceMin` ảnh/video, và `refundAccount` (ngân hàng, số TK, chủ TK). |
| BR-RET-03 | Seller phản hồi trong `SellerReturnResponseHours`: chấp nhận ⇒ `Returning` (T23); từ chối (kèm lý do) ⇒ `Disputed` (T24); quá hạn ⇒ `Disputed` (T25, lý do `SellerNoResponse`) — OQ-06. |
| BR-RET-04 | Buyer gửi hàng trả trong `ReturnShipDeadlineDays` kể từ T23 và nhập hãng + mã vận đơn (`POST /return-shipment`); không gửi kịp ⇒ T29 tự hoàn tất đơn, không hoàn tiền. |
| BR-RET-05 | Phí vận chuyển trả hàng: mặc định Seller chịu khi lý do thuộc lỗi hàng (mọi lý do Return hợp lệ); Buyer ghi chi phí thực tế trong `reasonNote`/evidence và Seller hoàn cùng khoản hoàn tiền (OQ-04). Tiền hoàn mặc định = `Payment.Amount`. |
| BR-RET-06 | Seller xác nhận nhận hàng trả (T27) ⇒ Order `Returned`, Payment → `RefundPending`; Seller có `RefundProofDueDays` để hoàn tiền (BR-PAY-08). |
| BR-RET-07 | Mỗi đơn chỉ có một `ReturnRequest`; Buyer rút (T26) một lần, không mở lại. Sau T26: `AutoCompleteAt = now + ReturnWithdrawGraceHours`. |
| BR-RET-08 | Đơn đang `ReturnRequested/Returning/Disputed` không bị `AutoCompleteJob` hoàn tất; sản phẩm giữ `Reserved`. |
| BR-RET-09 | Seller nhận hàng trả mà báo sai/hư/thiếu (T28) phải kèm bằng chứng; quá `ReturnReceiveConfirmDays` kể từ khi Buyer nhập mã gửi trả mà Seller im lặng ⇒ T28 System mở Dispute. |
| BR-DSP-01 | Dispute mở bởi: Buyer (T22), Seller (T24, T28), System (T25, T28). Mỗi đơn tối đa một Dispute `Open/UnderReview` tại một thời điểm. |
| BR-DSP-02 | Evidence: ảnh JPG/PNG/WEBP, video MP4 ≤ `EvidenceMaxSizeMB`, văn bản ≤ 2000 ký tự, mã vận đơn; mỗi bên ≤ `EvidenceMaxFiles`; **append-only**, không sửa/xoá (BR-DSP-06). |
| BR-DSP-03 | Chỉ Admin phán quyết: `SellerWins ⇒ T31 Completed`; `ReturnAndRefund ⇒ T32 Returning`; `RefundOnly ⇒ Payment RefundPending ⇒ T33 Refunded`. Không hoàn một phần ở giai đoạn này (OQ-08). |
| BR-DSP-04 | SLA: bên bị khiếu nại phản hồi trong `DisputeResponseHours`; Admin phán quyết trong `DisputeResolveSlaDays`; quá hạn ⇒ nhắc Admin (N32) và hiển thị cảnh báo ở hàng đợi. |
| BR-DSP-05 | Phán quyết bắt buộc `resolutionNote` (lý do) và được ghi audit log. |
| BR-DSP-06 | Evidence bất biến sau khi nộp; Admin chỉ có thể *ẩn* khi vi phạm (ghi audit), không xoá. |

## 4. Flow: Yêu cầu trả hàng (T21)

- **Actor:** Buyer.
- **Precondition:** Order `Delivered`; trong cửa sổ trả; chưa có ReturnRequest (BR-RET-07).
- **Trigger:** *Yêu cầu trả hàng* trên đơn.
- **Main flow:** Buyer upload evidence (`POST /orders/{id}/attachments?kind=ReturnEvidence`) → `POST /orders/{id}/request-return {reasonCode, reasonNote, evidenceIds[], refundAccount}` → tạo `ReturnRequest(Requested)` → Order `ReturnRequested` → xoá `AutoCompleteAt`, đặt `SellerDueAt` → history T21 → N16.
- **Alternative:** Buyer rút (T26) trước khi Seller phản hồi.
- **Exception:** ngoài cửa sổ ⇒ 409 `RETURN_WINDOW_EXPIRED` "Đã quá thời hạn yêu cầu trả hàng."; trùng ⇒ 409 `RETURN_ALREADY_REQUESTED`; thiếu bằng chứng ⇒ 400.
- **Postcondition:** `ReturnRequested`; sản phẩm `Reserved`.
- **Rules:** BR-RET-01, BR-RET-02, BR-RET-07, BR-RET-08.

## 5. Flow: Seller phản hồi (T23/T24/T25)

- **Actor:** Seller (Admin thay mặt); System khi quá hạn.
- **Precondition:** `ReturnRequested`; `now ≤ SellerDueAt` (System xử lý sau hạn).
- **Main flow chấp nhận:** `POST /accept-return` → `ReturnRequest.Status = Accepted`, Order `Returning`, `ReturnShipDueAt` → N18 (kèm địa chỉ nhận lại hàng = `PickupAddress` snapshot).
- **Alternative từ chối:** `POST /reject-return {reasonNote}` → tạo `Dispute(OpenedByType=Seller)`, Order `Disputed` → N17 tới Buyer và Admin.
- **Exception:** quá hạn ⇒ `ReturnResponseTimeoutJob` thực hiện T25 (lý do `SellerNoResponse`).
- **Postcondition:** `Returning` hoặc `Disputed`.
- **Rules:** BR-RET-03, BR-DSP-01.

## 6. Flow: Gửi trả & nhận hàng trả (T27/T28/T29)

1. Buyer: `POST /orders/{id}/return-shipment {carrier, trackingCode}` (không đổi `OrderStatus`; ghi `ShipmentEvent(ReturnShipped)` và history `ActionCode=ReturnShipment`).
2. Seller nhận hàng: `POST /confirm-return-received` ⇒ T27 `Returned`, PE05 `RefundPending`, N20, N21.
3. Hàng có vấn đề: `POST /report-return-issue {reasonNote, evidenceIds[]}` ⇒ T28 `Disputed`.
4. Buyer không gửi kịp `ReturnShipDueAt` ⇒ `ReturnShipTimeoutJob` T29 `Completed`; Product `Sold`; N25.
5. Hoàn tiền: PE06 → PE07 → T30 ([04](04-payment-refund.md) §6.2).

- **Postcondition (thành công):** `Refunded`, Payment `Refunded`, Product `Hidden` (BR-PRD-06).
- **Errors:** 409 `ORDER_INVALID_TRANSITION`; 400 thiếu mã vận đơn ("Vui lòng nhập mã vận đơn trả hàng.").

## 7. Flow: Khiếu nại (T22, và các Dispute tự tạo)

- **Actor:** Buyer (T22); Admin phán quyết.
- **Precondition:** T22: `Delivered`, trong cửa sổ.
- **Trigger:** *Khiếu nại* (ví dụ chưa nhận được hàng dù hãng báo đã giao, hàng giả).
- **Main flow:** `POST /orders/{id}/dispute {reasonCode, reasonNote, evidenceIds[]}` → `Dispute(Open)`, Order `Disputed`, `DisputeResponseDueAt` → N17 (Seller, Admin) → Seller phản hồi + evidence trong `DisputeResponseHours` → Admin xem `GET /api/admin/disputes/{id}` (toàn bộ evidence, history, snapshot tin đăng BR-PRD-09, ShipmentEvents) → `POST /api/admin/disputes/{id}/resolve {resolution, resolutionNote}`.
- **Kết quả:**

| `resolution` | Order | Payment | Product |
|---|---|---|---|
| `SellerWins` | T31 → `Completed` | Giữ `Paid` | `Sold` |
| `ReturnAndRefund` | T32 → `Returning`; sau đó T27 → T30 | `RefundPending` khi hàng về | `Hidden` khi `Refunded` |
| `RefundOnly` | Giữ `Disputed` → T33 `Refunded` khi tiền hoàn xong | `RefundPending` ngay lúc phán quyết | `Hidden` |

- **Exception:** bên bị khiếu nại không phản hồi ⇒ Admin vẫn phán quyết dựa trên evidence hiện có; ghi nhận "không phản hồi".
- **Postcondition:** Dispute `Resolved`; cả hai nhận N24; `resolution` ảnh hưởng chỉ số uy tín (BR-TRU-04).
- **Rules:** BR-DSP-01…06, BR-RET-08.
- **Errors:** 403 (không phải Admin cho `resolve`); 409 `DISPUTE_NOT_OPEN` "Khiếu nại này đã được giải quyết."; 400 thiếu `resolutionNote`.

## 8. Ma trận SLA

Giá trị ở [08](08-timeouts-policy-config.md). Tên key: `ReturnWindowDays`, `SellerReturnResponseHours`, `ReturnShipDeadlineDays`, `ReturnReceiveConfirmDays`, `ReturnWithdrawGraceHours`, `DisputeResponseHours`, `DisputeResolveSlaDays`, `RefundProofDueDays`, `RefundConfirmTimeoutDays`.

| Mốc | Bên phải hành động | Quá hạn thì |
|---|---|---|
| Cửa sổ trả hàng | Buyer | T20 tự `Completed` |
| `SellerDueAt` | Seller | T25 → `Disputed` |
| `ReturnShipDueAt` | Buyer | T29 → `Completed` |
| `ReturnReceiveConfirmDays` | Seller | T28 → `Disputed` |
| `DisputeResponseDueAt` | Bên bị khiếu nại | Admin xử theo evidence hiện có |
| `ResolveDueAt` | Admin | Cảnh báo hàng đợi (N32) |
| `RefundProofDueAt` | Seller | Leo thang Admin (N29, N32) |
| `RefundConfirmTimeoutDays` | Buyer | T30 tự xác nhận (System) |
