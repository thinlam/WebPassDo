# 02 — Vòng đời sản phẩm & đồng bộ Product ↔ Order

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | `ProductStatus.cs`, `ProductStatusTransitions.cs:5-31`, `CreateProductCommand.cs:101`, `UpdateProductStatusCommand.cs:55-75`, `CreateOrderCommand.cs:81,249-250`, `OrderActionCommands.cs:351-355,545-567` |

## 1. State diagram

`[Hiện trạng]` các cạnh Seller/Admin; `[Đích]` các cạnh do đơn hàng điều khiển (System).

```mermaid
stateDiagram-v2
    [*] --> Draft : Seller tạo tin
    Draft --> PendingReview : Seller gửi duyệt
    PendingReview --> Draft : Seller rút lại
    PendingReview --> Active : Admin duyệt
    PendingReview --> Rejected : Admin từ chối
    Rejected --> Draft : Seller sửa lại
    Active --> Hidden : Seller ẩn tin
    Hidden --> Active : Seller hiện lại
    Active --> Reserved : Order T01 hoặc T02 tạo đơn
    Reserved --> Active : Order Cancelled hoặc DeliveryFailed
    Reserved --> Sold : Order T19 T20 T29 T31 Completed
    Reserved --> Hidden : Order Refunded sau trả hàng
    Sold --> [*]
```

Ghi chú:
- `Reserved` và `Sold` do luồng đơn hàng quản lý; Seller/Admin không set trực tiếp (`UpdateProductStatusCommand.cs:67-70`) `[Hiện trạng ✓]`.
- `Sold` là terminal: không đổi trạng thái (`UpdateProductStatusCommand.cs:62-65`) `[Hiện trạng ✓]`.
- Seller chỉ có hai cạnh vào `Active` ngoài Admin: `Hidden → Active`. Không có cạnh `Draft → Active` trực tiếp (`ProductStatusTransitions.cs:13-23`) `[Hiện trạng ✓]`; sản phẩm mới luôn bắt đầu `Draft` (`CreateProductCommand.cs:101`).

## 2. Quy tắc

| Rule | Nội dung | Nhãn |
|---|---|---|
| BR-PRD-01 | Mỗi sản phẩm là đơn chiếc: `Quantity = 1`; request tạo đơn có `Quantity` khác 1 → 400 `VALIDATION_FAILED`. | `[Hiện trạng ✗]` validator chỉ `GreaterThan(0)` (`CreateOrderCommand.cs:30`) và cho phép đến tồn kho (`:86`); `[Đích] [Phase P1]` |
| BR-PRD-02 | Chỉ sản phẩm `Active` mới đặt được. | `[Hiện trạng ✓]` `CreateOrderCommand.cs:81-84` |
| BR-PRD-03 | Sản phẩm → `Reserved` ngay khi đơn được tạo (T01/T02), cùng transaction với `Order`. | `[Hiện trạng ✓]` `:249-250` |
| BR-PRD-04 | Sản phẩm → `Sold` **chỉ** khi đơn → `Completed` (T19, T20, T29, T31). Khi `Delivered`, `ReturnRequested`, `Returning`, `Returned`, `Disputed` sản phẩm vẫn `Reserved`. | `[Hiện trạng ✗]` set `Sold` ngay ở `Delivered` (`OrderActionCommands.cs:351-355`); `[Đích] [Phase P1]` |
| BR-PRD-05 | Đơn → `Cancelled` hoặc `DeliveryFailed` ⇒ sản phẩm → `Active` (T04–T06, T08–T10, T12, T14, T18). Thực hiện **trong cùng transaction** và idempotent theo trạng thái (không cộng dồn `Quantity`). | `[Hiện trạng]` có (`RestoreStock` `:545-567`) nhưng cộng `Quantity += qty` không có khoá → race có thể làm `Quantity = 2` (GAP-04); `[Đích] [Phase P0]` |
| BR-PRD-06 | Đơn → `Refunded` do luồng trả hàng/khiếu nại (T30, T33) ⇒ sản phẩm → `Hidden` (Seller tự kiểm tra tình trạng hàng rồi `Hidden → Active`). Mặc định theo OQ-12. | `[Đích] [Phase P4]` |
| BR-PRD-07 | Tối đa **một** đơn active trên mỗi sản phẩm, được đảm bảo ở DB bằng unique index lọc. Tập "active" mở rộng gồm cả `Delivered, ReturnRequested, Returning, Returned, Disputed`. | `[Hiện trạng]` index `UX_Orders_OneActivePerProduct` chỉ gồm 5 trạng thái đầu (migration `20260729092731_RenameOrderStatuses.cs`, `OrderStatusGroups.ActiveProcessing` `OrderDto.cs:150-160`); `[Đích] [Phase P1]` migration additive tạo lại index |
| BR-PRD-08 | Khi có đơn active: không xoá sản phẩm, không đổi giá; chỉ tạo đơn mới bị chặn bởi BR-PRD-07. | `[Hiện trạng ✓]` `DeleteProductCommand.cs:52-62`, `UpdateProductCommand.cs:79-87`; tập "active" phải theo BR-PRD-07 `[Phase P1]` |
| BR-PRD-09 | Khi tạo đơn, snapshot nội dung tin vào đơn: mô tả, tình trạng (`Condition`), danh sách URL ảnh, giá. Seller sửa tin sau đó không làm đổi bằng chứng khi khiếu nại. | `[Hiện trạng ✗]` `OrderItem` chỉ lưu tên, ảnh chính, giá (`CreateOrderCommand.cs:205-213`); `[Đích] [Phase P4]` |
| BR-PRD-10 | Tin `Hidden/Draft/Rejected/PendingReview` không hiển thị công khai và không đặt được (suy ra từ BR-PRD-02, `ProductStatusTransitions.IsPubliclyListable`). | `[Hiện trạng ✓]` |

## 3. Đồng bộ Product ↔ Order

"Đơn active" (giữ sản phẩm) `[Đích]`: `AwaitingPayment, PendingSellerConfirmation, Preparing, ReadyForShipment, Shipping, Delivered, ReturnRequested, Returning, Returned, Disputed`.
"Đơn không giữ sản phẩm": `Completed` (sản phẩm `Sold`), `Cancelled`, `DeliveryFailed` (sản phẩm `Active`), `Refunded` (sản phẩm `Hidden`).

| Transition đơn | ProductStatus trước | ProductStatus sau | Ghi chú |
|---|---|---|---|
| T01, T02 | Active | Reserved | `Quantity` giữ 1 hoặc về 0 theo cách hiện tại; `[Đích]` không đổi `Quantity` (đơn chiếc) |
| T03, T07, T11, T13 | Reserved | Reserved | |
| T04, T05, T06, T08, T09, T10, T12, T14 | Reserved | Active | BR-PRD-05 |
| T15, T16, T17 | Reserved | Reserved | `[Hiện trạng ✗]` đang `Sold` |
| T18 | Reserved | Active | |
| T19, T20 | Reserved | **Sold** | BR-PRD-04 |
| T21–T28 | Reserved | Reserved | |
| T29, T31 | Reserved | Sold | Người mua không trả hàng / Admin xử Seller thắng |
| T30, T33 | Reserved | Hidden | BR-PRD-06 |
| T32 | Reserved | Reserved | Chỉ chuyển sang `Returning`; sản phẩm đổi khi đến T30 |

## 4. Flow: tạo đơn — tác động lên sản phẩm

- **Actor:** Buyer. **Trigger:** `POST /api/orders`.
- **Precondition:** sản phẩm `Active`, Buyer ≠ Seller, không có đơn active khác (BR-PRD-02, BR-PRD-07, BR-ORD-03).
- **Main flow:** server nạp sản phẩm → kiểm tra → tính tiền (BR-ORD-02) → tạo `Order` + `OrderItem` + `OrderPayment` + `OrderShipment` + history → `Product.Status = Reserved` → lưu một lần.
- **Exception:** hai Buyer đặt đồng thời → người thứ hai vi phạm unique index → 409 `PRODUCT_HAS_ACTIVE_ORDER` (`CreateOrderCommand.cs:257-260` `[Hiện trạng ✓]`).
- **Postcondition:** `Product.Status = Reserved`.
- **Side effects:** history, thông báo ([07](07-notification-timeline-ux.md)).
- **Error cases:** 404 `PRODUCT_NOT_FOUND` "Không tìm thấy sản phẩm."; 409 `PRODUCT_NOT_AVAILABLE` "Sản phẩm không còn khả dụng."; 409 `PRODUCT_HAS_ACTIVE_ORDER` "Sản phẩm đang có đơn hàng khác."; 409 `SELF_PURCHASE` "Bạn không thể mua sản phẩm của chính mình."; 400 `VALIDATION_FAILED`.

## 5. Khoảng trống Admin (duyệt tin)

`PendingReview → Active/Rejected` do Admin đã có ở backend (`ProductStatusTransitions.cs:25-31`) nhưng chưa có UI hàng đợi duyệt (`docs/issues/passdo-current-status.md`, mục Products) `[Hiện trạng ✗]`. Thuộc PASSDO-19, không nằm trong lõi giao dịch.
