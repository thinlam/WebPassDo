# 13 — Kịch bản kiểm thử & Ma trận truy vết

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | [15](15-business-rules-catalog.md) (BR), [03](03-order-lifecycle-state-machine.md) (T), [04](04-payment-refund.md) (PE), [12](12-redesign-blueprint.md) §3 (API), test hiện có tại `backend/tests/PassDo.UnitTests/Orders/*` |

Quy ước: **Góc nhìn** = bên thực hiện hoặc bên quan sát kết quả (Buyer, Seller, Admin, System, Carrier, Người ngoài). Cột *Expected* luôn bao gồm: trạng thái Order, PaymentStatus, ProductStatus, history, thông báo khi liên quan. Giá trị thời gian nói theo **key** ([08](08-timeouts-policy-config.md)); dùng `IDateTimeProvider` giả lập đồng hồ. `Đơn mẫu` = một sản phẩm `Active`, Seller S, Buyer B, đủ địa chỉ/tài khoản ngân hàng.

Test hiện có cần sửa: `ProductOrderReservationTests.ConfirmDelivered_SetsProductSold_EvenWhenQuantityStillPositive` (`ProductOrderReservationTests.cs:395`) mâu thuẫn BR-PRD-04 ⇒ đổi kỳ vọng thành `Reserved` ở `Delivered`, `Sold` ở `Completed` (TC-PRD-03).

## 1. State machine & đồng thời (TC-SM)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-SM-01 | BR-ORD-01 | Cả hai | Đơn ở từng `OrderStatus` S (14 giá trị) | Gọi mọi action **không** thuộc các T xuất phát từ S (tham số hoá theo bảng [03](03-order-lifecycle-state-machine.md) §4) | 409 `ORDER_INVALID_TRANSITION`; `Status`, history, Product, Payment không đổi |
| TC-SM-02 | BR-ORD-06, BR-PRD-05 | Buyer + Seller | Đơn `PendingSellerConfirmation` | B `cancel` và S `confirm` gửi đồng thời | Đúng một thành công; cái còn lại 409 (`ORDER_CONCURRENT_UPDATE` hoặc `ORDER_INVALID_TRANSITION`); history có đúng 1 dòng mới; Product nhất quán (`Active` nếu huỷ thắng, `Reserved` nếu xác nhận thắng); `Product.Quantity` không bị cộng hai lần |
| TC-SM-03 | BR-ORD-07 | Buyer | Đơn `Completed` bởi B | B gọi lại `complete` | 200, trả đơn `Completed`; không thêm history; không thêm thông báo |
| TC-SM-04 | BR-ORD-07 | Buyer | Chưa có đơn | B gửi `POST /orders` hai lần cùng `Idempotency-Key` và cùng nội dung; rồi lần ba cùng key nhưng khác `shippingAddressId` | Hai lần đầu trả **cùng** `orderId`, chỉ một đơn được tạo; lần ba 409 `IDEMPOTENCY_CONFLICT` |
| TC-SM-05 | BR-ORD-05 | Cả hai | Mỗi transition trong bảng | Thực hiện transition | History thêm đúng 1 dòng append-only có `TransitionCode`, `ActionCode`, `ActorType`, `ChangedByUserId`, `ReasonCode` (nếu có), `Seq` tăng liên tục; ghi trong cùng transaction với đổi trạng thái (lỗi giữa chừng ⇒ không dòng nào) |
| TC-SM-06 | BR-ORD-06, BR-TMO-05 | Seller + System | Đơn `PendingSellerConfirmation` quá `SellerConfirmDueAt` đúng lúc | S `confirm` đồng thời với `SellerConfirmTimeoutJob` | Kết quả hoặc `Preparing` hoặc `Cancelled`, không cả hai; job gặp xung đột thì bỏ qua và không lỗi |
| TC-SM-07 | BR-ORD-14 | Cả hai | Đơn `Completed`, `Cancelled`, `DeliveryFailed`, `Refunded`; và đơn `Returned` | Gọi mọi action | 4 trạng thái đầu: 409 cho mọi action; `Returned`: chỉ `confirm-refund` (T30) hợp lệ |

## 2. Đơn hàng (TC-ORD)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-ORD-01 | BR-ORD-03 | Seller (mua của mình) | Sản phẩm của S | S tạo đơn trên sản phẩm của mình | 409 `SELF_PURCHASE` "Bạn không thể mua sản phẩm của chính mình."; không đơn, Product vẫn `Active` |
| TC-ORD-02 | BR-ORD-02, BR-SEC-10, BR-SHP-04 | Buyer | Sản phẩm giá 350.000, giao nội thành | B gửi request kèm trường giả `price`, `shippingFee`, `grandTotal` khác | Trường giả bị bỏ qua; `ProductTotal`, `ShippingFee`, `GrandTotal` đúng theo cấu hình `Shipping` (nội thành 0đ); kiểu `decimal(18,2)`; `Payment.Amount = GrandTotal` |
| TC-ORD-03 | BR-ORD-04 | Buyer + Seller | Đơn mẫu đã tạo | B sửa/xoá địa chỉ giao; S sửa tài khoản ngân hàng | Đơn vẫn hiển thị địa chỉ/ngân hàng **tại thời điểm đặt** |
| TC-ORD-04 | BR-ORD-09 | Buyer | Bốn đơn: (a) `AwaitingPayment`+`Unpaid`, (b) `AwaitingPayment`+`AwaitingConfirmation`, (c) `PendingSellerConfirmation`, (d) `Preparing` | B gọi `cancel` | (a) → `Cancelled`, Product `Active`; (b) 409 `PAYMENT_PROOF_PENDING`; (c) → `Cancelled`; (d) 409 `ORDER_INVALID_TRANSITION` |
| TC-ORD-05 | BR-ORD-10 | Seller | Đơn `PendingSellerConfirmation` | S `reject` với: mỗi `reasonCode` hợp lệ; `Other` thiếu note; `Other` note 501 ký tự; `reasonCode` ngoài enum | Hợp lệ → `Cancelled` (Product `Active`, Buyer nhận N07); `Other` thiếu note → 400 "Vui lòng nhập lý do khi chọn 'Khác'."; quá 500 ký tự → 400; ngoài enum → 400 |
| TC-ORD-06 | BR-ORD-11 | Seller | Đơn `Preparing` và đơn `ReadyForShipment` | S `seller-cancel` với/không `reasonCode` | Có lý do → `Cancelled`, Product `Active`, B nhận N10; thiếu lý do → 400; đơn tính vào chỉ số huỷ của S ([09](09-trust-reputation.md) §4) |
| TC-ORD-07 | BR-ORD-12, BR-SEC-09 | Admin | Đơn `PendingSellerConfirmation` | Admin gọi `confirm` thay S: không `note`; rồi có `note` | Không note → 400; có note → thành công, history `ActorType = Admin`, có dòng `AuditLog`; user thường gọi `/admin/*` → 403 |
| TC-ORD-08 | BR-ORD-08, BR-SHP-02 | Seller | Đơn `Shipping` | S gọi `confirm-delivered` | 403 `ORDER_FORBIDDEN` "Chỉ người mua mới có thể xác nhận đã nhận hàng."; đơn vẫn `Shipping`; UI Seller không có nút này |
| TC-ORD-09 | BR-ORD-15, BR-PRD-04 | Buyer | Đơn `Delivered` | B `complete` | `Completed`, `CompletedAt` set, Product `Sold`, S nhận N15, hai bên có quyền đánh giá |
| TC-ORD-10 | BR-ORD-13 | Buyer | — | 1.000 đơn tạo song song (sản phẩm khác nhau) | Không trùng `OrderCode`; không lỗi 500 do vi phạm unique; thử lại tự động khi trùng |

## 3. Thanh toán & hoàn tiền (TC-PAY)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-PAY-01 | BR-PAY-01, BR-PAY-02 | Buyer | Sản phẩm nhận chuyển khoản | B tạo đơn `BankTransfer` | Order `AwaitingPayment`, Payment `Unpaid`, `TransferContent = "PASSDO {OrderCode}"`, `PaymentDueAt` set, B nhận N01, S **chưa** nhận thông báo |
| TC-PAY-02 | BR-PAY-01 | Buyer + Seller | Sản phẩm nhận COD | B tạo đơn COD | Order `PendingSellerConfirmation`, Payment `Unpaid`, S nhận N02 |
| TC-PAY-03 | BR-PAY-04 | Seller | Đơn bank transfer `AwaitingPayment` | S `confirm-payment` theo bảng chân trị: (1) `Unpaid`, chưa proof; (2) `AwaitingConfirmation` có proof; (3) đơn COD; (4) đơn đã `PendingSellerConfirmation` | (1) 409 `PAYMENT_PROOF_REQUIRED`; (2) thành công; (3) 409; (4) 409; ở (1) Payment vẫn `Unpaid` |
| TC-PAY-04 | BR-PAY-04, BR-PAY-10 | Buyer + Seller | Đơn có proof hợp lệ | S `confirm-payment` | Order `PendingSellerConfirmation`; Payment `Paid`, `ConfirmedAt/ConfirmedByUserId`; B nhận N05, S nhận N02 |
| TC-PAY-05 | BR-PAY-03 | Buyer | Đơn `AwaitingPayment` | B gửi `payment-proof` với URL ngoài `https://evil.example/x.png`; rồi với `attachmentId` của người khác; rồi `attachmentId` hợp lệ | Hai lần đầu 400/409 và Payment vẫn `Unpaid`; lần ba Payment `AwaitingConfirmation`, S nhận N03 |
| TC-PAY-06 | BR-PAY-11 | Seller + Buyer | Đơn `AwaitingConfirmation` | S `reject-payment-proof` `ProofMaxAttempts` lần (B gửi lại mỗi lần), rồi thêm một lần | Mỗi lần: Payment về `Unpaid`, B nhận N04, hạn `PaymentDueAt` không gia hạn; lần vượt: 409 `PROOF_ATTEMPTS_EXCEEDED` |
| TC-PAY-07 | BR-PAY-05 | Buyer + Seller | Đơn COD `Shipping` | B `confirm-delivered`; (đơn khác) S gọi | B: Order `Delivered`, Payment `Paid`; S: 403, Payment vẫn `Unpaid` |
| TC-PAY-08 | BR-PAY-07 | Buyer + Seller | Đơn `Paid` ở: `PendingSellerConfirmation`, `Preparing`, `Shipping` | B `cancel` (kèm `refundAccount`) / S `seller-cancel` / S `fail-delivery` (kèm evidence) | Order `Cancelled`/`DeliveryFailed`; Payment `RefundPending`; B, S nhận N21; thiếu `refundAccount` khi B huỷ đơn đã `Paid` → 400; đơn COD chưa trả → không `RefundPending` |
| TC-PAY-09 | BR-PAY-08 | Seller + Buyer | Payment `RefundPending` | S `refund-proof`; B `confirm-refund` | B nhận N22; sau xác nhận Payment `Refunded`, N23 cho hai bên; `confirm-refund` khi chưa có proof (B) → 409 `REFUND_PROOF_MISSING` |
| TC-PAY-10 | BR-PAY-08, BR-TMO-02 | System | Payment `RefundPending` có proof, B im lặng quá `RefundConfirmTimeoutDays` | `RefundConfirmJob` chạy (2 lần) | Payment `Refunded` đúng một lần; không thông báo lặp; nếu S không gửi proof quá `RefundProofDueDays` → N29 rồi N32 tới Admin |
| TC-PAY-11 | BR-PAY-10 | Buyer + Seller | — | PE01, PE02, T03 lần lượt | N03 (S), N04 (B), N05 (B) gửi đúng một lần mỗi sự kiện |
| TC-PAY-12 | BR-PAY-06 | Buyer | Đơn đã tạo | Thử đổi `Payment.Amount` qua mọi endpoint | Không endpoint nào cho phép; `Amount = GrandTotal` suốt vòng đời |
| TC-PAY-13 | BR-PAY-09 | Hệ thống | Đơn bank transfer | Theo dõi toàn bộ luồng | Không có lệnh gọi cổng thanh toán nào; `Paid` chỉ xuất hiện sau hành động của Seller/Admin (T03) hoặc COD khi `Delivered` |

## 4. Sản phẩm ↔ Đơn (TC-PRD)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-PRD-01 | BR-PRD-01 | Buyer | Sản phẩm `Active` | `POST /orders` với `quantity = 2` và `0` | 400 `VALIDATION_FAILED`; không đơn |
| TC-PRD-02 | BR-PRD-02, BR-PRD-03 | Buyer | Sản phẩm ở `Draft`, `Hidden`, `Active` | B tạo đơn | `Draft/Hidden` → 409 `PRODUCT_NOT_AVAILABLE`; `Active` → đơn + Product `Reserved` trong cùng transaction |
| TC-PRD-03 | BR-PRD-04 | Buyer | Đơn `Shipping` | `confirm-delivered`, sau đó `complete` | Sau `Delivered`: Product **vẫn `Reserved`**; sau `Completed`: `Sold`; Seller không sửa/ẩn được |
| TC-PRD-04 | BR-PRD-05 | Cả hai | Đơn có thể huỷ | Huỷ qua từng đường (T04–T06, T08–T10, T12, T14) và `fail-delivery` (T18); gọi lặp song song | Product → `Active` đúng một lần; không cộng dồn tồn; tạo đơn mới được sau đó |
| TC-PRD-05 | BR-PRD-07 | Buyer 2 | Một đơn `Delivered`/`ReturnRequested`/`Disputed` của sản phẩm P | Buyer khác tạo đơn trên P | 409 `PRODUCT_HAS_ACTIVE_ORDER`; hai Buyer đặt đồng thời: chỉ một thành công (unique index) |
| TC-PRD-06 | BR-PRD-08 | Seller | Đơn active ở mỗi trạng thái thuộc tập active | S xoá sản phẩm; S đổi giá | 409 cả hai; sau khi đơn `Cancelled` thì được |
| TC-PRD-07 | BR-PRD-09 | Seller + Admin | Đơn đã tạo | S sửa mô tả/ảnh; Admin xem khiếu nại | Đơn còn snapshot mô tả/tình trạng/ảnh/giá lúc đặt, Admin thấy bản gốc |
| TC-PRD-08 | BR-PRD-06 | Seller | Đơn `Returned` → `Refunded` (T30, T33) | Hoàn tất hoàn tiền | Product `Hidden`; Seller có thể `Hidden → Active` |
| TC-PRD-09 | BR-PRD-10 | Guest | Sản phẩm `Hidden/Draft/Rejected/PendingReview` | Tìm kiếm công khai; tạo đơn | Không xuất hiện; 409 khi tạo đơn |

## 5. Vận chuyển (TC-SHP)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-SHP-01 | BR-SHP-01 | Seller | Đơn `ReadyForShipment` | `hand-over` với: hãng GHN không mã vận đơn; hãng GHN + mã; `SelfDelivery` không tên/SĐT; `SelfDelivery` đủ | 400 "Vui lòng nhập mã vận đơn."; thành công `Shipping`; 400; thành công; B nhận N12 có hãng/mã/ETA; đơn ở trạng thái khác → 409 |
| TC-SHP-02 | BR-SHP-02 | Buyer, Admin, Carrier, Seller | Đơn `Shipping` | B / Admin (có note) / webhook `Delivered` / S xác nhận | B → T15; Admin → T16; Carrier → T17 (cả ba: `Delivered`, `AutoCompleteAt` set, Product `Reserved`); S → 403 |
| TC-SHP-03 | BR-SHP-03 | Seller | Đơn `Shipping` | S `fail-delivery` không evidence; rồi có evidence + lý do | 400; rồi `DeliveryFailed`, Product `Active`, B nhận N14, hoàn tiền nếu đã `Paid` |
| TC-SHP-04 | BR-SHP-05, BR-SHP-06 | Carrier | Đơn `Shipping` có mã vận đơn | Gửi 3 sự kiện hành trình; gửi lặp cùng `ExternalEventId`; gửi `Delivered` sau khi đơn đã `Delivered` | Mỗi sự kiện hiện trong timeline đúng một lần; lặp bị bỏ qua (200); sự kiện muộn không đổi trạng thái |
| TC-SHP-05 | BR-SHP-06 | Carrier | — | Webhook sai chữ ký | 401; không ghi gì |
| TC-SHP-06 | BR-SHP-04, BR-SHP-07 | Hệ thống | — | Tính phí cùng tỉnh/nội thành/liên tỉnh; xem danh sách role | Phí theo cấu hình `Shipping`, không nhận phí từ client; chỉ có role `User`, `Admin` |
| TC-SHP-07 | BR-SHP-08 | System | Đơn `Shipping` quá `EstimatedDeliveryTo + ShippingOverdueGraceDays` | `ReminderJob` chạy 2 lần | N30 tới B, S, Admin đúng một lần; trạng thái không đổi |
| TC-SHP-08 | BR-SHP-09 | Seller + Admin | Đơn `Shipping` | S sửa địa chỉ nhận; S sửa mã vận đơn; Admin sửa mã vận đơn | S: 409/403; Admin: thành công, ghi history + audit |

## 6. Trả hàng (TC-RET)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-RET-01 | BR-RET-01, BR-RET-02 | Buyer | Đơn `Delivered`, trong `ReturnWindowDays` | B `request-return` đủ lý do + evidence + `refundAccount` | `ReturnRequested`; `AutoCompleteAt` bị huỷ; S nhận N16; Product `Reserved` |
| TC-RET-02 | BR-RET-01 | Buyer | Đơn `Delivered` quá `ReturnWindowDays` (hoặc đã `Completed`) | B `request-return` | 409 `RETURN_WINDOW_EXPIRED` "Đã quá thời hạn yêu cầu trả hàng." |
| TC-RET-03 | BR-RET-02 | Buyer | Đơn `Delivered` | `request-return` thiếu evidence; thiếu lý do; thiếu `refundAccount` | 400 mỗi trường hợp, không đổi trạng thái |
| TC-RET-04 | BR-RET-03, BR-RET-04 | Seller + Buyer | Đơn `ReturnRequested` | S `accept-return`; B `return-shipment` | `Returning`, `ReturnShipDueAt` set, B nhận N18; thiếu mã vận đơn → 400 |
| TC-RET-05 | BR-RET-03, BR-DSP-01 | Seller | Đơn `ReturnRequested` | S `reject-return` kèm lý do | `Disputed`, Dispute `OpenedByType = Seller`; B và Admin nhận N17 |
| TC-RET-06 | BR-RET-03, BR-TMO-02 | System | `ReturnRequested` quá `SellerReturnResponseHours` | `ReturnResponseTimeoutJob` chạy 2 lần | `Disputed` (lý do `SellerNoResponse`), một lần, N17 một lần |
| TC-RET-07 | BR-RET-07 | Buyer | `ReturnRequested` | B `withdraw-return`; rồi `request-return` lần nữa; rồi `withdraw-return` lần nữa | Lần đầu → `Delivered`, `AutoCompleteAt = now + ReturnWithdrawGraceHours`, S nhận N19; lần hai 409 `RETURN_ALREADY_REQUESTED`; lần ba 409 |
| TC-RET-08 | BR-RET-04 | System | `Returning` quá `ReturnShipDeadlineDays`, B chưa nhập mã | `ReturnShipTimeoutJob` | `Completed`, Product `Sold`, không `RefundPending`, N25 |
| TC-RET-09 | BR-RET-06 | Seller | `Returning`, B đã nhập mã | S `confirm-return-received` | `Returned`, Payment `RefundPending`, B nhận N20, N21; thiếu mã vận đơn → 409 `RETURN_SHIPMENT_MISSING` |
| TC-RET-10 | BR-RET-08 | System | Đơn `ReturnRequested`, `Returning`, `Disputed` quá `AutoCompleteAt` cũ | `AutoCompleteJob` | Không đơn nào bị `Completed`; Product vẫn `Reserved` |
| TC-RET-11 | BR-RET-09 | Seller + System | `Returning` | S `report-return-issue` không evidence; có evidence; (đơn khác) B đã nhập mã quá `ReturnReceiveConfirmDays`, S im lặng | 400; `Disputed`; `Disputed` do System; N17 |
| TC-RET-12 | BR-RET-05 | Admin/Buyer | Đơn trả vì lỗi hàng | Hoàn tất hoàn tiền | Số tiền hoàn = `Payment.Amount`; phí gửi trả ghi trong `reasonNote`/evidence và Seller hoàn cùng khoản (OQ-04) |

## 7. Khiếu nại (TC-DSP)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-DSP-01 | BR-DSP-01 | Buyer | Đơn `Delivered` trong cửa sổ | B `dispute` (`NotReceived`) kèm evidence; mở Dispute thứ hai | `Disputed`, Dispute `Open`, S và Admin nhận N17; Dispute thứ hai → 409 |
| TC-DSP-02 | BR-DSP-02, BR-DSP-06 | Buyer + Seller | Dispute `Open` | Mỗi bên thêm evidence tới `EvidenceMaxFiles`; thêm nữa; thêm `.exe`; sửa/xoá evidence | Vượt giới hạn → 409 `EVIDENCE_LIMIT_REACHED`; sai định dạng → 415; sửa/xoá → không có endpoint, Admin chỉ ẩn kèm audit |
| TC-DSP-03 | BR-DSP-03 | Admin | Dispute `Open` | `resolve` = `SellerWins` | T31: `Completed`, Product `Sold`, Payment `Paid`; hai bên nhận N24 |
| TC-DSP-04 | BR-DSP-03 | Admin + Seller + Buyer | Dispute `Open` | `resolve` = `ReturnAndRefund`; rồi chuỗi T23-like: B gửi trả, S nhận | T32: `Returning`; sau `confirm-return-received`: `Returned` → `confirm-refund` → `Refunded`, Product `Hidden` |
| TC-DSP-05 | BR-DSP-03 | Admin | Dispute `Open`, Payment `Paid` | `resolve` = `RefundOnly` | Payment `RefundPending` ngay; Order vẫn `Disputed`; sau `refund-proof` + `confirm-refund` → `Refunded` (T33), Product `Hidden` |
| TC-DSP-06 | BR-DSP-04, BR-DSP-03 | Admin, User thường, System | Dispute quá `ResolveDueAt`; user thường gọi `resolve` | `EscalationJob`; user gọi | N32 tới Admin đúng một lần; user thường 403; bên bị khiếu nại không phản hồi → Admin vẫn `resolve` được |
| TC-DSP-07 | BR-DSP-05 | Admin | Dispute `Open` | `resolve` thiếu `resolutionNote`; rồi đủ | 400; rồi thành công và có `AuditLog` (ai, trước/sau, lý do) |

## 8. Thông báo & Timeline (TC-NTF)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-NTF-01 | BR-NTF-01 | Buyer + Seller | Mỗi transition và PE | Thực hiện từng T/PE | Người nhận đúng theo cột *Notif* ([03](03-order-lifecycle-state-machine.md) §4, [04](04-payment-refund.md) §3, [07](07-notification-timeline-ux.md) §2); loại thông báo đúng (không dùng `OrderCancelled` cho giao thất bại) |
| TC-NTF-02 | BR-NTF-02 | Buyer + Seller | N02, N09 | Xem nội dung | Có đủ Who/What/Which (mã đơn + tên SP)/When (hạn)/Action (+ `ActionUrl = /orders/{id}`); không có tiếng Anh |
| TC-NTF-03 | BR-NTF-03 | Hệ thống | Một sự kiện | Phát lại cùng sự kiện (retry, job chạy lại) | Chỉ một bản ghi `Notification` cho `(UserId, DedupKey)` |
| TC-NTF-04 | BR-NTF-04, BR-SEC-05 | Seller | Đơn `PendingSellerConfirmation` | S `confirm` khi SignalR lỗi; rồi khi ghi outbox lỗi | SignalR lỗi: action vẫn 200, thông báo hiện ở chuông và được dispatcher gửi lại sau; outbox lỗi: **toàn bộ** transition rollback, không trạng thái nửa vời |
| TC-NTF-05 | BR-NTF-05 | Buyer | Đơn `Shipping` | B `confirm-delivered` | S nhận N13; B không nhận thông báo về hành động của chính mình |
| TC-NTF-06 | BR-NTF-06, BR-ORD-01 | Buyer + Seller | Đơn qua T01–T15 | Mở timeline ở hai tài khoản | Cùng sự kiện, nhãn khác theo góc nhìn ("Người bán đã chuẩn bị hàng" / "Bạn đã chuẩn bị hàng"); sắp theo thời gian; không lộ ghi chú nội bộ Admin |
| TC-NTF-07 | BR-NTF-07 | System | Đơn sắp tới `PaymentDueAt`, `SellerConfirmDueAt`, `SellerDueAt`, `ReturnShipDueAt` | `ReminderJob` chạy nhiều lần | N27/N26/N28/N33 đúng một lần mỗi mốc, vào đúng thời điểm theo key `PaymentExpiringReminderHours`, `SellerActionReminderBeforeHours`, `ReturnShipReminderBeforeHours` |

## 9. Hạn chót & Job (TC-TMO)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-TMO-01 | BR-TMO-03 | System | Đơn bank transfer `Unpaid` quá `PaymentDueAt`; đơn khác đã gửi proof | `PaymentTimeoutJob` | Đơn `Unpaid` → `Cancelled` (T06), Product `Active`, history `ActorType = System`, `ReasonCode = PaymentTimeout`, B nhận N09; đơn đã `AwaitingConfirmation` **không** bị huỷ (nhắc rồi leo thang Admin) |
| TC-TMO-02 | BR-TMO-03 | System | `PendingSellerConfirmation` quá `SellerConfirmDueAt` | `SellerConfirmTimeoutJob` | `Cancelled` (T10), nếu `Paid` thì `RefundPending`, N09 cho cả hai, tính vào chỉ số huỷ S |
| TC-TMO-03 | BR-TMO-03 | System | `Preparing` quá `PrepareDueAt`; `ReadyForShipment` quá `HandoverDueAt` | Hai job tương ứng | T12, T14 (System) → `Cancelled`; Product `Active`; hoàn tiền nếu đã trả |
| TC-TMO-04 | BR-TMO-03 | System | `Delivered` quá `AutoCompleteAt`, không Return/Dispute | `AutoCompleteJob` | `Completed` (T20), Product `Sold`, N15 cho cả hai |
| TC-TMO-05 | BR-TMO-02 | System | Bất kỳ đơn quá hạn | Chạy cùng job 3 lần liên tiếp | Kết quả như chạy một lần: một history, một thông báo, tồn kho đúng |
| TC-TMO-06 | BR-TMO-04 | System | Hai instance chạy cùng lúc | Cả hai kích hoạt cùng job | Không đơn nào bị xử lý hai lần (khoá `sp_getapplock`); lô ≤ `JobBatchSize` |
| TC-TMO-07 | BR-TMO-01 | Admin vận hành | Đơn A tạo khi `PaymentTimeoutHours = X` | Đổi cấu hình sang Y; tạo đơn B | Đơn A giữ hạn cũ; đơn B dùng hạn mới |
| TC-TMO-08 | BR-TMO-05 | System | Đơn quá hạn chưa tới `JobSafetyMarginMinutes` | Job chạy | Đơn chưa bị huỷ; sau biên an toàn mới huỷ; xung đột `RowVersion` → bỏ qua, lượt sau xử lý |
| TC-TMO-09 | BR-TMO-07 | System | Hệ thống ngừng dài hơn `JobOutageGapMinutes` | Khởi động lại | Hạn tự huỷ của đơn đang chạy được lùi đúng thời gian ngừng (ghi `Meta`); không huỷ hàng loạt oan |
| TC-TMO-10 | BR-TMO-06, BR-TMO-01 | Vận hành | `JobsEnabled = false` rồi `true` | Bật lại | Khi tắt: không đơn nào đổi; khi bật: xử lý bù theo lô, không mất đơn; hạn lưu theo cột `*DueAt` (BR-TMO-01) |

## 10. Uy tín (TC-TRU)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-TRU-01 | BR-TRU-01 | Buyer + Seller | Đơn ở `Delivered`, `Cancelled`, `Refunded`, `Completed` | Gửi đánh giá | Chỉ `Completed` được; còn lại 409 `REVIEW_NOT_ALLOWED`; quá `ReviewWindowDays` → 409 `REVIEW_WINDOW_CLOSED`; lần hai cùng bên → 409 `REVIEW_ALREADY_EXISTS` |
| TC-TRU-02 | BR-TRU-02 | Buyer + Seller | Đơn `Completed` | B gửi, S chưa gửi; S gửi | Giữa chừng: đánh giá của B **không** hiển thị với S; sau khi cả hai gửi (hoặc hết hạn): cả hai `Published` |
| TC-TRU-03 | BR-TRU-03 | Buyer | Đã có review | Sửa trong `ReviewEditHours`; sửa sau đó; Admin ẩn | Lần đầu OK; lần hai 409; Admin chỉ `Hidden` kèm audit, không xoá |
| TC-TRU-04 | BR-TRU-07 | Hệ thống | Cặp B–S có > `ReviewPairLimit` đơn; đơn giá < `ReviewMinOrderValueVnd`; B tự đánh giá (không thể do BR-ORD-03) | Tính điểm | Chỉ `ReviewPairLimit` đơn đầu của cặp và đơn đủ giá trị được tính; review vẫn hiển thị; tài khoản nghi vấn `Flagged` chờ Admin |
| TC-TRU-05 | BR-TRU-05 | Guest | Seller có `ReputationMinOrders − 1` đơn; rồi đủ | Xem hồ sơ | "Người bán mới" kèm số đơn; đủ đơn → hiển thị điểm và chỉ số |
| TC-TRU-06 | BR-TRU-04, BR-TRU-06 | Guest | Seller có đơn Completed, huỷ do Seller, Dispute thua | Xem chỉ số | Tỷ lệ hoàn tất/huỷ/khiếu nại thua/phản hồi đúng công thức [09](09-trust-reputation.md) §4; đơn từng khiếu nại có nhãn |
| TC-TRU-07 | BR-TRU-03, BR-SEC-04 | Admin | Review vi phạm | Admin `hide` | `Hidden`, có `AuditLog`, điểm tính lại |
| TC-TRU-08 | BR-TRU-08 | Buyer | Đơn `Completed` | Gửi `rating = 0`, `rating = 6`, `rating = 2` không comment, tag ngoài danh sách, comment 1001 ký tự | 400 cho cả năm trường hợp; `rating = 2` có comment thì OK |
| TC-TRU-09 | BR-ORD-15 | Buyer + Seller | Đơn chuyển `Completed` qua T19, T20, T29, T31 | Kiểm tra quyền đánh giá | Cả hai bên được mở quyền đánh giá trong mỗi trường hợp |

## 11. Bảo mật & toàn vẹn (TC-SEC)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-SEC-01 | BR-SEC-01 | Người ngoài | Đơn của B–S; user thứ ba U | U gọi **mọi** endpoint ghi/đọc đơn, attachment, timeline với `id` đó | Ghi: 403; đọc: 404 (đích) — không rò thông tin; danh sách của U không chứa đơn này |
| TC-SEC-02 | BR-SEC-02 | Người dùng | — | Gửi vượt ngưỡng vào login, tạo đơn, upload, action đơn | 429 `RATE_LIMITED` + `Retry-After`; sau thời gian chờ hoạt động lại |
| TC-SEC-03 | BR-SEC-03 | Buyer | Đơn `AwaitingPayment` | Upload: `.html` khai `image/png`; PNG đổi đuôi `.svg`; ảnh hợp lệ quá `ProofMaxSizeMB`; ảnh hợp lệ | 415 / 415 / 413 / thành công; tệp lưu tên GUID, phần mở rộng theo MIME đã xác minh |
| TC-SEC-04 | BR-SEC-12 | Người ngoài + Seller | Attachment minh chứng của đơn | Người ngoài `GET /attachments/{id}`; truy cập đường dẫn lưu trữ trực tiếp; Seller của đơn | Người ngoài 404; đường dẫn trực tiếp không phục vụ; Seller xem được |
| TC-SEC-05 | BR-SEC-04 | Admin | — | Resolve dispute, ẩn review, thay mặt Seller, đổi `OrderPolicy` | Mỗi hành động có `AuditLog` bất biến (ai, lúc nào, trước/sau, lý do, CorrelationId) |
| TC-SEC-06 | BR-SEC-06 | Vận hành | `Production` với `Jwt:Key` là giá trị mẫu hoặc < 32 ký tự | Khởi động | Ứng dụng thoát với thông báo rõ; `Development` không bị ảnh hưởng |
| TC-SEC-07 | BR-SEC-08 | Seller | Đơn ở `AwaitingPayment` rồi `Preparing` | S `GET /orders/{id}` | `AwaitingPayment`: chỉ tỉnh/thành, không SĐT/địa chỉ đầy đủ; `Preparing`: đầy đủ |
| TC-SEC-08 | BR-SEC-05 | Cả hai | Mọi action | Giả lập lỗi sau từng bước trong transaction | Hoặc tất cả (Order, history, Product, Payment, outbox, audit) cùng lưu, hoặc không gì cả |
| TC-SEC-09 | BR-SEC-13, BR-SEC-14 | Người ngoài | — | `GET /uploads/...`; kiểm header phản hồi; `GET /swagger/` ở production | `X-Content-Type-Options: nosniff`; phần mở rộng ngoài allowlist bị chặn; header bảo mật có mặt; Swagger không truy cập được |
| TC-SEC-10 | BR-SEC-07 | Người ngoài + Admin | Đơn có tài khoản ngân hàng | Xem đơn ở các góc nhìn | Bên tham gia thấy số đầy đủ; góc nhìn khác (nếu có quyền xem) thấy dạng che `**** **** 1234` |
| TC-SEC-11 | BR-SEC-11 | Admin | Đơn, history, payment, evidence, audit | Thử xoá | Chỉ xoá mềm (`IsDeleted`); không có API xoá cứng; Audit/History/Evidence không xoá được |
| TC-SEC-12 | BR-SEC-09 | User thường | — | Gọi `/api/admin/*` | 403 |

## 12. Giao diện (TC-UX)

| TC | Rule | Góc nhìn | Precondition | Action | Expected |
|---|---|---|---|---|---|
| TC-UX-01 | BR-NTF-06 | Buyer + Seller | Đơn ở mỗi trong 14 trạng thái | Mở trang đơn | Nhãn theo bảng [03](03-order-lifecycle-state-machine.md) §9 đúng cho từng phía; `PaymentStatus` có đủ 5 nhãn hai phía |
| TC-UX-02 | BR-ORD-08 | Seller | Đơn `Shipping` | Mở trang đơn | Không có nút *Giao thành công*; chỉ *Báo giao thất bại*; Buyer có nút *Tôi đã nhận hàng* |
| TC-UX-03 | BR-NTF-06 | Cả hai | — | Mất mạng, API lỗi 500, đơn 404, danh sách trống | Hiển thị loading/empty/error đúng bảng [07](07-notification-timeline-ux.md) §8; có nút *Thử lại* |
| TC-UX-04 | BR-NTF-06 | Cả hai | Mỗi trạng thái | Mở trang đơn | Khối *Việc cần làm* đúng bảng [07](07-notification-timeline-ux.md) §5 và hạn chót hiển thị theo `Asia/Ho_Chi_Minh` |
| TC-UX-05 | BR-ORD-06 | Cả hai | Hai tab cùng một đơn | Hành động ở tab 1 rồi tab 2 | Tab 2 nhận 409, tự tải lại đơn, toast "Đơn hàng vừa được cập nhật. Đã tải lại."; nút bấm đôi chỉ gửi một request |

## 13. Ma trận truy vết

`T`/`PE` = transition/payment event liên quan; `API` = endpoint ([12](12-redesign-blueprint.md) §3). Mỗi BR có ≥ 1 TC.

| BR | T / PE | API | TC |
|---|---|---|---|
| BR-PRD-01 | T01, T02 | `POST /orders` | TC-PRD-01 |
| BR-PRD-02 | T01, T02 | `POST /orders` | TC-PRD-02 |
| BR-PRD-03 | T01, T02 | `POST /orders` | TC-PRD-02 |
| BR-PRD-04 | T19, T20, T29, T31 | `confirm-delivered`, `complete` | TC-PRD-03, TC-ORD-09 |
| BR-PRD-05 | T04–T06, T08–T10, T12, T14, T18 | `cancel`, `reject`, `seller-cancel`, `fail-delivery` | TC-PRD-04, TC-SM-02 |
| BR-PRD-06 | T30, T33 | `confirm-refund` | TC-PRD-08 |
| BR-PRD-07 | T01, T02 | `POST /orders` | TC-PRD-05 |
| BR-PRD-08 | — | `DELETE/PUT /products/{id}` | TC-PRD-06 |
| BR-PRD-09 | T01, T02 | `POST /orders` | TC-PRD-07 |
| BR-PRD-10 | — | `GET /products` | TC-PRD-09 |
| BR-ORD-01 | Tất cả | Tất cả | TC-SM-01, TC-NTF-06 |
| BR-ORD-02 | T01, T02 | `POST /orders` | TC-ORD-02 |
| BR-ORD-03 | T01, T02 | `POST /orders` | TC-ORD-01, TC-TRU-04 |
| BR-ORD-04 | T01, T02 | `POST /orders` | TC-ORD-03 |
| BR-ORD-05 | Tất cả | Tất cả | TC-SM-05 |
| BR-ORD-06 | Tất cả | Tất cả | TC-SM-02, TC-SM-06, TC-UX-05 |
| BR-ORD-07 | T01, T02, T19 | `POST /orders`, `complete` | TC-SM-03, TC-SM-04 |
| BR-ORD-08 | T15 | `confirm-delivered` | TC-ORD-08, TC-UX-02 |
| BR-ORD-09 | T04, T09 | `cancel` | TC-ORD-04 |
| BR-ORD-10 | T05, T08 | `reject` | TC-ORD-05 |
| BR-ORD-11 | T12, T14 | `seller-cancel` | TC-ORD-06 |
| BR-ORD-12 | T03, T07, T11, T13, T16, T19 (Admin) | các endpoint Admin | TC-ORD-07 |
| BR-ORD-13 | T01, T02 | `POST /orders` | TC-ORD-10 |
| BR-ORD-14 | Terminal | Tất cả | TC-SM-07 |
| BR-ORD-15 | T19, T20, T29, T31 | `complete` | TC-ORD-09, TC-TRU-09 |
| BR-PAY-01 | T01, T02 | `POST /orders` | TC-PAY-01, TC-PAY-02 |
| BR-PAY-02 | T01 | `POST /orders` | TC-PAY-01 |
| BR-PAY-03 | PE01 | `payment-proof`, `attachments` | TC-PAY-05 |
| BR-PAY-04 | T03, PE03 | `confirm-payment` | TC-PAY-03, TC-PAY-04 |
| BR-PAY-05 | T15–T17, PE04 | `confirm-delivered` | TC-PAY-07 |
| BR-PAY-06 | — | — | TC-PAY-12 |
| BR-PAY-07 | PE05 | `cancel`, `reject`, `seller-cancel`, `fail-delivery` | TC-PAY-08 |
| BR-PAY-08 | PE06, PE07, T30 | `refund-proof`, `confirm-refund` | TC-PAY-09, TC-PAY-10 |
| BR-PAY-09 | — | — | TC-PAY-13 |
| BR-PAY-10 | PE01, PE02, T03 | `payment-proof`, `confirm-payment` | TC-PAY-04, TC-PAY-11 |
| BR-PAY-11 | PE02 | `reject-payment-proof` | TC-PAY-06 |
| BR-SHP-01 | T13 | `hand-over` | TC-SHP-01 |
| BR-SHP-02 | T15, T16, T17 | `confirm-delivered`, webhook | TC-SHP-02, TC-ORD-08 |
| BR-SHP-03 | T18 | `fail-delivery` | TC-SHP-03 |
| BR-SHP-04 | T01, T02 | `POST /orders`, `/shipping/calculate` | TC-ORD-02, TC-SHP-06 |
| BR-SHP-05 | T13, T17, T18 | webhook, `GET /timeline` | TC-SHP-04 |
| BR-SHP-06 | T17, T18 | webhook | TC-SHP-04, TC-SHP-05 |
| BR-SHP-07 | — | — | TC-SHP-06 |
| BR-SHP-08 | — | job `ReminderJob` | TC-SHP-07 |
| BR-SHP-09 | T13 | `hand-over` / admin sửa | TC-SHP-08 |
| BR-RET-01 | T21, T22 | `request-return`, `dispute` | TC-RET-01, TC-RET-02 |
| BR-RET-02 | T21 | `request-return` | TC-RET-01, TC-RET-03 |
| BR-RET-03 | T23, T24, T25 | `accept-return`, `reject-return` | TC-RET-04, TC-RET-05, TC-RET-06 |
| BR-RET-04 | T23, T29 | `return-shipment` | TC-RET-04, TC-RET-08 |
| BR-RET-05 | T27, T30 | `confirm-refund` | TC-RET-12 |
| BR-RET-06 | T27 | `confirm-return-received` | TC-RET-09 |
| BR-RET-07 | T26 | `withdraw-return` | TC-RET-07 |
| BR-RET-08 | T20 | job `AutoCompleteJob` | TC-RET-10 |
| BR-RET-09 | T28 | `report-return-issue` | TC-RET-11 |
| BR-DSP-01 | T22, T24, T25, T28 | `dispute`, `reject-return` | TC-DSP-01, TC-RET-05 |
| BR-DSP-02 | — | `disputes/{id}/evidence` | TC-DSP-02 |
| BR-DSP-03 | T31, T32, T33 | `admin/disputes/{id}/resolve` | TC-DSP-03, TC-DSP-04, TC-DSP-05, TC-DSP-06 |
| BR-DSP-04 | — | job `EscalationJob` | TC-DSP-06 |
| BR-DSP-05 | T31, T32, T33 | `resolve` | TC-DSP-07 |
| BR-DSP-06 | — | `disputes/{id}/evidence` | TC-DSP-02 |
| BR-NTF-01 | Tất cả | — | TC-NTF-01 |
| BR-NTF-02 | Tất cả | — | TC-NTF-02 |
| BR-NTF-03 | Tất cả | — | TC-NTF-03 |
| BR-NTF-04 | Tất cả | — | TC-NTF-04 |
| BR-NTF-05 | T15 | `confirm-delivered` | TC-NTF-05 |
| BR-NTF-06 | Tất cả | `GET /timeline` | TC-NTF-06, TC-UX-01, TC-UX-03, TC-UX-04 |
| BR-NTF-07 | — | job `ReminderJob` | TC-NTF-07 |
| BR-TMO-01 | T06, T10, T12, T14, T20 | cấu hình | TC-TMO-07, TC-TMO-10 |
| BR-TMO-02 | T06, T10, T12, T14, T20, T25, T29, PE07 | job | TC-TMO-05, TC-PAY-10, TC-RET-06 |
| BR-TMO-03 | T06, T10, T12, T14, T20 | job | TC-TMO-01, TC-TMO-02, TC-TMO-03, TC-TMO-04 |
| BR-TMO-04 | — | job | TC-TMO-06 |
| BR-TMO-05 | T06, T10 | job | TC-TMO-08, TC-SM-06 |
| BR-TMO-06 | — | `JobsEnabled` | TC-TMO-10 |
| BR-TMO-07 | — | job | TC-TMO-09 |
| BR-TRU-01 | — | `POST /orders/{id}/reviews` | TC-TRU-01 |
| BR-TRU-02 | — | reviews | TC-TRU-02 |
| BR-TRU-03 | — | `PUT /reviews/{id}`, admin hide | TC-TRU-03, TC-TRU-07 |
| BR-TRU-04 | — | `GET /users/{id}/reputation` | TC-TRU-06 |
| BR-TRU-05 | — | `GET /users/{id}/reputation` | TC-TRU-05 |
| BR-TRU-06 | — | `GET /users/{id}/reputation` | TC-TRU-06 |
| BR-TRU-07 | — | reviews | TC-TRU-04 |
| BR-TRU-08 | — | `POST /orders/{id}/reviews` | TC-TRU-08 |
| BR-SEC-01 | Tất cả | Tất cả | TC-SEC-01 |
| BR-SEC-02 | — | auth, orders, upload | TC-SEC-02 |
| BR-SEC-03 | PE01 | `attachments` | TC-SEC-03 |
| BR-SEC-04 | — | admin | TC-SEC-05, TC-TRU-07 |
| BR-SEC-05 | Tất cả | Tất cả | TC-SEC-08, TC-NTF-04 |
| BR-SEC-06 | — | khởi động | TC-SEC-06 |
| BR-SEC-07 | — | `GET /orders/{id}` | TC-SEC-10 |
| BR-SEC-08 | — | `GET /orders/{id}` | TC-SEC-07 |
| BR-SEC-09 | — | `/admin/*` | TC-SEC-12, TC-ORD-07 |
| BR-SEC-10 | T01, T02 | `POST /orders` | TC-ORD-02 |
| BR-SEC-11 | — | — | TC-SEC-11 |
| BR-SEC-12 | PE01 | `GET /attachments/{id}` | TC-SEC-04 |
| BR-SEC-13 | — | `/uploads` | TC-SEC-09 |
| BR-SEC-14 | — | nginx/API | TC-SEC-09 |
