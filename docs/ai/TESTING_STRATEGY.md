# TESTING_STRATEGY

## Purpose

Define validation expectations by change type.

## Validation Categories

### Build Validation

Run build validation for affected implementation changes.

Implemented baseline:

- backend build
- test project build
- migration compile/design-time validation

### Unit Tests

Use unit tests for:

- service business rules
- answer generation modes
- credit deduction calculations
- top-up approval/rejection logic
- validation helpers
- AI prompt guard rules
- AI output validator rules
- AI credit multiplier calculations
- AI provider settings required-field validation
- AI provider Base URL validation

### Integration Tests

Use integration tests for:

- controller endpoints
- EF Core persistence
- transaction behavior
- credit ledger writes
- usage log writes
- admin top-up approval workflow
- AI provider settings persistence and masked response behavior
- AI prompt profile persistence
- AI generation audit persistence

### Runtime Smoke Tests

See [QUALITY_GATES](agent/QUALITY_GATES.md) for the required runtime, browser and Done gates. The cases below add domain coverage without redefining those gates.

#### Production Admin smoke account

- Sign in as `admin@formauto.local` at [FormAuto Hub production](https://formautohub.servertun.pp.ua/login). Use this account for authorized smoke checks that require the `Admin` role.
- On the original Windows workspace, retrieve the password privately from the locally ignored archive `artifacts/reports/ui-refinement-2026-10-28/baseline-public/app/smoke-debug.mjs`. The password is on the line immediately after the account email. The archived script targets localhost. Obtain the password from the account owner when the archive is unavailable.
- Confirm `POST /api/auth/login` returns HTTP 200 with role `Admin` and `GET /api/admin/packages` returns HTTP 200. Keep the data checks read-only and sign out of the test session afterward.
- Verified on 2026-12-13 against production release `22d5aea`. The login and Admin package check passed, and the test session's refresh token was revoked after the smoke test.

### Session-expiry Regression Checks

For changes to frontend authentication/session handling:

- Run `npm run test:auth` in `apps/web` for deterministic refresh races and session preservation checks.
- Run `npx playwright test tests/auth-session.spec.ts` in `apps/web` for the browser regressions. The checked-in Playwright configuration uses port 3000; a custom configuration may target an already-running app on port 3020. State which runtime and browser were used.
- Verify an expired stored session settles on login with one expiry notification; it must not bounce back to dashboard.
- Verify concurrent requests share refresh, late responses do not erase a newer login, and network/503 failures preserve the session.
- Check authenticated JSON and blob requests have a bounded refresh retry; do not infer blob coverage from a JSON-only browser test.
- Verify refresh rotation with real local HTTP requests when the change affects that path, and remove any temporary test session rows.
- Report fixture/intercepted browser responses separately from real backend HTTP results. Report multi-tab behavior separately; same-page tests do not verify Web Locks coordination across tabs.

The dated repair evidence and unrun gates are recorded in `PHASE_7_CLOSEOUT.md#session-expiry-follow-up--2026-10-07`.

### Migration Validation

Database changes must validate:

- migration generation
- migration application on clean database
- migration application on existing test database when applicable
- runtime database has the required tables/columns before smoke tests that depend on them
- rollback or recovery notes when rollback is hard

### Credit Ledger Tests

Verify:

- approved top-up increases balance
- credit transaction is written
- tool usage deducts credits
- balance after transaction is correct
- failed submission refund behavior remains Deferred unless approved

### Usage Log Tests

Verify:

- form analysis logs usage when required
- response generation logs usage
- submission action logs usage
- failed actions log status honestly

### AI Generation Tests

Verify:

- admin AI provider settings never return raw API keys
- blank provider or blank default model is rejected before enabling generation
- invalid AI provider Base URL is rejected before saving
- OpenAI-compatible adapter does not expose raw API keys in stored raw request audit
- prompt auto-fill does not deduct credit
- unsafe prompts are rejected before provider calls
- invalid AI output schema is rejected
- choice-style answers outside stored options are rejected
- failed AI generation writes audit state and deducts 0 credits
- partial AI generation stores and charges only valid previews
- Option 2 uses multiplier 2
- Option 3 uses multiplier 3
- AI generation writes `GeneratedResponses`, `CreditTransactions`, `UsageLogs`, `AiGenerationRuns`, and `AiGenerationRunItems` as applicable
- AI-generated `GeneratedResponses` remain read-only
- default runtime AI adapter fails safely when no approved live adapter is configured
- deterministic AI adapter smoke is run only with explicit local/test configuration
- OpenAI-compatible adapter smoke is run only with explicit runtime configuration and real provider credentials

### Submission Validation Tests

Verify:

- preview is required before submission
- confirmation is required before sending
- preview response count is limited to 1 to 100 per action
- submission jobs are limited to 100 confirmed previews and sequential batches of 10
- pause/cancel behavior stops at a batch boundary
- supported answer modes generate valid preview payloads
- unsupported question types fail safely
- submission logs are written

### Anti-Abuse Tests

Verify the system rejects or does not implement:

- captcha bypass
- proxy rotation
- fake accounts
- unauthorized form submission
- spam-scale batch sizes
- AI auto-submit
- prompt instructions that try to force answers outside stored options

### Documentation Sync Review

Every docs change must verify:

- matching `docs/ai` and `docs/vi` file exists
- hard rules are present in both
- Deferred items are not promoted in either layer
- no stale conflicting project names or stacks remain

## Validation Report Format

Use the evidence labels and fields in [QUALITY_GATES](agent/QUALITY_GATES.md).
