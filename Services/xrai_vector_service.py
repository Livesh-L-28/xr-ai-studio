"""Optional, provider-neutral vector service. Run behind loopback or authenticated TLS.

All engines use supplied embeddings; this service never generates synthetic embeddings.
FAISS, Chroma and Qdrant can persist locally; pgvector requires a PostgreSQL server
with the vector extension. Select an engine at startup, not in untrusted requests.
"""
from __future__ import annotations
import contextlib

import hashlib
import hmac
import json
import logging
import os
import sqlite3
import threading
import uuid
from pathlib import Path
from typing import Literal

import numpy as np
from fastapi import Depends, FastAPI, HTTPException, Request
from pydantic import BaseModel, Field

log = logging.getLogger(__name__)
Engine = Literal["faiss", "chroma", "qdrant", "pgvector"]


class VectorRecord(BaseModel):
    id: str = Field(min_length=1, max_length=512)
    content: str = Field(max_length=1_000_000)
    vector: list[float] = Field(min_length=1, max_length=16000)
    metadata: dict[str, str] = Field(default_factory=dict)


class UpsertRequest(BaseModel):
    expected_backend: Engine | None = None
    collection: str = Field(default="default", min_length=1, max_length=256)
    records: list[VectorRecord] = Field(max_length=1024)


class QueryRequest(BaseModel):
    expected_backend: Engine | None = None
    collection: str = Field(default="default", min_length=1, max_length=256)
    query_vector: list[float] = Field(min_length=1, max_length=16000)
    top_k: int = Field(default=5, ge=1, le=100)
    filters: dict[str, str] = Field(default_factory=dict, max_length=32)


class DeleteRequest(BaseModel):
    expected_backend: Engine | None = None
    collection: str = Field(default="default", min_length=1, max_length=256)
    document_id: str = Field(min_length=1, max_length=512)


class CollectionRequest(BaseModel):
    expected_backend: Engine | None = None
    collection: str = Field(min_length=1, max_length=256)


def normalized(vector: list[float]) -> np.ndarray:
    arr = np.asarray(vector, dtype=np.float64)
    norm = np.linalg.norm(arr)
    if arr.ndim != 1 or not np.all(np.isfinite(arr)) or not np.isfinite(norm) or norm <= 0:
        raise ValueError("Vectors must contain finite numbers and have non-zero length.")
    return (arr / norm).astype(np.float32)


def collection_key(name: str) -> str:
    return "xrai_" + hashlib.sha256(name.encode("utf-8")).hexdigest()[:48]


def hit(record: dict, score: float, engine: str) -> dict:
    metadata = record.get("metadata") or {}
    return {
        "DocumentId": metadata.get("document_id", record["id"]),
        "ChunkId": metadata.get("chunk_id", record["id"]),
        "Content": record["content"],
        "Score": max(-1.0, min(1.0, float(score))),
        "Source": engine,
        "Metadata": metadata,
    }


class FaissStore:
    def __init__(self, root: Path):
        import faiss

        self.faiss = faiss
        self.db = root / "faiss.sqlite3"
        with contextlib.closing(sqlite3.connect(self.db)) as con:
            with con:
                con.executescript("""
                    CREATE TABLE IF NOT EXISTS collections (name TEXT PRIMARY KEY, dim INTEGER NOT NULL);
                    CREATE TABLE IF NOT EXISTS records (
                        collection TEXT NOT NULL, id TEXT NOT NULL, content TEXT NOT NULL,
                        metadata TEXT NOT NULL, embedding BLOB NOT NULL,
                        PRIMARY KEY(collection,id));
                """)

    def upsert(self, name, rows, vectors):
        with contextlib.closing(sqlite3.connect(self.db)) as con:
            with con:
                con.execute("BEGIN IMMEDIATE")
                dim = len(vectors[0])
                existing = con.execute("SELECT dim FROM collections WHERE name=?", (name,)).fetchone()
                if existing and existing[0] != dim:
                    raise ValueError("Collection embedding dimension does not match.")
                con.execute("INSERT OR IGNORE INTO collections VALUES (?,?)", (name, dim))
                con.executemany("INSERT INTO records VALUES (?,?,?,?,?) ON CONFLICT(collection,id) "
                                "DO UPDATE SET content=excluded.content, metadata=excluded.metadata, embedding=excluded.embedding",
                                [(name, r.id, r.content, json.dumps(r.metadata), v.tobytes()) for r, v in zip(rows, vectors)])
                return con.execute("SELECT COUNT(*) FROM records WHERE collection=?", (name,)).fetchone()[0]

    def query(self, name, vector, k, filters=None):
        with contextlib.closing(sqlite3.connect(self.db)) as con:
            dim = con.execute("SELECT dim FROM collections WHERE name=?", (name,)).fetchone()
            if not dim:
                return []
            if dim[0] != len(vector):
                raise ValueError("Collection embedding dimension does not match.")
            rows = con.execute("SELECT id,content,metadata,embedding FROM records WHERE collection=? ORDER BY id", (name,)).fetchall()
        if filters:
            rows = [row for row in rows if all(json.loads(row[2]).get(key) == value for key, value in filters.items())]
        if not rows:
            return []
        index = self.faiss.IndexFlatIP(len(vector))
        index.add(np.stack([np.frombuffer(row[3], dtype=np.float32) for row in rows]))
        scores, ids = index.search(vector.reshape(1, -1), min(k, len(rows)))
        return [hit({"id": rows[i][0], "content": rows[i][1], "metadata": json.loads(rows[i][2])}, score, "faiss")
                for i, score in zip(ids[0], scores[0]) if i >= 0]


    def delete_document(self, name, document_id):
        with contextlib.closing(sqlite3.connect(self.db)) as con:
            with con:
                return con.execute("DELETE FROM records WHERE collection=? AND json_extract(metadata, '$.document_id')=?",
                                   (name, document_id)).rowcount

    def delete_collection(self, name):
        with contextlib.closing(sqlite3.connect(self.db)) as con:
            with con:
                con.execute("DELETE FROM records WHERE collection=?", (name,))
                return bool(con.execute("DELETE FROM collections WHERE name=?", (name,)).rowcount)


class ChromaStore:
    def __init__(self, root: Path):
        import chromadb

        self.client = chromadb.PersistentClient(path=str(root / "chroma"))

    def upsert(self, name, rows, vectors):
        col = self.client.get_or_create_collection(collection_key(name), embedding_function=None,
                                                   metadata={"hnsw:space": "cosine"})
        col.upsert(ids=[r.id for r in rows], documents=[r.content for r in rows],
                   embeddings=[v.tolist() for v in vectors],
                   metadatas=[{"xrai_metadata": json.dumps(r.metadata)} for r in rows])
        return col.count()

    def query(self, name, vector, k, filters=None):
        from chromadb.errors import NotFoundError

        try:
            col = self.client.get_collection(collection_key(name), embedding_function=None)
        except NotFoundError:
            return []
        if not col.count():
            return []
        # Pre-filter before ranking. Also supports collections written by older service versions
        # which stored metadata only as JSON; explicit embeddings prevent automatic downloads.
        candidates = col.get(include=["metadatas"])
        ids = [record_id for record_id, meta in zip(candidates["ids"], candidates["metadatas"])
               if all(json.loads(meta["xrai_metadata"]).get(key) == value for key, value in (filters or {}).items())]
        if not ids:
            return []
        res = col.query(query_embeddings=[vector.tolist()], ids=ids, n_results=min(k, len(ids)),
                        include=["documents", "metadatas", "distances"])
        return [hit({"id": i, "content": doc, "metadata": json.loads(meta["xrai_metadata"])}, 1 - dist, "chroma")
                for i, doc, meta, dist in zip(res["ids"][0], res["documents"][0], res["metadatas"][0], res["distances"][0])]

    def delete_document(self, name, document_id):
        from chromadb.errors import NotFoundError
        try:
            col = self.client.get_collection(collection_key(name), embedding_function=None)
        except NotFoundError:
            return 0
        records = col.get(include=["metadatas"])
        ids = [record_id for record_id, meta in zip(records["ids"], records["metadatas"])
               if json.loads(meta["xrai_metadata"]).get("document_id") == document_id]
        if ids:
            col.delete(ids=ids)
        return len(ids)

    def delete_collection(self, name):
        from chromadb.errors import NotFoundError
        try:
            self.client.delete_collection(collection_key(name))
            return True
        except NotFoundError:
            return False

    def close(self):
        # Clearing Chroma's global cache neither closes native handles nor preserves
        # unrelated clients. Use the reference-counted public resource lifecycle.
        if self.client is not None:
            self.client.close()
            self.client = None


class QdrantStore:
    def __init__(self, root: Path):
        from qdrant_client import QdrantClient

        # Local Qdrant uses the real Qdrant vector engine without requiring Docker.
        self.client = QdrantClient(path=str(root / "qdrant"))

    def upsert(self, name, rows, vectors):
        from qdrant_client import models

        key = collection_key(name)
        if not self.client.collection_exists(key):
            self.client.create_collection(key, vectors_config=models.VectorParams(size=len(vectors[0]), distance=models.Distance.COSINE))
        if self.client.get_collection(key).config.params.vectors.size != len(vectors[0]):
            raise ValueError("Collection embedding dimension does not match.")
        points = [models.PointStruct(id=str(uuid.uuid5(uuid.NAMESPACE_URL, key + ":" + r.id)),
                                     vector=v.tolist(), payload={"id": r.id, "content": r.content, "metadata": r.metadata})
                  for r, v in zip(rows, vectors)]
        self.client.upsert(key, points=points, wait=True)
        return self.client.count(key, exact=True).count

    def query(self, name, vector, k, filters=None):
        key = collection_key(name)
        if not self.client.collection_exists(key):
            return []
        if self.client.get_collection(key).config.params.vectors.size != len(vector):
            raise ValueError("Collection embedding dimension does not match.")
        from qdrant_client import models
        if any('"' in field or not field for field in (filters or {})):
            raise ValueError("Qdrant metadata filter keys must be nonempty and cannot contain quotes.")
        conditions = [models.FieldCondition(key='metadata."' + field + '"', match=models.MatchValue(value=value))
                      for field, value in (filters or {}).items()]
        res = self.client.query_points(key, query=vector.tolist(), limit=k, with_payload=True,
                                      query_filter=models.Filter(must=conditions) if conditions else None)
        return [hit(p.payload, p.score, "qdrant") for p in res.points]

    def delete_document(self, name, document_id):
        from qdrant_client import models
        key = collection_key(name)
        if not self.client.collection_exists(key):
            return 0
        selector = models.Filter(must=[models.FieldCondition(
            key='metadata."document_id"', match=models.MatchValue(value=document_id))])
        count = self.client.count(key, count_filter=selector, exact=True).count
        self.client.delete(key, points_selector=models.FilterSelector(filter=selector), wait=True)
        return count

    def delete_collection(self, name):
        key = collection_key(name)
        if not self.client.collection_exists(key):
            return False
        # qdrant-client local delete_collection drops the collection reference without
        # closing its SQLite handle. Explicitly release that local collection before
        # deletion; otherwise Windows retains storage.sqlite and reindex can fail.
        # This adapter intentionally supports local Qdrant, not a remote transport.
        self.client._client.collections[key].close()
        self.client.delete_collection(key)
        return True

    def close(self):
        self.client.close()


class PgvectorStore:
    def __init__(self, dsn: str):
        import psycopg

        if not dsn:
            raise ValueError("Set XRAI_PGVECTOR_DSN to a PostgreSQL connection string.")
        self.psycopg, self.dsn = psycopg, dsn
        with psycopg.connect(dsn) as con:
            # Require extension preinstalled by database administrator; do not grant privileges.
            con.execute("SELECT '[1]'::vector")
            con.execute("CREATE TABLE IF NOT EXISTS xrai_vector_collections (name TEXT PRIMARY KEY, dim INTEGER NOT NULL)")
            con.execute("""CREATE TABLE IF NOT EXISTS xrai_vector_records (
                collection TEXT NOT NULL REFERENCES xrai_vector_collections(name),
                id TEXT NOT NULL, content TEXT NOT NULL, metadata JSONB NOT NULL, embedding vector NOT NULL,
                PRIMARY KEY(collection,id))""")

    @staticmethod
    def _literal(vector):
        return json.dumps(vector.tolist(), separators=(",", ":"))

    def upsert(self, name, rows, vectors):
        from psycopg.types.json import Jsonb

        dim = len(vectors[0])
        with self.psycopg.connect(self.dsn) as con:
            con.execute("INSERT INTO xrai_vector_collections VALUES (%s,%s) ON CONFLICT DO NOTHING", (name, dim))
            current = con.execute("SELECT dim FROM xrai_vector_collections WHERE name=%s FOR UPDATE", (name,)).fetchone()
            if current[0] != dim:
                raise ValueError("Collection embedding dimension does not match.")
            with con.cursor() as cur:
                cur.executemany("""INSERT INTO xrai_vector_records VALUES (%s,%s,%s,%s,%s::vector)
                    ON CONFLICT(collection,id) DO UPDATE SET content=EXCLUDED.content,
                    metadata=EXCLUDED.metadata, embedding=EXCLUDED.embedding""",
                    [(name, r.id, r.content, Jsonb(r.metadata), self._literal(v)) for r, v in zip(rows, vectors)])
            return con.execute("SELECT count(*) FROM xrai_vector_records WHERE collection=%s", (name,)).fetchone()[0]

    def query(self, name, vector, k, filters=None):
        with self.psycopg.connect(self.dsn) as con:
            current = con.execute("SELECT dim FROM xrai_vector_collections WHERE name=%s", (name,)).fetchone()
            if not current:
                return []
            if current[0] != len(vector):
                raise ValueError("Collection embedding dimension does not match.")
            # Scope the rows before distance calculation; collections may have different dimensions.
            rows = con.execute("""WITH candidates AS MATERIALIZED (
                SELECT id,content,metadata,embedding FROM xrai_vector_records WHERE collection=%s AND metadata @> %s::jsonb)
                SELECT id,content,metadata,1-(embedding <=> %s::vector) AS score
                FROM candidates ORDER BY score DESC,id LIMIT %s""", (name, json.dumps(filters or {}), self._literal(vector), k)).fetchall()
        return [hit({"id": r[0], "content": r[1], "metadata": r[2]}, r[3], "pgvector") for r in rows]


    def delete_document(self, name, document_id):
        with self.psycopg.connect(self.dsn) as con:
            return con.execute("DELETE FROM xrai_vector_records WHERE collection=%s AND metadata->>'document_id'=%s",
                               (name, document_id)).rowcount

    def delete_collection(self, name):
        with self.psycopg.connect(self.dsn) as con:
            con.execute("DELETE FROM xrai_vector_records WHERE collection=%s", (name,))
            return bool(con.execute("DELETE FROM xrai_vector_collections WHERE name=%s", (name,)).rowcount)


def create_app(engine: Engine = "faiss", data_dir: str | Path | None = None, token: str | None = None):
    from contextlib import asynccontextmanager

    if engine not in ("faiss", "chroma", "qdrant", "pgvector"):
        raise ValueError("Unsupported vector backend.")
    root = Path(data_dir or os.environ.get("XRAI_VECTOR_DATA_DIR", ".xrai-vector-data"))
    expected_token = os.environ.get("XRAI_VECTOR_TOKEN", "") if token is None else token
    # Trusted operator configuration contains credential variable names, never model/client grants.
    scope_json = os.environ.get("XRAI_VECTOR_ACCESS_POLICY", "")
    policies = []
    if scope_json:
        policies = json.loads(scope_json)
        if not isinstance(policies, list) or not policies or len(policies) > 100:
            raise ValueError("Vector access policy must be a nonempty list of at most 100 principals.")
        for policy in policies:
            if (not isinstance(policy, dict) or set(policy) != {"token_env", "collections", "document_ids", "can_write"}
                or not isinstance(policy["token_env"], str) or not policy["token_env"]
                or type(policy["can_write"]) is not bool):
                raise ValueError("Invalid vector principal policy.")
            for key in ("collections", "document_ids"):
                if (not isinstance(policy[key], list) or not 1 <= len(policy[key]) <= 32
                    or any(not isinstance(value, str) or not value or len(value) > 512 for value in policy[key])):
                    raise ValueError("Invalid vector principal scope.")
            if "*" in policy["collections"] or ("*" in policy["document_ids"] and len(policy["document_ids"]) != 1):
                raise ValueError("Collections must be explicit; wildcard documents must stand alone.")
    lock = threading.RLock()

    @asynccontextmanager
    async def lifespan(app):
        root.mkdir(parents=True, exist_ok=True)
        if engine == "pgvector":
            app.state.store = PgvectorStore(os.environ.get("XRAI_PGVECTOR_DSN", ""))
        else:
            app.state.store = {"faiss": FaissStore, "chroma": ChromaStore, "qdrant": QdrantStore}[engine](root)
        try:
            yield
        finally:
            closer = getattr(app.state.store, "close", None)
            if closer:
                closer()

    app = FastAPI(title=f"XR AI Studio Vector Service ({engine})", version="2.0.0", lifespan=lifespan)

    def authorize(request: Request):
        actual = request.headers.get("Authorization", "")
        if policies:
            for policy in policies:
                secret = os.environ.get(policy["token_env"], "")
                if secret and hmac.compare_digest(actual.encode("utf-8"), ("Bearer " + secret).encode("utf-8")):
                    return policy
            raise HTTPException(401, "Invalid or missing authorization.")
        if expected_token and not hmac.compare_digest(actual.encode("utf-8"), ("Bearer " + expected_token).encode("utf-8")):
            raise HTTPException(401, "Invalid or missing authorization.")
        return None

    def require_scope(policy, collection, write=False, document_id=None, entire_collection=False):
        if policy is None:
            return
        if collection not in policy["collections"] or (write and not policy["can_write"]):
            raise HTTPException(403, "Operation is outside the caller's configured scope.")
        documents = policy["document_ids"]
        if entire_collection and documents != ["*"]:
            raise HTTPException(403, "Collection deletion requires full document scope.")
        if document_id is not None and documents != ["*"] and document_id not in documents:
            raise HTTPException(403, "Document is outside the caller's configured scope.")

    def invoke(operation):
        try:
            with lock:
                return operation()
        except ValueError as error:
            raise HTTPException(400, str(error)) from error
        except Exception as error:
            # Do not expose database DSNs, credentials or document content in HTTP errors.
            log.warning("Vector operation failed: %s", type(error).__name__)
            raise HTTPException(503, "Vector backend operation failed.") from error

    @app.get("/health")
    def health(_=Depends(authorize)):
        return {"status": "ok", "service": "xrai-" + engine, **(
            {"faiss_version": app.state.store.faiss.__version__} if engine == "faiss" else {})}

    @app.post("/vectors/upsert")
    def upsert(req: UpsertRequest, _=Depends(authorize)):
        require_scope(_, req.collection, write=True)
        for record in req.records:
            require_scope(_, req.collection, write=True, document_id=record.metadata.get("document_id", ""))
        if req.expected_backend and req.expected_backend != engine:
            raise HTTPException(409, "Requested vector engine differs from running service.")
        if not req.records:
            return {"succeeded": True, "inserted": 0}
        def operation():
            vectors = [normalized(r.vector) for r in req.records]
            if len({len(v) for v in vectors}) != 1:
                raise ValueError("All records must have the same embedding dimension.")
            if len({r.id for r in req.records}) != len(req.records):
                raise ValueError("Duplicate IDs within one batch are not permitted.")
            total = app.state.store.upsert(req.collection, req.records, vectors)
            return {"succeeded": True, "collection": req.collection, "inserted": len(req.records), "total": total}
        return invoke(operation)

    @app.post("/vectors/query")
    def query(req: QueryRequest, _=Depends(authorize)):
        require_scope(_, req.collection, document_id=req.filters.get("document_id"))
        if req.expected_backend and req.expected_backend != engine:
            raise HTTPException(409, "Requested vector engine differs from running service.")
        def operation():
            vector = normalized(req.query_vector)
            if _ is not None and _["document_ids"] != ["*"] and "document_id" not in req.filters:
                # Enforce trusted document scopes before ranking. Client filters can narrow,
                # but never broaden, this set. Merge each authorized document's top-k.
                results = []
                for document_id in dict.fromkeys(_["document_ids"]):
                    filters = dict(req.filters, document_id=document_id)
                    results.extend(app.state.store.query(req.collection, vector, req.top_k, filters))
                results = sorted(results, key=lambda hit: hit["Score"], reverse=True)[:req.top_k]
            else:
                results = app.state.store.query(req.collection, vector, req.top_k, req.filters)
            return {"succeeded": True, "collection": req.collection, "results": results}
        return invoke(operation)

    @app.post("/vectors/delete-document")
    def delete_document(req: DeleteRequest, _=Depends(authorize)):
        require_scope(_, req.collection, write=True, document_id=req.document_id)
        if req.expected_backend and req.expected_backend != engine:
            raise HTTPException(409, "Requested vector engine differs from running service.")
        return invoke(lambda: {"succeeded": True, "collection": req.collection,
                               "deleted": app.state.store.delete_document(req.collection, req.document_id)})

    @app.post("/vectors/delete-collection")
    def delete_collection(req: CollectionRequest, _=Depends(authorize)):
        require_scope(_, req.collection, write=True, entire_collection=True)
        if req.expected_backend and req.expected_backend != engine:
            raise HTTPException(409, "Requested vector engine differs from running service.")
        return invoke(lambda: {"succeeded": True, "collection": req.collection,
                               "deleted": app.state.store.delete_collection(req.collection)})

    return app


app = create_app(os.environ.get("XRAI_VECTOR_ENGINE", "faiss"))
