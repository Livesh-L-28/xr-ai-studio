# External vector retrieval (B06)

The optional vector service supports real FAISS, Chroma, local Qdrant and PostgreSQL/pgvector. The Unity core does not require Python or any of these databases when not using this component. Embeddings are supplied by the configured embedding provider; the vector service does not create them.

## Start one engine (Windows PowerShell)

From the repository root:

```powershell
py -3.11 -m venv Services\.venv-vector
& Services\.venv-vector\Scripts\python.exe -m pip install -r Services\requirements-vector.txt
$env:XRAI_VECTOR_ENGINE = "faiss"  # faiss, chroma, qdrant, pgvector
$env:XRAI_VECTOR_DATA_DIR = "$PWD\.xrai-vector-data"
& Services\.venv-vector\Scripts\python.exe -m uvicorn Services.xrai_vector_service:app --host 127.0.0.1 --port 8766
```

For pgvector, provision a PostgreSQL database with the `vector` extension first. Set `XRAI_PGVECTOR_DSN` as an environment variable (never put the DSN in Unity assets). The database role needs access to its own schema and the ability to create/use these two XRAI tables. The optional service does not install extensions or change server configuration. Use a separate database or restricted role. Local FAISS stores rows and normalized vectors in SQLite and rebuilds an exact FAISS index for each query; suitable for small collections but not a large-scale indexed service. Chroma and Qdrant use their own persistent local storage.

Set `XRAI_VECTOR_TOKEN` on both service and Unity host if authentication is required; configure its *environment variable name* in the RAG node. Keep the service bound to loopback unless deployed behind an authenticated TLS gateway. Tokens provide service authentication, not multi-user authorization. The current protocol does not support metadata permission filtering; the SDK refuses filtered queries instead of returning unfiltered results.

## Unity (source integrated; Unity compilation and PlayMode verification pending)

1. Add a RAG node and choose `external_rag`.
2. Set Knowledge Base ID (collection), Vector Backend, Vector Service URL (e.g. `http://127.0.0.1:8766`), the embedding endpoint/model (local Ollama), and optional token environment variable.
3. Choose a document and click **Index Document into Collection**. Then click **Test Retrieval**. Wire the node to LLM evidence input. Runtime queries the existing index and does not need the original document file.
4. Use distinct collection IDs for distinct embedding models. Do not mix embeddings from different models even when dimensions match. Upserts replace existing IDs, but deleting obsolete chunks/document versions requires a new collection until explicit deletion is implemented. Collection-level permission controls remain an outstanding requirement.

FAISS legacy command `uvicorn Services.xrai_faiss_service:app` remains supported. Engine names are validated on every request made by the new Unity client.

## Automated verification

```powershell
& Services\.venv-vector\Scripts\python.exe -m unittest discover -s Services/tests -v
```

The tests execute actual engines (not fake vector stores), using temporary local database directories and FastAPI's in-process HTTP test client. pgvector requires `XRAI_PGVECTOR_DSN` pointing to an isolated test database. Tests generate unique collection IDs; the database can contain test rows afterward, so never point them at a production database.

Verified on Linux with faiss-cpu 1.16.1, Chroma 1.5.9 and qdrant-client 1.21.0. pgvector test was skipped: the current sandbox prohibits the AF_UNIX socket required to start the isolated PostgreSQL server. Unity is not installed in this environment. C# integration tests are provided but not yet executed in Unity.
