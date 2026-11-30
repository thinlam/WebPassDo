# 15 — Danh mục Business Rules (BR Catalog)

> **Cập nhật 2026-11-30:** hiện trạng trong file này mô tả code trước khi sửa (commit `524a868`). Xem hiện trạng mới nhất ở [18-implementation-status](18-implementation-status.md).

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | Toàn bộ [01](01-overview-actors-glossary.md)–[12](12-redesign-blueprint.md); code tại commit `524a868` |

Đây là **nơi định nghĩa duy nhất** của từng rule; các file khác chỉ nhắc ID. ID là ID tạm (Spec v1.0 chưa có trong repo — OQ-01); khi có Spec, giữ ID của Spec và remap ID tạm, không đổi ngược.

Chú giải: **Hiện trạng** `✓` = code đã đúng, `✗` = vi phạm/thiếu, `≈` = đúng một phần; `—` = chưa tồn tại. **Phase** theo [12](12-redesign-blueprint.md) §4. Test case ở [13](13-test-scenarios.md).

## PRD — Sản phẩm

| ID | Rule | Hiện trạng | Đích / Phase |
|---|---|---|---|
| BR-PRD-01 | Mỗi sản phẩm đơn chiếc, `Quantity = 1`; đơn có số lượng khác 1 bị từ chối. | ✗ `CreateOrderCommand.cs:30,86` | [Đích] P1 |
| BR-PRD-02 | Chỉ sản phẩm `Active` được đặt mua. | ✓ `:81-84` | giữ |
| BR-PRD-03 | Sản phẩm → `Reserved` khi tạo đơn, cùng transaction. | ✓ `:249-250` | giữ |
| BR-PRD-04 | Sản phẩm → `Sold` chỉ khi đơn `Completed`. | ✗ `OrderActionCommands.cs:351-355` | [Đích] P1 |
| BR-PRD-05 | Đơn `Cancelled/DeliveryFailed` ⇒ sản phẩm → `Active`, idempotent, không cộng dồn tồn. | ≈ có nhưng không an toàn đồng thời `:545-567` | [Đích] P0 |
| BR-PRD-06 | Đơn `Refunded` do trả hàng/khiếu nại ⇒ sản phẩm → `Hidden`. | — | [Đích] P4 |
| BR-PRD-07 | Tối đa một đơn active/sản phẩm; tập active gồm cả `Delivered…Disputed`. | ≈ index 5 trạng thái đầu | [Đích] P1 |
| BR-PRD-08 | Có đơn active thì không xoá sản phẩm, không đổi giá. | ✓ `DeleteProductCommand.cs:52-62`, `UpdateProductCommand.cs:79-87` (tập active theo BR-PRD-07) | giữ, P1 |
| BR-PRD-09 | Snapshot nội dung tin (mô tả, tình trạng, ảnh, giá) vào đơn khi tạo. | ✗ chỉ tên/ảnh chính/giá `:205-213` | [Đích] P4 |
| BR-PRD-10 | Tin `Hidden/Draft/Rejected/PendingReview` không hiển thị và không đặt được. | ✓ `ProductStatusTransitions.cs:10-11` | giữ |

## ORD — Đơn hàng

| ID | Rule | Hiện trạng | Đích / Phase |
|---|---|---|---|
| BR-ORD-01 | Mọi chuyển trạng thái qua một `OrderStateMachine`; ngoài bảng → 409. | ✗ `OrderActionCommands.cs:493-498` | [Đích] P0 |
| BR-ORD-02 | Server tính giá, phí, tổng; client không gửi tiền. | ✓ `CreateOrderCommand.cs:140-147` | giữ |
| BR-ORD-03 | Không mua sản phẩm của chính mình. | ✓ `:76-79` | giữ |
| BR-ORD-04 | Snapshot địa chỉ giao/lấy hàng và tài khoản ngân hàng vào đơn. | ✓ `:186-202` | giữ |
| BR-ORD-05 | Mỗi transition ghi history append-only (mã transition, hành động, actor, lý do, thứ tự) cùng transaction. | ≈ thiếu mã/lý do/actor System `OrderStatusHistory.cs` | [Đích] P0 |
| BR-ORD-06 | `RowVersion`; xung đột → retry một lần rồi 409 `ORDER_CONCURRENT_UPDATE`. | ✗ | [Đích] P0 |
| BR-ORD-07 | Idempotency: `Idempotency-Key` khi tạo đơn; action lặp ở trạng thái đích ⇒ 200 không lặp side effect. | ≈ chỉ `complete` `:390-393` | [Đích] P0/P1 |
| BR-ORD-08 | Seller **không** xác nhận `Delivered`. | ✗ `:320-325` | [Đích] P0 |
| BR-ORD-09 | Buyer chỉ huỷ ở `AwaitingPayment` (chưa gửi minh chứng) và `PendingSellerConfirmation`. | ≈ `:209-212`, chưa chặn khi đã gửi minh chứng | [Đích] P1 |
| BR-ORD-10 | Seller từ chối bằng `reasonCode` enum (+ note nếu `Other`). | ✓ `:37-48` | giữ |
| BR-ORD-11 | Sau khi xác nhận, chỉ Seller/Admin/System huỷ (kèm lý do), tính vào chỉ số huỷ của Seller. | ✗ không có đường huỷ | [Đích] P1 |
| BR-ORD-12 | Admin thao tác thay mặt phải có lý do và được audit. | ✗ `:569-585` | [Đích] P5 |
| BR-ORD-13 | `OrderCode` duy nhất, sinh an toàn song song. | ≈ ngẫu nhiên 10⁶, kiểm tra-rồi-chèn `OrderHelpers.cs:146-150` | [Đích] P1 |
| BR-ORD-14 | Terminal: `Completed, Cancelled, DeliveryFailed, Refunded`; `Returned` không terminal. | ✗ `OrderStatusTransitions.cs:7-12` | [Đích] P0 |
| BR-ORD-15 | Khi `Completed`, mở đánh giá cho cả hai bên. | — | [Đích] P6 |

## PAY — Thanh toán & Hoàn tiền

| ID | Rule | Hiện trạng | Đích / Phase |
|---|---|---|---|
| BR-PAY-01 | Bank transfer ⇒ `AwaitingPayment`+`Unpaid`; COD ⇒ `PendingSellerConfirmation`+`Unpaid`. | ✓ `CreateOrderCommand.cs:149-155` | giữ |
| BR-PAY-02 | Nội dung chuyển khoản `PASSDO {OrderCode}`. | ✓ `:220-222` | giữ |
| BR-PAY-03 | Minh chứng là tệp ảnh do Buyer tải lên PassDo, không phải URL tự do. | ✗ `OrderActionCommands.cs:55-58` | [Đích] P1 |
| BR-PAY-04 | `confirm-payment` chỉ khi `AwaitingPayment` + `BankTransfer` + `AwaitingConfirmation` + có minh chứng. | ✗ `:124` | [Đích] P0 |
| BR-PAY-05 | COD: `Paid` khi `Delivered`, do Buyer/Admin/Carrier xác nhận, không do Seller. | ≈ `:340-349` | [Đích] P1 |
| BR-PAY-06 | `Payment.Amount = GrandTotal`, bất biến. | ✓ `:215-219` | giữ |
| BR-PAY-07 | Huỷ/từ chối/giao thất bại/trả hàng với tiền đã nhận ⇒ `RefundPending`. | ✗ | [Đích] P1 |
| BR-PAY-08 | Hoàn tiền: Seller chuyển lại + minh chứng; Buyer xác nhận hoặc tự xác nhận sau hạn; quá hạn Seller ⇒ leo thang Admin. | — | [Đích] P1/P4 |
| BR-PAY-09 | PassDo không giữ tiền (không escrow). | ✓ (mô hình hiện tại) | giữ (ADR-02) |
| BR-PAY-10 | Seller được báo khi có minh chứng; Buyer được báo khi tiền xác nhận/minh chứng bị từ chối. | ✗ `:120-161` | [Đích] P2 |
| BR-PAY-11 | Seller từ chối minh chứng tối đa `ProofMaxAttempts` lần. | — | [Đích] P1 |

## SHP — Vận chuyển

| ID | Rule | Hiện trạng | Đích / Phase |
|---|---|---|---|
| BR-SHP-01 | Hand-over ở `ReadyForShipment`; `deliveryCompany` bắt buộc; mã vận đơn bắt buộc trừ `SelfDelivery`; tên/SĐT người giao chỉ bắt buộc với `SelfDelivery`. | ≈ `:60-86` | [Đích] P3 |
| BR-SHP-02 | `Delivered` do Buyer, Admin (kèm lý do) hoặc Carrier; Seller bị cấm. | ✗ `:320-325` | [Đích] P0 |
| BR-SHP-03 | Giao thất bại có lý do + bằng chứng; sản phẩm → `Active`; hoàn tiền theo BR-PAY-07. | ≈ `:421-438` | [Đích] P3 |
| BR-SHP-04 | Phí và ETA do server tính theo cấu hình `Shipping`. | ✓ `CreateOrderCommand.cs:142-147` | giữ |
| BR-SHP-05 | Hành trình ghi `ShipmentEvent` append-only, hiển thị trong timeline. | — | [Đích] P3 |
| BR-SHP-06 | Dữ liệu vận chuyển đi qua `IShippingProvider`; mặc định `Manual`. | — | [Đích] P3/P5 |
| BR-SHP-07 | Không có role/tài khoản Shipper nội bộ. | ✓ `Roles.cs` | giữ |
| BR-SHP-08 | Đơn `Shipping` quá hạn dự kiến + grace ⇒ nhắc, không tự đổi trạng thái. | — | [Đích] P2 |
| BR-SHP-09 | Sau hand-over Seller không sửa địa chỉ/phương thức giao; sửa mã vận đơn chỉ Admin (ghi history). | — | [Đích] P3 |

## RET — Trả hàng

| ID | Rule | Hiện trạng | Đích / Phase |
|---|---|---|---|
| BR-RET-01 | Yêu cầu trả/khiếu nại chỉ khi `Delivered` trong `ReturnWindowDays`. | — | [Đích] P4 |
| BR-RET-02 | Yêu cầu trả có lý do enum, ghi chú, ≥ `ReturnEvidenceMin` bằng chứng, tài khoản nhận hoàn. | — | [Đích] P4 |
| BR-RET-03 | Seller phản hồi trong `SellerReturnResponseHours`: chấp nhận → `Returning`; từ chối/quá hạn → `Disputed`. | — | [Đích] P4 |
| BR-RET-04 | Buyer gửi trả trong `ReturnShipDeadlineDays` và nhập mã vận đơn; quá hạn → `Completed` không hoàn tiền. | — | [Đích] P4 |
| BR-RET-05 | Phí vận chuyển trả hàng do Seller chịu khi lỗi hàng; tiền hoàn mặc định = `Payment.Amount` (OQ-04). | — | [Đích] P4 |
| BR-RET-06 | Seller xác nhận nhận hàng trả ⇒ `Returned` + `RefundPending`. | — | [Đích] P4 |
| BR-RET-07 | Mỗi đơn một `ReturnRequest`; Buyer rút một lần, không mở lại; sau rút có thời gian ân hạn trước khi tự hoàn tất. | — | [Đích] P4 |
| BR-RET-08 | Đơn đang `ReturnRequested/Returning/Disputed` không bị tự hoàn tất; sản phẩm giữ `Reserved`. | — | [Đích] P4 |
| BR-RET-09 | Seller báo hàng trả có vấn đề phải kèm bằng chứng; Seller im lặng quá hạn xác nhận ⇒ mở Dispute. | — | [Đích] P4 |

## DSP — Khiếu nại

| ID | Rule | Hiện trạng | Đích / Phase |
|---|---|---|---|
| BR-DSP-01 | Dispute mở bởi Buyer (T22), Seller (T24, T28), System (T25, T28); tối đa một Dispute mở/đơn. | — | [Đích] P4 |
| BR-DSP-02 | Evidence: ảnh/video/văn bản/mã vận đơn, giới hạn số lượng/dung lượng, append-only. | — | [Đích] P4 |
| BR-DSP-03 | Chỉ Admin phán quyết: `SellerWins`→`Completed`; `ReturnAndRefund`→`Returning`; `RefundOnly`→`Refunded`; không hoàn một phần. | — | [Đích] P4/P5 |
| BR-DSP-04 | SLA phản hồi và phán quyết; quá hạn nhắc/leo thang. | — | [Đích] P4/P5 |
| BR-DSP-05 | Phán quyết có `resolutionNote` và audit. | — | [Đích] P5 |
| BR-DSP-06 | Evidence bất biến; Admin chỉ ẩn khi vi phạm, có audit. | — | [Đích] P4 |

## NTF — Thông báo & Timeline

| ID | Rule | Hiện trạng | Đích / Phase |
|---|---|---|---|
| BR-NTF-01 | Mỗi transition/payment event phát đúng các thông báo theo ma trận N01–N33. | ≈ 10 loại, thiếu nhiều | [Đích] P2 |
| BR-NTF-02 | Nội dung theo 5W (Who/What/Which/When/Action) + deep link. | ≈ có link, thiếu hạn/hành động | [Đích] P2 |
| BR-NTF-03 | Dedup theo `(UserId, DedupKey)`. | ✗ | [Đích] P2 |
| BR-NTF-04 | Outbox: thông báo ghi cùng transaction; lỗi gửi realtime không ảnh hưởng action. | ✗ `NotificationService.cs:40-41` | [Đích] P2 |
| BR-NTF-05 | Không thông báo cho chính actor, trừ nhắc/job. | ✓ (một phần) `:358-380` | [Đích] P2 |
| BR-NTF-06 | Timeline hiển thị cho cả hai bên, nhãn theo góc nhìn. | ≈ danh sách phẳng `OrderDetailPage.tsx:295-312` | [Đích] P2 |
| BR-NTF-07 | Nhắc trước hạn cho bên phải hành động. | — | [Đích] P2/P4 |

## TMO — Hạn chót & Job

| ID | Rule | Hiện trạng | Đích / Phase |
|---|---|---|---|
| BR-TMO-01 | Mọi hạn là key `OrderPolicy:*`, hạn từng đơn lưu cột `*DueAt` lúc phát sinh. | — | [Đích] P2 |
| BR-TMO-02 | Job idempotent: nạp lại, kiểm tra lại điều kiện, áp qua state machine; chạy lại không đổi kết quả. | — | [Đích] P2 |
| BR-TMO-03 | Job ghi history với `ActorType = System` và mã lý do. | — | [Đích] P2 |
| BR-TMO-04 | Chạy theo lô, có khoá toàn cục theo tên job khi nhiều instance. | — | [Đích] P2 |
| BR-TMO-05 | Biên an toàn: chỉ huỷ khi quá hạn ≥ `JobSafetyMarginMinutes`; xung đột `RowVersion` để lượt sau. | — | [Đích] P2 |
| BR-TMO-06 | Công tắc `JobsEnabled`; bật lại xử lý bù theo lô. | — | [Đích] P2 |
| BR-TMO-07 | Sau thời gian ngừng dài, lùi hạn tự huỷ bằng đúng thời gian ngừng. | — | [Đích] P2 |

## TRU — Uy tín

| ID | Rule | Hiện trạng | Đích / Phase |
|---|---|---|---|
| BR-TRU-01 | Chỉ đánh giá đơn `Completed`; mỗi bên một đánh giá/đơn; trong `ReviewWindowDays`. | — | [Đích] P6 |
| BR-TRU-02 | Double-blind: ẩn cho đến khi cả hai gửi hoặc hết hạn. | — | [Đích] P6 |
| BR-TRU-03 | Sửa trong `ReviewEditHours`; Admin chỉ ẩn, không xoá. | — | [Đích] P6 |
| BR-TRU-04 | Chỉ số uy tín tính từ dữ liệu đơn và review đã đăng, cập nhật theo sự kiện. | — | [Đích] P6 |
| BR-TRU-05 | Chỉ hiển thị điểm khi ≥ `ReputationMinOrders` đơn. | — | [Đích] P6 |
| BR-TRU-06 | Đơn từng khiếu nại (bên bị khiếu nại thua) gắn nhãn, tính vào tỷ lệ khiếu nại thua. | — | [Đích] P6 |
| BR-TRU-07 | Chống thao túng: cấm tự đánh giá, giới hạn cặp lặp, bỏ đơn giá trị thấp, gắn cờ tài khoản nghi vấn, báo cáo review. | — | [Đích] P6 |
| BR-TRU-08 | Review có rating 1–5, tags cố định, comment ≤ 1000, bắt buộc comment khi ≤ 2 sao. | — | [Đích] P6 |

## SEC — Bảo mật & Toàn vẹn

| ID | Rule | Hiện trạng | Đích / Phase |
|---|---|---|---|
| BR-SEC-01 | Phân quyền theo đối tượng; người ngoài đọc đơn ⇒ 404, thao tác ⇒ 403. | ≈ đủ quyền nhưng trả 403 `GetOrderByIdQuery.cs:47-50` | [Đích] P6 |
| BR-SEC-02 | Rate limit auth, tạo đơn, upload, action đơn, chat. | ✗ `Program.cs` | [Đích] P6 |
| BR-SEC-03 | Upload: allowlist MIME + magic bytes, đặt lại phần mở rộng, giới hạn dung lượng/số lượng, tên GUID. | ✗ `UploadProductImageCommand.cs:22-38`, `LocalFileStorageService.cs:36-37` | [Đích] P1 |
| BR-SEC-04 | `AuditLog` append-only cho transition, hành động Admin, đổi cấu hình. | ✗ | [Đích] P5 |
| BR-SEC-05 | Một transition = một transaction (đơn, history, sản phẩm, payment, outbox, audit). | ✗ `NotificationService.cs:40-41` | [Đích] P0/P2 |
| BR-SEC-06 | Không commit bí mật; production fail-fast nếu `Jwt:Key` là giá trị mẫu. | ✗ `appsettings.json:3,6` | [Đích] P0 |
| BR-SEC-07 | Che số tài khoản với người không tham gia đơn. | ✓ `OrderMapper.MaskAccountNumber` | giữ |
| BR-SEC-08 | Lộ dần SĐT/địa chỉ theo trạng thái đơn. | ✗ `OrderMapper.cs:114-148` | [Đích] P6 |
| BR-SEC-09 | Endpoint Admin dùng policy riêng; thao tác thay mặt cần lý do. | ✗ | [Đích] P5 |
| BR-SEC-10 | Tiền dùng `decimal(18,2)`, chỉ server tính. | ✓ `OrderConfiguration.cs:15-18` | giữ |
| BR-SEC-11 | Xoá mềm cho dữ liệu giao dịch; không xoá cứng Order/History/Payment/Evidence/Audit. | ✓ `OrderConfiguration.cs:69` | giữ |
| BR-SEC-12 | Tệp thuộc đơn lưu riêng tư, tải qua API có kiểm quyền. | ✗ | [Đích] P1 |
| BR-SEC-13 | Phục vụ `/uploads` công khai với `nosniff`, chặn phần mở rộng ngoài allowlist. | ✗ `Program.cs:105-109` | [Đích] P1 |
| BR-SEC-14 | Header bảo mật; không lộ Swagger ở production. | ✗ `frontend/nginx.conf` | [Đích] P6 |
