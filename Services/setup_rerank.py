"""Provision pinned public cross-encoder artifacts into an isolated local directory.

Model weights and the environment remain local and are excluded from release archives.
"""
from pathlib import Path
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
import sys
import urllib.request

MODEL = "cross-encoder/ms-marco-MiniLM-L6-v2"
REVISION = "233902d25c440f23af6f7d6e94d2946bac0bee0a"
FILES = {"model.onnx": "onnx/model.onnx", "tokenizer.json": "tokenizer.json", "config.json": "config.json", "MODEL_CARD.md": "README.md"}


def download(directory):
    directory = Path(directory).resolve()
    directory.mkdir(parents=True, exist_ok=True)
    provenance = {"model_id": MODEL, "revision": REVISION, "license": "apache-2.0",
                  "license_source": "https://huggingface.co/" + MODEL + "/blob/" + REVISION + "/README.md",
                  "installed_utc": datetime.now(timezone.utc).isoformat(), "files": {}}
    tree_url = "https://huggingface.co/api/models/" + MODEL + "/tree/" + REVISION + "?recursive=true"
    with urllib.request.urlopen(tree_url, timeout=60) as response:
        upstream = {entry["path"]: entry for entry in json.load(response) if entry["type"] == "file"}
    for name, remote in FILES.items():
        url = "https://huggingface.co/" + MODEL + "/resolve/" + REVISION + "/" + remote
        target = directory / name
        temporary = target.with_suffix(target.suffix + ".download")
        if not target.is_file():
            with urllib.request.urlopen(url, timeout=120) as response, temporary.open("wb") as stream:
                while True:
                    block = response.read(1024 * 1024)
                    if not block: break
                    stream.write(block)
            temporary.replace(target)
        sha = hashlib.sha256(target.read_bytes()).hexdigest()
        metadata = upstream[remote]
        if "lfs" in metadata:
            if sha != metadata["lfs"]["oid"]: raise RuntimeError("Downloaded artifact differs from pinned LFS object: " + name)
        else:
            data = target.read_bytes()
            git_sha = hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()
            if git_sha != metadata["oid"]: raise RuntimeError("Downloaded artifact differs from pinned Git object: " + name)
        provenance["files"][name] = {"source": url, "bytes": target.stat().st_size, "sha256": sha,
                                     "upstream_git_object": metadata["oid"], "upstream_lfs_sha256": metadata.get("lfs", {}).get("oid")}
        print(name, target.stat().st_size, sha)
    card = (directory / "MODEL_CARD.md").read_text(encoding="utf-8")
    if "license: apache-2.0" not in card:
        raise RuntimeError("Pinned model card does not declare the expected Apache-2.0 license")
    (directory / "model-provenance.json").write_text(json.dumps(provenance, indent=2) + "\n", encoding="utf-8")
    return provenance


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model-directory", default=str(Path(__file__).resolve().parent / ".rerank-model"))
    args = parser.parse_args()
    download(args.model_directory)
