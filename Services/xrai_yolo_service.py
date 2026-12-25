"""
XR AI Studio 2.0 — Real GPU YOLO11n Object Detection Service
Runs inside Services/.venv-gpu (PyTorch 2.11.0+cu128 + Ultralytics on RTX 5060).
No model weights are bundled in the Unity UPM package.
"""
import base64
import io
import time
from typing import List

import torch
from fastapi import FastAPI
from pydantic import BaseModel
from PIL import Image
from ultralytics import YOLO

app = FastAPI(title="XR AI Studio 2.0 YOLO Service", version="2.0.0")
_MODEL = None


def _get_model():
    global _MODEL
    if _MODEL is None:
        _MODEL = YOLO("yolo11n.pt")
    return _MODEL


class YoloRequest(BaseModel):
    image_base64: str
    confidence_threshold: float = 0.25


@app.get("/health")
def health():
    return {
        "status": "ok",
        "service": "xrai-yolo-gpu",
        "cuda": torch.cuda.is_available(),
        "device": torch.cuda.get_device_name(0) if torch.cuda.is_available() else "cpu",
    }


@app.post("/vision/yolo")
def detect(req: YoloRequest):
    raw = base64.b64decode(req.image_base64)
    img = Image.open(io.BytesIO(raw)).convert("RGB")
    device = "cuda" if torch.cuda.is_available() else "cpu"
    model = _get_model()

    t0 = time.perf_counter()
    res = model.predict(img, device=device, conf=req.confidence_threshold, verbose=False)
    latency_ms = round((time.perf_counter() - t0) * 1000.0, 2)

    detections: List[dict] = []
    w, h = img.size
    for box in res[0].boxes:
        xyxy = box.xyxy[0].tolist()
        cls_id = int(box.cls[0].item())
        label = model.names.get(cls_id, str(cls_id))
        detections.append({
            "Label": label,
            "Confidence": round(float(box.conf[0].item()), 4),
            "X": round(xyxy[0] / max(1, w), 4),
            "Y": round(xyxy[1] / max(1, h), 4),
            "Width": round((xyxy[2] - xyxy[0]) / max(1, w), 4),
            "Height": round((xyxy[3] - xyxy[1]) / max(1, h), 4),
        })

    vram_mb = round(torch.cuda.max_memory_allocated() / (1024 * 1024), 1) if torch.cuda.is_available() else 0.0
    return {
        "Succeeded": True,
        "Task": "ObjectDetection",
        "Device": device,
        "LatencyMs": latency_ms,
        "PeakVramMb": vram_mb,
        "SummaryText": f"YOLO11n detected {len(detections)} object(s) in {latency_ms} ms on {device}.",
        "Detections": detections,
    }
