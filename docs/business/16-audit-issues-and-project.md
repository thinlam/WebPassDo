# 16 — Đánh giá Dự án & Issues theo chuẩn Business

> **Cập nhật 2026-11-30:** hiện trạng trong file này mô tả code trước khi sửa (commit `524a868`). Xem hiện trạng mới nhất ở [18-implementation-status](18-implementation-status.md).

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | Chuẩn: [03](03-order-lifecycle-state-machine.md)–[10](10-security-data-integrity.md), [15](15-business-rules-catalog.md). Đối tượng: code `main@524a868`; `docs/issues/PASSDO-01…21`, `docs/issues/README.md`, `docs/issues/passdo-current-status.md`, `docs/superpowers/specs/*`. `PassDo-Roadmap-Tracker.xlsx` **chưa đọc** (không mở được bằng công cụ hiện có). Hướng sửa: [17](17-correction-plan.md) |

Chuẩn "business" ở đây là bộ BR-ID ở file 15 (ID tạm, chưa đối chiếu Spec v1.0 — OQ-01). Kết luận có thể đổi khi có Spec.

Chú giải: ✅ đúng nghiệp vụ · 🟡 đúng một phần, cần chỉnh · 🔴 mâu thuẫn với business · ⬜ chưa làm, hướng đi đúng · ⬜🟡 chưa làm, cần viết lại trước khi làm.

## 1. Kết luận tổng quát

1. **Dự án đúng hướng ở phần khung** (role, đặt đơn, xác nhận/từ chối, bàn giao, snapshot, tính tiền server) nhưng **chưa đúng chuẩn business ở các điểm quyết định tiền và hàng**: Seller xác nhận được `Delivered`, guard thanh toán sai, `Sold` quá sớm, không đồng thời, không timeout, không hoàn tiền (GAP-01…07).
2. **Trong 96 rule**: 18 đạt (19%), 13 đạt một phần, 26 vi phạm hoặc thiếu hụt, 39 chưa tồn tại (toàn bộ trả hàng, khiếu nại, timeout, uy tín).

| Domain | Đạt | Một phần | Vi phạm | Chưa có | Tổng |
|---|---|---|---|---|---|
| PRD Sản phẩm | 4 | 2 | 3 | 1 | 10 |
| ORD Đơn hàng | 4 | 4 | 6 | 1 | 15 |
| PAY Thanh toán | 4 | 1 | 4 | 2 | 11 |
| SHP Vận chuyển | 2 | 2 | 1 | 4 | 9 |
| RET Trả hàng | 0 | 0 | 0 | 9 | 9 |
| DSP Khiếu nại | 0 | 0 | 0 | 6 | 6 |
| NTF Thông báo | 1 | 3 | 2 | 1 | 7 |
| TMO Hạn chót | 0 | 0 | 0 | 7 | 7 |
| TRU Uy tín | 0 | 0 | 0 | 8 | 8 |
| SEC Bảo mật | 3 | 1 | 10 | 0 | 14 |
| **Tổng** | **18** | **13** | **26** | **39** | **96** |

3. **Các issue đã đánh dấu "Done" nhưng trái business** (phải mở lại): PASSDO-03 (Sold), PASSDO-04 (state machine, `Returned`), PASSDO-07 (actor Delivered), PASSDO-20 (upload).
4. **Các issue chưa làm nhưng thiết kế sai so với business** (phải viết lại trước khi làm): PASSDO-18, PASSDO-21, và một mục của PASSDO-10.
5. **Chất lượng theo dõi:** `docs/issues/README.md` và `passdo-current-status.md` mâu thuẫn với chính file issue (xem §4).

## 2. Đánh giá từng issue

| Issue | Trạng thái ghi trong issue | Kết luận | Lý do chính (BR) | Hành động ([17](17-correction-plan.md)) |
|---|---|---|---|---|
| PASSDO-01 Audit | Done | 🟡 | Nội dung lỗi thời (trước migration `RenameOrderStatuses`, ghi PASSDO-04 "chưa đạt") | Thay bằng [11](11-gap-analysis-current-vs-target.md) |
| PASSDO-02 Roles | Done | ✅ | Khớp BR-ORD-03, BR-SHP-07. Chỉ lệch: ghi "`EnsureSeller`" nhưng code là `EnsureSellerOrAdmin` (Admin thao tác thay không lý do, BR-ORD-12) | Giữ; thêm ghi chú BR-ORD-12 |
| PASSDO-03 Product status | Done | 🔴 | Checklist "Giao dịch xong → `Sold`" đúng, nhưng code `Sold` ở `Delivered` (BR-PRD-04); unique index bỏ `Delivered…` (BR-PRD-07); `Quantity` > 1 (BR-PRD-01) | Mở lại → PASSDO-25 |
| PASSDO-04 Order status | Done (core) | 🔴 | "State machine tập trung" thực tế chỉ là helper (BR-ORD-01); `Returned/Refunded` không handler; coi `Returned` terminal (BR-ORD-14); không `RowVersion` (BR-ORD-06); `Disputed` defer | Mở lại → PASSDO-22, 23 |
| PASSDO-05 DeliveryCompany | Done | 🟡 | Fix đúng. Nhưng validator buộc tên + SĐT người giao, không bắt mã vận đơn (BR-SHP-01); self-delivery đẩy sang PASSDO-21 | Chỉnh → PASSDO-32 |
| PASSDO-06 Seller confirm | Done | 🟡 | Enum lý do từ chối ✅ (BR-ORD-10). Thiếu: hoàn tiền khi từ chối đơn đã trả (BR-PAY-07), hạn xác nhận (BR-TMO), huỷ sau xác nhận (BR-ORD-11). Văn bản "Luồng hiện có" dùng tên cũ (`PendingConfirmation`, `Available`) | Chỉnh văn bản; → PASSDO-27, 28, 29 |
| PASSDO-07 Notifications | Done (core) | 🔴 | "OrderDelivered (cần verify actor)": đã verify — Seller có thể là actor (BR-ORD-08); thiếu thông báo minh chứng/tiền (BR-PAY-10); không outbox/dedup (BR-NTF-03/04); `OrderShipping` không dùng | Mở lại → PASSDO-30 |
| PASSDO-08 Auth | Chưa | ⬜ | Không xung đột business. Thiếu rate limit/lockout (BR-SEC-02) — rủi ro trực tiếp tới tài khoản giao dịch | Giữ; gắn BR-SEC-02 → PASSDO-37 |
| PASSDO-09 Địa chỉ VN | Done (core) | ✅ | Khớp BR-ORD-04. Việc còn lại (snapshot code, fallback) là cải tiến, không xung đột | Giữ |
| PASSDO-10 Chi tiết SP | Chưa | 🟡 | Mục "**Đánh dấu đã bán (manual)**" **mâu thuẫn** BR-PRD-04 (Sold chỉ do luồng đơn); "Available" là tên cũ; "Chặn xoá khi có đơn active" thực tế đã có (BR-PRD-08 ✓, cần mở rộng tập active) | Bỏ/đổi mục manual-sold; cập nhật |
| PASSDO-11 Tìm kiếm | Chưa | ⬜ | Không liên quan luồng giao dịch | Giữ, ưu tiên sau P2 |
| PASSDO-12 Dark mode | Done (core) | ✅ | Không xung đột. Cần thêm trạng thái UI theo [07](07-notification-timeline-ux.md) §8 | Giữ; bổ sung → PASSDO-31 |
| PASSDO-13 Reviews | Chưa | ⬜🟡 | Chỉ buyer đánh giá; business hai chiều, double-blind, cửa sổ, chống thao túng (BR-TRU-01…08) | Viết lại theo [09](09-trust-reputation.md) → PASSDO-36 |
| PASSDO-14 Uy tín | Chưa | ⬜ | Chỉ số khớp; thiếu tỷ lệ huỷ do Seller, khiếu nại thua, ngưỡng tối thiểu (BR-TRU-04/05) | Bổ sung → PASSDO-36 |
| PASSDO-15 Minh bạch SP | Chưa | ⬜ | Hợp lý; dữ liệu cần snapshot vào đơn (BR-PRD-09) để làm bằng chứng | Bổ sung snapshot → PASSDO-33 |
| PASSDO-16 Lịch sử giá | Chưa | ⬜ | Khớp BR-PRD-08 (khoá giá khi có đơn); giá đơn đã snapshot ✅ | Giữ |
| PASSDO-17 Ảnh/khuyết điểm | Chưa | ⬜ | Hợp lý; bắt buộc đi cùng BR-SEC-03 (upload an toàn) | Phụ thuộc PASSDO-26 |
| PASSDO-18 Khiếu nại | Chưa | ⬜🟡 | Vòng đời `Opened→Waiting…→UnderReview→Resolved/Rejected` khác business (Dispute `Open/UnderReview/Resolved` + `resolution`); thiếu Return, cửa sổ, hoàn tiền, SLA, evidence bất biến/riêng tư (BR-RET, BR-DSP, BR-SEC-12) | Viết lại theo [06](06-return-dispute.md) → PASSDO-33 |
| PASSDO-19 Admin | Chưa | ⬜ | Hướng đúng; thiếu hàng đợi khiếu nại/hoàn tiền/minh chứng quá SLA, Admin thay mặt phải có lý do (BR-ORD-12, BR-DSP-04) | Bổ sung → PASSDO-34 |
| PASSDO-20 Security/ops | Partial | 🔴 | Đánh dấu ✅ "kiểm tra loại file (content-type)" và "secret từ env" nhưng thực tế: chỉ tin header client, giữ đuôi do client đặt, `/uploads` cùng origin (GAP-21); `appsettings.json` có key mẫu và chuỗi kết nối cục bộ (BR-SEC-06) | Sửa checklist; → PASSDO-26, 37, 38 |
| PASSDO-21 Vận chuyển | Chưa | ⬜🟡 | **Thêm ~8 trạng thái OrderStatus** (Chờ VC lấy hàng, Đã nhận hàng, Chờ giao lại, Từ chối nhận, Đang hoàn, Thất lạc…) trái nguyên tắc enum cố định — phải là `ShipmentEvent`; **"hold payout/giải ngân"** giả định escrow trái BR-PAY-09; entity nặng (`ShippingOrder/Driver/DeliveryProof/WebhookLog`) | Viết lại theo [05](05-shipping-delivery.md) → PASSDO-32, 35 |

Ghi chú các điểm 🔴/🟡 của PASSDO-21 để giữ ý đúng: "Delivered ≠ Completed" ✅ (BR-SHP-02, T17), "webhook verify + chống trùng + không đi lùi" ✅ (BR-SHP-06, `ExternalEventId`), "không fake GPS" ✅, "tự giao" ✅ (BR-SHP-01 `SelfDelivery`), "khiếu nại pause complete" ✅ (BR-RET-08).

## 3. Đánh giá dự án (code) theo business

Chi tiết từng GAP: [11](11-gap-analysis-current-vs-target.md). Phần này gom theo nghiệp vụ người dùng thấy.

| Luồng | Kết luận | Chứng cứ chính |
|---|---|---|
| Đăng sản phẩm → duyệt → hiển thị | 🟡 | Vòng đời đúng (`ProductStatusTransitions.cs`); thiếu hàng đợi Admin duyệt (UI) |
| Đặt đơn | 🟡 | Server tính tiền, snapshot ✅; `Quantity` > 1, thiếu `Idempotency-Key`, mã đơn ngẫu nhiên 10⁶ (GAP-13/14/16). FE còn ô số lượng (`CheckoutPage.tsx:183-185`, `CreateProductPage.tsx:184`, `EditProductPage.tsx:230`, `ProductDetailPage.tsx:128`) |
| Thanh toán chuyển khoản | 🔴 | Guard sai (GAP-02); minh chứng là URL tuỳ ý (GAP-09); Seller không được báo (GAP-10) |
| Seller xác nhận/từ chối | 🟡 | Đúng; thiếu hạn, hoàn tiền, huỷ sau xác nhận (GAP-06/07/11) |
| Bàn giao & giao hàng | 🔴 | Seller tự xác nhận `Delivered` (GAP-01); không `ShipmentEvent`/provider (GAP-23) |
| Hoàn tất & `Sold` | 🔴 | `Sold` ở `Delivered` (GAP-03); không tự hoàn tất (GAP-06) |
| Trả hàng/Khiếu nại/Hoàn tiền | ⬜ | Chưa có (GAP-07/08) |
| Thông báo & timeline | 🟡 | 10 loại, thiếu nhiều, không outbox; timeline phẳng, một góc nhìn (GAP-10/17) |
| Uy tín | ⬜ | Chưa có (GAP-20) |
| Bảo mật giao dịch | 🔴 | Không đồng thời (GAP-04), upload (GAP-21), rate limit/secret (GAP-18), PII (GAP-22) |
| Kiểm thử | 🟡 | Có unit test auth/order/ownership; một test khẳng định hành vi sai (`ProductOrderReservationTests.cs:395`); không test guard `confirm-payment` (GAP-24) |

## 4. Lỗi nhất quán của hệ thống theo dõi

| Vấn đề | Chứng cứ | Hậu quả |
|---|---|---|
| `docs/issues/README.md` ghi PASSDO-03 và PASSDO-04 chưa làm (`[ ]`) trong khi file issue ghi Done; audit 2026-07-27 | `README.md` bảng | Người đọc không biết trạng thái thật |
| `passdo-current-status.md` (29/07) nói PASSDO-04 "chưa đạt, thiếu `Completed`", trái `OrderStatus.cs` có `Completed=10` | `passdo-current-status.md` | Quyết định ưu tiên sai |
| PASSDO-04 và PASSDO-06 dùng tên cũ (`PendingConfirmation`, `AwaitingPreparation`, `Available`) trong phần mô tả luồng | `PASSDO-06` "Luồng hiện có" | Nhầm lẫn khi onboarding |
| "Done (core)" không kèm tiêu chí đo được so với business | Mọi issue Done | Dễ đánh dấu Done khi vẫn vi phạm BR |
| Issue chưa gắn BR-ID/TC | Toàn bộ | Không truy vết được (BR ↔ TC ở [13](13-test-scenarios.md)) |
| `docs/superpowers/specs/2026-07-29-order-status-design.md` quyết định "không viết lại IStateMachine", "Auto-complete deferred", `Returned/Refunded` terminal | Spec cũ | Đã bị thay thế bởi ADR-01, ADR-10, ADR-11 |

## 5. Rủi ro nếu giữ nguyên

| Rủi ro | Kịch bản | Mức |
|---|---|---|
| Mất tiền Buyer | Seller đánh dấu đã giao khi chưa giao (GAP-01): sản phẩm thành `Sold`, COD thành `Paid`, Buyer không còn đường hoàn tiền (GAP-07/08) | Cao |
| Mất tiền Buyer | Hai bên bấm đồng thời, hoặc huỷ sau khi đã chuyển khoản mà không có hoàn tiền (GAP-04/07) | Cao |
| Seller mất hàng | Xác nhận thanh toán không có minh chứng bị lợi dụng (GAP-02) | Cao |
| Hàng treo | Không timeout (GAP-06) | Cao |
| XSS lưu trữ | Upload HTML/SVG qua ảnh sản phẩm (GAP-21) | Cao |
| Mất uy tín nền tảng | Không có kênh khiếu nại/uy tín (GAP-08/20) | Trung bình |
