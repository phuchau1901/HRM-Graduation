# Ảnh minh chứng đơn nghỉ phép

## Nghiệp vụ

Người gửi có thể đính kèm ảnh khi tạo đơn hoặc bổ sung khi đơn đang PENDING/APPROVED, kể cả đơn quá khứ đã được duyệt và kỳ công đã khóa. Ảnh bổ sung không thay đổi ngày nghỉ, nội dung đơn, version leave/approval, kết quả duyệt, số dư phép hay snapshot công/lương. Không tạo lại workflow hoặc trừ phép lần nữa.

Ảnh chỉ được thêm mới, không có API sửa/xóa ảnh cũ. Metadata giữ người tải, timestamp UTC và trạng thái đơn tại lúc tải; UI ghi “Bổ sung sau duyệt” cho ảnh tải khi APPROVED. Không cho upload vào REJECTED/CANCELLED/CANCELLATION_PENDING. Người quản lý không tải ảnh thay người gửi, dù có scope ALL.

## Lưu trữ và Migration

Chưa có kho upload/attachment ở Leave hay hệ thống file storage dùng chung. Thêm đúng một bảng `leave_evidences`, FK RESTRICT tới leave_requests và users; `content` là MEDIUMBLOB, không lưu trong wwwroot/ổ tạm Railway. Không cần cấu hình bucket hoặc public URL. Metadata có filename, MIME suy từ chữ ký file, length, SHA256, uploaded_by, uploaded_at_utc, leave_status_at_upload. Unique (leave_request_id, sha256) chống lưu trùng khi retry. Danh sách chỉ SELECT metadata, không tải blob.

Migration cần duyệt/chạy có chủ ý: **20261207021409_AddLeaveEvidence**. SQL review tại `database/migrations/20261207021409_AddLeaveEvidence.sql`. Không tự apply hoặc deploy. BLOB tăng dung lượng database/backup; giới hạn mỗi đơn 5 ảnh, mỗi ảnh 5 MiB, toàn đơn 10 MiB. Hạ tầng proxy và MySQL packet cần cho phép kích thước này. HTTP multipart tổng tối đa11 MiB để có phần overhead. Ảnh vẫn được bảo vệ bởi JWT + quyền đọc, không có URL công khai.

## API

Tất cả endpoint yêu cầu JWT. Tên multipart field là **files**, lặp lại field để gửi nhiều ảnh; để HTTP client tự tạo Content-Type boundary. Chỉ nhận .png/.jpg/.jpeg/.webp có chữ ký file tương ứng; không nhận SVG, HTML, PDF hoặc các file khác. Có kiểm tra chữ ký/kích thước/tên file; không giải mã/re-encode hoặc cung cấp virus scanner.

| Method / Route | Quyền và body | Response |
|---|---|---|
| POST `/api/leave-requests` | JSON cũ, WEB_LEAVE_REQUESTS NEW | Giữ nguyên contract cũ |
| POST `/api/leave-requests/with-evidence` | multipart: leaveTypeId, fromDate, toDate, reason, files (tùy chọn); WEB_LEAVE_REQUESTS NEW, chính chủ ACTIVE, không scope NEW | 201 WorkflowReceipt `{id,approvalId,status,version}`; leave/balance/approval/ảnh/audit cùng transaction |
| POST `/api/leave-requests/{id}/evidence` | multipart files (bắt buộc); WEB_LEAVE_REQUESTS UPDATE, chính chủ tài khoản ACTIVE; không scope UPDATE | 200 `{success:true,data:[metadata]}`; chỉ PENDING/APPROVED |
| GET `/api/leave-requests/{id}/evidence` | Quyền VIEW đọc theo đơn như dưới | 200 `{success:true,data:[metadata]}` |
| GET `/api/leave-requests/{id}/evidence/{evidenceId}/file` | Cùng quyền đọc; evidence phải thuộc đúng leaveId | Binary download attachment, MIME thực, nosniff, CSP sandbox, Cache-Control no-store |

Đọc ảnh: người gửi có WEB_LEAVE_REQUESTS VIEW được xem chính chủ; HR/manager có WEB_LEAVE_REQUESTS VIEW phải trong scope VIEW; hoặc có WEB_APPROVALS VIEW và được API approval detail cho phép xem phiếu tương ứng theo scope. Không cần đồng thời VIEW cả hai màn hình. Không ẩn UI thay thế authorization. Ngoài scope hoặc không phải chủ đơn khi upload trả404, thiếu screen action403, file/body không hợp lệ400/413, trạng thái/quota/concurrency409. Quyền VIEW và Scope của danh sách/chi tiết Leave cũ giữ nguyên.

Metadata:

```json
{
  "id": 1,
  "fileName": "bien-lai.png",
  "contentType": "image/png",
  "length": 102400,
  "uploadedBy": "employee-user",
  "uploadedAtUtc": "2026-12-07T02:00:00Z",
  "leaveStatusAtUpload": "APPROVED"
}
```

Upload retry cùng nội dung trả metadata đã có, không tạo ảnh/audit trùng và không tiêu quota thêm. Uploads cùng đơn được serialize bằng row lock leave_requests trong transaction, kiểm tra quota lại trong lock. Không tăng leave.Version để minh chứng không làm stale bước duyệt/hủy. Audit `LEAVE_EVIDENCE_ADDED` chỉ chứa id/length/status, không lưu ảnh, filename y tế hoặc nội dung nhạy cảm.

## Frontend

My Leave: chọn ảnh ngay form tạo; có ảnh thì gọi with-evidence atomically, không có ảnh giữ JSON POST. Chi tiết đơn PENDING/APPROVED của chính mình có UPDATE cho bổ sung. Chi tiết ở Team Leave/Leave Management và Approval Center có danh sách ảnh + preview/download qua fetch có JWT, không dựng link public/static. Object URL bị revoke khi đóng/đổi đơn; file không hiện trực tiếp trong danh sách nhân viên hay logs.

## Kiểm thử

LeaveEvidenceTests: multipart create, binary/metadata/audit; supplement sau duyệt không scope UPDATE, không đổi version/used balance; retry dedup; approver chỉ có Approval VIEW đọc được nhưng không upload hộ; ngoài phòng/đổi parent ID bị404; fake image/oversize/extension sai bị từ chối; workflow lỗi rollback cả leave và reservation/ảnh. Frontend test form upload multipart, supplement sau duyệt, lỗi server, read-only và Content-Type boundary.
