# 08 — Hạn chót, Chính sách & Cấu hình (OrderPolicy)

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | `Program.cs:95-121` (không có hosted service / rate limiter), `appsettings.json` (cấu hình `Shipping` làm mẫu cấu hình bind theo section), `ShippingOptions.cs` |

> **Đây là nơi duy nhất ghi giá trị mặc định.** Các file khác chỉ dùng *tên key*. Mọi giá trị là **cấu hình** (`appsettings` section `OrderPolicy`, ghi đè bằng biến môi trường `OrderPolicy__<Key>`), không hard-code. Đổi giá trị chỉ áp cho hạn tính **sau** thời điểm đổi: các cột `*DueAt` được tính và lưu lúc phát sinh sự kiện (BR-TMO-01).

`[Hiện trạng ✗]` hệ thống hiện **không có** timeout nào và không có `BackgroundService`/`IHostedService` (grep trong `backend/src` không thấy): đơn chờ thanh toán/xác nhận giữ sản phẩm `Reserved` vô thời hạn; `Delivered` không tự hoàn tất (spec cũ ghi "Auto-complete deferred", `docs/superpowers/specs/2026-07-29-order-status-design.md`). Toàn bộ file này là `[Đích]`, `[Phase P2]` trừ khi ghi khác.

## 1. Bảng hạn chót

| Key `OrderPolicy:*` | Mặc định | Bắt đầu tính từ | Hết hạn thì | Transition / thông báo |
|---|---|---|---|---|
| `PaymentTimeoutHours` | 24 | Tạo đơn bank transfer (`PaymentDueAt`) | Hủy nếu Payment `Unpaid` | T06 / N09; nhắc N27 |
| `PaymentExpiringReminderHours` | 3 | Trước `PaymentDueAt` | Nhắc Buyer | N27 |
| `SellerPaymentConfirmSlaHours` | 12 | Khi PE01 (Buyer gửi minh chứng) | Nhắc rồi leo thang Admin; **không** tự đổi trạng thái | N26, N32 (OQ-05) |
| `SellerConfirmTimeoutHours` | 48 | T02 hoặc T03 (`SellerConfirmDueAt`) | Hủy đơn; tính vào chỉ số huỷ Seller | T10 / N09 |
| `SellerActionReminderBeforeHours` | 12 | Trước mọi hạn Seller (`SellerConfirmDueAt`, `PrepareDueAt`, `HandoverDueAt`, `SellerDueAt`) | Nhắc Seller | N26, N28 |
| `PrepareTimeoutDays` | 3 | T07 (`PrepareDueAt`) | Hủy đơn, tính vào chỉ số huỷ Seller | T12 (System) / N09 |
| `HandoverTimeoutDays` | 3 | T11 (`HandoverDueAt`) | Hủy đơn, tính vào chỉ số huỷ Seller | T14 (System) / N09 |
| `ShippingOverdueGraceDays` | 3 | Sau `EstimatedDeliveryTo` | Nhắc Buyer/Seller/Admin; **không** tự đổi trạng thái | N30 (OQ-07) |
| `ReturnWindowDays` | 3 | `DeliveredAt` (`AutoCompleteAt = DeliveredAt + ReturnWindowDays`) | Tự `Completed` nếu không có Return/Dispute | T20 / N15 |
| `ReturnWithdrawGraceHours` | 24 | T26 (Buyer rút yêu cầu trả) | Tự `Completed` | T20 |
| `SellerReturnResponseHours` | 48 | T21 (`SellerDueAt`) | Mở Dispute `SellerNoResponse` | T25 / N17; nhắc N28 |
| `ReturnShipDeadlineDays` | 5 | T23 (`ReturnShipDueAt`) | Đơn `Completed`, không hoàn tiền | T29 / N25; nhắc N33 |
| `ReturnShipReminderBeforeHours` | 24 | Trước `ReturnShipDueAt` | Nhắc Buyer | N33 |
| `ReturnReceiveConfirmDays` | 3 | Buyer nhập mã gửi trả (`ReturnShipment`) | Mở Dispute | T28 (System) / N17 |
| `RefundProofDueDays` | 3 | PE05 (`RefundProofDueAt`) | Nhắc rồi leo thang Admin | N21→N29, N32 |
| `RefundConfirmTimeoutDays` | 3 | PE06 (Seller gửi minh chứng hoàn tiền) | Tự xác nhận hoàn tiền | PE07 / T30 / N23 |
| `DisputeResponseHours` | 48 | Mở Dispute (`ResponseDueAt`) | Admin xử theo evidence sẵn có | N17 |
| `DisputeResolveSlaDays` | 5 | Mở Dispute (`ResolveDueAt`) | Cảnh báo Admin | N32 |
| `ProofMaxAttempts` | 3 | — | Sau số lần Seller từ chối minh chứng chỉ còn hủy/Admin | PE02 |
| `ReviewWindowDays` | 14 | `CompletedAt` | Đóng đánh giá | [09](09-trust-reputation.md) |
| `ReviewEditHours` | 24 | Lúc gửi đánh giá | Khóa sửa | [09](09-trust-reputation.md) |
| `ReviewReminderDays` | 3 | `CompletedAt` | Nhắc nếu chưa đánh giá | N31 |
| `IdempotencyKeyTtlHours` | 24 | Lúc lưu key | Xoá key | [03](03-order-lifecycle-state-machine.md) §7 |

## 2. Giới hạn tệp & bằng chứng

| Key | Mặc định | Ý nghĩa |
|---|---|---|
| `ProofMaxSizeMB` | 10 | Ảnh minh chứng thanh toán/hoàn tiền |
| `EvidenceMaxFiles` | 6 | Số tệp mỗi bên trên một Return/Dispute |
| `EvidenceMaxSizeMB` | 10 | Mỗi ảnh |
| `EvidenceMaxVideoSizeMB` | 50 | Mỗi video MP4 |
| `ReturnEvidenceMin` | 1 | Số ảnh/video tối thiểu khi yêu cầu trả hàng |
| `DeliveryFailEvidenceMin` | 1 | Số bằng chứng tối thiểu khi Seller báo giao thất bại |
| `ReputationMinOrders` | 5 | Số đơn tối thiểu để hiển thị điểm uy tín ([09](09-trust-reputation.md)) |
| `ReputationPriorMean` | 4.0 | Điểm trung bình tiên nghiệm (công thức Bayes, [09](09-trust-reputation.md) §4) |
| `ReputationPriorWeight` | 5 | Trọng số tiên nghiệm tương đương số đánh giá |
| `ReviewPairLimit` | 3 | Số đơn tối đa của cùng cặp Buyer–Seller được tính vào điểm |
| `ReviewMinOrderValueVnd` | 50000 | Giá trị đơn tối thiểu (sản phẩm) để đánh giá được tính vào điểm |

`[Hiện trạng]` giới hạn upload ảnh sản phẩm 10 MB (`ProductsController.cs:150`).

## 3. Job nền

| Job | Việc | Quét điều kiện | Transition |
|---|---|---|---|
| `PaymentTimeoutJob` | Hủy đơn quá hạn thanh toán | `Status = AwaitingPayment AND Payment = Unpaid AND PaymentDueAt ≤ now` | T06 |
| `SellerConfirmTimeoutJob` | Hủy đơn Seller không xác nhận | `Status = PendingSellerConfirmation AND SellerConfirmDueAt ≤ now` | T10 |
| `PrepareTimeoutJob` | Hủy đơn quá hạn chuẩn bị | `Status = Preparing AND PrepareDueAt ≤ now` | T12 |
| `HandoverTimeoutJob` | Hủy đơn quá hạn bàn giao | `Status = ReadyForShipment AND HandoverDueAt ≤ now` | T14 |
| `AutoCompleteJob` | Tự hoàn tất | `Status = Delivered AND AutoCompleteAt ≤ now` và không có Return/Dispute | T20 |
| `ReturnResponseTimeoutJob` | Seller không phản hồi trả hàng | `Status = ReturnRequested AND SellerDueAt ≤ now` | T25 |
| `ReturnShipTimeoutJob` | Buyer không gửi trả | `Status = Returning AND ReturnShipDueAt ≤ now AND chưa có mã gửi trả` | T29 |
| `ReturnReceiveTimeoutJob` | Seller không xác nhận nhận hàng trả | `Status = Returning AND đã có mã gửi trả AND ReturnShippedAt + ReturnReceiveConfirmDays ≤ now` | T28 |
| `RefundConfirmJob` | Tự xác nhận hoàn tiền | `Payment = RefundPending AND RefundProof có AND RefundProofSentAt + RefundConfirmTimeoutDays ≤ now` | PE07/T30 |
| `ReminderJob` | Nhắc theo mốc sắp hết hạn | Theo cột `*DueAt` | N26–N31, N33 |
| `EscalationJob` | Leo thang Admin | Minh chứng chờ quá SLA; hoàn tiền/khiếu nại quá SLA | N32 |
| `NotificationDispatcher` | Gửi realtime cho outbox | `Notifications.PublishedAt IS NULL` | — |

## 4. Quy tắc job (idempotent)

| Rule | Nội dung |
|---|---|
| BR-TMO-01 | Mọi hạn là key `OrderPolicy:*`; hạn từng đơn được **lưu** vào cột `*DueAt` (nullable, additive) lúc phát sinh sự kiện — đổi cấu hình không đổi hạn của đơn đang chạy. |
| BR-TMO-02 | Job **idempotent**: mỗi đơn xử lý trong transaction riêng; nạp lại đơn (kèm `RowVersion`), **kiểm tra lại** trạng thái nguồn và điều kiện quá hạn, rồi mới gọi `OrderStateMachine.Apply(actor = System)`. Đã xử lý rồi hoặc đã bị người dùng thao tác trước ⇒ bỏ qua, không lỗi, không thông báo lặp (`DedupKey`). Chạy lại bao nhiêu lần cũng cùng kết quả. |
| BR-TMO-03 | Mỗi lần job đổi trạng thái ghi history với `ActorType = System`, `ReasonCode` mã hết hạn (ví dụ `PaymentTimeout`), `TransitionCode`. |
| BR-TMO-04 | Job chạy theo lô: `JobBatchSize` đơn/lượt, mỗi `JobIntervalMinutes`; có khoá toàn cục theo tên job (SQL `sp_getapplock`) để chạy nhiều instance không xử lý trùng. |
| BR-TMO-05 | Biên an toàn `JobSafetyMarginMinutes`: chỉ hủy khi quá hạn tối thiểu từng ấy phút để tránh đua với người dùng thao tác sát giờ; xung đột `RowVersion` ⇒ để lượt sau. |
| BR-TMO-06 | Job không thực thi khi `OrderPolicy:JobsEnabled = false` (công tắc vận hành); khi bật lại, xử lý bù theo lô, không mất đơn. |
| BR-TMO-07 | Sau thời gian ngừng hệ thống dài hơn `JobOutageGapMinutes`, hạn tự hủy do Seller/Buyer của các đơn đang chạy được lùi bằng đúng thời gian ngừng (ghi `Meta`), để không phạt oan. |

| Key vận hành | Mặc định |
|---|---|
| `JobsEnabled` | `true` |
| `JobIntervalMinutes` | 5 |
| `JobBatchSize` | 200 |
| `JobSafetyMarginMinutes` | 10 |
| `JobOutageGapMinutes` | 60 |

## 5. Cột hạn chót cần lưu (additive, nullable)

| Bảng | Cột | Dùng cho |
|---|---|---|
| `Orders` | `PaymentDueAt`, `SellerConfirmDueAt`, `PrepareDueAt`, `HandoverDueAt`, `AutoCompleteAt` | T06, T10, T12, T14, T20 |
| `Orders` | `RowVersion` | BR-ORD-06 |
| `OrderPayments` | `ProofSubmittedAt`, `RefundProofDueAt`, `RefundProofSentAt` | N03/N32, PE05–PE07 |
| `ReturnRequests` | `SellerDueAt`, `ReturnShipDueAt`, `ReturnShippedAt` | T25, T29, T28 |
| `Disputes` | `ResponseDueAt`, `ResolveDueAt` | BR-DSP-04 |

Index lọc theo `Status` + `*DueAt` để job quét hiệu quả.

## 6. Bind cấu hình

Tương tự `Shipping` (`ShippingOptions`), tạo `OrderPolicyOptions` bind từ section `OrderPolicy`; validate khi khởi động (giá trị > 0). Hot-reload tuỳ chọn (`IOptionsMonitor`). Đổi ngoài giờ cao điểm.
