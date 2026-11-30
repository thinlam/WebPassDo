# 14 — Decision Log, Đề xuất thay đổi Spec, Open Questions

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA (soạn); PO (quyết định) |
| Nguồn tham chiếu | [03](03-order-lifecycle-state-machine.md)–[12](12-redesign-blueprint.md); nguyên tắc thiết kế trong yêu cầu |

## 1. ADR (Architecture/Decision Records)

Trạng thái: **Đề xuất** = chờ PO duyệt; **Cố định** = lấy từ nguyên tắc thiết kế (không đổi).

### ADR-01 — Một `OrderStateMachine` duy nhất · Cố định
- **Quyết định:** toàn bộ chuyển trạng thái đi qua một bảng transition T01–T33; ngoài bảng → 409.
- **Phương án:** (a) giữ `if` rải rác trong handler [hiện trạng]; (b) bảng tự viết trong Application; (c) thư viện state machine (Stateless).
- **Chọn:** (b). **Trade-off:** tự viết ít phụ thuộc và dễ gắn guard/side-effect theo domain, đổi lại tự bảo trì; (c) mạnh hơn nhưng khó ánh xạ side effect Product/Payment/Outbox và thêm phụ thuộc. Thay thế cho quyết định "không viết lại IStateMachine" của `docs/superpowers/specs/2026-07-29-order-status-design.md`.

### ADR-02 — Không escrow, thanh toán P2P ở giai đoạn đầu · Đề xuất
- **Quyết định:** Buyer chuyển trực tiếp cho Seller; PassDo ghi nhận minh chứng và điều phối hoàn tiền (BR-PAY-09).
- **Phương án:** cổng thanh toán giữ tiền; tự đối soát chuyển khoản; chỉ COD ([04](04-payment-refund.md) §8).
- **Chọn:** P2P. **Trade-off:** không phí, không nghĩa vụ giữ tiền; đổi lại rủi ro gian lận hai chiều và hoàn tiền phụ thuộc Seller. Chốt: OQ-03.

### ADR-03 — Product `Sold` chỉ khi `Completed` · Cố định
- **Lý do:** `Delivered` còn cửa sổ trả hàng/khiếu nại; đánh `Sold` sớm làm mất khả năng quay về `Active`.
- **Hệ quả:** `Reserved` kéo dài đến `Completed`; unique index và `ActiveProcessing` phải mở rộng (BR-PRD-07).

### ADR-04 — Seller không xác nhận `Delivered` · Cố định
- **Lý do:** Seller có lợi ích xác nhận sớm (kích hoạt `Paid` COD, `Sold`, bắt đầu đồng hồ hoàn tất).
- **Nguồn xác nhận:** Buyer; Carrier (webhook); Admin khi có bằng chứng.

### ADR-05 — Optimistic concurrency bằng `RowVersion`
- **Phương án:** (a) `rowversion` + retry một lần; (b) khoá bi quan (`UPDLOCK`) khi đọc đơn; (c) isolation `Serializable`.
- **Chọn:** (a). **Trade-off:** ít khoá, hợp mô hình ít xung đột; đổi lại cần xử lý `DbUpdateConcurrencyException`. (b)/(c) làm giảm thông lượng và dễ deadlock.

### ADR-06 — Outbox thông báo dùng bảng `Notifications`
- **Phương án:** (a) gửi thông báo sau commit như hiện tại; (b) outbox ngay trong bảng `Notifications` (+ `PublishedAt`, `DedupKey`); (c) message broker.
- **Chọn:** (b). **Trade-off:** đơn giản, nguyên tử với transaction, không thêm hạ tầng; dispatcher cần polling. (c) quá nặng cho quy mô hiện tại.

### ADR-07 — Hoàn tiền theo dõi bằng `PaymentStatus`
- **Quyết định:** `Cancelled`/`DeliveryFailed` giữ trạng thái; tiền hoàn theo `RefundPending → Refunded`. `OrderStatus.Refunded` chỉ dùng cho luồng trả hàng/khiếu nại (T30, T33).
- **Phương án:** thêm trạng thái `CancelledRefundPending`; hoặc đưa mọi hoàn tiền về `Refunded`.
- **Trade-off:** không phình số trạng thái; đổi lại người đọc phải nhìn hai trường. Timeline và nhãn gộp hai trường để người dùng thấy một thông điệp.

### ADR-08 — Job nền: `BackgroundService` + `sp_getapplock`
- **Phương án:** Hangfire/Quartz; `BackgroundService` tự viết.
- **Chọn:** `BackgroundService`. **Trade-off:** không thêm phụ thuộc/bảng lưu trữ lịch, đổi lại tự lo khoá/retry/giám sát; có thể thay bằng Hangfire sau mà không đổi nghiệp vụ.

### ADR-09 — Enum lưu chuỗi, migration additive
- **Quyết định:** giữ `HasConversion<string>()`; thêm giá trị enum không cần migration dữ liệu; mọi bảng/cột mới nullable; không sửa migration cũ (nguyên tắc thiết kế).
- **Ngoại lệ có kiểm soát:** tạo lại index lọc bằng migration **mới** (M3), có script kiểm dữ liệu trước.

### ADR-10 — `Returned` không terminal · Đề xuất đổi
- **Quyết định:** `Returned → Refunded` (T30) bắt buộc; terminal gồm `Completed, Cancelled, DeliveryFailed, Refunded`.
- **Khác hiện trạng:** `OrderStatusTransitions.IsTerminal` coi `Returned` terminal (`OrderStatusTransitions.cs:7-12`). Xem SP-01.

### ADR-11 — Tự hoàn tất khi hết cửa sổ trả hàng
- **Quyết định:** `Delivered` tự `Completed` sau `ReturnWindowDays` (T20).
- **Phương án:** chỉ Buyer xác nhận (như hiện tại) ⇒ đơn treo, Seller không nhận được tiền/uy tín; tự hoàn tất sau khoảng dài hơn.
- **Trade-off:** Buyer im lặng bị coi như chấp nhận; bù bằng thông báo N13 nhắc hạn rõ ràng.

### ADR-12 — Tệp giao dịch riêng tư, truy cập qua API
- **Phương án:** URL công khai theo GUID; URL ký thời hạn; tải qua API có kiểm quyền.
- **Chọn:** tải qua API có kiểm quyền (BR-SEC-12). **Trade-off:** tốn băng thông API (nhỏ vì chỉ ảnh minh chứng); đổi lại không rò thông tin tài khoản/PII.

## 2. Đề xuất thay đổi Spec

Spec v1.0 chưa có trong repo nên chưa kiểm tra được từng điểm dưới đây có trái Spec hay không. **Không tự đổi**; mỗi mục chờ PO xác nhận (Chấp nhận / Từ chối / Điều chỉnh).

| ID | Đề xuất | Lý do | Phương án khác | Tác động nếu chấp nhận |
|---|---|---|---|---|
| SP-01 | `Returned` không terminal; bắt buộc sang `Refunded` | Còn nghĩa vụ hoàn tiền; tránh đơn "đã trả hàng" nhưng người mua chưa nhận tiền | Giữ `Returned` terminal và theo dõi hoàn tiền bằng PaymentStatus (như ADR-07 cho Cancelled) | `OrderStatusTransitions`, FE nhãn/tab lọc; T27/T30 |
| SP-02 | Thêm PE02 `reject-payment-proof` (Seller từ chối minh chứng, tối đa `ProofMaxAttempts`) | Hiện Seller chỉ có "xác nhận" hoặc "từ chối đơn"; thiếu đường "tôi không thấy tiền" | Seller `reject` đơn | Endpoint mới, N04, `OrderPayments.ProofAttempts` |
| SP-03 | T22 `Delivered → Disputed` trực tiếp (không qua `ReturnRequested`) | Khiếu nại *chưa nhận được hàng/hàng giả* không có hàng để trả | Bắt buộc đi qua `ReturnRequested` | Endpoint `dispute`; lý do `NotReceived` |
| SP-04 | T29 `Returning → Completed` khi Buyer không gửi trả đúng hạn | Tránh đơn treo và hàng bị giữ vô hạn | `Returning → Delivered` rồi tự hoàn tất | Job `ReturnShipTimeoutJob`; N25; Product `Sold` |
| SP-05 | T26 `ReturnRequested → Delivered` (Buyer rút yêu cầu, một lần) | Buyer đổi ý sau khi xin trả | Không cho rút (chỉ chờ Seller từ chối) | Endpoint `withdraw-return`; `ReturnWithdrawGraceHours` |
| SP-06 | T12/T14 Seller/Admin/System huỷ ở `Preparing`/`ReadyForShipment` | Hiện không có đường thoát (GAP-11) | Chỉ Admin huỷ | Endpoint `seller-cancel`, chỉ số huỷ của Seller |
| SP-07 | T33 gồm hai bước (quyết định rồi hoàn tiền xong mới `Refunded`) | Order không được `Refunded` khi tiền chưa hoàn | `Disputed → Refunded` ngay lúc Admin quyết | Order giữ `Disputed` đến khi PE07 |
| SP-08 | T20 tự hoàn tất sau `ReturnWindowDays` (ADR-11) | Tránh đơn treo | Buyer xác nhận thủ công | Job `AutoCompleteJob` |
| SP-09 | Thông báo N01 chỉ tới Buyer khi tạo đơn chuyển khoản; Seller chỉ được báo khi cần hành động (N03, N02) | Giảm nhiễu cho Seller; hiện báo ngay khi tạo (`CreateOrderCommand.cs:262-270`) | Giữ nguyên | Thay đổi nội dung/thời điểm N02 |

## 3. Open Questions

Mỗi câu có **đề xuất mặc định**; nếu PO không phản hồi, tài liệu dùng mặc định.

| ID | Câu hỏi | Mặc định đề xuất | Ảnh hưởng |
|---|---|---|---|
| OQ-01 | Spec v1.0 và Product Vision có thể dán vào `docs/business/source/` không? | Làm tiếp bằng ID BR tạm; remap khi có Spec; G1–G8 ghi "chưa xác minh" | Toàn bộ; file 11 §1 |
| OQ-02 | Trả hàng chỉ cho lỗi hàng/giao sai, không cho "đổi ý"? Độ dài cửa sổ trả hàng? | Chỉ lỗi hàng/giao sai; `ReturnWindowDays` theo file 08 | BR-RET-01/02; T21 |
| OQ-03 | Có triển khai escrow/cổng thanh toán không? | Không ở P0–P4; xét lại sau P6 | ADR-02; [04](04-payment-refund.md) |
| OQ-04 | Ai chịu phí vận chuyển trả hàng và hoàn bao nhiêu? | Seller chịu khi lỗi hàng; hoàn toàn bộ `Payment.Amount` | BR-RET-05; T30 |
| OQ-05 | Seller im lặng sau khi Buyer gửi minh chứng thì sao? | Nhắc rồi leo thang Admin; không tự đổi trạng thái | BR-PAY-10; N26/N32 |
| OQ-06 | Seller im lặng khi Buyer yêu cầu trả hàng? | Tự mở Dispute (T25), Admin phán quyết | BR-RET-03 |
| OQ-07 | Buyer không xác nhận nhận hàng thì có tự `Delivered` không? | Không; nhắc (N30) và Admin T16 hoặc Carrier T17 (P5) | BR-SHP-02/08 |
| OQ-08 | Có hoàn một phần trong khiếu nại không? | Không (chỉ toàn phần) ở P4 | BR-DSP-03 |
| OQ-09 | Xử lý phản đối sau `DeliveryFailed` và khiếu nại sau `Completed`? | Ngoài luồng: Admin xử lý thủ công, ghi audit; không thêm transition | GAP-12; T-table |
| OQ-10 | Tài khoản nhận hoàn tiền: nhập theo từng đơn hay lưu mặc định? | Nhập theo từng đơn, snapshot vào đơn | BR-RET-02, PE05 |
| OQ-11 | Buyer có được yêu cầu huỷ sau khi Seller đã xác nhận? | Không; liên hệ qua chat và Seller `seller-cancel` | BR-ORD-09/11 |
| OQ-12 | Sản phẩm sau `Refunded` do trả hàng về trạng thái nào? | `Hidden`, Seller tự rà soát rồi mở lại | BR-PRD-06 |
| OQ-13 | Thời điểm Seller được thấy SĐT/địa chỉ đầy đủ của Buyer? | Từ `Preparing` trở đi | BR-SEC-08 |
| OQ-14 | Ngưỡng huy hiệu uy tín và công thức cuối cùng? | Chốt ở P6 cùng PO; dùng tham số `Reputation*` ở file 08 | BR-TRU-04/05 |
| OQ-15 | Tin hiện có `Quantity > 1` xử lý thế nào khi áp BR-PRD-01? | Mỗi tin = 1 chiếc; Seller tách/chỉnh về 1 trước ngày bật, chuyển tiếp chỉ chặn đơn mới có `quantity ≠ 1` | BR-PRD-01; PASSDO-25 ([17](17-correction-plan.md) §4) |
| OQ-16 | Đơn `Delivered` cũ (sản phẩm đã `Sold`) khi bật job nền? | `AutoCompleteAt = DeliveredAt + ReturnWindowDays`; quá hạn thì hoàn tất ở lượt job đầu | M4; T20 |
| OQ-17 | PASSDO-21 cũ còn giữ làm epic? | Giữ làm epic tham chiếu, thay nội dung bằng PASSDO-32/35 | [16](16-audit-issues-and-project.md) §2 |
