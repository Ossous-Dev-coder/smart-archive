# Security and access control

[Architecture](ARCHITECTURE.md) · [Database](DATABASE.md) · [RAG pipeline](RAG_PIPELINE.md) · [Roadmap](IMPLEMENTATION_ROADMAP.md)

## Current exposure

Use non-confidential samples in an isolated development environment. These findings come from repository inspection. No live deployment or penetration test was performed.

| Observation | Consequence | First control |
| --- | --- | --- |
| [Program.cs](../Program.cs) calls authorization middleware without configuring sign-in or requiring authorization on either controller. | Anyone with network access can upload or ask questions. | Add Identity and require authenticated, active accounts by default. |
| [Retrieval](../Data/DocumentChunkRepository.cs) filters by embedding model alone. | A caller can receive another department's text and filenames. | Restrict each content query before ranking or model calls. |
| Groq can receive the question and up to five passages. Ollama's destination is configurable. | Provider selection alone cannot guarantee offline operation. | Enforce allowed destinations and block external requests in local-only mode. |
| Upload size limits exist, but parsing and inference run during requests with no application rate limits. | Repeated or expensive requests can exhaust resources. | Bound request rates, parsing time, concurrency and queue capacity. |
| The model selects a checked substring from untrusted documents. | A genuine quote can still mislead or repeat an instruction. | Preserve provenance, test adversarial text and keep all access decisions in application code. |

Existing protections include parameterized SQL, transactional inserts, strict UTF-8 decoding, filename cleanup and quote verification. There is no persistent audit trail for account, document or model activity.

## Proposed identity rules

Use ASP.NET Core Identity cookie authentication with HTTPS, Secure and HttpOnly cookies, an appropriate SameSite policy and antiforgery validation for state-changing browser requests, including login and logout. Provide the frontend a token acquisition path and refresh the token after an identity change. Return API errors without redirects. Limit anonymous routes to explicitly reviewed operations.

Use server-managed accounts. Protect initial administrator creation with an explicit operator action and no default password. Enforce login throttling, lockout and generic failure messages. Check current account activity and invalidate stale sessions after deactivation or privilege changes. Do not trust browser-supplied actor IDs, memberships or permission claims.

| Decision | Required evidence |
| --- | --- |
| Manage accounts, roles and groups | Active user with the administrator policy. Protect the last active administrator. |
| Upload or manage documents | Appropriate application capability and applicable document grant for existing resources. Define each action explicitly. |
| Read content | Active user with a current group that holds Read on the document. Admin, DocumentManager and Auditor have no automatic content rights. |
| Read audit events | Dedicated audit policy with restricted fields. Audit access must never expose document bodies. |

An administrator who can change memberships may indirectly grant themselves access. Audit actor, beneficiary and affected group for every change. Decide before confidential deployment whether sensitive groups need an independent approver.

## Proposed content authorization

For a new search, enforce all conditions in **each database query** before returning candidates. The following is a logical predicate, independent of physical table naming.

```text
active authenticated user
  AND document is not archived
  AND version belongs to document
  AND version.id = document.currentVersionId
  AND version.status = Ready
  AND chunk belongs to version
  AND EXISTS current membership for this user
      joined to a Read grant for this document via the same group
```

Use an existence check to avoid duplicate candidates when two groups grant access. Check the embedding model in the semantic branch. Use equivalent document rules for lists, previews, downloads and citations. Keep metadata needed for administrative tasks separate from readable content. Avoid exposing restricted filenames or confirming resource existence through inconsistent errors.

- **Reranking and generation.** Pass only authorized candidates. Recheck before disclosing results across long-running operations. Cancel further streaming if access is lost. Bytes already delivered cannot be withdrawn.
- **History.** Verify conversation ownership and reauthorize every source supplied to the model, including dependencies from earlier turns. Withhold the entire dependent answer if any required source is inaccessible or missing. Apply the same rule to titles, snippets, follow-ups and model context. As a conservative default, hide superseded versions from normal history until a historical access policy is approved.
- **Revocation.** Query current memberships and grants independently of the embedding index. Avoid caching confidential results initially. Any future cache must reauthorize on reads and account for user, version and permission changes.
- **PostgreSQL row-level security.** Evaluate as defense in depth after application queries are tested. Use a non-owner application role without bypass privileges, transaction-scoped identity and a separate worker policy. Test missing identity, pooled connection reuse and maintenance paths before relying on it.

## Files, providers and audit

Store originals outside the web root under server-generated names. Authorize downloads through the API. Validate format and size, isolate parsing, bound resource use and keep internal services private. Never accept a client storage path.

Default to local-only operation. Validate every configured model destination, including embeddings and redirects. Restrict outbound traffic at deployment and test with external connectivity disabled. Only administrators may explicitly enable an external provider. Keep secrets server-side and out of logs. Preserve Groq compatibility for deployments that opt in.

Record authentication successes and failures, access denials, account and permission changes, document lifecycle events, retrieval decisions, provider configuration and AI requests and responses. Correlate request, actor, outcome, document version, supplied sources and message references where available. Use append-only storage with restricted reads and a separate retention process. Exclude passwords, cookies, keys, raw prompts, answers and unnecessary document content.

## Required verification

Test an authorized employee, an unrelated department, an administrator without Read, a disabled account and a user with two granting groups. Remove one grant, then the last. Confirm that only the final removal eliminates access. Check database results, reranker inputs, model payloads, browser responses and history. Include wrong-owner conversations, forged identifiers, stale sessions, missing antiforgery tokens and offline provider configuration. Treat any unauthorized disclosure as a release blocker.
