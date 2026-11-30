# 07 — Thông báo, Timeline & Trải nghiệm Buyer/Seller

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | `NotificationTypes.cs:5-14`, `NotificationService.cs:18-59`, `Notification.cs`, `OrderActionCommands.cs` (các `NotifyBuyer/NotifySeller`), `frontend/src/pages/OrderDetailPage.tsx:295-441`, `frontend/src/components/notifications/NotificationBell.tsx`, `NotificationRealtimeBridge.tsx` |

## 1. Hiện trạng

- `[Hiện trạng]` `Notification(UserId, Type, Title, Content, RelatedEntityId/Type, ActionUrl, IsRead, ReadAt)`; `NotifyAsync` **tự `SaveChanges`** rồi push SignalR (`NotificationService.cs:40-58`). Gọi **sau** khi đơn đã lưu (`OrderActionCommands.cs:461-467`) ⇒ nếu gửi lỗi, request trả 500 dù trạng thái đã đổi; không có retry/dedup (BR-NTF-03/04 ✗).
- `[Hiện trạng]` 10 loại: `NewOrder, OrderConfirmed, OrderPrepared, OrderHandedOver, OrderShipping (không dùng), OrderDelivered, OrderCompleted, OrderCancelled, OrderRejected, NewMessage`.
- `[Hiện trạng ✗]` Không có thông báo khi Buyer gửi minh chứng (Seller không biết cần xác nhận) và khi tiền được xác nhận (`OrderActionCommands.cs:120-161`); giao thất bại dùng lại `OrderCancelled` (`:434-438`); mọi nội dung thiếu hạn chót/hành động tiếp theo.
- `[Hiện trạng]` FE: chuông thông báo + realtime bridge; trang đơn có thẻ *Lịch sử trạng thái* (danh sách phẳng `statusHistory`, nhãn một góc nhìn, `OrderDetailPage.tsx:295-312`); một ô *Ghi chú hành động* dùng chung (`:329+`); chưa có "việc cần làm tiếp theo", hạn chót, đếm ngược.

## 2. Ma trận sự kiện → người nhận

`Dùng cho cả in-app (Notification + SignalR) và, khi có, email/push (ngoài phạm vi).` Mọi thông báo kèm `ActionUrl = /orders/{id}`. **Không** gửi cho chính actor vừa thực hiện (BR-NTF-05), trừ nhắc/job.

| ID | Loại (`Type`) | Khi nào | Người nhận | Nội dung chính | Phase |
|---|---|---|---|---|---|
| N01 | `PaymentInstructions` | T01 | Buyer | Chuyển khoản đúng số tiền & nội dung, hạn `PaymentDueAt` | P2 |
| N02 | `NewOrder` | T02, T03 | Seller | Có đơn cần xác nhận, hạn `SellerConfirmDueAt` | `[Hiện trạng]` gửi khi tạo cả 2 loại đơn (`CreateOrderCommand.cs:262-270`); đích: gửi khi đơn thực sự cần Seller hành động |
| N03 | `PaymentProofUploaded` | PE01 | Seller | Buyer đã gửi minh chứng, cần đối chiếu sao kê | P2 |
| N04 | `PaymentProofRejected` | PE02 | Buyer | Minh chứng bị từ chối + lý do, gửi lại trước `PaymentDueAt` | P2 |
| N05 | `PaymentConfirmed` | T03 | Buyer | Người bán đã nhận tiền | P2 |
| N06 | `OrderConfirmed` | T07 | Buyer | Người bán đã xác nhận | `[Hiện trạng ✓]` |
| N07 | `OrderRejected` | T05, T08 | Buyer | Bị từ chối + lý do (enum + note); nếu đã trả tiền: sẽ được hoàn | `[Hiện trạng ✓]` thiếu phần hoàn tiền |
| N08 | `OrderCancelledByBuyer` | T09 | Seller | Người mua đã hủy + lý do | `[Hiện trạng]` loại `OrderCancelled` (`:218-224`) |
| N09 | `OrderCancelledBySystem` | T06 (Buyer); T10, T12, T14 System (Buyer+Seller) | Như bên | Tự hủy do quá hạn + hạn nào | P2 |
| N10 | `OrderCancelledBySeller` | T12, T14 (Seller/Admin) | Buyer | Người bán hủy + lý do; hoàn tiền nếu đã trả | P2 |
| N11 | `OrderPrepared` | T11 | Buyer | Đã chuẩn bị, sắp bàn giao | `[Hiện trạng ✓]` |
| N12 | `OrderHandedOver` | T13 | Buyer | Đã bàn giao cho {hãng}, mã {tracking}, dự kiến {ETA} | `[Hiện trạng ✓]` thiếu hãng/mã |
| N13 | `OrderDelivered` | T15 (Seller); T16, T17 (Buyer+Seller) | Như bên | Đã giao; Buyer: xác nhận hoàn tất hoặc yêu cầu trả trước `AutoCompleteAt` | `[Hiện trạng]` gửi cho bên kia (`:358-380`) |
| N14 | `DeliveryFailed` | T18 | Buyer (+Admin) | Giao thất bại + lý do; hoàn tiền nếu đã trả | `[Hiện trạng]` loại `OrderCancelled` |
| N15 | `OrderCompleted` | T19 (Seller); T20 (Buyer+Seller) | Như bên | Đơn hoàn tất; mời đánh giá | `[Hiện trạng ✓]` (T19) |
| N16 | `ReturnRequested` | T21 | Seller | Buyer yêu cầu trả + lý do; phản hồi trước `SellerDueAt` | P4 |
| N17 | `DisputeOpened` | T22 (Seller+Admin); T24, T25 (Buyer+Admin); T28 (bên còn lại+Admin) | Như bên | Khiếu nại đã mở; hạn phản hồi/evidence | P4 |
| N18 | `ReturnAccepted` | T23 | Buyer | Gửi trả trước `ReturnShipDueAt`, địa chỉ nhận | P4 |
| N19 | `ReturnWithdrawn` | T26 | Seller | Buyer rút yêu cầu | P4 |
| N20 | `ReturnReceived` | T27 | Buyer | Người bán đã nhận hàng trả | P4 |
| N21 | `RefundPending` | PE05 | Seller (cần hoàn trước `RefundProofDueAt`), Buyer (đang chờ hoàn) | Số tiền, TK nhận hoàn | P1 |
| N22 | `RefundSent` | PE06 | Buyer | Người bán báo đã hoàn; xác nhận khi nhận | P1 |
| N23 | `Refunded` | PE07, T30 | Buyer+Seller | Hoàn tiền hoàn tất | P1 |
| N24 | `DisputeResolved` | T31, T32, T33 | Buyer+Seller | Kết quả + lý do Admin | P4 |
| N25 | `ReturnExpired` | T29 | Buyer+Seller | Hết hạn gửi trả, đơn hoàn tất | P4 |
| N26 | `SellerActionReminder` | Nhắc xác nhận đơn / xác nhận tiền / chuẩn bị / bàn giao trước hạn | Seller | "Còn {X giờ} để …" | P2 |
| N27 | `PaymentExpiring` | `PaymentExpiringReminderHours` trước `PaymentDueAt` | Buyer | Sắp hết hạn thanh toán | P2 |
| N28 | `ReturnResponseReminder` | Trước `SellerDueAt` | Seller | Chưa phản hồi trả hàng | P4 |
| N29 | `RefundProofReminder` | Trước/sau `RefundProofDueAt` | Seller | Cần hoàn tiền | P4 |
| N30 | `ShippingOverdue` | Quá `EstimatedDeliveryTo + ShippingOverdueGraceDays` | Buyer, Seller, Admin | Đơn giao chậm | P2 |
| N31 | `ReviewReminder` | `ReviewReminderDays` sau `Completed` nếu chưa đánh giá | Buyer, Seller | Mời đánh giá | P6 |
| N32 | `AdminEscalation` | Minh chứng chờ quá SLA; hoàn tiền quá hạn; khiếu nại quá SLA | Admin | Hàng đợi cần xử lý | P5 |
| N33 | `ReturnShipReminder` | Trước `ReturnShipDueAt` | Buyer | Gửi trả hàng đúng hạn | P4 |

Quy tắc ánh xạ: mỗi transition/PE trong [03](03-order-lifecycle-state-machine.md) §4 và [04](04-payment-refund.md) §3 có đúng các `Nxx` nêu ở cột *Notif* của chúng.

## 3. Quy tắc nội dung — 5W (BR-NTF-02)

Mỗi thông báo trả lời đủ:

| W | Câu hỏi | Cách thể hiện |
|---|---|---|
| **Who** | Ai làm? | "Người bán {tên}" / "Người mua {tên}" / "Hệ thống" / "PassDo" |
| **What** | Điều gì xảy ra? | Động từ rõ ràng trong **Title** (≤ 60 ký tự) |
| **Which** | Đơn/sản phẩm nào? | Mã đơn `DH…` + tên sản phẩm trong **Content** |
| **When** | Khi nào / hạn chót? | Thời điểm hoặc "trước {giờ ngày}" theo `Asia/Ho_Chi_Minh` |
| **Action** | Tôi cần làm gì? | Câu hướng dẫn + `ActionUrl` mở đúng đơn; thông báo chỉ-để-biết ghi "Không cần thao tác." |

Ví dụ N02 (Seller): *Title* "Cần xác nhận đơn DH482913" — *Content* "Người mua Nguyễn A đặt “Áo khoác Uniqlo” (350.000đ). Xác nhận trước 21:00 20/11 để giữ đơn." — *Action* "Xem đơn".

Ví dụ N09 (Buyer, T06): *Title* "Đơn DH482913 đã tự hủy" — *Content* "Hệ thống hủy đơn “Áo khoác Uniqlo” vì chưa nhận được thanh toán trước 21:00 19/11. Sản phẩm đã được mở bán lại. Không cần thao tác."

## 4. Dedup & Outbox (BR-NTF-03, BR-NTF-04)

- Thêm cột nullable vào `Notifications`: `OrderId`, `EventCode` (`N05`…), `DedupKey`, `PublishedAt` (`[Đích] [Phase P2]`, migration additive). `DedupKey = {OrderId}:{EventCode}:{HistorySeq}`; unique `(UserId, DedupKey)` ⇒ chèn trùng bị bỏ qua.
- **Outbox:** `OrderStateMachine` chèn các `Notification` (với `PublishedAt = null`) **trong cùng `SaveChanges`** với history/product/payment. `NotificationDispatcher` (BackgroundService, `JobIntervalMinutes` hoặc ngay sau commit) đọc `PublishedAt IS NULL`, push SignalR, set `PublishedAt`; lỗi ⇒ retry, **không** ảnh hưởng kết quả action. Người dùng luôn thấy thông báo khi mở chuông (đọc DB), realtime chỉ là gia tốc.
- Job nhắc (N26–N33) dùng cùng cơ chế với `DedupKey = {OrderId}:{EventCode}:{DueAt}`, nên chạy lại không gửi trùng.

## 5. Timeline (BR-NTF-06)

`GET /api/orders/{id}/timeline` (`[Đích] [Phase P2]`) trả danh sách đã gộp và sắp theo thời gian:

| Trường | Mô tả |
|---|---|
| `at` | Thời điểm UTC |
| `kind` | `Status`, `Payment`, `Shipment`, `Return`, `Dispute`, `System` |
| `code` | `T07`, `PE01`, `ShipmentEvent.Type`… |
| `title` | Nhãn theo **góc nhìn của người xem** (ví dụ cùng T11: Buyer "Người bán đã chuẩn bị hàng"; Seller "Bạn đã chuẩn bị hàng") |
| `actor` | `{type: Buyer|Seller|Admin|System|Carrier, displayName}`; ẩn tên thật Admin ("Hỗ trợ PassDo") |
| `note` | Lý do/ghi chú (đã lọc theo quyền xem) |
| `attachments` | Evidence được phép thấy (xem [10](10-security-data-integrity.md) §4) |
| `visibility` | `Both | BuyerOnly | SellerOnly` (ví dụ lý do nội bộ Admin chỉ Admin) |

Nguồn: `OrderStatusHistory` + `ShipmentEvents` + sự kiện payment (history `ActionCode`) + `ReturnRequest`/`Dispute`/`DisputeEvidence`.

Thêm khối **Việc cần làm tiếp theo** (next action) ở đầu trang đơn, dựa trên `Status`, `PaymentStatus`, góc nhìn:

| Status | Buyer | Seller |
|---|---|---|
| `AwaitingPayment` (Unpaid) | Chuyển khoản trước {PaymentDueAt}; gửi minh chứng | Chờ người mua thanh toán |
| `AwaitingPayment` (AwaitingConfirmation) | Chờ người bán xác nhận tiền | Đối chiếu sao kê, bấm *Đã nhận tiền* hoặc *Từ chối minh chứng* |
| `PendingSellerConfirmation` | Chờ người bán xác nhận (hạn {…}) | Xác nhận hoặc từ chối trước {SellerConfirmDueAt} |
| `Preparing` | Chờ người bán chuẩn bị | Chuẩn bị hàng, bấm *Đã chuẩn bị* trước {PrepareDueAt} |
| `ReadyForShipment` | Chờ bàn giao | Bàn giao cho hãng, nhập mã vận đơn trước {HandoverDueAt} |
| `Shipping` | Nhận hàng rồi bấm *Tôi đã nhận hàng* | Chờ người mua/hãng xác nhận |
| `Delivered` | Xác nhận hoàn tất hoặc yêu cầu trả hàng/khiếu nại trước {AutoCompleteAt} | Chờ người mua xác nhận |
| `ReturnRequested` | Chờ người bán phản hồi (hạn {SellerDueAt}) | Chấp nhận hoặc từ chối trước {SellerDueAt} |
| `Returning` | Gửi hàng trả trước {ReturnShipDueAt}, nhập mã vận đơn | Chờ hàng trả về |
| `Returned` / RefundPending | Chờ hoàn tiền | Hoàn tiền và gửi minh chứng trước {RefundProofDueAt} |
| `Disputed` | Bổ sung bằng chứng trước {DisputeResponseDueAt} | Phản hồi & bổ sung bằng chứng trước {DisputeResponseDueAt} |
| Terminal | Không có thao tác (nếu `Completed`: *Đánh giá*) | Như bên |

## 6. Wireframe text — Buyer (trang `/orders/:id`)

```text
┌──────────────────────────────────────────────────────────────┐
│ ← Đơn mua           DH482913                  [Đang giao đến bạn] │
├──────────────────────────────────────────────────────────────┤
│ ▶ VIỆC CẦN LÀM: Nhận hàng rồi bấm “Tôi đã nhận hàng”.          │
│   Dự kiến giao: 20/11 – 22/11                                  │
├──────────────────────────────────────────────────────────────┤
│ Tiến trình:  ●Đặt ─●Thanh toán ─●Xác nhận ─●Chuẩn bị ─◉Giao ─○Nhận ─○Hoàn tất │
├──────────────────────────────────────────────────────────────┤
│ [ảnh] Áo khoác Uniqlo           350.000đ                       │
│ Phí ship 25.000đ · Tổng 375.000đ · Chuyển khoản · Đã thanh toán │
│ Giao tới: Nguyễn A · 09xx… · 12 Lê Lợi, Q1, TP.HCM             │
│ Vận chuyển: GHN · Mã GHN123 · [Theo dõi]                        │
├──────────────────────────────────────────────────────────────┤
│ Lịch sử:                                                       │
│  19/11 21:05  Bạn đã đặt hàng                                  │
│  19/11 21:30  Bạn đã gửi minh chứng thanh toán                 │
│  19/11 22:10  Người bán xác nhận đã nhận tiền                  │
│  20/11 09:00  Người bán đã bàn giao cho GHN (GHN123)           │
├──────────────────────────────────────────────────────────────┤
│ [Tôi đã nhận hàng]                    [Liên hệ người bán]      │
└──────────────────────────────────────────────────────────────┘
```

Biến thể: `AwaitingPayment` hiển thị khối *Thông tin chuyển khoản* (ngân hàng, STK, chủ TK, số tiền, nội dung `PASSDO DH…`, đếm ngược hạn) + nút *Tải minh chứng* (chọn tệp ảnh, thay cho ô URL hiện tại) + *Hủy đơn*. `Delivered`: hai nút *Xác nhận hoàn tất* và *Yêu cầu trả hàng / Khiếu nại* + đếm ngược cửa sổ trả. `Disputed`: khung bằng chứng hai bên.

## 7. Wireframe text — Seller (trang `/orders/:id`, góc nhìn bán)

```text
┌──────────────────────────────────────────────────────────────┐
│ ← Đơn bán           DH482913          [Cần bạn xác nhận đơn]  │
├──────────────────────────────────────────────────────────────┤
│ ▶ VIỆC CẦN LÀM: Xác nhận hoặc từ chối trước 21:00 20/11 (còn 3 giờ) │
├──────────────────────────────────────────────────────────────┤
│ Người mua: Nguyễn A (★4.8 · 12 đơn · 0 khiếu nại)              │
│ [ảnh] Áo khoác Uniqlo  350.000đ · Phí ship 25.000đ · Chuyển khoản │
│ Thanh toán: Đã nhận tiền (xác nhận 19/11 22:10)                 │
│ Giao tới: … · Lấy hàng tại: …                                   │
├──────────────────────────────────────────────────────────────┤
│ Lịch sử: (cùng nguồn Timeline, nhãn góc nhìn người bán)         │
├──────────────────────────────────────────────────────────────┤
│ [Xác nhận đơn]   [Từ chối ▾ Lý do: Hết hàng | Đã bán nơi khác …] │
└──────────────────────────────────────────────────────────────┘
```

Biến thể: `AwaitingPayment + AwaitingConfirmation` hiển thị ảnh minh chứng phóng to + cảnh báo "Chỉ xác nhận khi tiền đã vào tài khoản của bạn" + *Đã nhận tiền* / *Từ chối minh chứng*. `Shipping`: **không có** nút *Giao thành công* (BR-ORD-08), chỉ *Báo giao thất bại* (kèm bằng chứng). `Returned`: khối hoàn tiền (TK nhận, số tiền, nút *Tải minh chứng hoàn tiền*).

## 8. Trạng thái giao diện

| Màn hình | Loading | Empty | Error |
|---|---|---|---|
| Chi tiết đơn | Skeleton thẻ trạng thái + timeline | — (đơn luôn có ≥ 1 sự kiện) | 404: "Không tìm thấy đơn hàng." + về danh sách; 403: "Bạn không có quyền xem đơn này."; lỗi mạng: banner + nút *Thử lại* |
| Danh sách Đơn mua/Đơn bán | Skeleton hàng | "Bạn chưa có đơn mua nào. Khám phá sản phẩm →" / "Chưa có đơn bán. Đăng sản phẩm →" | Banner lỗi + *Thử lại*; giữ bộ lọc |
| Thực hiện action (nút) | Nút `disabled` + "Đang xử lý…"; chống bấm đôi (kèm Idempotency/row version) | — | 409 `ORDER_CONCURRENT_UPDATE`/`ORDER_INVALID_TRANSITION`: tự tải lại đơn và toast "Đơn hàng vừa được cập nhật. Đã tải lại."; 400: lỗi theo trường; 429: "Bạn thao tác quá nhanh." |
| Tải ảnh minh chứng/evidence | Thanh tiến trình, xem trước | — | `UPLOAD_TOO_LARGE`, `UPLOAD_INVALID_FILE` hiển thị dưới ô tải; giữ tệp đã chọn để thử lại |
| Chuông thông báo | Skeleton 3 dòng | "Chưa có thông báo." | "Không tải được thông báo." + *Thử lại*; vẫn dùng đếm chưa đọc đã cache |
| Timeline | Skeleton | "Chưa có hoạt động." (không xảy ra với đơn thật) | Ẩn khối, hiện "Không tải được lịch sử." + *Thử lại* |
