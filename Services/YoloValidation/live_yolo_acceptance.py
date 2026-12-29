"""Actual local model acceptance; run with existing isolated GPU interpreter."""
from pathlib import Path
import argparse
import base64
import hashlib
import importlib.util
import json
import os
import secrets
import sys
import time

parser=argparse.ArgumentParser()
parser.add_argument('--repository',type=Path,required=True)
parser.add_argument('--model',type=Path,required=True)
parser.add_argument('--output',type=Path,required=True)
args=parser.parse_args()
args.repository=args.repository.resolve()
args.output.mkdir(parents=True,exist_ok=True)
sys.path.insert(0,str(args.repository))
os.environ['XRAI_YOLO_MODEL']=str(args.model.resolve())
os.environ['XRAI_SERVICE_TOKEN']=secrets.token_urlsafe(32)
from fastapi.testclient import TestClient
import torch
from Services import xrai_yolo_service as service
asset=Path(importlib.util.find_spec('ultralytics').origin).parent/'assets/bus.jpg'
data=asset.read_bytes()
started=time.monotonic()
record={'autoinstall_disabled':os.environ.get('YOLO_AUTOINSTALL') == 'false','production_ready':False,'scope':'actual installed YOLO detection through service TestClient on existing GPU; not Unity capture/physical hardware acceptance',
        'model_sha256':hashlib.sha256(args.model.read_bytes()).hexdigest(),
        'image_sha256':hashlib.sha256(data).hexdigest(),
        'source_sha256':hashlib.sha256(Path(service.__file__).read_bytes()).hexdigest(),
        'torch':torch.__version__,'cuda':torch.cuda.is_available(),'runs':[]}
try:
    with TestClient(service.app) as client:
        assert client.get('/health').status_code==401
        client.headers['Authorization']='Bearer '+os.environ['XRAI_SERVICE_TOKEN']
        assert client.get('/health').json()['model_ready'] is False
        assert client.post('/vision/yolo',json={'ImageBytes':'invalid!'}).status_code==400
        assert client.post('/vision/yolo',json={'image_base64':base64.b64encode(data).decode(),'task':'Ocr'}).status_code==422
        assert client.post('/vision/yolo',json={'ImageBytes':'AA==','ConfidenceThreshold':2}).status_code==422
        for index in range(3):
            payload={'ImageBytes':base64.b64encode(data).decode(),'Task':'ObjectDetection','ConfidenceThreshold':0.25}
            response=client.post('/vision/yolo',json=payload)
            assert response.status_code==200,response.text
            result=response.json()
            labels=[item['Label'] for item in result['Detections']]
            assert result['Succeeded'] and 'bus' in labels and 'person' in labels,labels
            assert all(0<=item['Confidence']<=1 and 0<=item['Width']<=1 and 0<=item['Height']<=1 for item in result['Detections'])
            record['runs'].append({'labels':labels,'latency_ms':result['LatencyMs'],'peak_vram_mb':result['PeakVramMb'],'device':result['Device']})
        assert client.get('/health').json()['model_ready'] is True
        service._SLOT.acquire()
        try:
            assert client.post('/vision/yolo',json=payload).status_code==503
        finally:
            service._SLOT.release()
        assert client.post('/vision/yolo',json=payload).status_code==200
    record['result']='PASSED'
except Exception as exc:
    record['result']='FAILED'
    record['error_type']=type(exc).__name__
    raise
finally:
    record['elapsed_seconds']=round(time.monotonic()-started,3)
    (args.output/'yolo-live-acceptance.json').write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(record,indent=2))
