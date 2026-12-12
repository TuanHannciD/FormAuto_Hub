import { expect, test, type Page } from "@playwright/test";

const order = { id: "ui-order", packageId: "ui-package", credits: 100, amount: 4000, status: "Pending", paymentMethod: "Manual", paymentNote: "Dữ liệu thử nghiệm", evidenceFileId: null, createdAt: "2026-12-12T00:00:00Z" };
const summary = { currentCreditBalance: 5, availableCreditBalance: 5, reservedCreditBalance: 0, totalCreditsDeposited: 5, totalCreditsUsed: 0, pendingTopupOrders: 1, recentTopupOrders: [order], recentUsageLogs: [] };

async function mockUser(page: Page, signedIn = true) {
  const session = { userId: "ui-user", fullName: "Người dùng thử nghiệm", email: "ui@example.test", role: "User", accessToken: "fixture-access", refreshToken: "fixture-refresh", accessTokenExpiresAt: new Date(Date.now() + 3600000).toISOString(), refreshTokenExpiresAt: new Date(Date.now() + 86400000).toISOString() };
  if (signedIn) {
    await page.addInitScript(value => localStorage.setItem("formauto.auth.session", JSON.stringify(value)), session);
  }
  await page.route("**/api/**", route => {
    const pathname = new URL(route.request().url()).pathname;
    if (pathname === "/api/auth/login") return route.fulfill({ json: session });
    if (pathname === "/api/dashboard/summary") return route.fulfill({ json: summary });
    if (pathname === "/api/packages") return route.fulfill({ json: [{ id: "ui-package", name: "Gói thử", credits: 100, price: 4000, isActive: true }] });
    if (pathname === "/api/topup-orders") return route.fulfill({ json: { items: [order] } });
    return route.fulfill({ status: 404, json: {} });
  });
}

test("QHD trang chủ giữ các mục chính trong cùng khung và giải thích 5 credit", async ({ page }) => {
  await page.setViewportSize({ width: 2560, height: 1289 });
  await page.goto("/");
  const bounds = await page.locator("#bang-gia").evaluate(section => {
    const cards = section.querySelector("article")?.parentElement?.getBoundingClientRect();
    const firstHeading = document.querySelector("h1")?.getBoundingClientRect();
    return { width: cards?.width, x: cards?.x, headingX: firstHeading?.x, document: document.documentElement.scrollWidth };
  });
  expect(bounds.width).toBeCloseTo(1440, 0);
  expect(bounds.x).toBeCloseTo(bounds.headingX!, 0);
  expect(bounds.document).toBe(2560);
  await expect(page.getByText(/tối đa 5 phản hồi theo quy tắc/i).first()).toBeVisible();
  await expect(page.getByRole("link", { name: "Xem gói nạp hiện có" })).toHaveAttribute("href", "/login?intent=top-up");
  await expect(page.getByText("2.000₫", { exact: true })).toHaveCount(0);
});

test("điều hướng thu gọn vẫn mở và đóng bằng bàn phím ở 1279 px", async ({ page }) => {
  await page.setViewportSize({ width: 1279, height: 800 });
  await page.goto("/");
  const toggle = page.locator("header summary");
  await expect(toggle).toBeVisible();
  await toggle.focus();
  await page.keyboard.press("Enter");
  await expect(page.getByRole("link", { name: "Hướng dẫn", exact: true })).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(toggle).toBeFocused();
  await expect(page.getByRole("link", { name: "Hướng dẫn", exact: true })).toHaveCount(0);
  await page.setViewportSize({ width: 1280, height: 800 });
  await expect(page.getByRole("navigation", { name: "Điều hướng chính" })).toBeVisible();
  await expect(toggle).toBeHidden();
});

test("đăng ký phân biệt quy tắc gửi ngay với AI xác nhận", async ({ page }) => {
  await page.goto("/register");
  await expect(page.getByText(/tối đa 5 phản hồi theo quy tắc/i).first()).toBeVisible();
  await expect(page.getByText(/Với AI, xem trước rồi xác nhận gửi/)).toBeVisible();
  await expect(page.getByText("Xác nhận rồi mới gửi", { exact: true })).toHaveCount(0);
});

test("đích nạp được giữ sau khi đăng nhập bằng mật khẩu", async ({ page }) => {
  await mockUser(page, false);
  await page.goto("/login?intent=top-up");
  await page.getByLabel("Email").fill("ui@example.test");
  await page.locator("input[name='password']").fill("fixture-password");
  await page.locator("form").getByRole("button", { name: "Đăng nhập", exact: true }).click();
  await expect(page).toHaveURL(/\/dashboard\/top-up$/);
});

test("phiên đã đăng nhập chỉ chấp nhận ý định nạp đã biết", async ({ page }) => {
  await mockUser(page);
  await page.goto("/login?intent=https%3A%2F%2Fexample.test");
  await expect(page).toHaveURL(/\/dashboard$/);
  await page.goto("/login?intent=top-up");
  await expect(page).toHaveURL(/\/dashboard\/top-up$/);
});

test("callback PayOS hiển thị trạng thái chờ dù URL ghi đã trả hay đã hủy", async ({ page }) => {
  for (const path of ["return?status=PAID&orderCode=123456", "cancel?cancel=true&status=CANCELLED&orderCode=123456"]) {
    await page.goto(`/payment/payos/${path}`);
    await expect(page.getByText("Đang xác minh thanh toán", { exact: true })).toBeVisible();
    await expect(page.getByText("123456", { exact: true })).toBeVisible();
    await expect(page.getByText(/đã ghi nhận thanh toán|thanh toán đã hủy/i)).toHaveCount(0);
    await expect(page.getByRole("link", { name: "Xem lịch sử nạp" })).toHaveAttribute("href", "/dashboard/top-up#lich-su-nap");
  }
});

test("khách chưa đăng nhập quay lại đúng lịch sử nạp từ PayOS", async ({ page }) => {
  await mockUser(page, false);
  await page.goto("/payment/payos/return");
  await page.getByRole("link", { name: "Xem lịch sử nạp" }).click();
  await expect(page).toHaveURL(/\/login\?intent=top-up-history$/);
  await page.getByLabel("Email").fill("ui@example.test");
  await page.locator("input[name='password']").fill("fixture-password");
  await page.locator("form").getByRole("button", { name: "Đăng nhập", exact: true }).click();
  await expect(page).toHaveURL(/\/dashboard\/top-up#lich-su-nap$/);
  await expect(page.getByRole("heading", { name: "Lịch sử yêu cầu nạp" })).toBeInViewport();
});

test("dashboard phân biệt credit khả dụng và tổng được cộng, topbar cùng trục nội dung", async ({ page }) => {
  await mockUser(page);
  await page.setViewportSize({ width: 2560, height: 1289 });
  await page.goto("/dashboard");
  await expect(page.getByText("Tổng credit được cộng", { exact: true })).toBeVisible();
  await expect(page.getByText("Credit khả dụng", { exact: true })).toBeVisible();
  const topbar = await page.locator("main header").first().boundingBox();
  const title = await page.getByRole("heading", { name: "Tổng quan" }).boundingBox();
  expect(Math.abs(topbar!.x - title!.x)).toBeLessThanOrEqual(1);
});

test("lịch sử nạp đổi sang thẻ khi sidebar giảm chiều rộng, chi tiết giữ số liệu đơn", async ({ page }) => {
  await mockUser(page);
  await page.setViewportSize({ width: 1024, height: 768 });
  await page.goto("/dashboard/top-up#lich-su-nap");
  await expect(page.getByRole("heading", { name: /Lịch sử yêu cầu nạp/ })).toBeVisible();
  await expect(page.getByRole("table")).toHaveCount(0);
  await page.getByRole("button", { name: "Xem chi tiết", exact: true }).click();
  const details = page.getByRole("dialog", { name: "Chi tiết yêu cầu nạp" });
  await expect(details.getByText("Gói credit", { exact: true })).toHaveCount(0);
  await expect(details.getByText(/4\.000/)).toBeVisible();
  await details.getByRole("button", { name: "Đóng", exact: true }).click();
  await page.setViewportSize({ width: 1440, height: 900 });
  await expect(page.getByRole("table")).toBeVisible();
});

test("CTA hướng dẫn đưa người đọc tới dữ liệu mẫu trên chính trang", async ({ page }) => {
  await page.goto("/google-forms/sample-data");
  await page.getByRole("link", { name: "Xem bảng dữ liệu mẫu", exact: true }).click();
  await expect(page).toHaveURL(/#du-lieu-mau$/);
  await expect(page.getByRole("heading", { name: "Bảng dữ liệu mẫu", exact: true })).toBeInViewport();
});

const projectId = "ui-form";
const formUrl = "https://docs.google.com/forms/d/e/ui-fixture/viewform";
const question = { id: "q1", projectId, label: "Bạn thấy thế nào?", entryId: "entry.1", questionType: "MultipleChoice", options: ["Tốt", "Bình thường"], required: true, orderIndex: 0 };

async function analyzeFixture(page: Page) {
  await mockUser(page);
  await page.route("**/api/forms/analyze", route => route.fulfill({ json: { projectId, formUrl, formTitle: "Mẫu thử", name: "Mẫu thử", status: "Analyzed", createdAt: order.createdAt, questions: [question] } }));
  await page.goto("/dashboard/forms");
  await page.getByLabel("Đường dẫn Google Form").fill(formUrl);
  await page.getByRole("button", { name: "Kiểm tra biểu mẫu", exact: true }).click();
  await expect(page.getByRole("button", { name: "Tạo và gửi ngay" })).toBeVisible();
}

test("thanh gửi quy tắc nằm trong luồng cuộn ở 320 × 568", async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 568 });
  await analyzeFixture(page);
  const action = page.getByRole("region", { name: "Tạo và gửi theo quy tắc" });
  expect(await action.evaluate(element => getComputedStyle(element).position)).toBe("static");
  const button = action.getByRole("button", { name: "Tạo và gửi ngay" });
  await button.scrollIntoViewIfNeeded();
  await expect(button).toBeInViewport();
  expect((await button.boundingBox())!.height).toBeGreaterThanOrEqual(44);
});

test("AI hiện phí tạo đã trừ và phí gửi chưa phát sinh", async ({ page }) => {
  await analyzeFixture(page);
  await page.route(`**/api/projects/${projectId}/ai-prompt-profile**`, route => route.request().method() === "GET"
    ? route.fulfill({ status: 404, json: {} }) : route.fulfill({ json: { id: "ui-profile", projectId, mode: "Option2", promptScope: "General", globalPrompt: "", questionPrompts: [] } }));
  await page.route("**/ai-responses/generate", route => route.fulfill({ json: { runId: "ui-run", status: "Completed", requestedCount: 1, generatedCount: 1, generationBatchId: "ui-batch", credits: { balance: 4, reserved: 0, available: 4 }, generationFeePerResponse: 1, multiplier: 1, creditsUsed: 1, missingCredits: 0, balanceAfter: 4, generatedPreviewIds: ["ui-preview"] } }));
  await page.route("**/responses?*", route => route.fulfill({ json: { items: [{ id: "ui-preview", projectId, status: "Previewed", source: "AI", isReadOnly: true, previewText: "Tốt", createdAt: order.createdAt, answers: [{ questionId: question.id, entryId: question.entryId, label: question.label, questionType: question.questionType, values: ["Tốt"] }] }] } }));
  await page.getByRole("button", { name: /AI mặc định/ }).click();
  await page.getByRole("button", { name: "Lưu và tạo bản xem trước AI" }).click();
  const fees = page.getByRole("complementary", { name: "Tóm tắt lượt tạo" });
  await expect(fees.locator("dl > div").filter({ hasText: "Phí tạo đã trừ" })).toHaveText(/Phí tạo đã trừ\s*1 credit/);
  await expect(fees.locator("dl > div").filter({ hasText: "Phí gửi tối đa" })).toHaveText(/Phí gửi tối đa\s*1 credit/);
  await expect(fees.locator("dl > div").filter({ hasText: "Phí gửi đã trừ" })).toHaveText(/Phí gửi đã trừ\s*0 credit/);
  const send = page.getByRole("button", { name: "Xác nhận gửi 1 lượt" });
  let sends = 0;
  let releaseSend: () => void = () => {};
  const pendingSend = new Promise<void>(resolve => { releaseSend = resolve; });
  await page.route("**/submissions/send", async route => {
    sends++;
    const request = route.request().postDataJSON();
    expect(request.confirmed).toBe(true);
    await pendingSend;
    return route.fulfill({ json: { id: request.commandId, projectId, status: "Completed", total: 1, successCount: 1, failedCount: 0, createdAt: order.createdAt, logs: [], fees: { reservationId: "ui-reservation", maximumSendCredits: 1, heldCredits: 0, settledCredits: 1, releasedCredits: 0, unknownCount: 0, notDispatchedCount: 0, runnerAcknowledged: true, credits: { balance: 3, reserved: 0, available: 3 } } } });
  });
  await expect(send).toBeDisabled();
  expect(sends).toBe(0);
  await page.locator("#workflow-step-4").getByRole("checkbox").check();
  await send.click();
  try {
    await expect.poll(() => sends).toBe(1);
    await expect(fees.locator("dl > div").filter({ hasText: "Phí gửi đã trừ" })).toHaveText(/Phí gửi đã trừ\s*—/);
  } finally {
    releaseSend();
  }
  await expect(fees.locator("dl > div").filter({ hasText: "Phí gửi đã trừ" })).toHaveText(/Phí gửi đã trừ\s*1 credit/);
  await expect(fees.locator("dl > div").filter({ hasText: "Phí tạo đã trừ" })).toHaveText(/Phí tạo đã trừ\s*1 credit/);
  expect(sends).toBe(1);
});
