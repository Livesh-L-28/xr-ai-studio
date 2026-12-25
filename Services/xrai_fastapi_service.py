"""
XR AI Studio 2.0 — FastAPI Local AI Backend Service
Provides real document ingestion (PDF, DOCX, TXT, MD via pypdf/python-docx),
real image inspection (dimensions, format, RGB means via Pillow),
and MCP JSON-RPC 2.0 tool discovery/invocation.
Uses only dependencies in Services/requirements-core.txt (zero bundled model weights).
"""
import base64
import io
from typing import Any, Dict, List

from fastapi import FastAPI
from pydantic import BaseModel
from PIL import Image
from pypdf import PdfReader
from docx import Document

app = FastAPI(title="XR AI Studio 2.0 Local Backend", version="2.0.0")


class DocumentIngestRequest(BaseModel):
    filename: str
    content_base64: str


class ImageInspectRequest(BaseModel):
    mime_type: str = "image/png"
    image_base64: str


class McpRequest(BaseModel):
    jsonrpc: str = "2.0"
    id: Any = 1
    method: str
    params: Dict[str, Any] = {}


@app.get("/health")
def health():
    return {"status": "ok", "service": "xrai-fastapi-backend", "version": "2.0.0"}


@app.post("/ingest/document")
def ingest_document(req: DocumentIngestRequest):
    raw = base64.b64decode(req.content_base64)
    lower = req.filename.lower()
    if lower.endswith(".pdf"):
        reader = PdfReader(io.BytesIO(raw))
        text = "\n".join((p.extract_text() or "") for p in reader.pages)
        parser = "pypdf"
        pages = len(reader.pages)
    elif lower.endswith(".docx"):
        doc = Document(io.BytesIO(raw))
        text = "\n".join(p.text for p in doc.paragraphs)
        parser = "python-docx"
        pages = 1
    else:
        text = raw.decode("utf-8", errors="replace")
        parser = "utf8-text"
        pages = 1

    return {
        "succeeded": True,
        "filename": req.filename,
        "parser": parser,
        "pages": pages,
        "char_count": len(text),
        "text": text,
    }


@app.post("/vision/inspect")
def inspect_image(req: ImageInspectRequest):
    raw = base64.b64decode(req.image_base64)
    img = Image.open(io.BytesIO(raw)).convert("RGB")
    w, h = img.size
    pixels = list(img.getdata())
    n = max(1, len(pixels))
    mean_r = round(sum(p[0] for p in pixels) / n, 2)
    mean_g = round(sum(p[1] for p in pixels) / n, 2)
    mean_b = round(sum(p[2] for p in pixels) / n, 2)
    return {
        "succeeded": True,
        "width": w,
        "height": h,
        "mean_rgb": [mean_r, mean_g, mean_b],
        "summary": f"Analyzed {w}x{h} RGB image (mean R={mean_r}, G={mean_g}, B={mean_b}).",
    }


@app.post("/mcp")
def mcp(req: McpRequest):
    if req.method == "initialize":
        return {
            "jsonrpc": "2.0",
            "id": req.id,
            "result": {
                "protocolVersion": "2024-11-05",
                "serverInfo": {"name": "xrai-fastapi-mcp", "version": "2.0.0"},
            },
        }
    if req.method == "tools/list":
        return {
            "jsonrpc": "2.0",
            "id": req.id,
            "result": {
                "tools": [
                    {"name": "get_equipment_status", "description": "Returns status for an equipment ID."}
                ]
            },
        }
    if req.method == "tools/call":
        name = req.params.get("name", "")
        args = req.params.get("arguments", {})
        if name == "get_equipment_status":
            eq = args.get("equipment_id", "unknown")
            return {
                "jsonrpc": "2.0",
                "id": req.id,
                "result": {
                    "content": [{"type": "text", "text": f"equipment={eq};state=ready;source=fastapi_mcp"}]
                },
            }
        return {"jsonrpc": "2.0", "id": req.id, "error": {"code": -32601, "message": f"Unknown tool: {name}"}}
    return {"jsonrpc": "2.0", "id": req.id, "error": {"code": -32601, "message": f"Unknown method: {req.method}"}}
