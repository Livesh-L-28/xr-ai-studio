"""Explicit, isolated provisioning. Importing this module never installs/downloads."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time
import urllib.request
import venv

MARKER = ".xrai-voice-environment.json"
MAX_DOWNLOAD_BYTES = 1024 * 1024 * 1024


def sha256(path):
    digest = hashlib.sha256()
    with Path(path).open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def write_json(path, content):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", dir=path.parent, delete=False, suffix=".tmp") as stream:
        temporary = Path(stream.name)
        json.dump(content, stream, indent=2)
        stream.write("\n")
    try:
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


def environment_python(root):
    return root / ("Scripts/python.exe" if os.name == "nt" else "bin/python")


def ensure_environment(root):
    root = Path(root).resolve()
    marker = root / MARKER
    if root.exists() and any(root.iterdir()) and not marker.is_file():
        raise ValueError("Refusing to modify an existing unowned directory/environment. Select a new empty --env path.")
    root.mkdir(parents=True, exist_ok=True)
    if not marker.exists():
        write_json(marker, {"owner": "xrai-voice-setup", "schema_version": 1})
    elif json.loads(marker.read_text(encoding="utf-8")).get("owner") != "xrai-voice-setup":
        raise ValueError("Environment ownership marker does not match.")
    python = environment_python(root)
    if not python.is_file():
        venv.EnvBuilder(with_pip=True, clear=False, system_site_packages=False).create(root)
    return python


def checked_destination(root, relative):
    root = Path(root).resolve()
    target = (root / relative).resolve()
    if target == root or root not in target.parents:
        raise ValueError("Model destination must stay inside the selected model directory.")
    return target


def download_asset(asset, root, previous=None):
    target = checked_destination(root, asset["path"])
    expected = asset.get("sha256")
    if expected and not re.fullmatch(r"[a-f0-9]{64}", expected):
        raise ValueError("Manifest contains an invalid SHA256.")
    if not asset["url"].startswith("https://"):
        raise ValueError("Model download URL must use HTTPS.")
    if target.exists():
        observed = sha256(target)
        required = expected or (previous or {}).get("observed_sha256")
        if not required:
            raise ValueError("Existing model has no recorded provenance; choose a new --models-dir instead of overwriting it.")
        if required != observed:
            raise ValueError("Existing model checksum differs; preserving the file and refusing reuse.")
        return {**asset, "observed_sha256": observed, "bytes": target.stat().st_size,
                "verification": "upstream_sha256" if expected else "observed_download_checksum"}
    target.parent.mkdir(parents=True, exist_ok=True)
    temporary = None
    try:
        with tempfile.NamedTemporaryFile(dir=target.parent, suffix=".part", delete=False) as stream:
            temporary = Path(stream.name)
            request = urllib.request.Request(asset["url"], headers={"User-Agent": "XR-AI-Studio-Voice-Setup/2.0"})
            deadline, count = time.monotonic() + 1800, 0
            with urllib.request.urlopen(request, timeout=30) as response:
                length = response.headers.get("Content-Length")
                if length and int(length) > MAX_DOWNLOAD_BYTES:
                    raise ValueError("Download exceeds the per-file size limit.")
                while True:
                    block = response.read(1024 * 1024)
                    if not block:
                        break
                    count += len(block)
                    if count > MAX_DOWNLOAD_BYTES or time.monotonic() > deadline:
                        raise ValueError("Download exceeded its size or time limit.")
                    stream.write(block)
                if not count or (length and count != int(length)):
                    raise ValueError("Download was empty or truncated.")
            stream.flush()
            os.fsync(stream.fileno())
        observed = sha256(temporary)
        if expected and observed != expected:
            raise ValueError("Downloaded model failed its upstream SHA256 check.")
        # Preserve another writer's completed asset rather than silently replacing it.
        if target.exists():
            raise ValueError("Model destination appeared during download; refusing overwrite.")
        os.replace(temporary, target)
        return {**asset, "observed_sha256": observed, "bytes": count,
                "verification": "upstream_sha256" if expected else "observed_download_checksum"}
    finally:
        if temporary is not None:
            temporary.unlink(missing_ok=True)


def install_models(manifest, root):
    root = Path(root).resolve()
    record = root / "download-record.json"
    previous = json.loads(record.read_text(encoding="utf-8")) if record.is_file() else {"files": []}
    existing = {item["path"]: item for item in previous.get("files", [])}
    records = []
    for model in manifest["models"]:
        for asset in model["files"]:
            print("Provisioning " + asset["path"], flush=True)
            entry = download_asset(asset, root, existing.get(asset["path"]))
            records.append(entry)
            # Persist progress so interrupted installation can safely resume completed assets.
            remaining = [item for path, item in existing.items() if path not in {done["path"] for done in records}]
            write_json(record, {"schema_version": 1, "files": records + remaining})
    return records


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--env", type=Path, required=True, help="New isolated environment, or one owned by this utility")
    parser.add_argument("--manifest", type=Path, default=Path(__file__).with_name("voice-models.json"))
    parser.add_argument("--requirements-lock", type=Path, help="Optional exact resolved dependency pins, e.g. the tested Windows Python 3.11 lock")
    parser.add_argument("--install-models", action="store_true", help="Explicitly permit model downloads")
    parser.add_argument("--models-dir", type=Path, help="Explicit local model destination, required with --install-models")
    args = parser.parse_args(argv)
    if args.install_models and args.models_dir is None:
        parser.error("--install-models requires --models-dir")
    manifest = json.loads(args.manifest.read_text(encoding="utf-8"))
    dependencies = manifest["dependencies"]
    if not dependencies or any(not re.fullmatch(r"[A-Za-z0-9_.-]+==[A-Za-z0-9_.+-]+", item) for item in dependencies):
        raise ValueError("Dependencies must be exact package==version pins.")
    if args.requirements_lock:
        locked = [line.strip() for line in args.requirements_lock.read_text(encoding="utf-8").splitlines()
                  if line.strip() and not line.lstrip().startswith("#")]
        if not locked or any(not re.fullmatch(r"[A-Za-z0-9_.-]+==[A-Za-z0-9_.+-]+", item) for item in locked):
            raise ValueError("Dependency lock must contain exact package==version pins only.")
        normalize = lambda item: re.sub(r"[-_.]+", "-", item).lower()
        if not {normalize(item) for item in dependencies}.issubset({normalize(item) for item in locked}):
            raise ValueError("Dependency lock must include every manifest direct dependency at its pinned version.")
        dependencies = locked
    python = ensure_environment(args.env)
    requirements = args.env.resolve() / "requirements-requested.txt"
    requirements.write_text("\n".join(dependencies) + "\n", encoding="utf-8")
    subprocess.run([str(python), "-m", "pip", "install", "--disable-pip-version-check", "-r", str(requirements)], check=True)
    subprocess.run([str(python), "-m", "pip", "check"], check=True)
    resolved = subprocess.check_output([str(python), "-m", "pip", "freeze"], text=True)
    (args.env.resolve() / "requirements-resolved.txt").write_text(resolved, encoding="utf-8")
    configuration = {"python": str(python), "models_installed": False,
                     "manifest_sha256": sha256(args.manifest), "hardware_acceptance": "not_run"}
    if args.requirements_lock:
        configuration["dependency_lock_sha256"] = sha256(args.requirements_lock)
    hardware_probe = "import ctranslate2,json,os,platform,onnxruntime; print(json.dumps({'architecture':platform.machine(),'logical_cpus':os.cpu_count(),'cpu_compute_types':sorted(ctranslate2.get_supported_compute_types('cpu')),'onnx_providers':onnxruntime.get_available_providers()}))"
    configuration["detected_hardware"] = json.loads(subprocess.check_output([str(python), "-c", hardware_probe], text=True))
    if args.install_models:
        install_models(manifest, args.models_dir)
        configuration.update({"models_installed": True,
                              "XRAI_VOICE_MODELS_DIR": str(args.models_dir.resolve()),
                              "XRAI_WHISPER_MODEL": str(args.models_dir.resolve() / "faster-whisper-tiny.en")})
    write_json(args.env.resolve() / "voice-configuration.json", configuration)
    print(json.dumps(configuration, indent=2))


if __name__ == "__main__":
    main()
