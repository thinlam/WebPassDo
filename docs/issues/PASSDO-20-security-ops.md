# PASSDO-20 — Bảo mật và vận hành

## Trạng thái

- [ ] Đã làm
- [ ] Đã cập nhật thêm

## Hiện trạng

| Hạng mục | Nội dung |
| -------- | -------- |
| Backend | ✅ Exception middleware, health, CORS config, JWT. ⚠️ File upload content-type only. ❌ Rate limiting, login lockout |
| Frontend | ⚠️ Token trong store; 401 → logout. ❌ Không refresh retry; tránh log secret |
| Docker | ✅ Compose + volume DB + healthcheck + env secrets |
| Database | ✅ Backup cần quy trình ops (chưa document runbook đầy đủ trong issue này) |
| Việc tiếp theo | Rate limit, magic-byte upload, tách config Dev/Prod rõ hơn |

## Checklist Backend

- [ ] Rate limiting
- [x] Kiểm tra loại file (content-type) + size
- [ ] Magic-byte / không tin filename client
- [x] Authorization ownership
- [x] Global exception handling
- [ ] Structured logging đầy đủ (Serilog/enrichers)
- [x] Health check
- [ ] Backup DB runbook
- [x] CORS theo domain config
- [x] Secret từ env (không commit .env)

## Checklist Frontend

- [x] Không render HTML user tùy ý (React text)
- [ ] Xử lý token an toàn hơn + refresh
- [x] Session hết hạn → login
- [x] Chống double submit (một phần)
- [ ] Không log thông tin nhạy cảm

## Checklist Docker

- [x] Env-based config
- [x] Volume DB
- [x] Healthcheck
- [ ] Tách compose override Dev/Prod chuyên nghiệp hơn

## Definition of Done

**Partial — chưa hoàn thành** theo DoD roadmap.

## Cập nhật theo chuẩn business (2026-11-19)

- Đính chính checklist: "kiểm tra content-type" trước đây chưa đủ (giữ đuôi tệp do client đặt, chỉ tin header) — nay: đuôi lấy theo MIME đã xác minh, kiểm magic bytes, `X-Content-Type-Options: nosniff` cho `/uploads` (BR-SEC-03, BR-SEC-13).
- [x] Rate limit cho `/api/auth/*` và `POST /api/orders` (BR-SEC-02).
- [x] Production từ chối khởi động nếu `Jwt:Key` còn giá trị mẫu (BR-SEC-06).
- [ ] Còn lại: tách origin cho `/uploads`, tệp minh chứng riêng tư (BR-SEC-12), audit log, header bảo mật.
