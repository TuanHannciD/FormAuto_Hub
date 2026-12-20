# FAH-PAYOS-001 — Khôi phục PayOS và kiểm tra giải mã

## Phạm vi và hiện trạng

Phương án được duyệt ngày 17/12/2026. Base `22d5aea677bcaad2d87d336ee16f225b40939256`. Code và kiểm thử ban đầu thực hiện trong checkout riêng `fix/payos-key-recovery-20261217`. Giữ các chỉnh sửa đã có ở checkout main. Release này không thay endpoint sản phẩm, trạng thái thanh toán, cơ chế cộng credit hay schema.

Khi phát triển local, production trả HTTP 530 / Cloudflare 1033 và SSH timeout hai lần. Sau đó đã truy cập lại qua địa chỉ VPS mới. Kết quả triển khai production nằm ở cuối hồ sơ. Đợt này chưa ghi nhận review độc lập cho thay đổi bảo mật và thanh toán.

## 1. Khôi phục PayOS qua API Admin hiện có

1. Khi VPS truy cập được, ghi nhận release thực tế, health, kết quả đọc PayOS, volume SQL/key, danh tính DB và thống kê thanh toán làm baseline. Đối chiếu dashboard PayOS. Xác nhận đúng tài khoản, Client ID, URL hoàn tất/hủy, trạng thái bật và hai khóa PayOS hợp lệ qua kênh bảo mật đã duyệt.
2. Sao lưu SQL và key ring theo cùng đợt, đồng thời lưu bản sao có bảo vệ của đúng bản ghi cấu hình PayOS. Chốt dữ liệu và phiên bản bản ghi trước khi ghi để có thể hoàn nguyên hẹp. Kiểm tra restore trên bản sao tách biệt trước khi thay đổi production. Bảo toàn cấu hình runtime dưới dạng sao lưu bảo mật riêng.
3. Dùng phiên Admin gọi thao tác cập nhật PayOS hiện có với cả hai trường thông tin xác thực. Giữ các thông số còn lại đã xác nhận. Không ghi payload, preview, token hoặc giá trị bí mật ra log. Handler lưu trước rồi mới dựng response, nên nếu HTTP báo lỗi cần đọc lại trạng thái đã lưu trước khi retry.
4. Xác nhận đọc cấu hình thành công, chỉ trả bản xem trước đã che, và thao tác cấu hình giữ nguyên lịch sử thanh toán và credit. Đối chiếu đơn chờ với PayOS trước khi xử lý. Giao dịch và webhook thử phải được phép riêng và ghi đúng một bút toán cộng credit dù gửi lại webhook. Không xử lý đơn chờ chỉ dựa vào dữ liệu trong SQL.
5. Nếu cần lùi, giữ key ring và dùng bản ghi đã bảo vệ làm phạm vi hoàn nguyên. Xác minh không đè thay đổi mới hơn. Trạng thái cũ có thể vẫn lỗi giải mã. Không restore đè cả database để rollback ứng dụng.

## 2. Cấu hình sao lưu và kiểm tra deploy

Lệnh kiểm tra của API `--verify-protected-data` thoát trước khi mở HTTP hoặc chạy migration. Lệnh xác minh đúng DB, không còn migration chờ, có bộ khóa sẵn và các giá trị PayOS, AI, Google OAuth lưu trong SQL đọc được. Lệnh không refresh token, gọi nhà cung cấp, gửi form hay tự tạo khóa. Chỉ xuất số lượng và loại lỗi đã lọc. Khi chạy thủ công đặt `FORMAUTO_EXPECTED_DATABASE`. Số lượng bằng 0 nghĩa là chưa có giá trị lưu ở nhóm đó.

Script deploy so volume trong Compose chuẩn bị chạy với volume đang gắn vào API và SQL, chạy kiểm tra giải mã và migration bằng image ứng viên, tạo bộ backup SQL/key được kiểm checksum và mã hóa, tạo lại container qua Compose rồi kiểm giải mã lần nữa trước khi ghi release được nghiệm thu. Nếu kiểm tra sau deploy lỗi, container mới có thể đang chạy trong khi `.deploy/current-release` vẫn ghi release đã nghiệm thu gần nhất. Kiểm tra nhãn image thực tế. Chỉ rollback image sau khi xác nhận image cũ đọc được schema và các khóa hiện dùng. Giữ nguyên cả hai volume.

Hạ tầng cần Docker Compose, Python 3, công cụ GNU và GnuPG. VPS hiện tại dùng `.deploy/backup.env` dưới `DEPLOY_PATH`, thuộc tài khoản deploy với mode 0600. `FORMAUTO_BACKUP_CONFIG` chỉ định file khác nếu đã đặt. Nếu biến này chưa đặt và `/etc/formauto/backup.env` tồn tại, script ưu tiên file đó. File cấu hình có các dòng `TÊN=giá_trị` theo đúng tên biến sau:

- `APP_DB` là tên DB production đã đối chiếu độc lập.
- `BACKUP_ROOT` là thư mục staging có sẵn, thuộc tài khoản deploy và mode 0700.
- `BACKUP_STORAGE=vps` cho phép lưu gói trong thư mục thật thuộc tài khoản deploy, mode 0700. `BACKUP_STORAGE=mounted` yêu cầu đích là mount và là mặc định nếu bỏ biến này.
- `BACKUP_DESTINATION` là đích lưu đã cấu hình. Trên VPS này dùng `/home/deploy/formauto-backups/predeploy/archives`. Thư mục staging là `/home/deploy/formauto-backups/predeploy/staging`. Không lưu archive vào volume SQL hoặc volume Data Protection.
- `BACKUP_RECIPIENT` là fingerprint đầy đủ của khóa công khai mã hóa backup đã duyệt, được nhập vào GnuPG keyring của tài khoản deploy. Khóa riêng để mở backup lưu nơi khác.

Script dùng SQL `COPY_ONLY, CHECKSUM` và `RESTORE VERIFYONLY`, kiểm SHA-256 bộ khóa trước/sau bản SQL, rồi mã hóa gói trước khi xuất ra nơi lưu. Script kiểm tra đích trước khi tạo backup và trước khi ghi gói. Gói chỉ mang tên cuối cùng sau khi mã hóa thành công. Khi lỗi có thể còn bản staging với quyền hạn chế. Giữ bản backup tốt trước đó và đọc log staging qua kênh bảo mật. Gói hiện bao gồm SQL và key XML. Cần sao lưu cấu hình runtime, khóa riêng chứng chỉ và file bằng chứng Google riêng theo cùng hồ sơ phục hồi.

Để chạy định kỳ, cấu hình systemd service do người vận hành quản lý. Dùng file cấu hình trên làm environment file, chạy bản script đã review cố định phiên bản, và đặt riêng `DEPLOY_PATH`. Chốt nhịp timer theo mức mất dữ liệu chấp nhận được và gửi lỗi tới kênh có người theo dõi. Script deploy đã gọi backup trước khi tạo lại container. Lịch, mount ngoài VPS và nơi nhận cảnh báo phụ thuộc hạ tầng, chưa được cài hay kiểm chứng bởi nhánh này.

Trước lần deploy đầu tiên, diễn tập mở gói mã hóa, kiểm `SHA256SUMS`, restore trên môi trường tách biệt rồi chạy kiểm giải mã với kết nối nhà cung cấp bên ngoài bị chặn. Thử cố ý thiếu hoặc sai khóa để xác nhận quy trình dừng. SQL VERIFYONLY chưa chứng minh ứng dụng đọc được dữ liệu sau restore.

## 3. Bật chứng chỉ sau khi diễn tập thành công

Giữ bộ khóa lịch sử và content root hiện tại của API. File override Compose tùy chọn `/etc/formauto/docker-compose.key-protection.yml` mount chỉ đọc thư mục chứng chỉ do người vận hành cấp vào API. Volume Data Protection hiện tại giữ nguyên. Đặt `DataProtection__CertificatePath` và `DataProtection__CertificatePasswordFile` theo đường dẫn trong container. Khi đổi chứng chỉ, giữ chứng chỉ cũ kèm khóa riêng qua `DataProtection__PreviousCertificates__0__Path` và `DataProtection__PreviousCertificates__0__PasswordFile`, tăng chỉ số nếu có nhiều bộ. Lưu khóa riêng và file mật khẩu riêng với quyền phù hợp, đồng thời có bản phục hồi bảo mật. Lệnh kiểm tra deploy và API cần dùng cùng cấu hình.

Khóa có sẵn vẫn đọc theo định dạng cũ. Chứng chỉ đang bật chỉ bảo vệ khóa sinh mới. Kiểm thử cả hai định dạng trước triển khai và khi đổi chứng chỉ. Sau khi đã ghi dữ liệu bằng khóa mới được chứng chỉ bảo vệ, lùi về image từ trước tính năng này có thể làm dữ liệu đó không đọc được. Giữ một release tương thích và chứng chỉ cũ để rollback. Giữ lại khóa và chứng chỉ còn được dữ liệu hoặc backup tham chiếu.

Xác minh production có file bằng chứng gửi Google Forms ngoài SQL hay không trước khi diễn tập chuyển VPS. Bảo toàn file và tham chiếu trong DB trước khi gắn volume riêng. Nhánh này chưa xác nhận có file đã mất và chưa di chuyển các file đó.


## Kiểm chứng local ngày 17/12/2026

- HTTP thật trên loopback qua controller Admin, với EF InMemory và dữ liệu PayOS giả, tái hiện HTTP 500 khi sai bộ khóa, xác minh cập nhật thành công và HTTP 200 chỉ trả preview đã che, rồi hoàn nguyên bản ghi cấu hình cũ mà giữ nguyên đơn và credit thử.
- Ca chứng chỉ xác minh đọc khóa cũ, bảo vệ khóa mới và đổi chứng chỉ trong khi giữ chứng chỉ trước.
- Mô phỏng deploy qua các ca sai volume, kiểm tra trước lỗi, backup lỗi, kiểm tra sau lỗi và ca thành công. Mô phỏng backup qua các ca mất mount, SQL lỗi, bộ khóa thay đổi và ca mở gói thành công kèm xác minh checksum.
- CLI chỉ đọc trên SQL local chặn DB còn migration chờ, tên DB không đúng và thư mục khóa thiếu. Lệnh không tạo thư mục khóa. Chính sách chạy lệnh đã chặn chuỗi dựng/dọn SQL tạm. Ca HTTP dùng InMemory, nên diễn tập restore SQL vẫn chưa được thực hiện.
- Ghi PayOS production, diễn tập restore, cấu hình kho ngoài VPS, lịch backup/cảnh báo, cài chứng chỉ và thử thanh toán thật vẫn bị chặn hoặc chưa chạy.

## Khôi phục production ngày 17/12/2026

- Cập nhật host trong GitHub Environment production và xác minh fingerprint ECDSA đã ghim với endpoint mới. Fingerprint của workflow đã khớp. Đợt khôi phục chưa push code, kích hoạt workflow hay deploy release mới.
- Tạo bộ sao lưu SQL và key ring theo cùng đợt trên VPS và kiểm bằng checksum. Restore thành công vào SQL Server local tách biệt và diễn tập hoàn nguyên đúng bản ghi PayOS. Đã dọn database và file backup tạm trên local.
- Xác minh thông tin PayOS được cung cấp bằng phản hồi có chữ ký cho một đơn hiện có. Cập nhật riêng bản ghi cấu hình PayOS qua API Admin sẵn có. Phiên Admin độc lập đọc HTTP 200 sau lỗi HTTP 500 trước đó. SQL xác nhận cả hai giá trị mã hóa đã thay đổi và các thông số còn lại được giữ nguyên. Phản hồi lịch sử thanh toán giữ nguyên.
- Đối soát chỉ đọc xác nhận một đơn PayOS đã thanh toán nhưng ứng dụng vẫn ghi chờ. Sáu đơn chờ còn lại chưa xác minh được. Lượt đối soát chưa đổi đơn, số dư hay webhook. Chưa thực hiện giao dịch thử mới.
- VPS chưa có cấu hình kho backup ngoài máy chủ tại thời điểm kiểm tra. Release bảo vệ deploy vẫn cần cấp kho backup, diễn tập restore từ kho đó và review độc lập.

## Xử lý một đơn PayOS trên production ngày 18/12/2026

- Xác minh đúng một đơn PayOS chờ có giá trị 2.000₫ qua phản hồi có chữ ký của PayOS. Mã đơn và mã link khớp, số tiền được thanh toán đủ, và SQL chưa có bút toán credit tham chiếu đơn.
- Diễn tập hai lần chạy đồng thời trên bản SQL Server tách biệt. Một lần cộng 100 credit, lần còn lại nhận diện đơn đã xử lý. Tác vụ production áp dụng giao dịch cho đúng một đơn dưới khóa tài khoản, dùng service credit hiện có. Việc đối soát không ghi metadata webhook giả.
- Xác minh độc lập trạng thái Paid / Approved, đúng một bút toán TopupApproved trị giá 100 credit, số dư và tổng credit nạp tăng 100. Danh sách thanh toán Admin và doanh thu trả HTTP 200. API chi tiết từng giao dịch trả HTTP 500. Đợt này chưa sửa API đó.
- Giữ biên nhận thao tác trong thư mục bảo vệ trên VPS. Đã gỡ chương trình tạm khỏi container đang chạy và dọn database cùng bản sao backup thử trên local.

## Triển khai production ngày 20/12/2026 (giờ Việt Nam)

- Release `afa11925509a3b6ababa07da978f61d8824e7b1f` chứa bản sửa chi tiết giao dịch `bbc49a1`. EF Core không dịch được điều kiện lọc ID lặp sau khi dựng DTO trả về. Bản sửa giữ điều kiện lọc ngay trên bản ghi thanh toán trước khi dựng kết quả. Bản sửa không thêm migration.
- Trước khi deploy, theo xác nhận của người dùng, đã gỡ hai giá trị OAuth không đọc được của một liên kết NCKH cũ. Tài khoản, định danh đăng nhập Google và dữ liệu khảo sát được giữ nguyên. Image ứng viên đọc được hai giá trị PayOS và một giá trị AI. Không còn token Google OAuth đã lưu để kiểm tra.
- [Workflow production lần hai](https://github.com/TuanHannciD/FormAuto_Hub/actions/runs/50220053390/attempts/2) thành công. Workflow ghi gói SQL và bộ khóa đã mã hóa vào kho Windows tạm. Gói của lần deploy đã mở được trên Windows và các checksum trùng khớp. Một gói trước đó từ cùng kho tạm đã được restore và kiểm tra trên SQL Server local tách biệt.
- Sau khi gỡ `/etc/formauto/backup.env` và đóng cầu nối Windows, API, web và SQL đều hoạt động tốt trên đúng release. Chi tiết đơn đã đối soát 2.000₫ / 100 credit trả HTTP 200 với trạng thái Paid / Approved. Mã không tồn tại trả 404 và yêu cầu chưa đăng nhập trả 401. API danh sách thanh toán, cấu hình PayOS và doanh thu trả 200.
- Ca thanh toán/webhook mới và việc đối soát sáu đơn chờ còn lại nằm ngoài lượt nghiệm thu release này. Trước lần deploy tiếp theo cần cấu hình một đích backup ngoài VPS. Kho dài hạn, lịch sao lưu và việc bật chứng chỉ Data Protection vẫn chưa được triển khai.

## Sao lưu ngay trên VPS trước deploy ngày 21/12/2026

- Quy trình deploy chuyển sang tạo gói SQL cùng bộ khóa đã mã hóa ngay trên VPS trước mỗi release. Đã thiết lập một lần file `.deploy/backup.env` có mode 0600 và thư mục staging, archive có mode 0700, đều thuộc tài khoản deploy. Lần triển khai thông thường chỉ cần push khi CI và các bước kiểm tra release đều qua.
- Đã chạy script mới đối với release đang hoạt động mà không thay container. Script tạo gói mode 0600, SQL kiểm tra backup thành công và gói mở được để đối chiếu checksum độc lập. Đã dọn các bản sao kiểm chứng. API vẫn trả Healthy và qua bước kiểm tra giải mã.
- Mô phỏng xác nhận luồng sao lưu VPS thành công và không thay container khi quyền thư mục sai, kho ở chế độ mount chưa được gắn hoặc mã hóa thất bại. Lần chạy workflow GitHub đầu tiên qua quy trình mới còn chờ push.
- VPS giữ các file backup hoàn chỉnh trong thư mục archive. Lịch sao chép và thời hạn giữ bản ngoài VPS chưa được thiết lập. Nếu mất VPS hoặc ổ đĩa thì gói lưu cùng máy có thể mất theo.
