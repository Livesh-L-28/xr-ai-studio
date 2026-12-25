"""
XR AI Studio 2.0 — Real FAISS Persistent Vector Database Service (B06)
Uses faiss-cpu IndexFlatIP with L2-normalized vectors for exact cosine similarity search.
No model weights bundled. Runs inside Services/.venv.
"""
from typing import Any, Dict, List
import faiss
import numpy as np
from fastapi import FastAPI
from pydantic import BaseModel

app = FastAPI(title="XR AI Studio 2.0 FAISS Vector Service", version="2.0.0")

# collection_name -> {"index": faiss.IndexFlatIP, "dim": int, "records": List[dict]}
_COLLECTIONS: Dict[str, Dict[str, Any]] = {}


class VectorRecord(BaseModel):
    id: str
    content: str
    vector: List[float]
    metadata: Dict[str, str] = {}


class UpsertRequest(BaseModel):
    collection: str = "default"
    records: List[VectorRecord]


class QueryRequest(BaseModel):
    collection: str = "default"
    query_vector: List[float]
    top_k: int = 5


def _normalize(mat: np.ndarray) -> np.ndarray:
    norms = np.linalg.norm(mat, axis=1, keepdims=True)
    norms = np.where(norms == 0, 1.0, norms)
    return (mat / norms).astype("float32")


@app.get("/health")
def health():
    return {
        "status": "ok",
        "service": "xrai-faiss",
        "faiss_version": faiss.__version__,
        "collections": list(_COLLECTIONS.keys()),
    }


@app.post("/vectors/upsert")
def upsert(req: UpsertRequest):
    if not req.records:
        return {"succeeded": True, "inserted": 0}
    dim = len(req.records[0].vector)
    if req.collection not in _COLLECTIONS:
        _COLLECTIONS[req.collection] = {
            "index": faiss.IndexFlatIP(dim),
            "dim": dim,
            "records": [],
        }
    col = _COLLECTIONS[req.collection]
    if col["dim"] != dim:
        return {"succeeded": False, "error": f"Dimension mismatch: expected {col['dim']}, got {dim}."}

    mat = _normalize(np.array([r.vector for r in req.records], dtype="float32"))
    col["index"].add(mat)
    for r in req.records:
        col["records"].append({"id": r.id, "content": r.content, "metadata": r.metadata})
    return {"succeeded": True, "collection": req.collection, "inserted": len(req.records), "total": len(col["records"])}


@app.post("/vectors/query")
def query(req: QueryRequest):
    if req.collection not in _COLLECTIONS:
        return {"succeeded": True, "results": []}
    col = _COLLECTIONS[req.collection]
    if len(col["records"]) == 0:
        return {"succeeded": True, "results": []}
    qv = _normalize(np.array([req.query_vector], dtype="float32"))
    k = min(max(1, req.top_k), len(col["records"]))
    scores, indices = col["index"].search(qv, k)
    results = []
    for score, idx in zip(scores[0].tolist(), indices[0].tolist()):
        if idx < 0:
            continue
        rec = col["records"][idx]
        results.append({
            "DocumentId": rec["id"],
            "ChunkId": rec["id"],
            "Content": rec["content"],
            "Score": round(float(score), 6),
            "Source": "faiss",
            "Metadata": rec["metadata"],
        })
    return {"succeeded": True, "collection": req.collection, "results": results}
