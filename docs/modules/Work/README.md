# Work — Ca và lịch làm việc

[API](API.md) · [Lịch tuần/tháng, bulk, preview, copy, export](WORK_SCHEDULES.md)

Module sở hữu ShiftsController, WorkSchedulesController, WorkScheduleService, WorkScreens và DTO ca/lịch. Frontend nằm tại `web-admin/src/work/`: WorkWorkspace và WorkScheduleCalendar. Nhóm giao diện Attendance & Timekeeping, giữ URL frontend cũ để không làm hỏng bookmark.

Quyền WEB_SHIFTS và WEB_WORK_SCHEDULES giữ nguyên. Scope theo action VIEW/NEW/UPDATE/DELETE/EXPORT, snapshot, transaction, audit và notification giữ nguyên. AttendanceOperationsService và AttendanceRules thuộc module Attendance. System chỉ cung cấp cấu hình chung, password policy và audit dùng chung.

Entity/Fluent Shift, WorkSchedule chuyển file vào Work/Entities và Work/Configurations; giữ namespace/persistence mapping Attendance cũ để bảo toàn EF migration/snapshot, không tạo entity/table thay thế hoặc đổi schema. Việc tách controller/service/DTO là thay đổi tổ chức source, không thay đổi database.

Không có endpoint trùng, không có Migration mới, không apply Migration hoặc deploy Railway.

Tự động phân lịch hàng tháng: cấu hình `autoScheduleEnabled` trong GET/PUT `/api/system-settings/attendance` (mặc định true). Job Work chạy từ 00:00 ngày cuối tháng giờ Việt Nam để tạo toàn bộ tháng kế tiếp, lặp mẫu tuần đã kết thúc gần nhất của từng nhân viên ACTIVE còn hợp đồng ACTIVE. Chỉ điền ngày trống, không ghi đè; chạy bù muộn chỉ xử lý ngày/ca chưa bắt đầu của tháng hiện tại. [Chi tiết lịch chạy, hợp đồng và retry](WORK_SCHEDULES.md).
