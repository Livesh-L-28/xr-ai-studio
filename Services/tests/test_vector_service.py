"""Exercises real vector engines, no synthetic stores. Optional pgvector DSN."""
import os
import tempfile
import unittest
import uuid

from fastapi.testclient import TestClient
from Services.xrai_vector_service import create_app


class TestRealVectorStores(unittest.TestCase):
    def _exercise(self, engine):
        with tempfile.TemporaryDirectory() as root:
            collection = "acceptance-" + uuid.uuid4().hex
            headers = {"Authorization": "Bearer test-token"}
            def client():
                return TestClient(create_app(engine, root, token="test-token"))
            def record(id, content, vector):
                return {"id": id, "content": content, "vector": vector,
                        "metadata": {"document_id": "manual", "chunk_id": id, "source_title": "Manual"}}
            def upsert(c, rows, name=collection):
                return c.post("/vectors/upsert", json={"collection": name, "records": rows}, headers=headers)
            def query(c, vec=[1, 0, 0], name=collection):
                return c.post("/vectors/query", json={"collection": name, "query_vector": vec, "top_k": 2}, headers=headers)
            with client() as c:
                self.assertEqual(c.get("/health").status_code, 401)
                self.assertEqual(c.get("/health", headers=headers).json()["service"], "xrai-" + engine)
                wrong_engine = "chroma" if engine == "faiss" else "faiss"
                self.assertEqual(c.post("/vectors/query", json={"expected_backend": wrong_engine, "query_vector": [1, 0]}, headers=headers).status_code, 409)
                self.assertEqual(upsert(c, [record("a", "old", [1, 0, 0]), record("b", "other", [0, 1, 0])]).status_code, 200)
                response = upsert(c, [record("a", "updated", [1, 0, 0])])
                self.assertEqual(response.status_code, 200, response.text)
                self.assertEqual(response.json()["total"], 2)
                self.assertNotEqual(upsert(c, [record("bad", "bad", [1, 0])]).status_code, 200)
                self.assertEqual(upsert(c, [record("bad", "bad", [0, 0, 0])]).status_code, 400)
                self.assertEqual(upsert(c, [record("private", "isolated", [1, 0])], collection+"-other").status_code, 200)
                self.assertEqual(query(c, name=collection+"-unknown").json()["results"], [])
                response = query(c)
                self.assertEqual(response.status_code, 200, response.text)
                hits = response.json()["results"]
                self.assertEqual(len(hits), 2)
                self.assertEqual(hits[0]["Content"], "updated")
                self.assertEqual(hits[0]["DocumentId"], "manual")
                self.assertAlmostEqual(hits[0]["Score"], 1, places=4)
                self.assertNotEqual(query(c, [1, 0]).status_code, 200)
                # Filtering happens before top-k, not after an unrestricted nearest match.
                self.assertEqual(upsert(c, [record("z", "allowed", [0.6, 0.8, 0])]).status_code, 200)
                filtered = c.post("/vectors/query", json={"collection": collection,
                    "query_vector": [1, 0, 0], "top_k": 1, "filters": {"chunk_id": "z"}}, headers=headers)
                self.assertEqual(filtered.status_code, 200, filtered.text)
                self.assertEqual([r["Content"] for r in filtered.json()["results"]], ["allowed"])
                missing = c.post("/vectors/query", json={"collection": collection,
                    "query_vector": [1, 0, 0], "filters": {"missing": "z"}}, headers=headers)
                self.assertEqual(missing.status_code, 200, missing.text)
                self.assertEqual(missing.json()["results"], [])
            with client() as c:
                response = query(c)
                self.assertEqual(response.status_code, 200, response.text)
                self.assertEqual(response.json()["results"][0]["Content"], "updated")
                delete = {"collection": collection, "document_id": "manual"}
                self.assertEqual(c.post("/vectors/delete-document", json=delete).status_code, 401)
                wrong = dict(delete, expected_backend="chroma" if engine == "faiss" else "faiss")
                self.assertEqual(c.post("/vectors/delete-document", json=wrong, headers=headers).status_code, 409)
                deleted = c.post("/vectors/delete-document", json=delete, headers=headers)
                self.assertEqual(deleted.status_code, 200, deleted.text)
                self.assertEqual(deleted.json()["deleted"], 3)
                self.assertEqual(query(c).json()["results"], [])
                self.assertEqual(c.post("/vectors/delete-document", json=delete, headers=headers).json()["deleted"], 0)
                self.assertEqual(query(c, [1, 0], collection+"-other").json()["results"][0]["Content"], "isolated")
                payload = {"collection": collection}
                self.assertTrue(c.post("/vectors/delete-collection", json=payload, headers=headers).json()["deleted"])
                self.assertFalse(c.post("/vectors/delete-collection", json=payload, headers=headers).json()["deleted"])
                self.assertEqual(query(c).json()["results"], [])
                # A removed collection can be recreated with a different embedding dimension.
                self.assertEqual(upsert(c, [record("new", "reindexed", [1, 0])]).status_code, 200)
            with client() as c:
                self.assertEqual(query(c, [1, 0]).json()["results"][0]["Content"], "reindexed")

    def test_faiss(self):
        self._exercise("faiss")

    def test_chroma(self):
        self._exercise("chroma")

    def test_qdrant(self):
        self._exercise("qdrant")

    @unittest.skipUnless(os.environ.get("XRAI_PGVECTOR_DSN"), "PostgreSQL with pgvector not configured")
    def test_pgvector(self):
        self._exercise("pgvector")


if __name__ == "__main__":
    unittest.main()
