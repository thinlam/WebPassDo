# 18 — Hiện trạng triển khai: đã làm và chưa làm

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-30 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | [15](15-business-rules-catalog.md) (96 rule), [12](12-redesign-blueprint.md) (backlog), code trong working tree của branch `main` (trên commit `524a868`, **chưa commit**) |

**Đây là nguồn hiện trạng mới nhất.** Cột *Hiện trạng* ở [11](11-gap-analysis-current-vs-target.md), [15](15-business-rules-catalog.md), [16](16-audit-issues-and-project.md) và mọi nhãn `[Hiện trạng]` trong [02](02-product-lifecycle.md)–[10](10-security-data-integrity.md) mô tả code **trước khi sửa** (commit `524a868`). Chuẩn đối chiếu vẫn là bản nháp: chưa có Spec v1.0 (OQ-01).

## 1. Chú giải và mức kiểm chứng

Trạng thái: ✅ đạt · 🟡 đạt một phần · ❌ chưa có hoặc đang vi phạm.

| Ký hiệu | Kiểm chứng bằng |
|---|---|
| **E** | Kịch bản đầu-cuối qua API trên Docker + SQL Server thật (30/11) |
| **T** | Unit test (82 unit + 1 integration pass trong container SDK .NET 8, 30/11) |
| **C** | Chỉ đọc code |

Giới hạn chung: **giao diện chưa được bấm thử trên trình duyệt** (chỉ `tsc`); rate limit chưa thử vượt ngưỡng; thử đua huỷ/xác nhận 15 lượt chỉ thấy nhánh xác nhận thắng; `dotnet test` chạy trực tiếp trên Windows bị Smart App Control chặn.

## 2. Tổng hợp

| Domain | ✅ | 🟡 | ❌ | Tổng |
|---|---|---|---|---|
| PRD Sản phẩm | 6 | 2 | 2 | 10 |
| ORD Đơn hàng | 9 | 4 | 2 | 15 |
| PAY Thanh toán | 6 | 3 | 2 | 11 |
| SHP Vận chuyển | 2 | 3 | 4 | 9 |
| RET Trả hàng | 0 | 0 | 9 | 9 |
| DSP Khiếu nại | 0 | 0 | 6 | 6 |
| NTF Thông báo | 0 | 4 | 3 | 7 |
| TMO Hạn chót | 0 | 0 | 7 | 7 |
| TRU Uy tín | 0 | 0 | 8 | 8 |
| SEC Bảo mật | 3 | 5 | 6 | 14 |
| **Tổng** | **26** | **21** | **49** | **96** |

## 3. Rà lại danh sách "đã làm nhưng còn lệch chuẩn"

| Mục | Trạng thái | Đã làm | Còn lại | Rule | KC |
|---|---|---|---|---|---|
| State machine | ✅ | `OrderStateMachine` là bảng duy nhất; mọi đổi trạng thái đi qua bảng; ngoài bảng → 409; `Returned` hết terminal | Chưa đăng ký T21–T33 (làm cùng trả hàng); actor/guard vẫn nằm trong handler | BR-ORD-01, 14 | T, E |
| Xử lý đồng thời | 🟡 | `Orders.RowVersion`; xung đột → 409, không lưu gì | Chưa tự thử lại một lần | BR-ORD-06, BR-PRD-05 | E |
| Hoàn tiền | 🟡 | `RefundPending` khi huỷ/từ chối/giao thất bại; Buyer xác nhận → `Refunded`; báo hai bên | Tài khoản nhận hoàn, minh chứng hoàn, tự xác nhận quá hạn, leo thang Admin | BR-PAY-07, 08 | T, E |
| Thoát đơn | 🟡 | Seller/Admin huỷ ở `Preparing`, `ReadyForShipment` kèm lý do | Tự huỷ quá hạn; tính chỉ số huỷ; danh sách lý do riêng; loại thông báo riêng | BR-ORD-11 | T, E |
| Buyer huỷ | ✅ | Chặn huỷ khi đã gửi minh chứng | — | BR-ORD-09 | T, E |
| Minh chứng thanh toán | ❌ | Guard xác nhận tiền đã đúng (BR-PAY-04) | Vẫn là URL tuỳ ý, chưa upload riêng tư | BR-PAY-03 | C |
| Bàn giao | ❌ | — | Vẫn bắt tên + SĐT, không bắt mã vận đơn, không có `SelfDelivery` | BR-SHP-01 (🟡) | C |
| Giao thất bại | 🟡 | Loại thông báo riêng; theo dõi hoàn tiền | Không cần bằng chứng | BR-SHP-03 | C |
| Thông báo | 🟡 | Thêm loại: minh chứng, đã nhận tiền, giao thất bại, chờ hoàn, đã hoàn | Vẫn lưu ở lần `SaveChanges` thứ hai; chưa chống trùng, outbox, nhắc hạn | BR-NTF-01, 03, 04, 07 | E |
| Giao diện | 🟡 | Nhãn 3 trạng thái mới + "Chờ hoàn tiền"; nút Seller huỷ, Buyer xác nhận hoàn; bỏ nút Seller "Giao thành công" | Một bộ nhãn cho cả hai phía; timeline phẳng; chưa có "việc cần làm tiếp theo" | BR-NTF-06 | C |
| Admin | ❌ | History ghi `ActorType = Admin` | Không bắt lý do, không audit log | BR-ORD-12, BR-SEC-04 | C |
| Mã đơn | ✅ | `DH` + 8 ký tự ngẫu nhiên mật mã | Đơn cũ giữ mã cũ | BR-ORD-13 | E |
| Lộ dữ liệu | ❌ | — | Seller vẫn thấy SĐT/địa chỉ đầy đủ ngay khi đặt | BR-SEC-08 | C |
| Snapshot tin đăng | ❌ | — | Chưa lưu mô tả, tình trạng, bộ ảnh vào đơn | BR-PRD-09 | C |

## 4. Toàn bộ 96 rule

### Sản phẩm
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-PRD-01 | 🟡 | Đơn chỉ nhận số lượng 1; form đăng/sửa tin vẫn nhập số lượng (OQ-15) | E |
| BR-PRD-02 | ✅ | Chỉ `Active` đặt được | T |
| BR-PRD-03 | ✅ | `Reserved` khi tạo đơn | T, E |
| BR-PRD-04 | ✅ | `Sold` chỉ khi `Completed` | T, E |
| BR-PRD-05 | ✅ | Huỷ/thất bại → `Active`; `RowVersion` chặn cộng kho hai lần | T, E |
| BR-PRD-06 | ❌ | Chưa có luồng trả hàng | — |
| BR-PRD-07 | 🟡 | Index gồm `Delivered`; chưa gồm 4 trạng thái trả hàng/khiếu nại | E |
| BR-PRD-08 | ✅ | Chặn xoá, đổi giá khi có đơn đang giữ | C |
| BR-PRD-09 | ❌ | Chưa snapshot nội dung tin | C |
| BR-PRD-10 | ✅ | Tin không công khai không đặt được | T |

### Đơn hàng
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-ORD-01 | ✅ | Một state machine | T |
| BR-ORD-02 | ✅ | Server tính tiền | C |
| BR-ORD-03 | ✅ | Không mua hàng của mình | T |
| BR-ORD-04 | ✅ | Snapshot địa chỉ, ngân hàng | C |
| BR-ORD-05 | 🟡 | Có `ActionCode`, `ActorType`; thiếu mã transition, mã lý do, `Seq`, actor System | E |
| BR-ORD-06 | 🟡 | Có `RowVersion`; chưa tự thử lại | E |
| BR-ORD-07 | 🟡 | `Idempotency-Key` khi tạo đơn; action khác chỉ `complete` idempotent; key chưa hết hạn | T, E |
| BR-ORD-08 | ✅ | Seller không xác nhận `Delivered` | T, E |
| BR-ORD-09 | ✅ | Buyer huỷ đúng điều kiện | T, E |
| BR-ORD-10 | ✅ | Lý do từ chối enum | T |
| BR-ORD-11 | 🟡 | Seller/Admin huỷ được; chưa có System, chưa tính chỉ số | T, E |
| BR-ORD-12 | ❌ | Admin không bắt lý do, không audit | C |
| BR-ORD-13 | ✅ | Mã đơn mới | E |
| BR-ORD-14 | ✅ | `Returned` không terminal | T |
| BR-ORD-15 | ❌ | Chưa có đánh giá | — |

### Thanh toán
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-PAY-01 | ✅ | Trạng thái khởi tạo đúng | T |
| BR-PAY-02 | ✅ | Nội dung chuyển khoản | C |
| BR-PAY-03 | ❌ | URL tự do | C |
| BR-PAY-04 | ✅ | Guard đúng | T, E |
| BR-PAY-05 | ✅ | COD `Paid` khi Buyer/Admin xác nhận giao | C |
| BR-PAY-06 | ✅ | Số tiền bất biến | C |
| BR-PAY-07 | 🟡 | `RefundPending` đã có; chưa thu tài khoản nhận hoàn | T, E |
| BR-PAY-08 | 🟡 | Buyer xác nhận; thiếu minh chứng, tự xác nhận, leo thang | T, E |
| BR-PAY-09 | ✅ | Không giữ tiền | C |
| BR-PAY-10 | 🟡 | Báo minh chứng và đã nhận tiền; chưa có từ chối minh chứng | E |
| BR-PAY-11 | ❌ | Chưa có `reject-payment-proof` | — |

### Vận chuyển
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-SHP-01 | 🟡 | Có bàn giao; sai trường bắt buộc | C |
| BR-SHP-02 | 🟡 | Seller bị cấm; Admin chưa bắt lý do; chưa có Carrier | T, E |
| BR-SHP-03 | 🟡 | Thiếu bằng chứng | C |
| BR-SHP-04 | ✅ | Phí tính ở server | C |
| BR-SHP-05 | ❌ | Chưa có `ShipmentEvent` | — |
| BR-SHP-06 | ❌ | Chưa có provider interface | — |
| BR-SHP-07 | ✅ | Không role Shipper | C |
| BR-SHP-08 | ❌ | Chưa nhắc đơn giao chậm | — |
| BR-SHP-09 | ❌ | Chưa có luồng Admin sửa mã vận đơn | — |

### Trả hàng, Khiếu nại, Hạn chót, Uy tín (chưa bắt đầu)
| BR | TT | Ghi chú |
|---|---|---|
| BR-RET-01, BR-RET-02, BR-RET-03, BR-RET-04, BR-RET-05, BR-RET-06, BR-RET-07, BR-RET-08, BR-RET-09 | ❌ | Chỉ mới thêm giá trị enum `ReturnRequested`, `Returning`, `Disputed` |
| BR-DSP-01, BR-DSP-02, BR-DSP-03, BR-DSP-04, BR-DSP-05, BR-DSP-06 | ❌ | Chưa có entity, API, UI |
| BR-TMO-01, BR-TMO-02, BR-TMO-03, BR-TMO-04, BR-TMO-05, BR-TMO-06, BR-TMO-07 | ❌ | Chưa có job nền |
| BR-TRU-01, BR-TRU-02, BR-TRU-03, BR-TRU-04, BR-TRU-05, BR-TRU-06, BR-TRU-07, BR-TRU-08 | ❌ | Chưa có review, reputation |

### Thông báo
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-NTF-01 | 🟡 | Thêm 5 loại; chưa đủ ma trận | E |
| BR-NTF-02 | 🟡 | Có Which + link; thiếu hạn, hành động | C |
| BR-NTF-03 | ❌ | Không dedup | C |
| BR-NTF-04 | ❌ | Không outbox | C |
| BR-NTF-05 | 🟡 | Phần lớn không tự báo mình; thông báo chờ hoàn tiền gửi cả người thao tác | C |
| BR-NTF-06 | 🟡 | Timeline phẳng, một góc nhìn | C |
| BR-NTF-07 | ❌ | Chưa nhắc hạn | — |

### Bảo mật
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-SEC-01 | 🟡 | Phân quyền đủ; người ngoài vẫn nhận 403 thay vì 404 | T |
| BR-SEC-02 | 🟡 | Rate limit auth và tạo đơn; chưa cho upload, action, chat | C |
| BR-SEC-03 | 🟡 | Ảnh sản phẩm: magic bytes, đuôi theo MIME; chưa có upload minh chứng | E |
| BR-SEC-04 | ❌ | Không audit log | C |
| BR-SEC-05 | ❌ | Thông báo lưu riêng giao dịch | C |
| BR-SEC-06 | 🟡 | Fail-fast key mẫu; `appsettings.json` còn chuỗi kết nối cục bộ | C |
| BR-SEC-07 | ✅ | Che số tài khoản | C |
| BR-SEC-08 | ❌ | Lộ liên hệ sớm | C |
| BR-SEC-09 | ❌ | Chưa có endpoint/policy Admin riêng | C |
| BR-SEC-10 | ✅ | `decimal`, server tính | C |
| BR-SEC-11 | ✅ | Xoá mềm | C |
| BR-SEC-12 | ❌ | Chưa có tệp riêng tư | C |
| BR-SEC-13 | 🟡 | `nosniff`, đuôi mới theo allowlist; tệp cũ không được lọc, chưa tách origin | C |
| BR-SEC-14 | ❌ | Chưa có header bảo mật; nginx vẫn proxy `/swagger/` | C |

## 5. Hạn chế phát sinh từ đợt sửa

| # | Hạn chế | Hệ quả | Hướng xử lý |
|---|---|---|---|
| L1 | Chưa có "từ chối minh chứng" (PE02). Seller không thấy tiền chỉ còn cách từ chối đơn, và đơn chuyển `RefundPending` | Seller có thể kẹt trạng thái "cần hoàn tiền" dù chưa nhận tiền (minh chứng giả); chỉ Buyer/Admin gỡ được | Làm PE02 cùng đợt upload minh chứng (PASSDO-26, 27) |
| L2 | Hệ thống chưa thu tài khoản nhận hoàn | Hai bên phải tự trao đổi qua chat | PASSDO-27 |
| L3 | Đơn `Delivered` không tự hoàn tất, nay sản phẩm giữ `Reserved` đến khi Buyer bấm hoàn tất | Seller chờ vô hạn nếu Buyer im lặng | PASSDO-29 (ưu tiên) |
| L4 | Đơn `Delivered` cũ có sản phẩm đã `Sold` | Dữ liệu không đồng nhất | OQ-16 |
| L5 | Backend tin mọi proxy khi đọc `X-Forwarded-For` | Nếu mở thẳng cổng backend, rate limit theo IP bị giả mạo | Giới hạn `KnownNetworks` khi triển khai (PASSDO-37) |
| L6 | Smart App Control chặn DLL build trên máy dev | Test phải chạy trong container | Quyết định của chủ máy |

## 6. Backlog theo issue

| Issue | Nội dung | TT | Còn lại chính |
|---|---|---|---|
| PASSDO-22 | State machine | 🟡 | T21–T33 |
| PASSDO-23 | Đồng thời, idempotency, history | 🟡 | Tự thử lại, cột history còn lại, gom thông báo vào giao dịch |
| PASSDO-24 | Guard thanh toán, quyền `Delivered` | 🟡 | Admin bắt lý do |
| PASSDO-25 | Product ↔ Order, số lượng, mã đơn | 🟡 | Form số lượng, index 4 trạng thái mới |
| PASSDO-26 | Attachment, minh chứng | ❌ | Toàn bộ |
| PASSDO-27 | Hoàn tiền | 🟡 | Tài khoản nhận, minh chứng hoàn, PE02 |
| PASSDO-28 | Huỷ sau xác nhận | 🟡 | Chỉ số huỷ, lý do riêng |
| PASSDO-29 | OrderPolicy, job | ❌ | Toàn bộ |
| PASSDO-30 | Outbox, ma trận thông báo | ❌ | Mới thêm vài loại |
| PASSDO-31 | Timeline, nhãn góc nhìn | ❌ | Toàn bộ |
| PASSDO-32 | ShipmentEvent, provider | ❌ | Toàn bộ |
| PASSDO-33 | Trả hàng, khiếu nại | ❌ | Toàn bộ |
| PASSDO-34 | Admin, audit | ❌ | Toàn bộ |
| PASSDO-35 | Hãng vận chuyển | ❌ | Toàn bộ |
| PASSDO-36 | Đánh giá, uy tín | ❌ | Toàn bộ |
| PASSDO-37 | Hardening | 🟡 | Rate limit còn lại, header, 404, PII |
| PASSDO-38 | Fail-fast bí mật, docs | 🟡 | Chuỗi kết nối cục bộ, docs cũ |

Issue cũ 01–21: đánh giá ở [16](16-audit-issues-and-project.md) §2; mục "Cập nhật theo chuẩn business" đã thêm vào 03, 04, 07, 20.

## 7. Thứ tự đề xuất tiếp theo

1. Commit phần đã kiểm chứng.
2. PASSDO-26 + 27: tệp riêng tư, minh chứng thanh toán, PE02, tài khoản và minh chứng hoàn tiền (xử lý L1, L2).
3. PASSDO-29: job nền và hạn chót (xử lý L3).
4. PASSDO-30, 31: thông báo và timeline.
5. PASSDO-33, 34: trả hàng, khiếu nại, Admin (nên có Spec v1.0 trước).
6. PASSDO-32, 35, 36, 37.

## 8. Đã thay đổi gì trong code

| Nhóm | Thay đổi |
|---|---|
| Đơn hàng | `OrderStateMachine`; `seller-cancel`, `confirm-refund`; guard thanh toán; quyền `Delivered`; `Sold` ở `Completed`; chặn Buyer huỷ; mã đơn; `Idempotency-Key` |
| Database (3 migration mới) | `20261119000000_ExtendActiveOrderIndexWithDelivered`, `20261119132654_AddOrderRowVersion`, `20261130000000_AddIdempotencyKeysAndHistoryActor` |
| Bảo mật | Upload ảnh, `nosniff`, fail-fast `Jwt:Key`, rate limit |
| Frontend | Nút theo vai trò, bỏ ô số lượng ở Checkout, nhãn mới, gửi `Idempotency-Key` |
| Môi trường | `CLAUDE.md`, `scripts/check-env.ps1` |
