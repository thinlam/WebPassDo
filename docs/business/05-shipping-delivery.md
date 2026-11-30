# 05 — Vận chuyển & Giao nhận

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | `OrderShipment.cs`, `OrderShipmentConfiguration`, `OrderActionCommands.cs:60-86,250-313,315-381,421-438`, `ShippingController.cs:22-31`, `appsettings.json:19-51` (`Shipping`), `frontend/src/lib/deliveryCompanies.ts`, `docs/COMMERCE_HANDOVER.md` |

## 1. Hiện trạng

- `[Hiện trạng]` `OrderShipment` lưu thông tin do **Seller nhập tay** khi bàn giao: `DeliveryPersonName`, `DeliveryPersonPhone`, `DeliveryCompany`, `VehicleNumber`, `TrackingCode`, `DeliveryNote`, mốc `SellerHandedOverAt/PickedUpAt/DeliveredAt` (`OrderShipment.cs:6-34`).
- `[Hiện trạng]` Phí và ETA tính bằng cấu hình `Shipping:*` (nội thành 0đ, cùng tỉnh, tỉnh lân cận, xa) qua `IShippingCalculator`; không gọi API hãng, không dùng bản đồ (`appsettings.json:19-51`, `docs/COMMERCE_HANDOVER.md` mục Shipping fee rules).
- `[Hiện trạng]` Không có role Shipper (BR-SHP-07 ✓); `CarrierName` mặc định `"PassDo"` khi tạo (`CreateOrderCommand.cs:236`) rồi bị ghi đè bằng `DeliveryCompany` lúc bàn giao (`OrderActionCommands.cs:276`).
- `[Hiện trạng ✗]` Không có `ShipmentEvent`, không có provider interface, không có webhook; trạng thái hành trình chỉ là `OrderStatus.Shipping`.
- `[Hiện trạng ✗]` Seller được xác nhận `Delivered` (`OrderActionCommands.cs:320-325`, FE nút *Giao thành công* `OrderDetailPage.tsx:430-433`) — vi phạm BR-SHP-02/BR-ORD-08.

## 2. Quy tắc

| Rule | Nội dung | Nhãn |
|---|---|---|
| BR-SHP-01 | Bàn giao (T13) chỉ khi `ReadyForShipment`. Bắt buộc `deliveryCompany`; `trackingCode` bắt buộc trừ khi `deliveryCompany = SelfDelivery` (Seller tự giao, chỉ nội thành); tên/SĐT người giao chỉ bắt buộc với `SelfDelivery`. | `[Hiện trạng]` tên + SĐT người giao **luôn** bắt buộc, mã vận đơn tuỳ chọn (`OrderActionCommands.cs:60-86`); `[Đích] [Phase P3]` |
| BR-SHP-02 | Người được xác nhận `Delivered`: **Buyer** (T15), **Admin** (T16, kèm lý do), **Carrier** qua webhook (T17). **Seller bị cấm** (403). | `[Hiện trạng ✗]` `[Đích] [Phase P0]` |
| BR-SHP-03 | Giao thất bại (T18): Seller/Admin/Carrier; `reason` bắt buộc; Seller phải đính ≥ `DeliveryFailEvidenceMin` ảnh/biên bản hãng. Sản phẩm → `Active`; hoàn tiền theo BR-PAY-07. | `[Hiện trạng]` có T18 nhưng không bằng chứng (`:421-438`); `[Đích] [Phase P3]` |
| BR-SHP-04 | Phí ship và ETA do **server** tính theo cấu hình `Shipping:*`; client không gửi phí. | `[Hiện trạng ✓]` `CreateOrderCommand.cs:142-147` |
| BR-SHP-05 | Hành trình ghi nhận dưới dạng `ShipmentEvent` append-only; hiển thị trong Timeline. | `[Đích] [Phase P3]` |
| BR-SHP-06 | Mọi nguồn dữ liệu vận chuyển đi qua `IShippingProvider`; mặc định provider `Manual` (Seller nhập tay). Thêm hãng = thêm provider, không sửa state machine. | `[Đích] [Phase P3/P5]` |
| BR-SHP-07 | Không có role/tài khoản Shipper nội bộ. | `[Hiện trạng ✓]` `Roles.cs` chỉ `User`, `Admin` |
| BR-SHP-08 | Đơn `Shipping` quá `EstimatedDeliveryTo + ShippingOverdueGraceDays` ⇒ nhắc Buyer, Seller, Admin (N30); **không** tự chuyển trạng thái. | `[Đích] [Phase P2]` (OQ-07) |
| BR-SHP-09 | Sau T13, Seller không sửa địa chỉ nhận/phương thức giao; sai mã vận đơn chỉ Admin sửa (ghi history). | `[Đích] [Phase P3]` |

## 3. Mô hình dữ liệu mục tiêu (additive)

```mermaid
erDiagram
    ORDER ||--o| ORDER_SHIPMENT : has
    ORDER_SHIPMENT ||--o{ SHIPMENT_EVENT : logs
    ORDER ||--o{ SHIPMENT_EVENT : "denormalized key"
    SHIPMENT_EVENT {
        guid Id PK
        guid ShipmentId FK
        guid OrderId FK
        string Type
        string Source
        datetime OccurredAt
        string Description
        string ExternalEventId "unique theo Provider"
        string RawPayload
    }
    ORDER_SHIPMENT {
        guid Id PK
        string Provider "Manual|SelfDelivery|GHN|GHTK..."
        string DeliveryCompany
        string TrackingCode
        string ProviderShipmentId
    }
```

`ShipmentEvent.Type` ∈ `HandedOver, InTransit, OutForDelivery, Delivered, DeliveryFailed, ReturnShipped, ReturnReceived`. `Source` ∈ `Seller, Buyer, Admin, Carrier, System`. Unique `(Provider, ExternalEventId)` để webhook idempotent.
Thêm cột nullable `Provider`, `ProviderShipmentId` vào `OrderShipments`; bảng `ShipmentEvents` mới (migration additive).

## 4. Provider interface (đặc tả hợp đồng)

| Thành phần | Mô tả |
|---|---|
| `Code` | Mã provider: `Manual`, `GHN`, `GHTK`, … |
| `QuoteAsync(request)` | Trả `ShippingQuote{Fee, EtaFrom, EtaTo, IsInnerCity}`. Provider `Manual` bọc `IShippingCalculator` hiện có |
| `CreateShipmentAsync(request)` | Tạo vận đơn, trả `TrackingCode`, `ProviderShipmentId`. `Manual` trả mã Seller nhập |
| `GetTrackingAsync(trackingCode)` | Trả danh sách `ShipmentEventDto` (đối soát khi webhook trễ) |
| `VerifyWebhook(headers, body)` | Kiểm chữ ký/secret; sai ⇒ 401, không xử lý |
| `ParseWebhook(body)` | Chuyển payload hãng → `ShipmentEventDto{Type, OccurredAt, ExternalEventId}` |

Quy tắc áp dụng sự kiện: `Delivered` ⇒ T17; `DeliveryFailed` ⇒ T18 (Carrier); các loại khác chỉ ghi `ShipmentEvent`. Sự kiện đến trễ/lặp: bỏ qua nếu `ExternalEventId` đã có hoặc đơn không còn `Shipping`.

## 5. Flow: Bàn giao vận chuyển (T13)

- **Actor:** Seller (Admin thay mặt). **Trigger:** *Bàn giao* trên đơn `ReadyForShipment`.
- **Precondition:** `Status = ReadyForShipment`.
- **Main flow:** nhập `deliveryCompany`, `trackingCode` (+ ETA tuỳ chọn) → server kiểm tra BR-SHP-01 → ghi `SellerHandedOverAt`, `PickedUpAt`, ETA (nếu Seller không nhập: tính lại từ `IShippingCalculator`, `[Hiện trạng ✓]` `:291-304`) → `Status = Shipping` → `ShipmentEvent(HandedOver)` → history → N12.
- **Alternative:** `SelfDelivery` ⇒ bắt buộc tên + SĐT người giao.
- **Exception:** `Status` khác `ReadyForShipment` ⇒ 409.
- **Postcondition:** `Shipping`; Buyer thấy thông tin vận chuyển (`OrderDetailPage.tsx:224-232`).
- **Rules:** BR-SHP-01, BR-SHP-05, BR-ORD-05.
- **Errors:** 400 `VALIDATION_FAILED` ("Vui lòng chọn hoặc nhập đơn vị vận chuyển." / "Vui lòng nhập mã vận đơn."); 403; 409.

## 6. Flow: Xác nhận đã nhận hàng (T15/T16/T17)

- **Actor:** Buyer; Admin; Carrier (System). **Seller: cấm.**
- **Precondition:** `Status = Shipping`.
- **Trigger:** Buyer bấm *Tôi đã nhận hàng*; hoặc Admin (kèm lý do) khi Buyer vắng mặt và có bằng chứng hãng; hoặc webhook `Delivered`.
- **Main flow:** guard actor → `DeliveredAt = now`, Shipment `DeliveredAt`, `DeliveredConfirmedByUserId` → nếu COD thì Payment `Paid` (PE04) → `Status = Delivered` → `AutoCompleteAt = now + ReturnWindowDays` → `ShipmentEvent(Delivered)` → history → N13.
- **Alternative:** Buyer không xác nhận ⇒ vẫn `Shipping`; sau `ShippingOverdueGraceDays` nhắc (N30), Admin xử lý bằng T16.
- **Exception:** Seller gọi ⇒ 403 `ORDER_FORBIDDEN` "Chỉ người mua mới có thể xác nhận đã nhận hàng."
- **Postcondition:** `Delivered`; sản phẩm **vẫn `Reserved`** (BR-PRD-04); đếm ngược cửa sổ trả hàng.
- **Rules:** BR-SHP-02, BR-ORD-08, BR-PAY-05, BR-PRD-04.
- **Hiện trạng ✗:** `OrderActionCommands.cs:315-381` cho phép Seller, set `Sold` (`:351-355`), và có test khẳng định hành vi này (`backend/tests/PassDo.UnitTests/Orders/ProductOrderReservationTests.cs:395` `ConfirmDelivered_SetsProductSold_EvenWhenQuantityStillPositive`) — test phải sửa theo BR-PRD-04.

## 7. Flow: Giao thất bại (T18)

- **Actor:** Seller (kèm bằng chứng), Admin, Carrier.
- **Precondition:** `Status = Shipping`.
- **Main flow:** `POST /fail-delivery {reason, attachmentIds[]}` → `DeliveryFailed` → Product `Active` → nếu đã `Paid` ⇒ `RefundPending` → `ShipmentEvent(DeliveryFailed)` → N14 (+N21).
- **Alternative:** Buyer phản đối (nhận được hàng): mở khiếu nại — hiện **không** có đường từ `DeliveryFailed` (terminal). Admin xử lý ngoài luồng; ghi nhận ở OQ-09/GAP-12.
- **Exception:** thiếu bằng chứng (Seller) ⇒ 400.
- **Postcondition:** `DeliveryFailed` terminal; hàng thực tế phải được hoàn về Seller (ngoài hệ thống).
- **Rules:** BR-SHP-03, BR-PAY-07, BR-PRD-05.
- **Lưu ý thông báo:** `[Hiện trạng ✗]` đang dùng loại `OrderCancelled` (`:434-438`); đích dùng loại riêng N14.

## 8. Giao hàng nội bộ / hãng nhỏ

`[Hiện trạng]` danh sách hãng gợi ý `GHN, GHTK, J&T Express, Viettel Post, SPX Express, Vietnam Post, Ninja Van, Best Express` hoặc nhập tay (`frontend/src/lib/deliveryCompanies.ts:2-16`). `[Đích]` thêm `SelfDelivery` (BR-SHP-01); danh sách hãng cấu hình ở backend để FE không hard-code.
