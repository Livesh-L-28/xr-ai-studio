"""Optional actual YOLO inference; explicit local model, bounded inputs and owned execution slot."""
import base64
import binascii
import io
import os
from pathlib import Path
import secrets
import threading
import time
from typing import List

import torch
from fastapi import FastAPI, HTTPException, Request
from pydantic import BaseModel, Field, AliasChoices
from PIL import Image, UnidentifiedImageError
os.environ["YOLO_AUTOINSTALL"] = "false"
from ultralytics import YOLO

app = FastAPI(title="XR AI Studio YOLO Service", version="2.0.0")
_MODEL = None
_SLOT = threading.Lock()


@app.middleware("http")
async def boundary(request: Request, call_next):
    token = os.environ.get("XRAI_SERVICE_TOKEN", "")
    if token and not secrets.compare_digest(request.headers.get("authorization", ""), "Bearer " + token):
        from fastapi.responses import JSONResponse
        return JSONResponse({"detail": "Unauthorized"}, status_code=401)
    length = request.headers.get("content-length")
    if length:
        try:
            if int(length) > 16 * 1024 * 1024:
                raise ValueError()
        except ValueError:
            from fastapi.responses import JSONResponse
            return JSONResponse({"detail": "Request body exceeds limit"}, status_code=413)
    return await call_next(request)


def _get_model():
    global _MODEL
    if _MODEL is None:
        path = Path(os.environ.get("XRAI_YOLO_MODEL", ""))
        if not path.is_file() or path.suffix.lower() != ".pt":
            raise HTTPException(503, "Configure XRAI_YOLO_MODEL with an installed local object-detection model. Requests never download models.")
        candidate = YOLO(str(path))
        if candidate.task != "detect":
            raise HTTPException(503, "Configured model does not support object detection.")
        _MODEL = candidate
    return _MODEL


class YoloRequest(BaseModel):
    image_base64: str = Field(min_length=1, max_length=16 * 1024 * 1024,
                             validation_alias=AliasChoices("image_base64", "ImageBytes"))
    confidence_threshold: float = Field(default=0.25, ge=0, le=1,
                                       validation_alias=AliasChoices("confidence_threshold", "ConfidenceThreshold"))
    Task: str | int = Field(default="ObjectDetection", validation_alias=AliasChoices("task", "Task"))


@app.get("/health")
def health():
    return {"status": "ok", "service": "xrai-yolo", "model_ready": _MODEL is not None,
            "supported_tasks": ["ObjectDetection"], "cuda": torch.cuda.is_available(),
            "device": torch.cuda.get_device_name(0) if torch.cuda.is_available() else "cpu"}


@app.post("/vision/yolo")
def detect(req: YoloRequest):
    if req.Task not in ("ObjectDetection", 1):
        raise HTTPException(422, "This provider supports object detection only.")
    try:
        raw = base64.b64decode(req.image_base64, validate=True)
        if len(raw) > 12 * 1024 * 1024:
            raise HTTPException(413, "Encoded image exceeds limit.")
        with Image.open(io.BytesIO(raw)) as source:
            if source.width < 1 or source.height < 1 or source.width * source.height > 16 * 1024 * 1024:
                raise HTTPException(413, "Image dimensions exceed limit.")
            img = source.convert("RGB")
    except HTTPException:
        raise
    except (binascii.Error, ValueError, UnidentifiedImageError, OSError, Image.DecompressionBombError):
        raise HTTPException(400, "Invalid base64 or image data.") from None
    if not _SLOT.acquire(blocking=False):
        img.close()
        raise HTTPException(503, "Inference is busy; retry later.", headers={"Retry-After": "1"})
    try:
        model = _get_model()
        device = "cuda" if torch.cuda.is_available() else "cpu"
        if device == "cuda":
            torch.cuda.reset_peak_memory_stats()
        started = time.perf_counter()
        with torch.inference_mode():
            results = model.predict(img, device=device, conf=req.confidence_threshold, verbose=False)
        if device == "cuda":
            torch.cuda.synchronize()
        latency = round((time.perf_counter() - started) * 1000, 3)
        detections: List[dict] = []
        for box in results[0].boxes:
            xyxy = box.xyxy[0].tolist()
            label = model.names.get(int(box.cls[0].item()), str(int(box.cls[0].item())))
            detections.append({"Label": label, "Confidence": float(box.conf[0].item()),
                               "X": xyxy[0] / img.width, "Y": xyxy[1] / img.height,
                               "Width": (xyxy[2] - xyxy[0]) / img.width,
                               "Height": (xyxy[3] - xyxy[1]) / img.height})
        peak = round(torch.cuda.max_memory_allocated() / (1024 * 1024), 3) if device == "cuda" else 0
        return {"Succeeded": True, "Task": "ObjectDetection", "Device": device,
                "LatencyMs": latency, "PeakVramMb": peak, "Detections": detections,
                "SummaryText": "Detected %d objects using the configured YOLO model." % len(detections)}
    except HTTPException:
        raise
    except Exception:
        raise HTTPException(503, "Object detection failed; check local model and hardware configuration.") from None
    finally:
        img.close()
        _SLOT.release()
