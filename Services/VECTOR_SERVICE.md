# Optional persistent vector service

Supported engines are FAISS/SQLite, Chroma, local Qdrant and PostgreSQL/pgvector. Python/database dependencies remain optional and are absent from the Unity core package. The client supplies actual embeddings; the service never synthesizes them.

Create a separate Python 3.11 environment and install `requirements-vector.txt`. The observed workstation versions are pinned in `requirements-vector.windows-py311.lock.txt`; that lock describes Windows/Python 3.11 and is not a cross-platform compatibility claim. Preserve existing environments.

```powershell
$env:XRAI_VECTOR_ENGINE = 'faiss' # chroma, qdrant, pgvector
$env:XRAI_VECTOR_DATA_DIR = "$PWD\.xrai-vector-data"
& Services\.venv-vector\Scripts\python.exe -m uvicorn Services.xrai_vector_service:app --host 127.0.0.1 --port 8766
```

Set `XRAI_VECTOR_TOKEN` in the service/Unity environment for bearer authentication. Configure only its environment-variable name in Unity assets. For pgvector set `XRAI_PGVECTOR_DSN`; an administrator must provision PostgreSQL and install the vector extension first. No DSN belongs in a Unity asset or distributable. Tests require an isolated database, not production data.

`POST /vectors/upsert` persists record IDs/content/embeddings/metadata in one collection. `POST /vectors/query` accepts `collection`, `query_vector`, `top_k`, and optional exact-equality `filters` (string values combined with AND). Filtering occurs before top-k selection. `POST /vectors/delete-document` accepts a collection and `document_id`, deleting all matching chunks. `POST /vectors/delete-collection` removes a collection and its dimension constraint. Every request may include `expected_backend`; mismatches fail with 409. Delete operations are idempotent and return actual deleted counts/booleans.

The Unity `HttpFaissVectorAdapter` implements `IManagedVectorDatabaseAdapter` for filtered queries and deletion. `ExternalVectorKnowledgeProvider` forwards filters and fails closed if evidence violates them. The RAG node inspector exposes document and collection deletion with confirmation. Index and retrieval controls use the same configured service.

Authentication to this service is not per-user authorization. Caller-supplied metadata filters do not enforce a trusted permission policy by themselves. Protect collection access in the application/gateway. Collections must not mix embedding models even if dimensions match. Replacing a document with fewer chunks requires explicit removal of stale chunks; atomic document replacement/versioning is still unfinished.

Operational constraints: FAISS rebuilds an exact index per query; Chroma's compatibility filter path enumerates collection metadata before querying selected IDs. Both need larger-scale benchmarks before production sizing. Local Qdrant is serialized in-process and uses the pinned client's local collection-close workaround to release Windows SQLite files before deletion. Qdrant filter keys must be nonempty and cannot contain quotes. The service supports small local collections; no unmeasured throughput/memory/GPU claim is made.

Fresh FAISS/Chroma/Qdrant persistence/filter/delete/reindex tests are in `Services/tests/test_vector_service.py`. Run `python -m unittest discover -s Services/tests -v` from the repository root in the vector environment. pgvector remains skipped without its configured server. Current logs are under `ReleaseValidation/current/evidence`; historical Linux results do not substitute for current workstation evidence.

## Trusted caller document scopes

`XRAI_VECTOR_ACCESS_POLICY` optionally contains a JSON array of trusted operator-defined principals. Each entry has exactly `token_env`, `collections`, `document_ids`, and `can_write`. Values reference server-side credential environment variable names; never put this policy under model/client control. Example shape (names only, no credentials):

```json
[{"token_env":"XRAI_READER_TOKEN","collections":["manuals"],"document_ids":["public-manual"],"can_write":false}]
```

When a policy is configured, the legacy shared token cannot bypass it. Collections must be explicit. Document scopes are enforced before ranking; omitted client document filters are narrowed to the server-authorized set. Explicit client requests for disallowed documents/collections return403. Read-only principals cannot write; restricted writers cannot modify/delete other documents or delete an entire collection. A document wildcard must be explicit and stand alone, and collection deletion requires it plus write permission. Missing credentials deny access. Invalid/empty policy configuration refuses startup rather than disabling authorization. With no policy configured, the original single-token local-service mode remains available and is not multi-user document authorization.

Affected acceptance against actual FAISS,Chroma,Qdrant and isolated PostgreSQL/pgvector: `ReleaseValidation/current/evidence/vector-permissions/pgvector-live-acceptance.json`;6tests passed without skips, including ranking/write/delete scopes,credential bypass attempts,concurrent operations,outage and restart persistence. This does not establish an organization's identity provider or external network perimeter.
