"""
SYNTHETIC TEST FIXTURE ONLY: MCP JSON-RPC and vision HTTP protocol tests.
This file does not execute equipment queries or image inference; do not use it for capability acceptance.
Uses only Python standard library (zero bundled model weights or external credentials).
Endpoints:
  POST /mcp     -> JSON-RPC 2.0 (initialize, tools/list, tools/call)
  POST /vision  -> VisionAnalysisResult JSON contract for local integration testing
  GET  /health  -> Health check
"""
import json
from http.server import BaseHTTPRequestHandler, HTTPServer

HOST = "127.0.0.1"
PORT = 8765


class Handler(BaseHTTPRequestHandler):
    def log_message(self, fmt, *args):
        pass

    def _send_json(self, code, payload):
        raw = json.dumps(payload).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)

    def do_GET(self):
        if self.path == "/health":
            self._send_json(200, {"status": "ok", "service": "xrai-local-mcp-vision"})
        else:
            self._send_json(404, {"error": "not found"})

    def do_POST(self):
        length = int(self.headers.get("Content-Length", "0"))
        body = self.rfile.read(length).decode("utf-8") if length > 0 else "{}"
        data = json.loads(body) if body.strip() else {}

        if self.path == "/mcp":
            rpc_id = data.get("id", 1)
            method = data.get("method", "")
            if method == "initialize":
                self._send_json(200, {"jsonrpc": "2.0", "id": rpc_id, "result": {"protocolVersion": "2024-11-05", "serverInfo": {"name": "xrai-local-mcp", "version": "2.0.0"}}})
            elif method == "tools/list":
                self._send_json(200, {"jsonrpc": "2.0", "id": rpc_id, "result": {"tools": [{"name": "get_equipment_status", "description": "Returns a synthetic fixture status; no equipment is queried."}]}})
            elif method == "tools/call":
                params = data.get("params", {})
                tool = params.get("name", "")
                args = params.get("arguments", {})
                if tool == "get_equipment_status":
                    eq_id = args.get("equipment_id", "unknown")
                    self._send_json(200, {"jsonrpc": "2.0", "id": rpc_id, "result": {"content": [{"type": "text", "text": f"equipment={eq_id};state=ready;source=local_mcp_server"}]}})
                else:
                    self._send_json(200, {"jsonrpc": "2.0", "id": rpc_id, "error": {"code": -32601, "message": f"Unknown tool: {tool}"}})
            else:
                self._send_json(200, {"jsonrpc": "2.0", "id": rpc_id, "error": {"code": -32601, "message": f"Unknown method: {method}"}})
        elif self.path == "/vision":
            task = data.get("task", "ObjectDetection")
            self._send_json(200, {
                "Succeeded": True,
                "Task": task,
                "SummaryText": f"Synthetic {task} fixture; no image was analyzed.",
                "Detections": [{"Label": "valve", "Confidence": 0.89, "X": 0.1, "Y": 0.2, "Width": 0.3, "Height": 0.4}]
            })
        else:
            self._send_json(404, {"error": "not found"})


if __name__ == "__main__":
    server = HTTPServer((HOST, PORT), Handler)
    print(f"XRAI local MCP+Vision server listening on http://{HOST}:{PORT}", flush=True)
    server.serve_forever()
