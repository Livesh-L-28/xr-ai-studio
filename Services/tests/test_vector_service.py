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
            with client() as c:
                response = query(c)
                self.assertEqual(response.status_code, 200, response.text)
                self.assertEqual(response.json()["results"][0]["Content"], "updated")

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
