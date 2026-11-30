# 11 — Gap Analysis: Hiện trạng vs Đích

> **Cập nhật 2026-11-30:** hiện trạng trong file này mô tả code trước khi sửa (commit `524a868`). Xem hiện trạng mới nhất ở [18-implementation-status](18-implementation-status.md).

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | Khảo sát read-only code tại commit `524a868`; chi tiết file:dòng ở từng dòng bảng |

Mức độ: **Critical** = phá vỡ nguyên tắc thiết kế hoặc gây mất tiền/hàng/dữ liệu; **High** = thiếu chức năng lõi hoặc rủi ro vận hành lớn; **Medium** = suy giảm trải nghiệm/độ tin cậy; **Low** = dọn dẹp.

## 1. Đối chiếu G1–G8 của Spec v1.0

Spec v1.0 **không có trong repo** nên G1–G8 **chưa xác minh được** (OQ-01). Khi có Spec, điền bảng:

| G | Nội dung G (từ Spec) | Xác nhận/Bác bỏ | Map sang GAP |
|---|---|---|---|
| G1…G8 | Chưa xác minh — cần `docs/business/source/` | — | Dự kiến trùng một số GAP-01…GAP-08 dưới đây |

## 2. Gap Analysis

| ID | Mức | Hiện trạng (bằng chứng) | Đích | Rule | Phase | File liên quan |
|---|---|---|---|---|---|---|
| GAP-01 | **Critical** | Seller được `confirm-delivered`: handler cho phép `isSeller`; FE hiện nút *Giao thành công* cho Seller | Chỉ Buyer/Admin/Carrier (T15–T17); Seller 403 | BR-ORD-08, BR-SHP-02 | P0 | `OrderActionCommands.cs:320-325`; `OrderDetailPage.tsx:430-433` |
| GAP-02 | **Critical** | Guard `confirm-payment` dùng `&&` (`Status != AwaitingPayment && PaymentStatus != AwaitingConfirmation`) ⇒ xác nhận được khi Buyer chưa gửi minh chứng; không kiểm `PaymentMethod`/proof; không có test | Guard theo BR-PAY-04 + test | BR-PAY-04 | P0 | `OrderActionCommands.cs:124`; [04](04-payment-refund.md) §5 |
| GAP-03 | **High** | `Product → Sold` ngay ở `Delivered`; unique index và `ActiveProcessing` chỉ 5 trạng thái đầu nên `Delivered/…` không giữ chỗ; test hiện tại khẳng định hành vi sai | `Sold` ở `Completed`; index/`ActiveProcessing` mở rộng | BR-PRD-04, BR-PRD-07 | P1 | `OrderActionCommands.cs:351-355`; `OrderDto.cs:150-160`; `20260729092731_RenameOrderStatuses.cs`; `ProductOrderReservationTests.cs:395` |
| GAP-04 | **Critical** | Không có concurrency token; `RestoreStock` cộng `Quantity += qty` không khoá ⇒ hai request song song (huỷ + từ chối) có thể cộng 2 lần; request ghi sau thắng | `RowVersion` + retry + 409 | BR-ORD-06, BR-PRD-05 | P0 | `OrderConfiguration.cs` (không có `IsRowVersion`); `OrderActionCommands.cs:451-461,545-567` |
| GAP-05 | High | Không có state machine: mỗi handler tự `if` và `ChangeStatus`; `OrderStatusTransitions` chỉ có `IsTerminal/IsActive/...` | `OrderStateMachine` + bảng T01–T33 | BR-ORD-01 | P0 | `OrderActionCommands.cs:493-498`; `OrderStatusTransitions.cs:5-25` |
| GAP-06 | **Critical** | Không có job/timeout: đơn bỏ hoang giữ sản phẩm `Reserved` mãi; `Delivered` không tự hoàn tất | `OrderPolicy` + job idempotent | BR-TMO-01…07 | P2 | `Program.cs:95-121` (không `AddHostedService`); [08](08-timeouts-policy-config.md) |
| GAP-07 | High | `PaymentStatus.Refunded`, `OrderStatus.Returned/Refunded` có trong enum nhưng **không code nào set**; không có `RefundPending`, không theo dõi hoàn tiền khi huỷ/từ chối/giao thất bại | `RefundPending`, PE05–PE07 | BR-PAY-07, BR-PAY-08 | P1 | `PaymentStatus.cs`; grep chỉ gặp `OrderStatusTransitions.cs:10-11` |
| GAP-08 | High | Không có trả hàng/khiếu nại: thiếu 3 trạng thái, entity, endpoint, UI; `docs/issues/PASSDO-18` chưa làm | T21–T33 | BR-RET-*, BR-DSP-* | P4 | `OrderStatus.cs`; [06](06-return-dispute.md) |
| GAP-09 | High | Minh chứng thanh toán là **chuỗi URL tuỳ ý** ≤ 500 ký tự, FE ô nhập URL; không có endpoint upload minh chứng | Attachment tải lên + kiểm tra | BR-PAY-03, BR-SEC-03 | P1 | `OrderActionCommands.cs:55-58,142-161`; `OrderDetailPage.tsx:358-366`; `OrdersController.cs:80-85` |
| GAP-10 | Medium | Thiếu thông báo (Buyer gửi minh chứng → Seller không biết; tiền xác nhận → Buyer không biết); giao thất bại dùng loại `OrderCancelled`; `OrderShipping` không dùng; thông báo lưu ở lần `SaveChanges` thứ hai, không dedup/outbox | Ma trận N01–N33, outbox, dedup | BR-NTF-01…07, BR-PAY-10 | P2 | `OrderActionCommands.cs:120-161,434-438,461-467`; `NotificationTypes.cs`; `NotificationService.cs:40-41` |
| GAP-11 | High | Không có đường thoát từ `Preparing`/`ReadyForShipment` (không ai huỷ được); Seller/Buyer kẹt nếu hết hàng/không liên lạc được | T12, T14 (Seller/Admin/System) | BR-ORD-11 | P1/P2 | `OrderActionCommands.cs:205-224` (cancel chỉ Buyer, chỉ 2 trạng thái đầu) |
| GAP-12 | Medium | `DeliveryFailed` terminal, Seller tự khai thất bại không cần bằng chứng, Buyer không có đường phản đối | Bằng chứng bắt buộc; đường xử lý Admin (OQ-09) | BR-SHP-03 | P3/P4 | `OrderActionCommands.cs:421-438` |
| GAP-13 | Medium | `Quantity` do client gửi, cho phép > 1 đến hết tồn kho; trừ `Quantity` và `Reserved` dù còn hàng | `Quantity = 1` | BR-PRD-01 | P1 | `CreateOrderCommand.cs:30,86,249-250` |
| GAP-14 | Medium | `OrderCode` ngẫu nhiên 1–999999, kiểm tra tồn tại trước khi chèn (đua → 500) | Sinh an toàn song song | BR-ORD-13 | P1 | `OrderHelpers.cs:146-150`; `CreateOrderCommand.cs:157-161` |
| GAP-15 | Medium | Admin thao tác thay Seller/Buyer không cần lý do, không audit | Lý do bắt buộc + `AuditLog` | BR-ORD-12, BR-SEC-04, BR-SEC-09 | P5 | `OrderActionCommands.cs:569-585` |
| GAP-16 | Medium | History thiếu mã transition/lý do/actor `System`; tạo đơn không có `Idempotency-Key` (bấm đúp tạo hai đơn bị chặn gián tiếp bởi index một-đơn-active nhưng trả lỗi thay vì kết quả cũ) | History mở rộng; `Idempotency-Key` | BR-ORD-05, BR-ORD-07 | P0/P1 | `OrderStatusHistory.cs`; `CreateOrderCommand.cs:126-135` |
| GAP-17 | Medium | FE: một bộ nhãn cho cả hai phía, thiếu 3 trạng thái và `RefundPending`; timeline chỉ liệt kê history; không có "việc cần làm tiếp theo", hạn chót, đếm ngược; một ô ghi chú chung cho mọi hành động | Nhãn theo góc nhìn, Timeline, next action | BR-NTF-06 | P2 | `orderStatus.ts:11-23,70-75`; `OrderDetailPage.tsx:295-312,329+` |
| GAP-18 | Medium | Không rate limit (API và nginx); `appsettings.json` chứa `Jwt:Key` mẫu và chuỗi kết nối cục bộ; `client_secret_*.json` nằm trong thư mục làm việc (đã `.gitignore`); `/swagger/` được nginx proxy | Rate limit; fail-fast secret; header bảo mật | BR-SEC-02, BR-SEC-06, BR-SEC-14 | P0 (secret)/P6 | `Program.cs`; `appsettings.json:3,6`; `frontend/nginx.conf`; `.gitignore:34` |
| GAP-19 | Medium | Không snapshot nội dung tin (mô tả, tình trạng, ảnh) vào đơn; Seller sửa tin sau khi có đơn không bị chặn (chỉ chặn đổi giá) ⇒ mất bằng chứng khiếu nại | Snapshot khi tạo đơn | BR-PRD-09 | P4 | `CreateOrderCommand.cs:205-213`; `UpdateProductCommand.cs:79-87` |
| GAP-20 | Medium | Chưa có review/uy tín | BR-TRU-* | BR-TRU-* | P6 | `PassDo.Domain/Entities/*`; `docs/issues/PASSDO-13/14` |
| GAP-21 | Medium | Upload: chỉ kiểm `Content-Type` do client khai; lưu phần mở rộng do client đặt; `/uploads` cùng origin với web, tệp `.html/.svg` có thể chạy script (XSS lưu trữ); tệp nào cũng công khai | Magic bytes, đặt lại phần mở rộng, tách origin/`nosniff`, lưu riêng + kiểm quyền cho minh chứng | BR-SEC-03, BR-SEC-12, BR-SEC-13 | P1 (đơn) / P6 | `UploadProductImageCommand.cs:22-38`; `LocalFileStorageService.cs:36-37`; `Program.cs:105-109`; `frontend/nginx.conf` |
| GAP-22 | Medium | Seller thấy SĐT/địa chỉ đầy đủ của Buyer ngay khi tạo đơn, kể cả khi chưa thanh toán/xác nhận | Lộ dần theo trạng thái | BR-SEC-08 | P6 | `OrderMapper.cs:114-148` |
| GAP-23 | Medium | Hand-over bắt buộc tên và SĐT người giao dù đi qua hãng; mã vận đơn tuỳ chọn; không có `SelfDelivery`/provider | Theo BR-SHP-01 | BR-SHP-01, BR-SHP-06 | P3 | `OrderActionCommands.cs:60-86` |
| GAP-24 | Medium | Test: một unit test khẳng định `Sold` ở `Delivered`; không có test cho guard `confirm-payment` và quyền xác nhận Delivered | Cập nhật/ bổ sung theo [13](13-test-scenarios.md) | — | P0 | `ProductOrderReservationTests.cs:395`; (grep `backend/tests/**/*.cs` không thấy `ConfirmPaymentCommand`) |
| GAP-25 | Low | Docs cũ lỗi thời (xem §3) | Cập nhật | — | P0 | `docs/COMMERCE_HANDOVER.md`, `docs/issues/passdo-current-status.md` |

## 3. Khuyến nghị sửa docs cũ (không sửa trong đợt này)

| Tài liệu | Nội dung lỗi thời | Khuyến nghị |
|---|---|---|
| `docs/COMMERCE_HANDOVER.md` | Chuỗi trạng thái dùng tên cũ `AwaitingPreparation`, `AwaitingHandover`; cuối chuỗi là `Delivered` (không có `Completed`); ghi "Full return/refund workflow UI" là gap | Trỏ sang [03](03-order-lifecycle-state-machine.md); cập nhật tên; bỏ `Delivered` là cuối chuỗi |
| `docs/issues/passdo-current-status.md` (audit 2026-07-29) | Ghi PASSDO-04 "⬜ Chưa đạt roadmap … thiếu `Completed`/`Disputed`" trong khi `Completed` đã có (`OrderStatus.cs:15`) và migration `RenameOrderStatuses` đã chạy; bảng migration dừng ở `20260729074415` | Cập nhật trạng thái PASSDO-04, thêm `20260729061211`, `20260729092731`, và các migration sau |
| `docs/superpowers/specs/2026-07-29-order-status-design.md` | "Auto-complete deferred"; mô hình `IsTerminal` coi `Returned/Refunded` terminal | Đánh dấu được thay thế bởi [03](03-order-lifecycle-state-machine.md) và [08](08-timeouts-policy-config.md) (ADR-10) |
| `docs/issues/PASSDO-13/14/18/19/20/21` | Kế hoạch độc lập, chưa gắn nguyên tắc mới | Liên kết với backlog [12](12-redesign-blueprint.md) §6 (PASSDO-33…37 mở rộng các issue này) |
| `README.md` | Chưa nhắc `docs/business/` | Thêm liên kết khi duyệt tài liệu |

## 4. Phát hiện bổ sung (lỗ hổng nghiệp vụ mới, ngoài danh sách có sẵn)

1. **Mất bằng chứng khiếu nại** (GAP-19): tin đăng sửa được khi đơn đang chạy.
2. **Xác nhận tiền không bằng chứng** (GAP-02) — lỗi guard nhỏ nhưng phá vỡ toàn bộ cơ chế P2P.
3. **Seller kẹt đơn** (GAP-11): không đường thoát sau khi xác nhận.
4. **XSS lưu trữ qua upload** (GAP-21): ảnh sản phẩm hợp lệ thành vector tấn công vào mọi người xem.
5. **Thông báo "nửa vời"** (GAP-10): trạng thái đổi mà người dùng nhận 500; Seller không được báo khi có minh chứng (đơn chờ vô thời hạn).
6. **Tập "đơn active" không nhất quán** (GAP-03): `ActiveProcessing` (kiểm tra xoá/sửa/mua) bỏ qua `Delivered…`, trong khi sản phẩm đã `Sold`; sau khi đổi sang `Sold` ở `Completed`, bắt buộc mở rộng.

## 5. Tóm tắt mức độ

| Mức | Số lượng | GAP |
|---|---|---|
| Critical | 4 | 01, 02, 04, 06 |
| High | 6 | 03, 05, 07, 08, 09, 11 |
| Medium | 14 | 10, 12–24 (trừ ghi chú) |
| Low | 1 | 25 |
