# Actual local YOLO and Unity acceptance

These optional checks use an already installed local detection model and isolated GPU Python environment. They never download models or modify existing services. The Unity core has no dependency on Torch, Ultralytics, GPU hardware or model weights.

```powershell
& Services/.venv-gpu/Scripts/python.exe Services/YoloValidation/live_yolo_acceptance.py --repository . --model <authorized-local-model.pt> --output ReleaseValidation/current/evidence/vision-yolo
& Services/.venv-gpu/Scripts/python.exe Services/YoloValidation/run_unity_yolo.py --repository . --model <authorized-local-model.pt> --core-package <reviewed-current-core.tgz> --output ReleaseValidation/current/UnityVisionAcceptance
```

Use a new empty directory for each independent Unity run. It installs a copied archive in a fresh project and starts only its owned token-protected loopback YOLO service. Random credentials are passed to Unity through environment variables and never saved to configuration/evidence. The protected service rejects unauthorized, malformed and unsupported-task requests; the host briefly acquires its inference slot to verify the real HTTP busy response, then verifies recovery. The Unity test executes `HttpVisionProviderClient`, maps bus/person detections to actual named Unity scene objects, invokes the shipped vision application workflow through its real `VisionHandler`, and generates its final answer using actual local Ollama `llama3.2:3b`. No provider doubles are used by the two integration cases. Five separate package credential contract cases are explicitly included in the test filter.

Model, sample image, service, test and archive hashes are recorded with measured GPU latency/VRAM and Unity XML. The input image is the existing installed Ultralytics `assets/bus.jpg`; this validation does not redistribute it or model weights. Review upstream code/model/asset licenses before any distribution. Only the owned Unity child and service thread are stopped; unrelated Unity projects, Ollama services and environments are preserved.

Scene mapping verifies label-to-entity association, not camera pose estimation or physical XR grounding. No live camera, physical device, perceptual vision quality, broader task support or sustained inference limits are certified by these checks. Successful acceptance does not classify the framework as production-ready.
