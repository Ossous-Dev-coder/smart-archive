# Database design and migration

[Architecture](ARCHITECTURE.md) · [Security](SECURITY.md) · [Roadmap](IMPLEMENTATION_ROADMAP.md)

## Current schema

[Schema.sql](../Data/Schema.sql) enables pgvector and creates one table. This describes the repository script. The live database has not been inspected.

| Column in `document_chunks` | Required type | Meaning |
| --- | --- | --- |
| `document_id` | uuid | Generated once per upload |
| `chunk_number` | integer | One-based position within the upload |
| `file_name` | text | Original display name repeated per chunk |
| `content` | text | Extracted passage |
| `embedding_model` | text | Retrieval compatibility filter |
| `embedding` | vector(768) | Ollama output |

The primary key is `(document_id, chunk_number)`. The script defines no parent document, foreign keys, vector index or migration history. Original bytes, uploader, timestamps and page boundaries cannot be recovered reliably from overlapping chunks.

## Phase 1 Identity foundation

[ApplicationDbContext](../Data/ApplicationDbContext.cs) shares the existing Npgsql data source with the chunk repository. The scoped context maps ASP.NET Core Identity users and roles with UUID keys. The repository still owns `document_chunks`, which is outside the EF Core model.

[ApplicationUser](../Features/Identity/ApplicationUser.cs) initializes `CreatedAt` in UTC and defaults `IsActive` to false. Account creation will need to set the active state explicitly. Identity managers and stores are registered, but no migration or authentication endpoints have been added. The existing API routes remain unauthenticated.

## Proposed logical model

Names below describe relationships. Follow Identity conventions for physical tables. Prefer UUID identifiers and UTC instants stored as `timestamptz`. Use composite keys for joins. The diagram omits auxiliary Identity tables and actor references for readability.

```mermaid
erDiagram
    Users ||--o{ UserRoles : holds
    Roles ||--o{ UserRoles : assigns
    Users ||--o{ UserGroups : joins
    Groups ||--o{ UserGroups : includes
    Groups ||--o{ DocumentPermissions : receives
    Documents ||--o{ DocumentPermissions : grants
    Documents ||--o{ DocumentVersions : contains
    DocumentVersions ||--o{ DocumentChunks : owns
    DocumentVersions ||--o{ ProcessingJobs : requires
    Users ||--o{ Conversations : owns
    Conversations ||--o{ Messages : contains
    Messages ||--o{ MessageSources : uses
    DocumentChunks ||--o{ MessageSources : supports
    Users o|--o{ AuditLogs : initiates
```

### Identity and permissions

- Extend the Identity user with `IsActive` and `CreatedAt`. Keep Identity's username, email, credentials and role relationships. Start with Admin, DocumentManager, Employee and Auditor.
- Give groups a name, normalized unique name and creation time. Key memberships by `(UserId, GroupId)` and index the reverse direction. Membership changes take effect independently of embeddings.
- Key grants by `(DocumentId, GroupId, Permission)`. Constrain permission to Read, Update, Delete or Manage. Index `(GroupId, Permission, DocumentId)` for retrieval. Require explicit Read. Creating a document or holding an administrative role conveys no implicit read grant.

### Documents and versions

Use the updated proposal's **DocumentVersions** as the single version table. The unfinished **DocumentsVersioning** entry appears redundant. Chunks and processing jobs should reference `DocumentVersionId` so replacing a file cannot mix work or evidence across versions.

| Entity | Proposed fields and constraints |
| --- | --- |
| Documents | ID, title, creator, nullable current version, archive flag and creation/update times. A null pointer means no published content. |
| DocumentVersions | ID, document ID, positive version number, display filename, private storage path, SHA-256 hash of original bytes, MIME type, size, uploader, status, optional change description and creation time. Unique document and version number. |
| DocumentChunks | Stable ID, version ID, one-based chunk index, original and contextualized text, model identifier, vector(768), token count, optional page, JSONB structure metadata, full-text search vector and creation time. Unique version and chunk index for the initial indexing pass. |
| ProcessingJobs | ID, version ID, state, stage, attempt or retry count, progress, sanitized failure, creation/start/completion/retry times. Add a lease expiry and claim token for worker recovery. |

Enforce version ownership with a unique key on `DocumentVersions(DocumentId, Id)` and a composite foreign key from `Documents(Id, CurrentVersionId)`. Insert the document with a null pointer first. Publish only a Ready version in a transaction that locks the document, checks the expected predecessor and completes the job. A stale worker must never replace a newer publication. Retrieval independently checks readiness and archive state.

Keep original bytes and published chunks immutable. For reindexing, retain the previous chunks and create a new version for the first implementation, even if it references the same stored bytes. Distinguish reindexing in the change description. A separate indexing revision is worth considering if reindexing becomes frequent. Never deduplicate grants by content hash.

Index jobs by status and retry time, and index expired leases for recovery. Limit each version to one active ingestion job. Use bounded progress and nonnegative retries. Add GIN for full-text search in Phase 5. Evaluate cosine HNSW against exact authorized searches before adoption.

### Conversations, evidence and audit

- Conversations store owner, title and timestamps. Index owner and update time. Messages store conversation, role, content, model, token count and creation time. Order by creation time and a stable tie-breaker.
- Key MessageSources by message and chunk. Record all chunks supplied to the model, their order and applicable similarity and reranking scores. Mark displayed citations separately. Preserve dependencies inherited from previous messages for follow-up authorization.
- AuditLogs store ID, actor type, nullable user, action, resource type and ID, UTC time and limited JSONB details. Include request correlation, outcome and relevant version or message references. Allow System events without a user. Record failed anonymous requests without inventing an authenticated actor. Index by time, actor and correlation ID.
- Prefer account deactivation and document archival. Restrict deletion of referenced versions and chunks. Remove memberships and grants explicitly with an audit event. Delete message-source joins with their messages only under the history retention policy. Keep audit retention independent and protect it from application updates and deletes.

## Migration sequence

1. **Inspect and rehearse.** Compare the deployed schema, extension, model names, dimensions, row counts and distinct document IDs against the repository. Back up and test restoration on an isolated database. The current development data has no reported business value. No reset is implied.
2. **Phase 1.** Introduce reviewed EF Core migrations for Identity, groups and audit only. Keep the legacy table outside the initial migration. Verify both a fresh database with the legacy script and an existing installation. Check chunk counts and keys before and after.
3. **Phase 2.** Add documents, grants and the minimum version relationship required for secure retrieval. Create one restricted document per legacy ID. Keep the current pointer null for unverified imports. Preserve the original rows and model identity. Re-upload originals where available or keep entries quarantined. Never manufacture a file hash, uploader or storage path. Allow explicit legacy provenance for missing metadata or retain those rows in separate staging.
4. **Cut over under restricted access.** Coordinate writes during backfill. Reconcile counts, chunk order, content and vector compatibility. Test denial before any explicit grant. Route every content path through the authorized schema before enabling access. Do not run the unrestricted legacy reader alongside it.
5. **Phase 3 onward.** Add durable storage and jobs, replacement and recovery, then structured metadata, search indexes and message references as needed. Verify restore and retention behavior before separately approving cleanup of obsolete storage.

If migration checks fail, stop writes and keep content access closed. Roll back uncommitted work or restore a verified snapshot with matching files and application version in isolation. Reconcile writes made since the snapshot before reopening. Avoid destructive down migrations and never restore public access as a rollback shortcut.
