"""Trusted caller scopes exercised against actual optional vector stores."""
import json
import os
import secrets
import tempfile
import unittest
from unittest.mock import patch
from fastapi.testclient import TestClient
from Services.xrai_vector_service import create_app


class VectorPermissionTests(unittest.TestCase):
    def test_scopes_are_enforced_before_ranking_and_writes(self):
        engines = ["faiss", "chroma", "qdrant"]
        if os.environ.get("XRAI_PGVECTOR_DSN"):
            engines.append("pgvector")
        for engine in engines:
            with self.subTest(engine=engine), tempfile.TemporaryDirectory() as directory:
                reader, writer, admin = (secrets.token_urlsafe(32) for _ in range(3))
                policy = [
                    {"token_env":"XRAI_TEST_READER", "collections":["permission-test"], "document_ids":["public"], "can_write":False},
                    {"token_env":"XRAI_TEST_WRITER", "collections":["permission-test"], "document_ids":["public"], "can_write":True},
                    {"token_env":"XRAI_TEST_ADMIN", "collections":["permission-test"], "document_ids":["*"], "can_write":True},
                ]
                with patch.dict(os.environ, {"XRAI_VECTOR_ACCESS_POLICY":json.dumps(policy),"XRAI_TEST_READER":reader,"XRAI_TEST_WRITER":writer,"XRAI_TEST_ADMIN":admin}):
                    with TestClient(create_app(engine,data_dir=directory,token="legacy-token")) as client:
                        headers=lambda token:{"Authorization":"Bearer "+token}
                        record=lambda name,vector:{"id":name,"content":name,"vector":vector,"metadata":{"document_id":name,"chunk_id":"1"}}
                        payload={"collection":"permission-test","records":[record("private",[1,0]),record("public",[.6,.8])]}
                        self.assertEqual(client.post('/vectors/upsert',json=payload,headers=headers(admin)).status_code,200)
                        query={"collection":"permission-test","query_vector":[1,0],"top_k":1}
                        response=client.post('/vectors/query',json=query,headers=headers(reader))
                        self.assertEqual(response.status_code,200,response.text)
                        self.assertEqual([item['DocumentId'] for item in response.json()['results']],['public'])
                        forbidden=dict(query,filters={"document_id":"private"})
                        self.assertEqual(client.post('/vectors/query',json=forbidden,headers=headers(reader)).status_code,403)
                        self.assertEqual(client.post('/vectors/query',json=dict(query,collection="other"),headers=headers(reader)).status_code,403)
                        self.assertEqual(client.post('/vectors/query',json=query,headers=headers("legacy-token")).status_code,401)
                        self.assertEqual(client.post('/vectors/upsert',json=payload,headers=headers(reader)).status_code,403)
                        self.assertEqual(client.post('/vectors/upsert',json=payload,headers=headers(writer)).status_code,403)
                        self.assertEqual(client.post('/vectors/upsert',json={"collection":"permission-test","records":[record("public",[.8,.6])]},headers=headers(writer)).status_code,200)
                        self.assertEqual(client.post('/vectors/delete-document',json={"collection":"permission-test","document_id":"private"},headers=headers(writer)).status_code,403)
                        self.assertEqual(client.post('/vectors/delete-collection',json={"collection":"permission-test"},headers=headers(writer)).status_code,403)
                        self.assertEqual(client.post('/vectors/delete-document',json={"collection":"permission-test","document_id":"public"},headers=headers(writer)).status_code,200)
                        self.assertEqual(client.post('/vectors/query',json=query,headers=headers(reader)).json()['results'],[])
                        self.assertEqual(client.post('/vectors/delete-collection',json={"collection":"permission-test"},headers=headers(admin)).status_code,200)

    def test_invalid_or_empty_policy_refuses_service_configuration(self):
        for policy in ('[]','{}','[{"token_env":"missing"}]'):
            with self.subTest(policy=policy),patch.dict(os.environ,{"XRAI_VECTOR_ACCESS_POLICY":policy}):
                with self.assertRaises(ValueError):
                    create_app('faiss')


if __name__ == '__main__':
    unittest.main()
