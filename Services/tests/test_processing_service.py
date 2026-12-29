"""Real parsers and measured image data; no model or provider doubles."""
import base64
import io
import json
import os
import unittest
from unittest.mock import patch
from concurrent.futures import ThreadPoolExecutor
from fastapi.testclient import TestClient
from PIL import Image
from docx import Document
from Services.xrai_fastapi_service import app


def encoded(raw):
    return base64.b64encode(raw).decode()


class TestProcessingService(unittest.TestCase):
    def setUp(self):
        self.env = patch.dict(os.environ, {"XRAI_SERVICE_TOKEN": "validation-token"})
        self.env.start()
        self.client = TestClient(app, headers={"Authorization": "Bearer validation-token"})
        self.client.__enter__()

    def tearDown(self):
        self.client.__exit__(None, None, None)
        self.env.stop()

    def test_authentication_and_actual_capabilities(self):
        with TestClient(app) as anonymous:
            self.assertEqual(anonymous.get("/health").status_code, 401)
        state = self.client.get("/health").json()
        self.assertFalse(state["model_inference"])
        self.assertGreaterEqual(state["uptime_seconds"], 0)

    def test_document_formats_and_errors(self):
        for suffix in ("txt", "md", "csv"):
            response = self.client.post("/ingest/document", json={"filename": "input." + suffix, "content_base64": encoded(b"actual content")})
            self.assertEqual(response.status_code, 200, response.text)
            self.assertEqual(response.json()["text"], "actual content")
        for suffix, raw, expected in (("html", b"<p>visible</p><script>hidden</script>", "visible\n"),
                                       ("json", b'{"a":1}', '{"a":1}')):
            response = self.client.post("/ingest/document", json={"filename": "input." + suffix, "content_base64": encoded(raw)})
            self.assertEqual(response.json()["text"], expected)
        doc = Document()
        doc.add_paragraph("paragraph")
        doc.add_table(rows=1, cols=1).cell(0, 0).text = "table content"
        buffer = io.BytesIO()
        doc.save(buffer)
        response = self.client.post("/ingest/document", json={"filename": "real.docx", "content_base64": encoded(buffer.getvalue())})
        self.assertIn("table content", response.json()["text"])
        for filename, raw, status in (("bad.pdf", b"broken", 400), ("bad.json", b"{", 400), ("bad.exe", b"binary", 415)):
            response = self.client.post("/ingest/document", json={"filename": filename, "content_base64": encoded(raw)})
            self.assertEqual(response.status_code, status, response.text)
        self.assertEqual(self.client.post("/ingest/document", json={"filename": "a.txt", "content_base64": "!?bad"}).status_code, 400)

    def test_measured_image_and_malformed_input(self):
        image = Image.new("RGB", (3, 2), (10, 20, 30))
        buffer = io.BytesIO()
        image.save(buffer, format="PNG")
        response = self.client.post("/vision/inspect", json={"image_base64": encoded(buffer.getvalue())})
        self.assertEqual(response.status_code, 200, response.text)
        self.assertEqual(response.json()["mean_rgb"], [10, 20, 30])
        self.assertEqual(response.json()["width"], 3)
        self.assertEqual(self.client.post("/vision/inspect", json={"image_base64": encoded(b"invalid")}).status_code, 400)

    def test_real_mcp_tools_and_errors(self):
        def rpc(method, params=None):
            return self.client.post("/mcp", json={"jsonrpc": "2.0", "id": 1, "method": method, "params": params or {}})
        tools = rpc("tools/list").json()["result"]["tools"]
        self.assertNotIn("get_equipment_status", [tool["name"] for tool in tools])
        self.assertTrue(all("inputSchema" in tool for tool in tools))
        result = rpc("tools/call", {"name": "ingest_document", "arguments": {"filename": "a.txt", "content_base64": encoded(b"real source")}}).json()
        self.assertEqual(json.loads(result["result"]["content"][0]["text"])["text"], "real source")
        self.assertEqual(rpc("tools/call", {"name": "unknown"}).json()["error"]["code"], -32602)
        self.assertEqual(rpc("tools/call", {"name": "ingest_document", "arguments": []}).json()["error"]["code"], -32602)
        self.assertEqual(rpc("notifications/initialized").status_code, 202)

    def test_concurrent_processing_keeps_payloads_isolated(self):
        def ingest(index):
            text = "session-" + str(index)
            response = self.client.post("/ingest/document", json={"filename": "a.txt", "content_base64": encoded(text.encode())})
            return response.json()["text"] == text
        with ThreadPoolExecutor(max_workers=8) as pool:
            self.assertTrue(all(pool.map(ingest, range(40))))


if __name__ == "__main__":
    unittest.main()
