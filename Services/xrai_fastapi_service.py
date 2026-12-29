"""Optional document/image processing and MCP tools. No model inference is implied.

Bind to loopback. XRAI_SERVICE_TOKEN optionally protects all routes, including health.
Heavy model providers run separately; image inspection reports measured image statistics.
"""
import base64
import binascii
import hmac
import io
import json
import logging
import os
import time
import zipfile
from html.parser import HTMLParser
from typing import Any, Literal

from fastapi import FastAPI, HTTPException, Request
from fastapi.responses import JSONResponse, Response
from pydantic import BaseModel, Field, ValidationError
from PIL import Image, ImageStat, UnidentifiedImageError
from pypdf import PdfReader
from docx import Document

MAX_BODY = 17 * 1024 * 1024
MAX_BYTES = 12 * 1024 * 1024
MAX_PIXELS = 16_000_000
MAX_TEXT = 4_000_000
STARTED = time.monotonic()
log = logging.getLogger(__name__)
app = FastAPI(title="XR AI Studio Local Processing Backend", version="2.0.0")


class DocumentIngestRequest(BaseModel):
    filename: str = Field(min_length=1, max_length=512)
    content_base64: str = Field(min_length=1, max_length=16 * 1024 * 1024)


class ImageInspectRequest(BaseModel):
    mime_type: str = "image/png"
    image_base64: str = Field(min_length=1, max_length=16 * 1024 * 1024)


class McpRequest(BaseModel):
    jsonrpc: Literal["2.0"] = "2.0"
    id: str | int | None = None
    method: str = Field(min_length=1, max_length=128)
    params: dict[str, Any] = Field(default_factory=dict)


@app.middleware("http")
async def request_boundary(request: Request, call_next):
    token = os.environ.get("XRAI_SERVICE_TOKEN", "")
    if token and not hmac.compare_digest(request.headers.get("authorization", "").encode(), ("Bearer " + token).encode()):
        return JSONResponse({"detail": "Invalid or missing authorization."}, status_code=401)
    length = request.headers.get("content-length")
    if length is not None:
        try:
            size = int(length)
        except ValueError:
            return JSONResponse({"detail": "Invalid content length."}, status_code=400)
        if size < 0:
            return JSONResponse({"detail": "Invalid content length."}, status_code=400)
        if size > MAX_BODY:
            return JSONResponse({"detail": "Request exceeds size limit."}, status_code=413)
    chunks, size = [], 0
    async for chunk in request.stream():
        size += len(chunk)
        if size > MAX_BODY:
            return JSONResponse({"detail": "Request exceeds size limit."}, status_code=413)
        chunks.append(chunk)
    request._body = b"".join(chunks)
    return await call_next(request)


def decode_payload(value: str) -> bytes:
    try:
        raw = base64.b64decode(value, validate=True)
    except (ValueError, binascii.Error):
        raise HTTPException(400, "Payload must be valid base64.") from None
    if not raw:
        raise HTTPException(400, "Payload is empty.")
    if len(raw) > MAX_BYTES:
        raise HTTPException(413, "Decoded payload exceeds size limit.")
    return raw


class HtmlText(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.parts, self.hidden = [], 0

    def handle_starttag(self, tag, attrs):
        if tag in ("script", "style"):
            self.hidden += 1

    def handle_endtag(self, tag):
        if tag in ("script", "style"):
            self.hidden = max(0, self.hidden - 1)
        elif not self.hidden:
            self.parts.append("\n")

    def handle_data(self, data):
        if not self.hidden:
            self.parts.append(data)


@app.get("/health")
def health():
    return {"status": "ok", "service": "xrai-fastapi-backend", "version": "2.0.0",
            "capabilities": ["document_parsing", "image_statistics", "mcp_tools"],
            "model_inference": False, "uptime_seconds": round(time.monotonic() - STARTED, 3)}


@app.post("/ingest/document")
def ingest_document(req: DocumentIngestRequest):
    raw = decode_payload(req.content_base64)
    suffix = os.path.splitext(req.filename)[1].lower()
    pages = 1
    try:
        if suffix == ".pdf":
            reader = PdfReader(io.BytesIO(raw))
            if reader.is_encrypted:
                raise HTTPException(400, "Encrypted PDFs require a decrypted input document.")
            pages = len(reader.pages)
            if pages > 500:
                raise HTTPException(413, "PDF exceeds the 500-page limit.")
            parts, chars = [], 0
            for page in reader.pages:
                part = page.extract_text() or ""
                chars += len(part)
                if chars > MAX_TEXT:
                    raise HTTPException(413, "Extracted document exceeds text limit.")
                parts.append(part)
            text, parser = "\n".join(parts), "pypdf"
        elif suffix == ".docx":
            with zipfile.ZipFile(io.BytesIO(raw)) as archive:
                entries = archive.infolist()
                if len(entries) > 4096 or sum(entry.file_size for entry in entries) > 64 * 1024 * 1024:
                    raise HTTPException(413, "DOCX expanded content exceeds size limit.")
            document = Document(io.BytesIO(raw))
            parts = [paragraph.text for paragraph in document.paragraphs]
            parts.extend("\t".join(cell.text for cell in row.cells) for table in document.tables for row in table.rows)
            text, parser = "\n".join(parts), "python-docx"
        elif suffix in (".txt", ".md", ".csv", ".json", ".html", ".htm"):
            text, parser = raw.decode("utf-8-sig"), "utf8-text"
            if suffix == ".json":
                json.loads(text)
            if suffix in (".html", ".htm"):
                html = HtmlText()
                html.feed(text)
                text, parser = "".join(html.parts), "html-parser"
        else:
            raise HTTPException(415, "Supported document types: PDF, DOCX, TXT, MD, CSV, JSON and HTML.")
        if len(text) > MAX_TEXT:
            raise HTTPException(413, "Extracted document exceeds text limit.")
        return {"succeeded": True, "filename": req.filename, "parser": parser,
                "pages": pages, "char_count": len(text), "text": text}
    except HTTPException:
        raise
    except Exception as error:
        log.warning("Document parsing failed: %s", type(error).__name__)
        raise HTTPException(400, "Document is malformed or uses unsupported encoding/content.") from None


@app.post("/vision/inspect")
def inspect_image(req: ImageInspectRequest):
    raw = decode_payload(req.image_base64)
    try:
        with Image.open(io.BytesIO(raw)) as source:
            width, height = source.size
            if width * height > MAX_PIXELS:
                raise HTTPException(413, "Image exceeds pixel limit.")
            with source.convert("RGB") as image:
                means = [round(value, 2) for value in ImageStat.Stat(image).mean]
        return {"succeeded": True, "width": width, "height": height, "mean_rgb": means,
                "summary": f"Analyzed {width}x{height} RGB image.", "model_inference": False}
    except HTTPException:
        raise
    except (UnidentifiedImageError, OSError, ValueError, Image.DecompressionBombError):
        raise HTTPException(400, "Image is malformed or unsupported.") from None


TOOLS = [
    {"name": "ingest_document", "description": "Parse supplied document bytes into text.",
     "inputSchema": DocumentIngestRequest.model_json_schema()},
    {"name": "inspect_image", "description": "Measure image dimensions and RGB means; does not detect objects.",
     "inputSchema": ImageInspectRequest.model_json_schema()},
    {"name": "get_service_info", "description": "Read actual processing service capabilities and uptime.",
     "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False}},
]


@app.post("/mcp")
def mcp(req: McpRequest):
    envelope = {"jsonrpc": "2.0", "id": req.id}
    if req.method.startswith("notifications/"):
        return Response(status_code=202)
    if req.method == "initialize":
        return {**envelope, "result": {"protocolVersion": "2024-11-05",
                "capabilities": {"tools": {}}, "serverInfo": {"name": "xrai-fastapi-mcp", "version": "2.0.0"}}}
    if req.method == "tools/list":
        return {**envelope, "result": {"tools": TOOLS}}
    if req.method == "tools/call":
        name, arguments = req.params.get("name"), req.params.get("arguments", {})
        if not isinstance(arguments, dict):
            return {**envelope, "error": {"code": -32602, "message": "Tool arguments must be an object."}}
        if name not in {tool["name"] for tool in TOOLS}:
            return {**envelope, "error": {"code": -32602, "message": "Tool is not registered."}}
        try:
            if name == "get_service_info":
                if arguments:
                    raise ValueError("No arguments accepted")
                result = health()
            elif name == "ingest_document":
                result = ingest_document(DocumentIngestRequest.model_validate(arguments))
            else:
                result = inspect_image(ImageInspectRequest.model_validate(arguments))
            return {**envelope, "result": {"content": [{"type": "text", "text": json.dumps(result)}], "isError": False}}
        except (ValidationError, ValueError):
            return {**envelope, "error": {"code": -32602, "message": "Invalid tool arguments."}}
        except HTTPException as error:
            return {**envelope, "result": {"content": [{"type": "text", "text": error.detail}], "isError": True}}
    return {**envelope, "error": {"code": -32601, "message": "Method is not supported."}}
