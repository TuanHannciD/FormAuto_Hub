# TESTING_STRATEGY

## Mục đích

Định nghĩa kỳ vọng validation theo loại thay đổi.

## Nhóm validation

### Build validation

Chạy build validation cho implementation changes bị ảnh hưởng.

Baseline đã triển khai:

- backend build
- test project build
- migration compile/design-time validation

### Unit tests

Dùng unit tests cho:

- business rules trong services
- answer generation modes
- credit deduction calculations
- top-up approval/rejection logic
- validation helpers
- AI prompt guard rules
- AI output validator rules
- AI credit multiplier calculations
- validation field bắt buộc của AI provider settings
- validation Base URL của AI provider

### Integration tests

Dùng integration tests cho:

- controller endpoints
- EF Core persistence
- transaction behavior
- credit ledger writes
- usage log writes
- admin top-up approval workflow
- AI provider settings persistence và masked response behavior
- AI prompt profile persistence
- AI generation audit persistence

### Runtime smoke tests

Runtime/browser/Done gate bắt buộc thuộc [QUALITY_GATES](agent/QUALITY_GATES.md). Các ca bên dưới bổ sung coverage nghiệp vụ, không định nghĩa gate song song.

#### Tài khoản Admin kiểm thử trên production

- Đăng nhập bằng `admin@formauto.local` tại [FormAuto Hub production](https://formautohub.servertun.pp.ua/login). Dùng tài khoản này cho các ca smoke đã được phép và cần quyền `Admin`.
- Trên workspace Windows gốc, lấy mật khẩu riêng tư từ bản lưu cục bộ được Git bỏ qua `artifacts/reports/ui-refinement-2026-10-28/baseline-public/app/smoke-debug.mjs`. Mật khẩu ở dòng ngay sau email tài khoản. Script lưu trữ chạy với localhost. Nếu thiếu bản lưu, lấy mật khẩu từ người quản lý tài khoản.
- Xác nhận `POST /api/auth/login` trả HTTP 200 với role `Admin` và `GET /api/admin/packages` trả HTTP 200. Giữ các bước kiểm dữ liệu ở chế độ chỉ đọc và đăng xuất phiên test khi xong.
- Đã kiểm chứng ngày 13/12/2026 trên production release `22d5aea`. Đăng nhập và đọc danh sách gói Admin đều đạt. Refresh token của phiên test đã được thu hồi sau khi kiểm tra.

### Kiểm tra hồi quy hết hạn phiên

Khi thay đổi xử lý authentication/session ở frontend:

- Chạy `npm run test:auth` tại `apps/web` để kiểm tra race refresh có kiểm soát và việc giữ phiên.
- Chạy `npx playwright test tests/auth-session.spec.ts` tại `apps/web` cho browser regression. Cấu hình Playwright trong repo dùng port 3000; có thể dùng cấu hình riêng để kiểm tra app đang chạy tại port 3020. Ghi rõ runtime và browser đã dùng.
- Xác minh dữ liệu phiên hết hạn kết thúc tại login với một thông báo hết phiên; không chuyển ngược về dashboard.
- Xác minh các request đồng thời dùng chung refresh, phản hồi đến muộn không xóa phiên đăng nhập mới và lỗi mạng/503 giữ nguyên phiên.
- Kiểm tra request JSON và blob có xác thực giới hạn số lần retry refresh; không suy ra blob đã được kiểm tra từ browser test chỉ dùng JSON.
- Xác minh thay refresh token bằng HTTP local thật khi thay đổi ảnh hưởng luồng này và xóa các test session row tạm.
- Báo riêng phản hồi browser giả lập/chặn-thay thế với kết quả HTTP backend thật. Báo hành vi nhiều tab riêng; test trong một trang không xác minh Web Locks phối hợp giữa các tab.

Bằng chứng bản sửa có ngày và các gate chưa chạy nằm tại `PHASE_7_CLOSEOUT.md#follow-up-sửa-hết-hạn-phiên--07102026`.

### Migration validation

Database changes phải validate:

- migration generation
- apply migration trên clean database
- apply migration trên existing test database khi phù hợp
- runtime database có table/column cần thiết trước các smoke test phụ thuộc chúng
- rollback hoặc recovery notes khi rollback khó

### Credit ledger tests

Verify:

- approved top-up tăng balance
- credit transaction được ghi
- tool usage trừ credits
- balance after transaction đúng
- failed submission refund behavior vẫn Deferred nếu chưa duyệt

### Usage log tests

Verify:

- form analysis log usage khi cần
- response generation log usage
- submission action log usage
- failed actions log status trung thực

### AI generation tests

Verify:

- admin AI provider settings không bao giờ trả raw API keys
- provider rỗng hoặc default model rỗng bị reject trước khi enable generation
- Base URL của AI provider sai format bị reject trước khi lưu
- OpenAI-compatible adapter không expose raw API key trong raw request audit đã lưu
- prompt auto-fill không trừ credit
- unsafe prompts bị reject trước provider calls
- invalid AI output schema bị reject
- choice-style answers ngoài stored options bị reject
- AI generation failed ghi audit state và trừ 0 credit
- partial AI generation chỉ lưu và tính credit cho preview hợp lệ
- Option 2 dùng multiplier 2
- Option 3 dùng multiplier 3
- AI generation ghi `GeneratedResponses`, `CreditTransactions`, `UsageLogs`, `AiGenerationRuns`, và `AiGenerationRunItems` khi áp dụng
- AI-generated `GeneratedResponses` vẫn read-only
- runtime AI adapter mặc định fail an toàn khi chưa có live adapter được duyệt
- deterministic AI adapter smoke chỉ chạy khi bật rõ bằng cấu hình local/test
- OpenAI-compatible adapter smoke chỉ chạy khi bật rõ bằng runtime configuration và có credential provider thật

### Submission validation tests

Verify:

- preview là bắt buộc trước submission
- confirmation là bắt buộc trước khi gửi
- số preview response giới hạn 1 đến 100 mỗi action
- submission job giới hạn 100 confirmed previews và batch tuần tự 10
- pause/cancel dừng tại batch boundary
- supported answer modes sinh preview payload hợp lệ
- unsupported question types fail an toàn
- submission logs được ghi

### Anti-abuse tests

Verify hệ thống reject hoặc không implement:

- captcha bypass
- proxy rotation
- fake accounts
- unauthorized form submission
- spam-scale batch sizes
- AI auto-submit
- prompt instruction cố ép câu trả lời nằm ngoài stored options

### Documentation sync review

Mọi docs change phải verify:

- matching `docs/ai` và `docs/vi` file tồn tại
- hard rules có ở cả hai bên
- Deferred items không bị promote ở bất kỳ layer nào
- không còn project name hoặc tech stack conflict cũ

## Báo cáo kiểm chứng

Dùng nhãn và trường evidence trong [QUALITY_GATES](agent/QUALITY_GATES.md).
