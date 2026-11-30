# PassDo — hướng dẫn cho agent

## Rule bắt buộc: kiểm tra môi trường trước khi làm

Trước khi sửa code, build, test, migrate hoặc chạy app trong một phiên làm việc, chạy:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\check-env.ps1
```

- Có dòng `[THIEU]`: báo người dùng, cài/khắc phục xong và chạy lại cho đến khi đạt rồi mới làm tiếp. Việc cài phần mềm trên máy phải được người dùng đồng ý.
- Chỉ sửa tài liệu thì không cần Docker engine.
- Khi dự án đổi yêu cầu (phiên bản SDK, Node, biến `.env` mới…), cập nhật `scripts/check-env.ps1` trong cùng thay đổi.

## Tham chiếu

- Cách chạy dự án: `README.md`.
- Chuẩn nghiệp vụ: `docs/business/` (bắt đầu từ `00-README.md`).
