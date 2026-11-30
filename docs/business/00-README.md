# 00 — README: Bộ tài liệu nghiệp vụ WebPassDo (thiết kế lại luồng giao dịch C2C)

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | Business Analyst / Solution Architect (soạn); PO: chưa chỉ định |
| Nguồn tham chiếu | Code tại commit `524a868` (branch `main`); docs cũ `docs/COMMERCE_HANDOVER.md`, `docs/issues/*`, `docs/superpowers/specs/2026-07-29-order-status-design.md` |

> **Cảnh báo nguồn sự thật.** Hai nguồn ưu tiên cao nhất — *"WebPassDo — Đặc tả nghiệp vụ v1.0"* và *"PassDo – Product Vision, Current System, Future Roadmap & User Experience"* — **không có trong repo** (đã tìm `docs/`, `*.md`, `*.docx`, `*.pdf`). Hệ quả:
> - Các ID `BR-*` trong bộ này là **ID tạm do tài liệu này đặt** (trừ `BR-PAY-04`, được nhắc tên trong yêu cầu). Khi có Spec v1.0 phải remap, không đổi ngược ID của Spec.
> - **G1–G8 của Spec chưa xác minh được.** File 11 dùng mã `GAP-01…` riêng; có bảng đối chiếu chờ điền.
> - Nguyên tắc thiết kế (vòng đời, Seller không xác nhận Delivered, Product → Sold khi Completed, Quantity = 1, không role Shipper, một state machine, server tính tiền, migration additive) được lấy **nguyên văn từ yêu cầu** và coi như quyết định của Spec.
> Cách xử lý: dán Spec vào `docs/business/source/` rồi yêu cầu rà soát lại; file 14 mục *Open Questions* OQ-01.

## Mục lục

| File | Nội dung | Đọc nếu bạn là |
|---|---|---|
| [01-overview-actors-glossary](01-overview-actors-glossary.md) | Tầm nhìn, phạm vi, actors, RACI, thuật ngữ | Mọi người |
| [02-product-lifecycle](02-product-lifecycle.md) | State diagram sản phẩm, đồng bộ Product ↔ Order | BE, QA |
| [03-order-lifecycle-state-machine](03-order-lifecycle-state-machine.md) | **Lõi**: state machine đơn hàng, bảng T01–T33, nhãn VN, lỗi | BE, QA, PM |
| [04-payment-refund](04-payment-refund.md) | Thanh toán, PaymentStatus, hoàn tiền, rủi ro | BE, QA, PM |
| [05-shipping-delivery](05-shipping-delivery.md) | Vận chuyển, ShipmentEvent, ai xác nhận Delivered | BE |
| [06-return-dispute](06-return-dispute.md) | Trả hàng, khiếu nại, evidence, SLA | BE, FE, QA |
| [07-notification-timeline-ux](07-notification-timeline-ux.md) | Ma trận thông báo, Timeline, wireframe Buyer/Seller | FE, UX, QA |
| [08-timeouts-policy-config](08-timeouts-policy-config.md) | **Nơi duy nhất** chứa giá trị mặc định timeout/window | BE, Ops |
| [09-trust-reputation](09-trust-reputation.md) | Review, chống thao túng, chỉ số uy tín | PM, BE |
| [10-security-data-integrity](10-security-data-integrity.md) | Authz, concurrency, upload, audit | BE, Sec |
| [11-gap-analysis-current-vs-target](11-gap-analysis-current-vs-target.md) | Hiện trạng vs Đích, mức độ nghiêm trọng | PM, BE |
| [12-redesign-blueprint](12-redesign-blueprint.md) | Tác động theo module, API contract, lộ trình P0–P6, backlog PASSDO-22+ | PM, BE, FE |
| [13-test-scenarios](13-test-scenarios.md) | TC + ma trận truy vết BR ↔ T ↔ API ↔ TC | QA |
| [14-decision-log](14-decision-log.md) | ADR, đề xuất đổi Spec, Open Questions | PO, PM |
| [15-business-rules-catalog](15-business-rules-catalog.md) | Danh mục toàn bộ BR | Mọi người |
| [16-audit-issues-and-project](16-audit-issues-and-project.md) | Đánh giá dự án và issues 01–21 theo chuẩn business | PM, BE, QA |
| [17-correction-plan](17-correction-plan.md) | Hướng sửa dự án và docs issues, thứ tự các wave | PM, BE, FE |
| [18-implementation-status](18-implementation-status.md) | **Đã làm và chưa làm** theo 96 rule (hiện trạng mới nhất) | Mọi người |

Đọc theo vai trò:
- **PM/PO:** 01 → 11 → 12 (lộ trình) → 14 (câu hỏi cần chốt).
- **Backend:** 03 → 04 → 05 → 06 → 08 → 10 → 12.
- **Frontend:** 03 (nhãn VN) → 07 → 12 (API contract).
- **QA:** 03 → 15 → 13.

## Quy ước

- **Nhãn trạng thái của hành vi:** `[Hiện trạng]` (đã có trong code, kèm `file:dòng`), `[Đích]` (thiết kế mục tiêu), `[Phase Px]` (phase triển khai, xem file 12). Một quy tắc có thể mang nhiều nhãn, ví dụ `[Hiện trạng ✗] [Đích] [Phase P0]`; `✗` = hiện trạng vi phạm/thiếu, `✓` = đã đúng.
- **Rule ID:** `BR-<DOMAIN>-<NN>` với DOMAIN ∈ `PRD, ORD, PAY, SHP, RET, DSP, NTF, TMO, TRU, SEC`. Định nghĩa đầy đủ chỉ ở file 15; file khác chỉ link bằng ID.
- **Transition ID:** `T01…T33` (đơn hàng, file 03); **Payment event:** `PE01…PE07` (file 04); **Notification event:** `N01…N33` (file 07); **Gap:** `GAP-01…` (file 11); **ADR:** `ADR-01…`; **Open question:** `OQ-01…`; **Test case:** `TC-<nhóm>-<NN>`.
- **Giá trị mặc định** (timeout, window, giới hạn) chỉ nằm ở file 08, dưới dạng key cấu hình `OrderPolicy:*`. Các file khác chỉ nêu *tên key*.
- Identifier, enum, route, tên bảng/cột giữ tiếng Anh; mô tả bằng tiếng Việt.
- `Chưa xác minh` = không kiểm chứng được trong code; luôn kèm file cần kiểm.
- Mọi diagram dùng Mermaid.
- Thời gian lưu UTC, hiển thị `Asia/Ho_Chi_Minh` (`frontend/src/lib/orderStatus.ts:91`).

## Phạm vi tài liệu

Chỉ tài liệu. Không có thay đổi code, migration, config, test hay package. Docs cũ chỉ đọc; chỗ cần sửa docs cũ nằm ở file 11 (mục *Khuyến nghị sửa docs cũ*).

## Bảng version

| Version | Ngày | Thay đổi | Trạng thái |
|---|---|---|---|
| 0.1 | 2026-11-19 | Bản đầu, soạn khi chưa có Spec v1.0 | Draft |
