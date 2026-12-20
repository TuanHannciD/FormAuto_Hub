# FAH-PAYOS-001 — PayOS recovery and decryption checks

## Scope and ownership

Approved 2026-12-17. Base `22d5aea677bcaad2d87d336ee16f225b40939256`. Implementation and tests initially ran in the separate `fix/payos-key-recovery-20261217` checkout. Existing changes in the main checkout remain outside this task. No product endpoint, payment transition, credit logic, or schema change is part of this release.

Production was unreachable during local implementation with HTTP 530 / Cloudflare 1033 and two SSH timeouts. SSH access was later restored through the new endpoint. The production rollout is recorded below. Independent security/payment review was not recorded in this task.

## 1. Recover PayOS using the existing admin API

1. After regaining access, record the running release, health, PayOS read result, SQL/key volume identity, DB identity, and an aggregate payment baseline. Reconcile against the PayOS merchant dashboard. Confirm stable PayOS account, Client ID, return/cancel URLs, enabled state, and valid API/checksum keys through an approved private channel.
2. Capture a paired native SQL backup and the current key ring, plus a protected exact copy of the existing PayOS settings row for a scoped rollback. Scope recovery to that one row and record its baseline version before any write. Validate restoration into an isolated clone before changing production. Preserve protected runtime configuration separately.
3. With an Admin session use the existing PayOS update operation and provide both PayOS credential fields. Retain the verified settings for the other fields. Avoid logging the payload, response previews, tokens or credentials. The handler commits before constructing the response, so an HTTP failure requires re-reading the actual state before retrying.
4. Verify the read operation succeeds, that secrets are presented only as masked previews, and that payment histories and credits are unchanged by the settings operation. Reconcile pending orders with PayOS before any action. An approved test payment/webhook is a separate test and must produce exactly one credit ledger entry across repeat deliveries. Do not change pending orders solely from the local database state.
5. If the attempt must be reversed, preserve the current ring and use the protected captured settings row as the rollback boundary. Verify no newer settings write would be overwritten. The old state may still be unreadable. Do not restore the entire production DB as an application rollback.

## 2. Provision backup and deploy checks

The candidate API command `--verify-protected-data` exits before serving HTTP or running migrations. It checks the configured database identity and pending migrations, requires an existing nonempty key ring, and checks stored PayOS, AI and Google OAuth ciphertext. It does not refresh tokens, call a provider, submit anything, or generate keys. Outputs are aggregate counts and safe failure categories. For manual checks supply `FORMAUTO_EXPECTED_DATABASE`. A zero count means no stored value in that group, not an external-provider smoke result.

The deploy script compares candidate named volumes against running SQL and API mounts, checks decryption and migrations in the candidate image, creates a verified encrypted SQL/key bundle, replaces the API and web via Compose, then repeats decryption before recording the accepted release. A failed post-check can leave the new containers running while `.deploy/current-release` still identifies the last accepted release. Inspect image labels. Roll back the image only once the previous release's schema and active key compatibility are verified. Keep both volumes untouched.

Host prerequisites: Docker Compose, Python 3, GNU utilities and GnuPG. The current VPS uses `.deploy/backup.env` under `DEPLOY_PATH`, owned by the deploy account with mode 0600. An explicit `FORMAUTO_BACKUP_CONFIG` takes precedence. Otherwise, `/etc/formauto/backup.env` takes precedence when present. The config contains literal `NAME=value` lines:

- `APP_DB` is the independently confirmed production database name.
- `BACKUP_ROOT` is an existing directory owned by the deploy user with mode 0700.
- `BACKUP_STORAGE=vps` allows a regular destination directory owned by the deploy account with mode 0700. `BACKUP_STORAGE=mounted` requires a destination mount and is the default if unset.
- `BACKUP_DESTINATION` is the configured archive directory. The current VPS uses `/home/deploy/formauto-backups/predeploy/archives` and stages at `/home/deploy/formauto-backups/predeploy/staging`. Store archives outside the SQL and Data Protection volumes.
- `BACKUP_RECIPIENT` is the full fingerprint of the approved encryption public key in the deploy user's GnuPG keyring. Keep the private decryption key elsewhere.

The backup script uses SQL `COPY_ONLY, CHECKSUM` and `RESTORE VERIFYONLY`, snapshots the data-protection keys with SHA-256 comparisons before and after the SQL backup, and encrypts the archive before publishing it. It checks the destination before backup and before writing the archive. It publishes the final filename only after successful encryption. Failure may leave protected staging files. Keep the previous good backup and inspect the staged failure privately. The archive covers SQL and key XML. Runtime config, certificate private keys and any Google submission evidence files need separately protected copies tied to the same recovery record.

For periodic backups, provision an operator-owned systemd service with the same config as an environment file and an immutable reviewed copy of the backup script. Set `DEPLOY_PATH` separately. Choose timer cadence from the agreed recovery point objective, and send failures to a monitored alert destination. The deploy already invokes the backup script before replacing containers. The schedule, external mount and alert receiver are environment decisions, not installed or verified by this branch.

Before first rollout, rehearse decrypting the archive, checking `SHA256SUMS`, restoring on an isolated target, and running the decryption command with external provider traffic blocked. Verify a missing or wrong key prevents acceptance. Native backup verification alone does not verify that the application can read data after restore.

## 3. Enable certificate protection only after rehearsal

Keep the existing key ring and application content root. The optional certificate Compose override at `/etc/formauto/docker-compose.key-protection.yml` must bind the operator-provisioned certificate directory read-only into the API, without moving the existing Data Protection volume. Configure `DataProtection__CertificatePath` and `DataProtection__CertificatePasswordFile` with container paths. For rotation keep prior certificate/private-key pairs readable via `DataProtection__PreviousCertificates__0__Path` and `DataProtection__PreviousCertificates__0__PasswordFile`, incrementing the index as needed. Store certificate private keys and password files securely and back them up separately. Deploy verifier and app must see the same configuration.

Existing keys remain readable and retain their existing at-rest format. Only newly generated keys are protected with the active certificate. Test both formats before rollout and across a controlled key/certificate rotation. After certificate-protected keys are in use, rolling back to a pre-certificate image can make their ciphertext unreadable. Keep a certificate-capable release and the previous private certificate available for rollback. Never delete a key or private certificate that is still required by retained data or backup.

Check whether production has Google Forms submission evidence outside SQL before the VPS migration exercise. Preserve existing files and their database references before introducing a separate persistent mount. This branch detects no existing file loss and does not migrate those files.


## Local verification, 2026-12-17

- Real HTTP on loopback with the actual admin controller, EF InMemory and synthetic PayOS values reproduced HTTP 500 with the wrong key ring, verified successful replacement and masked HTTP 200, and restored the previous settings row without changing the test payment or credit records.
- Certificate test reads legacy keys, verifies certificate protection of a new key, and verifies rotation with the previous certificate retained.
- Shell simulations cover wrong volume, failed candidate check, failed backup, failed post-check, and success. Backup simulations cover missing mount, SQL failure, key ring drift, and successful package decryption with digest verification.
- A local, read-only CLI check refused the existing DB with pending migrations, the wrong expected database, and a missing key directory. The command did not create the missing directory. The attempted isolated SQL setup/cleanup sequence was rejected by command policy. The HTTP test uses InMemory, so SQL restore rehearsal remains open.
- Production PayOS write, restore drill, off-server storage provisioning, periodic backup/alerts, certificate installation and live payment verification remain blocked or not run.

## Production recovery on 2026-12-17

- Updated the GitHub Environment production host and verified the existing pinned ECDSA fingerprint against the new endpoint. The workflow's fingerprint already matched. No release was pushed, triggered, or deployed as part of the recovery.
- Created a paired SQL and key-ring backup with native checksum verification on the VPS. Successfully restored a protected temporary copy on local SQL Server and rehearsed restoring only the original PayOS settings row. The local database and backup copy were removed after verification.
- Verified the supplied PayOS credentials against an existing signed merchant response. Updated only the PayOS settings through the existing Admin API. An independent Admin session read HTTP 200 after the previous HTTP 500. SQL confirmed both protected values changed and that the other settings were preserved. The payment history response was unchanged.
- Read-only reconciliation found one PayOS-signed paid order still pending locally. The other six pending orders could not be verified. No order, credit balance or webhook was changed for reconciliation. A live new payment test remains open.
- The off-server backup configuration was absent on the VPS during verification. Deploying the guard release still requires provisioning that backup destination, the restore exercise for that destination, and independent release review.

## One-order production reconciliation on 2026-12-18

- Verified exactly one 2,000 VND pending PayOS order against a signed merchant response. Provider order and payment link identifiers matched, the amount was paid in full, and SQL showed no credit ledger entry referencing the order.
- Rehearsed two concurrent runs against an isolated SQL Server restore. One run applied 100 credit and the other observed the existing settlement. The production operation applied the same one-order transaction under the account lock using the existing credit service. It recorded approval without creating webhook metadata.
- Independently verified Paid / Approved, one TopupApproved ledger entry for 100 credit, and a 100-credit increase in balance and total deposited. Admin payment list and revenue returned HTTP 200. The individual payment detail API returned HTTP 500. That API was not changed.
- Retained the protected operation receipt on the VPS. Removed the temporary executable from the running container and cleaned up the local SQL clone and backup copy.

## Production release on 2026-12-20 (ICT)

- Release `afa11925509a3b6ababa07da978f61d8824e7b1f` includes the payment detail fix `bbc49a1`. EF Core could not translate a duplicate ID predicate applied after constructing the response DTO. The fix keeps the ID filter on the payment record before projection. It adds no database migration.
- Before deployment, two unreadable OAuth values from one legacy NCKH binding were cleared with user approval. The account, Google sign-in identity and survey data were preserved. The candidate preflight reported two readable PayOS values, one readable AI value and no stored Google OAuth tokens.
- The second [production workflow attempt](https://github.com/TuanHannciD/FormAuto_Hub/actions/runs/50220053390/attempts/2) succeeded. The workflow wrote an encrypted SQL and key-ring archive to the temporary Windows destination. The deployment archive was opened on Windows and its checksums verified. An earlier archive from the same destination was restored and checked on isolated local SQL Server.
- After removing the temporary `/etc/formauto/backup.env` and closing the Windows bridge, API, web and SQL were healthy on the intended release. The reconciled 2,000 VND / 100-credit order returned HTTP 200 with Paid / Approved. A missing ID returned 404 and an unauthenticated detail request returned 401. Admin payment list, PayOS settings and revenue returned 200.
- A new live payment/webhook test and reconciliation of the six remaining pending orders were outside this release verification. The next deployment requires a configured off-server backup destination. Permanent storage, backup scheduling and Data Protection certificate activation remain outstanding.

## VPS-local pre-deployment backup on 2026-12-21 (ICT)

- The deployment policy now uses an encrypted SQL and key-ring backup on the VPS before each release. The current VPS was provisioned once with a deploy-owned mode 0600 file at `.deploy/backup.env` and mode 0700 staging and archive directories. Routine deploys need only a push after CI passes and the existing release checks succeed.
- Verified the new script against the running release without replacing containers. It produced a mode 0600 archive, passed SQL native verification, and was decrypted successfully for an independent archive checksum check. The verification copies were removed. The running app returned Healthy and passed the protected data checks.
- Simulation checks covered successful VPS backup and refusal to replace the running containers when directory permissions were unsafe, the configured mounted destination was absent, or encryption failed. The first release through the revised GitHub workflow remains pending a push.
- The VPS keeps every completed archive under the archive directory. Schedule and retention for a separate off-server copy remain open. The VPS-local archive alone will not survive loss of the VPS or its disk.
