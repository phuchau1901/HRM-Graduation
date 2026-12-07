# Minh chứng nghỉ phép — tích hợp frontend

Contract backend: [EVIDENCE.md](https://github.com/phuchau1901/HRM-Graduation/blob/main/docs/modules/Leave/EVIDENCE.md).

- Form tạo nghỉ phép ở My Leave có chọn nhiều ảnh và xem trước trước khi gửi.
  Không chọn ảnh giữ POST JSON `/api/leave-requests`; có ảnh gửi một multipart
  `/api/leave-requests/with-evidence`, không tạo đơn rồi upload ở request thứ hai.
- Chi tiết đơn chính chủ PENDING/APPROVED có `WEB_LEAVE_REQUESTS/UPDATE` cho
  bổ sung ảnh bằng POST `/api/leave-requests/{id}/evidence`. Không gửi version,
  không gọi lại workflow hay điều chỉnh số dư. Lỗi giữ ảnh đã chọn để thử lại.
- Chi tiết nghỉ phép và Approval Center đọc metadata bằng GET evidence.
  Approval Center dùng `referenceId` của LEAVE/LEAVE_CANCELLATION, không dùng
  ID phê duyệt làm ID đơn. Chủ đơn có UPDATE được bổ sung cả khi mở chi tiết
  từ Approval Center; trạng thái dùng từ đơn nghỉ phép gốc, không lấy trạng thái
  phiếu duyệt thay thế. Tài khoản chỉ có `WEB_APPROVALS/VIEW` vẫn có thể đọc
  nếu backend cho phép, không đòi thêm quyền VIEW nghỉ phép ở frontend.
- Xem ảnh/tải xuống dùng GET `/api/leave-requests/{id}/evidence/{evidenceId}/file`
  có JWT và Blob URL, không dựng URL công khai. Chỉ chấp nhận MIME ảnh đã được
  hỗ trợ. Blob URL được thu hồi khi bỏ chọn/đóng ảnh/đổi popup/đóng popup.
- PNG/JPG/JPEG/WebP, tối đa 5 ảnh/đơn, 5 MiB/ảnh, 10 MiB/đơn. Frontend kiểm
  tra selection; backend quyết định chữ ký ảnh, quota tổng, chống trùng, owner,
  status và scope. Không có chức năng sửa/xóa ảnh đã tải. Metadata APPROVED
  có nhãn “Bổ sung sau duyệt”, timestamp theo giờ Việt Nam.

Source: `assets/js/pages/my-workspace/leave-evidence.js`, API client,
`assets/js/pages/approval-center/approvals.js` và cleanup trong dialog component.

Kiểm tra: `node --test tests/leave-evidence.test.js tests/approvals.test.js tests/my-leave.test.js`,
`npm test`, `npm run build`. Kiểm thử Chrome dùng transport giả lập cho JSON và
multipart create, bổ sung sau duyệt, quota error/retry, giữ nguyên version,
preview xác thực, thu hồi URL, owner/read-only, Approval VIEW-only và mobile.

Thay đổi này chỉ frontend; không áp migration, không seed hoặc deploy backend.
