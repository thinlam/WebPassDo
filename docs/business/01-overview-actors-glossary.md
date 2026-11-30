# 01 — Tổng quan, Actors, Thuật ngữ

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | Yêu cầu thiết kế lại (nguyên tắc thiết kế); `backend/src/PassDo.Domain/Constants/Roles.cs`; `docs/COMMERCE_HANDOVER.md` |

## 1. Tầm nhìn

WebPassDo là chợ C2C đồ cũ: một người dùng vừa đăng bán vừa mua của người khác. Giá trị cốt lõi là **giao dịch an toàn giữa hai người lạ** — người mua chắc chắn biết hàng đang ở đâu, tiền đang ở trạng thái nào; người bán chắc chắn không bị mất hàng khi chưa được thanh toán.

## 2. Nguyên tắc sản phẩm (bất biến, lấy từ yêu cầu)

| # | Nguyên tắc | Rule |
|---|---|---|
| P1 | Vòng đời chính `AwaitingPayment → PendingSellerConfirmation → Preparing → ReadyForShipment → Shipping → Delivered → Completed` | BR-ORD-01, [03](03-order-lifecycle-state-machine.md) |
| P2 | Seller **không** được xác nhận Delivered | BR-ORD-08, BR-SHP-02 |
| P3 | Product chỉ → `Sold` khi đơn `Completed` | BR-PRD-04 |
| P4 | Hàng đơn chiếc (`Quantity = 1`) | BR-PRD-01 |
| P5 | Không có role Shipper nội bộ | BR-SHP-07 |
| P6 | Mọi chuyển trạng thái qua **một** `OrderStateMachine`; ngoài bảng → 409 | BR-ORD-01 |
| P7 | Server tính giá/phí/tổng | BR-ORD-02 |
| P8 | Migration chỉ additive, không sửa migration cũ | [12](12-redesign-blueprint.md) §2 (nguyên tắc triển khai) |

## 3. Phạm vi

**Trong phạm vi:** vòng đời sản phẩm & đơn hàng; thanh toán chuyển khoản/COD; hoàn tiền; vận chuyển (nhập tay + provider interface); trả hàng; khiếu nại; thông báo & timeline; timeout/job; review & uy tín; bảo mật dữ liệu giao dịch.

**Ngoài phạm vi (out-of-scope):**
- Escrow/cổng thanh toán (PassDo không giữ tiền) — xem [ADR-02](14-decision-log.md), OQ-03.
- Đơn nhiều sản phẩm / giỏ hàng, hàng số lượng > 1.
- Hoàn tiền một phần trong khiếu nại (OQ-08).
- Khiếu nại sau `Completed` (OQ-09).
- Kế toán, hoá đơn, thuế.
- Đổi hàng (chỉ trả hàng + hoàn tiền).
- Đấu giá, thương lượng giá trong đơn.

## 4. Actors

| Actor | Mô tả | Cách xác định | Ghi chú |
|---|---|---|---|
| **Guest** | Chưa đăng nhập | Không có JWT | Chỉ xem sản phẩm công khai |
| **Buyer** | User đang mua đơn X | `order.BuyerId == currentUser.Id` | Không phải role; là *vai trò theo đơn* |
| **Seller** | User bán đơn X | `order.SellerId == currentUser.Id` | Như trên |
| **Admin** | Role `Admin` | `Roles.Admin` (`Roles.cs`) | `[Hiện trạng]` Admin được làm mọi thao tác Seller (`OrderActionCommands.cs:579-585`) và Buyer-complete (`:571-577`) mà không cần lý do |
| **System** | Job nền / webhook | Không có user | `[Hiện trạng ✗]` chưa tồn tại: không có `BackgroundService` (xem [11](11-gap-analysis-current-vs-target.md)) |
| **Carrier** | Hãng vận chuyển (qua webhook) | Chữ ký webhook | `[Phase P5]`; không đăng nhập |

Quan hệ: một User có role `User` hoặc `Admin`; Buyer/Seller là vai trò theo từng đơn. Một user không thể là cả Buyer và Seller của cùng một đơn (BR-ORD-03, `CreateOrderCommand.cs:76`).

### 4.1. Ma trận quyền / RACI trên đơn hàng

R = thực hiện, A = chịu trách nhiệm/quyết định cuối, C = được hỏi/cung cấp, I = được báo. `—` = không được phép. (T-id: [03](03-order-lifecycle-state-machine.md).)

| Hành động | T | Buyer | Seller | Admin | System | Carrier |
|---|---|---|---|---|---|---|
| Tạo đơn | T01, T02 | R/A | I | — | — | — |
| Gửi minh chứng thanh toán | PE01 | R/A | I | — | — | — |
| Xác nhận đã nhận tiền | T03 | I | R/A | R (ngoại lệ) | — | — |
| Từ chối minh chứng (yêu cầu gửi lại) | PE02 | I | R/A | R | — | — |
| Hủy đơn (chưa được Seller xác nhận) | T04, T09 | R/A | I | — | — | — |
| Từ chối đơn | T05, T08 | I | R/A | R | — | — |
| Tự hủy do quá hạn | T06, T10 | I | I | I | R | — |
| Xác nhận đơn | T07 | I | R/A | R | — | — |
| Đánh dấu đã chuẩn bị | T11 | I | R/A | R | — | — |
| Hủy sau khi đã xác nhận | T12, T14 | I | R/A | R | R (quá hạn) | — |
| Bàn giao vận chuyển | T13 | I | R/A | R | — | — |
| Xác nhận đã nhận hàng (Delivered) | T15 | R/A | **— (cấm)** | R (T16) | — | R (T17) |
| Báo giao thất bại | T18 | C | R (kèm bằng chứng) | R | — | R |
| Xác nhận hoàn tất | T19 | R/A | I | — | R (T20 tự động) | — |
| Yêu cầu trả hàng / mở khiếu nại | T21, T22 | R/A | I | I | — | — |
| Chấp nhận / từ chối trả hàng | T23, T24 | I | R/A | R | R (T25 quá hạn) | — |
| Rút yêu cầu trả hàng | T26 | R/A | I | — | — | — |
| Xác nhận nhận hàng trả | T27 | I | R/A | R | — | — |
| Báo hàng trả có vấn đề | T28 | I | R | I | R (quá hạn) | — |
| Xác nhận đã nhận hoàn tiền | T30 | R/A | I | R | R (tự động) | — |
| Phán quyết khiếu nại | T31–T33 | I | C | R/A | — | — |
| Gửi bằng chứng khiếu nại | — | R | R | I | — | — |
| Viết đánh giá | [09](09-trust-reputation.md) | R | R | — | — | — |

## 5. Từ điển thuật ngữ (nơi định nghĩa duy nhất)

| Thuật ngữ | Định nghĩa |
|---|---|
| **Order** | Một giao dịch mua một Product. `Quantity = 1` (BR-PRD-01). Entity `Order` (`Order.cs`). |
| **OrderStatus** | Trạng thái vòng đời đơn; 14 giá trị ở [03](03-order-lifecycle-state-machine.md) §2. Lưu dạng chuỗi (`OrderConfiguration.cs:20`). |
| **PaymentStatus** | Trạng thái tiền: `Unpaid, AwaitingConfirmation, Paid, Refunded, RefundPending(4)` ([04](04-payment-refund.md)). |
| **ProductStatus** | `Draft, Active, Reserved, Sold, Hidden, Rejected, PendingReview` ([02](02-product-lifecycle.md)). |
| **Transition (Txx)** | Một chuyển `OrderStatus` hợp lệ trong bảng của `OrderStateMachine`. |
| **Reserved** | Sản phẩm bị giữ cho một đơn active; không ai khác đặt được. |
| **Active order** | Đơn ở trạng thái giữ sản phẩm (xem [02](02-product-lifecycle.md) §3). Tối đa 1 đơn active/sản phẩm (BR-PRD-07). |
| **Terminal state** | Trạng thái không còn transition ra: `Completed, Cancelled, DeliveryFailed, Refunded`. |
| **Proof (minh chứng thanh toán)** | Ảnh biên lai chuyển khoản do Buyer tải lên. |
| **Hand-over (bàn giao)** | Seller giao hàng cho đơn vị vận chuyển và nhập thông tin vận đơn (T13). |
| **Return window** | Khoảng thời gian từ `DeliveredAt` mà Buyer được yêu cầu trả hàng/khiếu nại; key `OrderPolicy:ReturnWindowDays` ([08](08-timeouts-policy-config.md)). |
| **Dispute** | Hồ sơ khiếu nại do Admin phán quyết ([06](06-return-dispute.md)). |
| **Evidence** | Ảnh/video/văn bản đính kèm trong return/dispute/giao thất bại. |
| **RefundPending** | Tiền cần hoàn cho Buyer nhưng chưa được xác nhận đã hoàn. |
| **Escrow** | PassDo giữ tiền hộ đến khi Completed. **Không** làm ở giai đoạn này (ADR-02). |
| **System actor** | Job nền ghi `ChangedByRole = "System"` trong history. |
| **Timeline** | Danh sách sự kiện của đơn hiển thị cho cả hai bên ([07](07-notification-timeline-ux.md)). |
| **Outbox** | Bảng thông báo ghi cùng transaction với đổi trạng thái, gửi realtime sau commit (BR-NTF-04). |
| **Idempotent** | Gọi lặp cùng yêu cầu không tạo side effect lặp (BR-ORD-07). |
| **RowVersion** | Cột kiểm soát đồng thời lạc quan trên `Orders` (BR-ORD-06). |
| **OrderPolicy** | Nhóm cấu hình timeout/window ([08](08-timeouts-policy-config.md)). |
