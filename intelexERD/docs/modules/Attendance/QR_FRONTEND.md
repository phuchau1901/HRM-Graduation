# QR điểm danh — Intelex frontend

Contract: [Attendance/API.md](https://github.com/phuchau1901/HRM-Graduation/blob/main/docs/modules/Attendance/API.md).

## Vị trí

- Trang đăng nhập: QR và form nằm liền trong một khung có đường kẻ giữa trên desktop; trên
  điện thoại xếp dọc trong cùng khung, có đường phân cách ngang.
- My Workspace → My Attendance: nút **Xem QR điểm danh**.
- Topbar: nút cùng tên, thu gọn thành icon ở màn hình nhỏ.

Hai nút mở chung popup dùng component `assets/js/components/attendance-qr.js`.
Màn My Attendance vẫn cần `WEB_MY_ATTENDANCE/VIEW`; việc xem mã không đòi
`WEB_QR_SESSIONS/VIEW` vì API display là public. Không thay quyền punch.

## Dữ liệu và vòng đời

Chỉ GET `/api/qr-sessions/display?lifetimeSeconds=60`, thêm `locationCode` khi
người dùng chọn địa điểm. Danh sách lấy từ GET `/api/qr-sessions/locations`
  với response `{success:true,data:[{code,name}]}`; dropdown hiển thị tên và gửi
  code, mặc định chọn mục đầu tiên. Cả hai endpoint không gửi Authorization,
  kể cả đang đăng nhập.
Không gọi POST tạo phiên QR hoặc API quản trị lấy danh sách. Không có địa điểm
hoặc lỗi cấu hình thì hiển thị thông báo, cho tải lại; không tự tạo địa điểm.
Phần **Chọn địa điểm** dùng select theo danh sách API, nút **Áp dụng** lấy QR
cho địa điểm đã chọn. Không hiển thị nút làm mới thủ công; QR tự đổi khi hết hạn.

API trả session/token; frontend mã hóa đúng JSON:
`{qrSessionId:session.id,qrToken:token}` bằng thư viện qrcode, xử lý ngay trên
trình duyệt. Encoder build vào `assets/js/dist/attendance-qr-encoder.js`, tải
riêng khi cần. Không gửi token sang dịch vụ tạo QR ngoài, không lưu token vào
storage, URL trang hoặc logs.

Hiển thị tên địa điểm, thời gian còn lại và thanh thời gian giảm dần theo
validFromUtc/expiresAtUtc; thanh và chữ chuyển đỏ khi còn từ 1 đến 5 giây. Gọi GET lại tại expiresAtUtc; không
request mỗi giây (chỉ countdown UI). Mã hết hạn được xóa khỏi canvas trước khi
đổi. Lỗi retry sau 10 giây; 429 chờ 60 giây. Thao tác thủ công có cooldown để
tránh gọi liên tục. Khi ẩn trang thì dừng timer/abort; khi hiển thị thì lấy lại
mã. Đóng/đổi popup hoặc rời login dừng request, dọn timer và xóa canvas.

QR dùng chung cho địa điểm, không phải OTP đăng nhập. Người quét vẫn cần JWT,
nhân viên liên kết, quyền WEB_MY_ATTENDANCE/UPDATE và đáp ứng quy tắc QR/GPS,
ca làm việc do backend xác minh. Không tự check-in/out khi hiển thị QR.

## Kiểm tra

`node --test tests/attendance-qr.test.js tests/attendance-management.test.js tests/auth.test.js`
và `npm run build`. Chrome với API giả lập kiểm tra nội dung QR trên từng
module canvas so với payload chuẩn, anonymous header, tự xoay khi hết hạn,
địa điểm/lỗi/retry, đăng nhập, hai nút mở popup, cleanup, không lưu token và
responsive desktop/mobile. Không có thay đổi backend, migration hoặc deploy.

## Trang quản lý QR và cấu hình chấm công

- Đường dẫn chuẩn: `#/admin/qr-sessions` (menu Administration → QR chấm công).
- `#/screens/WEB_QR_SESSIONS` tự chuyển sang đường dẫn chuẩn.
- `#/admin/settings?tab=attendance` chuyển sang
  `#/admin/qr-sessions?tab=attendance`; System Settings không còn tab Chấm công.
- Tab **QR chấm công** cần `WEB_QR_SESSIONS/VIEW`, hiển thị QR hiện tại và danh
  sách metadata qua GET `/api/qr-sessions?page=...&pageSize=20` có JWT. Không
  hiển thị/lưu token trong bảng; phiên ACTIVE đã quá expiresAtUtc ghi Hết hạn.
- Tab **Chấm công** dùng lại form/validation/version/API cấu hình hiện có:
  GET/PUT `/api/system-settings/attendance`, vẫn cần `WEB_SYSTEM_SETTINGS/VIEW`
  và UPDATE để lưu. Không cấp quyền sửa cấu hình từ quyền QR VIEW.
- Role chuyển mục **Chấm công** từ nhóm System Settings sang **QR chấm công**,
  giữ nguyên screen/action của backend. WEB_SYSTEM_SETTINGS vẫn là mã dùng
  chung với các tab cấu hình khác; việc đổi vị trí menu không tạo quyền mới.
- Chuyển tab sẽ dừng QR display và hủy request metadata cũ. Có xác nhận khi
  form cấu hình chưa lưu, khóa tab trong lúc lưu. Link cũ không tạo menu trùng.

Kiểm tra thêm `tests/qr-sessions.test.js` và Chrome với API giả lập: redirects,
QR-only/Settings-only, lưu cấu hình đúng endpoint, cleanup khi chuyển tab và
responsive. Không đổi quyền backend, không migration hoặc deploy.
