# Implementation roadmap

[Overview](PROJECT_OVERVIEW.md) · [Architecture](ARCHITECTURE.md) · [Database](DATABASE.md) · [Security](SECURITY.md) · [RAG pipeline](RAG_PIPELINE.md)

## Phase 0 baseline

The current application indexes text and selectable PDFs into one shared PostgreSQL collection. It can return a verified quote from a semantic search. The main constraint on organizational use is unrestricted access to uploads and retrieval. A successful login alone would still leave all users sharing the same collection.

| Baseline check | Recorded result |
| --- | --- |
| .NET 10 target via smart-archive.slnx | Build succeeded with zero errors and warnings. No backend test project was present. |
| Frontend TypeScript, production build and ESLint | Passed |
| Frontend Node tests | Five passed, covering validation and mocked HTTP behavior |
| Live PostgreSQL, Ollama, Groq and end-to-end workflow | Unverified |

Keep the working API, React client, Npgsql queries and provider clients while their replacements are evaluated. The legacy solution references a missing project. Use the working solution consistently and handle any cleanup separately.

## Sequence and acceptance criteria

These are proposed milestones. Include applicable authorization, audit events, tests and documentation in each change. Review each phase before starting the next.

| Phase | Work | Evidence needed to finish |
| --- | --- | --- |
| 0 · Analysis | Inspect code, establish baseline, document design and migration choices. | Review findings, unresolved choices and Phase 1 scope. |
| 1 · Identity | Introduce Identity, secure sessions, administrator-managed users, roles, groups, memberships and audit. | Verify account lifecycle, role restrictions, session invalidation, CSRF and data preservation. Keep content isolated. |
| 2 · Document access | Add document records, minimal version linkage, explicit grants and protected upload and search. | PostgreSQL tests prove denial by default, cross-group isolation, revocation and exclusion of unpublished versions. |
| 3 · Durable ingestion | Store originals, implement replacement, job leasing, progress and retries. Update the upload UI for HTTP 202. | Simulate worker crashes, duplicate claims and failed replacements. No partial publication or duplicate active versions. |
| 4 · Parsing | Introduce FastAPI, Docling and token-aware HybridChunker. Preserve structure and contextual text. | Compare both ingestion paths on multilingual samples, tables and PDFs before retiring the old path. Evaluate OCR separately. |
| 5 · Hybrid retrieval | Add keyword and identifier search, configurable candidate counts and reciprocal rank fusion. | Both branches enforce permissions independently. Measure retrieval quality against labeled examples. |
| 6 · Conversations | Add owned conversations, titles, streaming, follow-ups, token budgets, citations and retention. | Verify source traceability and deny stale answers after revocation, including indirect follow-ups. |
| 7 · Reranking | Evaluate optional local reranking and filtered vector indexes. | Compare recall, precision, MRR, groundedness and latency with the baseline. Reject any unauthorized disclosure. |
| 8 · Provider administration | Extend the existing Ollama and Groq integration with administrative configuration and provider controls. | Verify local-only operation with external connectivity blocked and explicit opt-in for external requests. |
| 9 · Delivery | Complete administration UI, Docker Compose, GitHub Actions, deployment documentation and production hardening. | Rehearse fresh installation, offline restart, upgrades and restoration of database and files. |

### Sequencing recommendations

- Introduce only the version relationship needed for Phase 2 eligibility checks. Defer replacement workflows and durable jobs to Phase 3.
- Require active authentication on the existing routes in Phase 1. Keep deployments isolated with non-confidential fixtures until Phase 2 proves group-based access. If multiple users must share the environment earlier, keep the content routes closed until those checks pass.
- Preserve existing provider support. Use a local Ollama endpoint during development. Require enforced local-only controls before handling confidential data, even if that means bringing this part of Phase 8 forward.
- Deliver the minimum client changes needed to exercise each backend milestone. Reserve the full administration dashboard for Phase 9.

## Phase 1 implementation plan

**Objective.** Establish a dependable server-side identity for every protected operation. Leave document grants, ingestion replacement and retrieval ranking for their assigned phases.

### 1. Establish the test harness

- Add an xUnit integration project to [smart-archive.slnx](../smart-archive.slnx). Exclude its source from the root [web project](../smart-archive.csproj). Verify package compatibility with the .NET 10 target and existing Npgsql dependency.
- Host the API in tests against a disposable PostgreSQL instance with pgvector. Use controlled provider responses so tests require no external keys. Seed synthetic legacy chunks and record expected counts and IDs.
- Establish checks for the current upload and question contracts. Update tests for authentication as protection is introduced. Run the existing frontend suite throughout.

### 2. Add account persistence safely

- In `Data/`, introduce a scoped Identity EF Core context with UUID keys. Extend the user with active state and creation time. Add groups, unique group names, membership keys and append-only audit records.
- Generate and review an additive migration. Keep `document_chunks` intact and outside this migration. Rehearse against empty and populated databases using the [migration sequence](DATABASE.md#migration-sequence).
- Create Admin, DocumentManager, Employee and Auditor roles idempotently. Do not automatically enroll users in groups or grant document access.

### 3. Bootstrap and configure authentication

- Provide an explicit operator-run bootstrap action for the first administrator. Read credentials through a protected input channel. Prevent default credentials, repeated creation and concurrent bootstrap races. Record the event without secrets.
- Configure Identity, cookies, antiforgery, login throttling and authorization in [Program.cs](../Program.cs). Run authentication before authorization. Require an active account by default and explicitly identify anonymous routes.
- Add token acquisition, login, logout and current-user operations. Use consistent Problem Details responses, generic login errors, HTTP 401 for missing authentication and HTTP 403 for insufficient privileges. Define cookie expiration and persistence of protection keys for the deployment.

### 4. Implement administrator operations

- Keep controllers thin. Use Identity managers for account creation, credential handling and role assignments. Add account listing, activation and deactivation plus group creation, editing and membership management.
- Validate target IDs and look up the actor independently. Enforce administration policies server-side. Protect the last active administrator against concurrent removal or deactivation. Reject duplicate memberships consistently.
- Ensure the next protected request sees deactivation and privilege revocation even with an existing cookie. Validate current account state and session version on requests. Rotate the security stamp when appropriate and check invalidation without relying solely on periodic refresh.

### 5. Integrate audit and the existing client

- Record sign-in outcomes, logout, denials, account changes, role and membership updates with correlation IDs. Commit successful administrative mutations with their audit event. Preserve failure events independently of rolled-back changes.
- Adapt [the API client](../Frontend/src/api.ts) for antiforgery headers, session expiry and authorization errors. Add minimal sign-in and sign-out controls. Clear previous results and uploaded filenames on identity changes and ignore responses from an earlier session.
- Keep the current success payloads for uploads and questions. Verify login and logout through the Vite proxy. Defer the full administration interface.

### 6. Verify before review

| Scenario | Expected outcome |
| --- | --- |
| Bootstrap repeated or started concurrently | Only the intended first administrator is created. No password appears in logs. |
| Invalid credentials, disabled account or expired cookie | Access denied without exposing account status. |
| Missing or incorrect antiforgery token | State change rejected, including login and logout. |
| Employee submits an administrator request or supplies a forged actor ID | No unauthorized mutation. Denial is audited. |
| Existing session after role removal or deactivation | The next protected request loses the revoked capability. |
| Concurrent attempts to remove the last active administrator | At least one active administrator remains. |
| Duplicate membership or failed administrative write | No duplicate rows or partial mutation. Audit reflects the actual outcome. |
| Upgrade over existing chunks | Original keys, contents, embeddings and row counts are preserved. |
| User signs out while a question is pending | No late answer appears in the next session. |

Run the [repository checks](../AGENTS.md#verification-and-reporting), inspect actual test counts and report any skipped integrations. Review the migration SQL, API changes, bootstrap procedure and remaining content exposure before approving Phase 2.

## Decisions for review

The proposed first administrator workflow uses a local operator action. The proposed history policy withholds answers based on superseded versions. Retention durations, sensitive group approval rules and the handling of legacy rows without originals still need deployment-specific decisions. None of these choices authorizes a data reset or a feature implementation.
