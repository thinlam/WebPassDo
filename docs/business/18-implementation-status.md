# 18 — Hiện trạng triển khai: đã làm và chưa làm

| Mục | Giá trị |
|---|---|
| Version | 0.1 |
| Ngày | 2026-11-30 |
| Trạng thái | Draft |
| Owner | BA/SA |
| Nguồn tham chiếu | [15](15-business-rules-catalog.md) (96 rule), [12](12-redesign-blueprint.md) (backlog), code trên branch `feature/PASSDO-22-business-alignment` |

**Đây là nguồn hiện trạng mới nhất.** Cột *Hiện trạng* ở [11](11-gap-analysis-current-vs-target.md), [15](15-business-rules-catalog.md), [16](16-audit-issues-and-project.md) và mọi nhãn `[Hiện trạng]` trong [02](02-product-lifecycle.md)–[10](10-security-data-integrity.md) mô tả code **trước khi sửa** (commit `524a868`). Chuẩn đối chiếu vẫn là bản nháp: chưa có Spec v1.0 (OQ-01).

## 1. Chú giải và mức kiểm chứng

Trạng thái: ✅ đạt · 🟡 đạt một phần · ❌ chưa có hoặc đang vi phạm.

| Ký hiệu | Kiểm chứng bằng |
|---|---|
| **E** | Kịch bản đầu-cuối qua API trên Docker + SQL Server thật (30/11) |
| **T** | Unit test (92 unit + 1 integration pass trong container SDK .NET 8, 30/11) |
| **C** | Chỉ đọc code |

Giới hạn chung: giao diện đã chạy tự động trên Edge ẩn cho 10 luồng (đặt hàng chuyển khoản, minh chứng, giao hàng, trả hàng, khiếu nại, Admin, hoàn tiền, danh sách đơn, khổ điện thoại); các màn khác chưa thử; rate limit chưa thử vượt ngưỡng; thử đua huỷ/xác nhận 15 lượt chỉ thấy nhánh xác nhận thắng; job nền mới thử đầu-cuối nhánh quá hạn thanh toán, các nhánh khác qua unit test hoặc đọc code; `dotnet test` chạy trực tiếp trên Windows bị Smart App Control chặn.

## 2. Tổng hợp

| Domain | ✅ | 🟡 | ❌ | Tổng |
|---|---|---|---|---|
| PRD Sản phẩm | 8 | 2 | 0 | 10 |
| ORD Đơn hàng | 10 | 4 | 1 | 15 |
| PAY Thanh toán | 10 | 1 | 0 | 11 |
| SHP Vận chuyển | 2 | 3 | 4 | 9 |
| RET Trả hàng | 8 | 1 | 0 | 9 |
| DSP Khiếu nại | 3 | 3 | 0 | 6 |
| NTF Thông báo | 0 | 4 | 3 | 7 |
| TMO Hạn chót | 5 | 1 | 1 | 7 |
| TRU Uy tín | 0 | 0 | 8 | 8 |
| SEC Bảo mật | 6 | 5 | 3 | 14 |
| **Tổng** | **52** | **24** | **20** | **96** |

## 3. Rà lại danh sách "đã làm nhưng còn lệch chuẩn"

| Mục | Trạng thái | Đã làm | Còn lại | Rule | KC |
|---|---|---|---|---|---|
| State machine | ✅ | Bảng duy nhất gồm T01–T33; ngoài bảng → 409 | T16/T17 gộp chung, chưa có Carrier | BR-ORD-01, 14 | T, E |
| Xử lý đồng thời | 🟡 | `Orders.RowVersion`; xung đột → 409, không lưu gì | Chưa tự thử lại một lần | BR-ORD-06, BR-PRD-05 | E |
| Hoàn tiền | 🟡 | `RefundPending`; tài khoản nhận hoàn, minh chứng hoàn, tự xác nhận quá hạn | Leo thang Admin khi Seller không hoàn | BR-PAY-07, 08 | T, E |
| Thoát đơn | 🟡 | Seller/Admin huỷ kèm lý do; job tự huỷ quá hạn | Tính chỉ số huỷ; danh sách lý do riêng; loại thông báo riêng | BR-ORD-11 | T, E |
| Buyer huỷ | ✅ | Chặn huỷ khi đã gửi minh chứng | — | BR-ORD-09 | T, E |
| Minh chứng thanh toán | ✅ | Tải tệp riêng tư; Seller từ chối minh chứng | Chưa leo thang khi Seller không phản hồi | BR-PAY-03, 11 | T, E |
| Bàn giao | ❌ | — | Vẫn bắt tên + SĐT, không bắt mã vận đơn, không có `SelfDelivery` | BR-SHP-01 (🟡) | C |
| Giao thất bại | 🟡 | Loại thông báo riêng; theo dõi hoàn tiền | Không cần bằng chứng | BR-SHP-03 | C |
| Thông báo | 🟡 | Thêm loại: minh chứng, đã nhận tiền, giao thất bại, chờ hoàn, đã hoàn | Vẫn lưu ở lần `SaveChanges` thứ hai; chưa chống trùng, outbox, nhắc hạn | BR-NTF-01, 03, 04, 07 | E |
| Giao diện | 🟡 | Nhãn 3 trạng thái mới + "Chờ hoàn tiền"; nút Seller huỷ, Buyer xác nhận hoàn; bỏ nút Seller "Giao thành công" | Một bộ nhãn cho cả hai phía; timeline phẳng; chưa có "việc cần làm tiếp theo" | BR-NTF-06 | C |
| Admin | ✅ | Bắt lý do khi thao tác thay; audit log; trang khiếu nại và đơn quá hạn | Audit ngoài phạm vi đơn hàng | BR-ORD-12, BR-SEC-04 | T, E |
| Mã đơn | ✅ | `DH` + 8 ký tự ngẫu nhiên mật mã | Đơn cũ giữ mã cũ | BR-ORD-13 | E |
| Lộ dữ liệu | ❌ | — | Seller vẫn thấy SĐT/địa chỉ đầy đủ ngay khi đặt | BR-SEC-08 | C |
| Snapshot tin đăng | 🟡 | Mô tả, tình trạng, đường dẫn ảnh vào đơn | Giữ lại file ảnh khi Seller xoá | BR-PRD-09 | C |

## 4. Toàn bộ 96 rule

### Sản phẩm
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-PRD-01 | 🟡 | Đơn chỉ nhận số lượng 1; form đăng/sửa tin vẫn nhập số lượng (OQ-15) | E |
| BR-PRD-02 | ✅ | Chỉ `Active` đặt được | T |
| BR-PRD-03 | ✅ | `Reserved` khi tạo đơn | T, E |
| BR-PRD-04 | ✅ | `Sold` chỉ khi `Completed` | T, E |
| BR-PRD-05 | ✅ | Huỷ/thất bại → `Active`; `RowVersion` chặn cộng kho hai lần | T, E |
| BR-PRD-06 | ✅ | `Refunded` do trả hàng/khiếu nại → sản phẩm `Hidden` | T, E |
| BR-PRD-07 | ✅ | Index và tập đơn active gồm cả 4 trạng thái trả hàng/khiếu nại | E |
| BR-PRD-08 | ✅ | Chặn xoá, đổi giá khi có đơn đang giữ | C |
| BR-PRD-09 | 🟡 | Snapshot mô tả, tình trạng, đường dẫn ảnh; ảnh bị Seller xoá thì file không còn | C |
| BR-PRD-10 | ✅ | Tin không công khai không đặt được | T |

### Đơn hàng
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-ORD-01 | ✅ | Một state machine | T |
| BR-ORD-02 | ✅ | Server tính tiền | C |
| BR-ORD-03 | ✅ | Không mua hàng của mình | T |
| BR-ORD-04 | ✅ | Snapshot địa chỉ, ngân hàng | C |
| BR-ORD-05 | 🟡 | Có `ActionCode`, `ActorType` (gồm System); thiếu mã transition, mã lý do, `Seq` | E |
| BR-ORD-06 | 🟡 | Có `RowVersion`; chưa tự thử lại | E |
| BR-ORD-07 | 🟡 | `Idempotency-Key` khi tạo đơn; action khác chỉ `complete` idempotent; key chưa hết hạn | T, E |
| BR-ORD-08 | ✅ | Seller không xác nhận `Delivered` | T, E |
| BR-ORD-09 | ✅ | Buyer huỷ đúng điều kiện | T, E |
| BR-ORD-10 | ✅ | Lý do từ chối enum | T |
| BR-ORD-11 | 🟡 | Seller/Admin huỷ được; chưa có System, chưa tính chỉ số | T, E |
| BR-ORD-12 | ✅ | Admin thao tác thay người dùng bắt buộc lý do, ghi audit | T, E |
| BR-ORD-13 | ✅ | Mã đơn mới | E |
| BR-ORD-14 | ✅ | `Returned` không terminal | T |
| BR-ORD-15 | ❌ | Chưa có đánh giá | — |

### Thanh toán
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-PAY-01 | ✅ | Trạng thái khởi tạo đúng | T |
| BR-PAY-02 | ✅ | Nội dung chuyển khoản | C |
| BR-PAY-03 | ✅ | Minh chứng là tệp riêng tư do Buyer tải lên | T, E |
| BR-PAY-04 | ✅ | Guard đúng | T, E |
| BR-PAY-05 | ✅ | COD `Paid` khi Buyer/Admin xác nhận giao | C |
| BR-PAY-06 | ✅ | Số tiền bất biến | C |
| BR-PAY-07 | ✅ | `RefundPending`; Buyer nhập tài khoản nhận hoàn | T, E |
| BR-PAY-08 | 🟡 | Minh chứng hoàn, Buyer xác nhận, tự xác nhận quá hạn; chưa leo thang khi Seller không hoàn | T, E |
| BR-PAY-09 | ✅ | Không giữ tiền | C |
| BR-PAY-10 | ✅ | Báo minh chứng, đã nhận tiền, từ chối minh chứng | E |
| BR-PAY-11 | ✅ | Từ chối minh chứng có giới hạn số lần | T, E |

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

### Hạn chót
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-TMO-01 | ✅ | Key `OrderPolicy`, hạn lưu theo đơn (chưa có key nhắc hạn) | T, E |
| BR-TMO-02 | ✅ | Job kiểm tra lại trước khi áp, dùng `RowVersion` | T |
| BR-TMO-03 | ✅ | History actor System | T, E |
| BR-TMO-04 | 🟡 | Chạy theo lô; không có khoá toàn cục, dựa vào `RowVersion` | C |
| BR-TMO-05 | ✅ | Biên an toàn; xung đột thì để lượt sau | C |
| BR-TMO-06 | ✅ | Công tắc `JobsEnabled` | C |
| BR-TMO-07 | ❌ | Chưa lùi hạn sau thời gian ngừng | — |

### Trả hàng
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-RET-01 | ✅ | Chỉ trong cửa sổ trả hàng | T |
| BR-RET-02 | ✅ | Lý do, mô tả, bằng chứng, tài khoản nhận hoàn | T, E |
| BR-RET-03 | ✅ | Chấp nhận, từ chối, quá hạn → khiếu nại | T, E |
| BR-RET-04 | ✅ | Gửi trả kèm mã; quá hạn → hoàn tất | T, E |
| BR-RET-05 | 🟡 | Hoàn đủ số tiền; phí gửi trả chưa có cơ chế ghi nhận riêng | C |
| BR-RET-06 | ✅ | `Returned` + `RefundPending` | T, E |
| BR-RET-07 | ✅ | Một yêu cầu mỗi đơn; rút một lần | T |
| BR-RET-08 | ✅ | Không tự hoàn tất khi đang xử lý | T |
| BR-RET-09 | ✅ | Seller báo vấn đề kèm ảnh; im lặng → khiếu nại | C |

### Khiếu nại
| BR | TT | Ghi chú / còn thiếu | KC |
|---|---|---|---|
| BR-DSP-01 | ✅ | Buyer, Seller, System mở; một vụ đang mở mỗi đơn | T, E |
| BR-DSP-02 | 🟡 | Ảnh và văn bản, có giới hạn; chưa video | E |
| BR-DSP-03 | ✅ | Chỉ Admin; ba kết quả | T, E |
| BR-DSP-04 | 🟡 | Có hạn xử lý và cờ quá hạn; chưa có hạn phản hồi, nhắc hạn | C |
| BR-DSP-05 | ✅ | Bắt lý do, có audit | T, E |
| BR-DSP-06 | 🟡 | Bằng chứng không sửa/xoá được; chưa có chức năng Admin ẩn | C |

### Uy tín (chưa bắt đầu)
| BR | TT | Ghi chú |
|---|---|---|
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
| BR-SEC-03 | ✅ | Allowlist, magic bytes, giới hạn dung lượng, tên không do client đặt | E |
| BR-SEC-04 | 🟡 | `AuditLogs` cho thao tác đơn của Admin; chưa gồm sản phẩm, danh mục, cấu hình | T, E |
| BR-SEC-05 | ❌ | Thông báo lưu riêng giao dịch | C |
| BR-SEC-06 | 🟡 | Fail-fast key mẫu; `appsettings.json` còn chuỗi kết nối cục bộ | C |
| BR-SEC-07 | ✅ | Che số tài khoản | C |
| BR-SEC-08 | ❌ | Lộ liên hệ sớm | C |
| BR-SEC-09 | ✅ | `/api/admin/*` yêu cầu role Admin; thao tác thay mặt cần lý do | E |
| BR-SEC-10 | ✅ | `decimal`, server tính | C |
| BR-SEC-11 | ✅ | Xoá mềm | C |
| BR-SEC-12 | ✅ | Minh chứng lưu trong database, tải qua API có kiểm quyền (người ngoài 404) | E |
| BR-SEC-13 | 🟡 | `nosniff`, đuôi mới theo allowlist; tệp cũ không được lọc, chưa tách origin | C |
| BR-SEC-14 | ❌ | Chưa có header bảo mật; nginx vẫn proxy `/swagger/` | C |

## 5. Hạn chế đang còn

| # | Hạn chế | Hệ quả | Hướng xử lý |
|---|---|---|---|
| L12 | Seller xoá ảnh sản phẩm thì ảnh snapshot của đơn không còn xem được | Mất một phần bằng chứng | Sao chép ảnh vào kho riêng khi đặt đơn |
| L7 | Đơn chờ xác nhận minh chứng không tự chuyển | Chỉ hiện trong hàng đợi Admin | Đã có hàng đợi; Admin xử lý tay |
| L8 | Seller không hoàn tiền | Chỉ hiện trong hàng đợi Admin, chưa có chế tài | PASSDO-34 (khoá tài khoản) |
| L10 | Seller từ chối minh chứng sau khi quá `PaymentDueAt` | Job huỷ đơn ở lượt kế tiếp, Buyer không kịp gửi lại (đúng thiết kế PE02 nhưng gắt) | Quyết định có gia hạn không |
| L11 | Minh chứng cũ là đường link tự do | Hiển thị dạng link, không tự tải | Không cần xử lý thêm |
| L5 | Backend tin mọi proxy khi đọc `X-Forwarded-For` | Mở thẳng cổng backend thì rate limit bị giả mạo | PASSDO-37 |
| L6 | Smart App Control chặn DLL build trên máy dev | Test bằng `scripts/test-docker.ps1` | Quyết định của chủ máy |

Đã xử lý ở đợt PASSDO-33/34: L9 (đã có trả hàng và khiếu nại trước khi đơn tự hoàn tất).

Đã xử lý ở đợt trước: L1 (từ chối minh chứng), L2 (tài khoản nhận hoàn), L3 (tự hoàn tất), L4 (backfill hạn cho đơn cũ).

## 6. Backlog theo issue

| Issue | Nội dung | TT | Còn lại chính |
|---|---|---|---|
| PASSDO-22 | State machine | ✅ | — |
| PASSDO-23 | Đồng thời, idempotency, history | 🟡 | Tự thử lại, cột history còn lại, gom thông báo vào giao dịch |
| PASSDO-24 | Guard thanh toán, quyền `Delivered` | 🟡 | Admin bắt lý do |
| PASSDO-25 | Product ↔ Order, số lượng, mã đơn | 🟡 | Form số lượng, index 4 trạng thái mới |
| PASSDO-26 | Attachment, minh chứng | ✅ | — |
| PASSDO-27 | Hoàn tiền | 🟡 | Leo thang Admin, hạn gửi minh chứng hoàn |
| PASSDO-28 | Huỷ sau xác nhận | 🟡 | Chỉ số huỷ, lý do riêng |
| PASSDO-29 | OrderPolicy, job | 🟡 | Nhắc hạn, khoá toàn cục, bù thời gian ngừng, FE đếm ngược |
| PASSDO-30 | Outbox, ma trận thông báo | ❌ | Mới thêm vài loại |
| PASSDO-31 | Timeline, nhãn góc nhìn | ❌ | Toàn bộ |
| PASSDO-32 | ShipmentEvent, provider | ❌ | Toàn bộ |
| PASSDO-33 | Trả hàng, khiếu nại | 🟡 | Video, hạn phản hồi, nhắc hạn, phí trả hàng |
| PASSDO-34 | Admin, audit | 🟡 | Duyệt tin, khoá người dùng, audit ngoài đơn hàng |
| PASSDO-35 | Hãng vận chuyển | ❌ | Toàn bộ |
| PASSDO-36 | Đánh giá, uy tín | ❌ | Toàn bộ |
| PASSDO-37 | Hardening | 🟡 | Rate limit còn lại, header, 404, PII |
| PASSDO-38 | Fail-fast bí mật, docs | 🟡 | Chuỗi kết nối cục bộ, docs cũ |

Issue cũ 01–21: đánh giá ở [16](16-audit-issues-and-project.md) §2; mục "Cập nhật theo chuẩn business" đã thêm vào 03, 04, 07, 20.

## 7. Thứ tự đề xuất tiếp theo

1. PASSDO-30, 31: outbox, nhắc hạn, timeline hai góc nhìn.
2. PASSDO-32, 35: vận chuyển.
3. PASSDO-36, 37: uy tín, hardening.
4. CI chạy test tự động cho pull request.

Lỗi tìm được khi thử giao diện và đã sửa: trang đặt hàng gọi `/shipping/calculate` sai tên trường (luôn 400, lỗi có từ trước); mã tiếng Anh lộ ra giao diện; khung thao tác trống ở đơn đã kết thúc; danh sách đơn thiếu tab trạng thái mới. Còn lại: thiếu favicon (`/vite.svg` 404).

## 8. Đã thay đổi gì trong code

| Nhóm | Thay đổi |
|---|---|
| Đơn hàng | `OrderStateMachine`; `seller-cancel`, `confirm-refund`; guard thanh toán; quyền `Delivered`; `Sold` ở `Completed`; chặn Buyer huỷ; mã đơn; `Idempotency-Key` |
| Database (5 migration mới) | `20261119000000_ExtendActiveOrderIndexWithDelivered`, `20261119132654_AddOrderRowVersion`, `20261130000000_AddIdempotencyKeysAndHistoryActor`, `20261130030558_AddAttachmentsRefundAndDeadlines`, `20261130031445_AddReturnsDisputesAndAudit` |
| Bảo mật | Upload ảnh, `nosniff`, fail-fast `Jwt:Key`, rate limit |
| Frontend | Nút theo vai trò, bỏ ô số lượng ở Checkout, nhãn mới, gửi `Idempotency-Key` |
| Môi trường | `CLAUDE.md`, `scripts/check-env.ps1`, `scripts/test-docker.ps1` |
| Đợt PASSDO-33, 34 | Yêu cầu trả hàng, khiếu nại, phán quyết Admin, audit log, trang Admin, snapshot tin đăng |
| Đợt PASSDO-26, 27, 29 | Tệp riêng tư; từ chối minh chứng; tài khoản và minh chứng hoàn tiền; job hạn chót; `OrderPolicy` |
