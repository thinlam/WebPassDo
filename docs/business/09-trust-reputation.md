# 09 — Niềm tin & Uy tín (Review, Reputation)

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-19 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | `docs/issues/PASSDO-13-reviews.md`, `PASSDO-14-seller-reputation.md` (kế hoạch), `backend/src/PassDo.Domain/Entities/` (không có `Review`/`Reputation`), `docs/issues/passdo-current-status.md` (mục Reviews/Disputes/Admin) |

`[Hiện trạng ✗]` Không có entity, API, UI cho đánh giá hay uy tín (xác nhận qua danh sách `PassDo.Domain/Entities/*`). Toàn bộ là `[Đích] [Phase P6]`, trừ việc *mở đánh giá* gắn với T19/T20 (đã nêu ở [03](03-order-lifecycle-state-machine.md)). Giá trị mặc định ở [08](08-timeouts-policy-config.md).

## 1. Nguyên tắc

- Đánh giá phản ánh **giao dịch đã hoàn tất**, không phải cảm xúc ngoài giao dịch.
- Hai chiều: Buyer đánh giá Seller (chất lượng hàng, giao tiếp, giao nhận) và Seller đánh giá Buyer (thanh toán, phản hồi).
- Khó thao túng hơn là dễ đăng: ưu tiên chống đánh giá ảo/trả đũa.
- Uy tín tính từ **hành vi đo được** (huỷ, giao đúng hạn, khiếu nại), không chỉ sao.

## 2. Mô hình dữ liệu mục tiêu (additive)

```mermaid
erDiagram
    ORDER ||--o{ REVIEW : "tối đa 2"
    USER ||--o{ REVIEW : writes
    USER ||--o| USER_REPUTATION : has
    REVIEW {
        guid Id PK
        guid OrderId FK
        guid ReviewerId FK
        guid RevieweeId FK
        string ReviewerRole "Buyer|Seller"
        int Rating "1..5"
        string Tags
        string Comment
        string Status "Pending|Published|Hidden"
        datetime SubmittedAt
        datetime PublishedAt
        datetime EditedAt
    }
    USER_REPUTATION {
        guid UserId PK
        string Role "Seller|Buyer"
        int CompletedOrders
        decimal RatingScore
        decimal CancelRate
        decimal DisputeLossRate
        int MedianResponseMinutes
        datetime UpdatedAt
    }
```

Unique `(OrderId, ReviewerId)`.

## 3. Quy tắc review

| Rule | Nội dung |
|---|---|
| BR-TRU-01 | Chỉ đánh giá khi đơn `Completed` (T19, T20, T29, T31); mỗi bên **một** đánh giá/đơn; trong `ReviewWindowDays` kể từ `CompletedAt`. Đơn `Cancelled`, `DeliveryFailed`, `Refunded` không được đánh giá. |
| BR-TRU-02 | **Double-blind**: đánh giá ở trạng thái `Pending` (ẩn với đối phương) cho đến khi cả hai đã gửi hoặc hết `ReviewWindowDays`, rồi cùng `Published`. Chống trả đũa. |
| BR-TRU-03 | Người đánh giá có thể sửa trong `ReviewEditHours` (khi còn `Pending` hoặc vừa `Published`); sau đó khoá. Chỉ Admin được `Hidden` (không xoá) khi vi phạm (spam, lăng mạ, thông tin cá nhân), ghi audit. |
| BR-TRU-04 | Chỉ số uy tín (§4) tính từ dữ liệu đơn và đánh giá đã `Published`; cập nhật bởi sự kiện chuyển trạng thái (không tính lại thủ công). |
| BR-TRU-05 | Chỉ hiển thị điểm/xếp hạng khi số đơn hoàn tất ≥ `ReputationMinOrders`; dưới ngưỡng hiển thị "Người bán mới"/"Người mua mới" cùng số đơn. |
| BR-TRU-06 | Đơn từng có Dispute mà bên bị khiếu nại **thua** được gắn nhãn "Từng bị khiếu nại" ở đánh giá của đơn đó và luôn tính vào `DisputeLossRate`. |
| BR-TRU-07 | Chống thao túng: (a) cấm tự đánh giá — đảm bảo bởi BR-ORD-03 (không mua hàng của chính mình); (b) cặp Buyer–Seller lặp lại: chỉ `ReviewPairLimit` đơn đầu tiên của cặp đó được tính vào điểm; (c) đơn giá trị thấp hơn `ReviewMinOrderValueVnd` không tính vào điểm (vẫn hiển thị); (d) tài khoản tạo chưa đủ tuổi hoặc cùng thiết bị/IP với đối phương ⇒ đánh dấu `Flagged` để Admin xem trước khi tính (Chưa xác minh dữ liệu thiết bị/IP trong hệ thống hiện tại); (e) báo cáo đánh giá. |
| BR-TRU-08 | Đánh giá có `Rating` 1–5, `Tags` từ danh sách cố định, `Comment` ≤ 1000 ký tự; điều kiện bắt buộc `Comment` khi `Rating ≤ 2`. |

Tags Buyer→Seller: `AsDescribed, GoodPackaging, FastHandover, GoodCommunication, NotAsDescribed, SlowHandover, PoorCommunication`. Tags Seller→Buyer: `PaidOnTime, ResponsiveBuyer, Smooth, SlowPayment, Unresponsive`.

## 4. Chỉ số uy tín

| Chỉ số | Công thức | Nguồn |
|---|---|---|
| **Điểm sao** (Seller/Buyer) | `(M·W + Σ rating) / (W + n)`, `M = ReputationPriorMean`, `W = ReputationPriorWeight`, `n` = số đánh giá được tính (BR-TRU-07) | `Review` |
| **Tỷ lệ hoàn tất** | `Completed / (Completed + Cancelled do Seller + DeliveryFailed do Seller + Disputed thua)` | `OrderStatusHistory` (`ActorType`, `ReasonCode`) |
| **Tỷ lệ huỷ do Seller** (BR-ORD-11) | Số đơn kết thúc bởi T05, T08, T10, T12, T14 (loại `OutOfStock` do hiển thị sai chỉ khi Admin xác nhận) / tổng đơn đã nhận | history |
| **Tỷ lệ khiếu nại thua** | Dispute `resolution ∈ {ReturnAndRefund, RefundOnly}` / đơn đã `Delivered` | `Dispute` |
| **Thời gian phản hồi** (trung vị) | từ T02/T03 đến T07/T08 | history |
| **Tỷ lệ bàn giao đúng hạn** | đơn T13 trước `HandoverDueAt` / đơn đã `ReadyForShipment` | history, `Order` |
| **Buyer: tỷ lệ huỷ / không thanh toán** | T04, T06, T09 / tổng đơn đặt | history |
| **Buyer: khiếu nại thua** | Dispute do Buyer mở, `SellerWins` / đơn Delivered | `Dispute` |

Hiển thị: sao, số đơn, 3 chỉ số chính (hoàn tất, phản hồi, khiếu nại thua), tags nổi bật. Không hiển thị dữ liệu cá nhân nhạy cảm.

## 5. Flow: Gửi đánh giá

- **Actor:** Buyer hoặc Seller của đơn.
- **Precondition:** đơn `Completed`, trong `ReviewWindowDays`, chưa đánh giá.
- **Trigger:** thông báo N15/N31 hoặc nút *Đánh giá* trên đơn hoàn tất.
- **Main flow:** `POST /api/orders/{id}/reviews {rating, tags[], comment}` → tạo `Review(Pending)` → nếu đối phương đã gửi hoặc hết hạn ⇒ cả hai `Published` → cập nhật `UserReputation` → 200.
- **Alternative:** sửa trong `ReviewEditHours` (`PUT /api/reviews/{id}`); báo cáo (`POST /api/reviews/{id}/report`).
- **Exception:** lỗi: 409 `REVIEW_NOT_ALLOWED` "Bạn chỉ có thể đánh giá đơn đã hoàn tất."; 409 `REVIEW_ALREADY_EXISTS` "Bạn đã đánh giá đơn này."; 409 `REVIEW_WINDOW_CLOSED` "Đã hết thời hạn đánh giá."; 400 `VALIDATION_FAILED`; 403 không thuộc đơn.
- **Postcondition:** review `Pending`/`Published`.
- **Side effects:** Cập nhật chỉ số; không đổi trạng thái đơn/sản phẩm.
- **Rules:** BR-TRU-01…08.

## 6. Endpoint tham chiếu

| Method | Route | Actor | Ghi chú |
|---|---|---|---|
| POST | `/api/orders/{id}/reviews` | Buyer/Seller | Gửi đánh giá |
| PUT | `/api/reviews/{id}` | Tác giả | Sửa trong `ReviewEditHours` |
| GET | `/api/users/{id}/reputation` | Mọi người | Chỉ số công khai |
| GET | `/api/users/{id}/reviews` | Mọi người | Chỉ `Published`, phân trang |
| POST | `/api/reviews/{id}/report` | User đăng nhập | Báo cáo |
| POST | `/api/admin/reviews/{id}/hide` | Admin | Ẩn + lý do + audit |
