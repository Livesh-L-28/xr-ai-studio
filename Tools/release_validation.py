"""Local, fail-closed package and clean-project validation utilities.

This command creates acceptance artifacts; it never publishes or labels them production-ready.
Run from any directory: python Tools/release_validation.py package|init-project|test-python|summarize
"""
from __future__ import annotations
import argparse
from datetime import datetime, timezone
import gzip
import hashlib
import io
import json
import os
import re
from pathlib import Path
import subprocess
import sys
import tarfile
import time
import uuid
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "ReleaseValidation" / "current"
ALLOWED = {".cs", ".meta", ".asmdef", ".asmref", ".json", ".md", ".txt", ".uss", ".uxml", ".xml", ".prefab", ".asset", ".unity", ".shader", ".hlsl", ".cginc", ".png", ".jpg", ".jpeg", ".mat"}
PROTECTED_ASSETS = {"Packages/com.xrai.toolkit.core/Prefabs/Chat_Panel.prefab", "Packages/com.xrai.toolkit.core/Prefabs/Floating_Assistant.prefab"}
STAGES = ("EditMode", "PlayMode", "Windows", "Android")


def utc_now():
    return datetime.now(timezone.utc).isoformat()


def digest(path):
    hasher = hashlib.sha256()
    with Path(path).open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            hasher.update(block)
    return hasher.hexdigest()


def read_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def service_source_hashes():
    return {path.relative_to(ROOT).as_posix(): digest(path)
            for path in sorted((ROOT / "Services").rglob("*.py"))
            if not any(part.startswith(".") or part in {"__pycache__", "venv", "models"}
                       for part in path.relative_to(ROOT / "Services").parts)}


def source_payload(path):
    relative = path.relative_to(ROOT).as_posix()
    if relative in PROTECTED_ASSETS:
        return subprocess.check_output(["git", "show", "HEAD:" + relative], cwd=ROOT)
    return path.read_bytes()


def check_archive(item):
    archive = Path(item["path"])
    if not archive.is_file() or digest(archive) != item["sha256"]:
        raise RuntimeError("Package archive is missing or changed: " + str(archive))
    # Verify the entire package tree, including additions and removals after packaging.
    folder = ROOT / "Packages" / item["name"]
    current = {}
    for path in sorted(folder.rglob("*")):
        relative = path.relative_to(folder)
        if any(part.startswith(".") or part in {"Library", "Temp", "node_modules", "models", "__pycache__"} for part in relative.parts):
            continue
        if path.is_symlink():
            raise RuntimeError("Package may not contain symbolic links: " + str(path))
        if path.is_file():
            current["package/" + relative.as_posix()] = hashlib.sha256(source_payload(path)).hexdigest()
    with tarfile.open(archive, "r:gz") as tar:
        members = tar.getmembers()
        if any(not member.isfile() or member.name.startswith("/") or ".." in Path(member.name).parts for member in members):
            raise RuntimeError("Unsafe package archive members")
        packaged = {member.name: hashlib.sha256(tar.extractfile(member).read()).hexdigest() for member in members}
        if len(packaged) != len(members) or packaged != current:
            raise RuntimeError("Package does not match current source; repackage and rerun acceptance: " + item["name"])


def check_install():
    manifest = read_json(OUT / "package-manifest.json")
    for item in manifest["packages"]:
        check_archive(item)
    install = read_json(OUT / "clean-install-input.json")
    project = OUT / "CleanUnityProject"
    core = next(item for item in manifest["packages"] if item["name"] == "com.xrai.toolkit.core")
    if install["core_package"]["sha256"] != core["sha256"]:
        raise RuntimeError("Clean project uses an older package; refresh-project and rerun acceptance")
    deps = read_json(project / "Packages/manifest.json")["dependencies"]
    copied_name = deps["com.xrai.toolkit.core"]
    if not copied_name.startswith("file:../LocalPackages/"):
        raise RuntimeError("Clean project core package is not its isolated archive")
    copied = (project / "Packages" / copied_name[5:]).resolve()
    if copied.parent != (project / "LocalPackages").resolve() or digest(copied) != core["sha256"]:
        raise RuntimeError("Clean-project archive identity is invalid")
    return {"package_manifest_sha256": digest(OUT / "package-manifest.json"),
            "clean_install_sha256": digest(OUT / "clean-install-input.json"),
            "project_manifest_sha256": digest(project / "Packages/manifest.json"),
            "core_package_sha256": core["sha256"]}


def save_json(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def package():
    destination = OUT / "packages"
    destination.mkdir(parents=True, exist_ok=True)
    manifests = []
    protected_assets = PROTECTED_ASSETS
    for folder in sorted((ROOT / "Packages").iterdir()):
        if not (folder / "package.json").is_file():
            continue
        metadata = json.loads((folder / "package.json").read_text(encoding="utf-8-sig"))
        archive = destination / (metadata["name"] + "-" + metadata["version"] + ".tgz")
        files = []
        for path in sorted(folder.rglob("*")):
            if path.is_symlink():
                raise RuntimeError("Package may not contain symbolic links: " + str(path))
            if not path.is_file():
                continue
            relative = path.relative_to(folder)
            if any(part.startswith(".") or part in {"Library", "Temp", "node_modules", "models", "__pycache__"} for part in relative.parts):
                continue
            if path.suffix.lower() not in ALLOWED and path.name not in {"LICENSE", "NOTICE"}:
                raise RuntimeError("Review unexpected package file before distribution: " + str(relative))
            if path.suffix.lower() in {".cs", ".asmdef", ".prefab", ".asset", ".unity", ".uss", ".xml"} and not Path(str(path) + ".meta").is_file():
                raise RuntimeError("Unity immutable packages ignore assets without metadata: " + str(relative))
            files.append((path, relative))
        # Deterministic tar and gzip headers permit byte-identical repeat packaging.
        with archive.open("wb") as stream, gzip.GzipFile(filename="", fileobj=stream, mode="wb", mtime=0) as compressed:
            with tarfile.open(fileobj=compressed, mode="w") as tar:
                for path, relative in files:
                    # Preserve pre-existing local user prefab edits; package public HEAD bytes.
                    data = source_payload(path)
                    info = tarfile.TarInfo("package/" + relative.as_posix())
                    info.size, info.mtime, info.mode = len(data), 0, 0o644
                    tar.addfile(info, io.BytesIO(data))
        with tarfile.open(archive, "r:gz") as tar:
            members = tar.getnames()
            if "package/package.json" not in members or any(name.startswith("/") or ".." in Path(name).parts for name in members):
                raise RuntimeError("Unsafe or incomplete package archive")
        manifests.append({"name": metadata["name"], "version": metadata["version"], "path": str(archive),
                          "sha256": hashlib.sha256(archive.read_bytes()).hexdigest(), "files": len(files),
                          "preserved_user_assets_packaged_from_head": [item for item in sorted(protected_assets) if item.startswith("Packages/" + folder.name + "/")],
                          "dependencies": metadata.get("dependencies", {})})
    save_json(OUT / "package-manifest.json", {"release_status": "ACCEPTANCE_PENDING", "packages": manifests,
              "created_utc": utc_now(), "source_commit": subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()})
    print(json.dumps(manifests, indent=2))


def init_project():
    project = OUT / "CleanUnityProject"
    if (project / "Packages/manifest.json").exists():
        raise RuntimeError("Project already exists; use the explicit refresh-project command after repackaging.")
    (project / "Assets").mkdir(parents=True, exist_ok=True)
    (project / "ProjectSettings").mkdir(exist_ok=True)
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.5f2\n", encoding="utf-8")
    refresh_project()


def refresh_project():
    project = OUT / "CleanUnityProject"
    archives = read_json(OUT / "package-manifest.json")["packages"]
    for item in archives:
        check_archive(item)
    core = next(item for item in archives if item["name"] == "com.xrai.toolkit.core")
    # A copied tarball is the sole package source. No original Assets, Library or settings.
    import shutil
    # Content-addressed filenames prevent Unity reusing a stale same-version cached tarball.
    target = project / "LocalPackages" / (Path(core["path"]).stem + "-" + core["sha256"][:16] + ".tgz")
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(core["path"], target)
    deps = {"com.xrai.toolkit.core": "file:../LocalPackages/" + target.name,
            "com.unity.test-framework": "1.6.0", "com.unity.nuget.newtonsoft-json": "3.2.1", "com.unity.ugui": "2.0.0"}
    for module in ("animation", "audio", "imageconversion", "imgui", "jsonserialize", "ui", "uielements", "unitywebrequest", "unitywebrequestaudio", "physics"):
        deps["com.unity.modules." + module] = "1.0.0"
    save_json(project / "Packages/manifest.json", {"dependencies": deps, "testables": ["com.xrai.toolkit.core"]})
    save_json(OUT / "clean-install-input.json", {"project": str(project), "core_package": core,
              "source_assets_copied": False, "source_settings_copied": False})
    print(project)


def test_python():
    evidence = OUT / "evidence"
    evidence.mkdir(parents=True, exist_ok=True)
    interpreter = ROOT / "Services/.venv-vector/Scripts/python.exe"
    for prior in (evidence / "python-tests.log", evidence / "python-tests.json"):
        if prior.exists():
            history = evidence / "history" / (time.strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8])
            history.mkdir(parents=True, exist_ok=True)
            prior.rename(history / prior.name)
    service_sources = service_source_hashes()
    started = time.monotonic()
    command = [str(interpreter), "-m", "unittest", "discover", "-s", "Services/tests", "-v"]
    run = subprocess.run(command, cwd=ROOT, capture_output=True, text=True)
    (evidence / "python-tests.log").write_text(run.stdout + run.stderr, encoding="utf-8")
    save_json(evidence / "python-tests.json", {"command": command, "exit_code": run.returncode,
              "elapsed_seconds": round(time.monotonic() - started, 3), "completed_utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
              "service_source_sha256": service_sources, "log_sha256": digest(evidence / "python-tests.log"),
              "scope": "Parser/MCP HTTP contracts and real local vector engines. Optional pgvector may be skipped."})
    print(run.stdout + run.stderr)
    return run.returncode


def begin_stage(stage):
    inputs = check_install()
    save_json(OUT / "evidence" / (stage + "-input.json"),
              {"stage": stage, "run_id": str(uuid.uuid4()), "started_utc": utc_now(), "inputs": inputs})


def validate_stage(stage):
    evidence = OUT / "evidence"
    inputs = read_json(evidence / (stage + "-input.json"))
    process = read_json(evidence / (stage + "-process.json"))
    if inputs["stage"] != stage or inputs["inputs"] != check_install():
        raise RuntimeError("Stage inputs no longer match packaged source and installed archives")
    if process.get("input_sha256") != digest(evidence / (stage + "-input.json")):
        raise RuntimeError("Process record is not bound to this stage invocation")
    if process.get("exit_code") != 0:
        raise RuntimeError("Unity process failed: " + str(process.get("exit_code")))
    started = datetime.fromisoformat(inputs["started_utc"])
    process_started = datetime.fromisoformat(process["started_utc"].replace("Z", "+00:00"))
    if process_started < started or process_started > datetime.now(timezone.utc):
        raise RuntimeError("Process timestamps do not match this invocation")
    log = evidence / (stage + ".log")
    if not log.is_file() or log.stat().st_mtime < started.timestamp():
        raise RuntimeError("Fresh Unity log is missing")
    log_text = log.read_text(encoding="utf-8-sig", errors="replace")
    result = {"stage": stage, "result": "PASSED", "run_id": inputs["run_id"],
              "inputs": inputs["inputs"], "completed_utc": utc_now(), "log_sha256": digest(log)}
    if stage in ("EditMode", "PlayMode"):
        xml = evidence / (stage + ".xml")
        if not xml.is_file() or xml.stat().st_mtime < started.timestamp():
            raise RuntimeError("Fresh NUnit XML is missing")
        root = ET.parse(xml).getroot()
        if root.tag != "test-run" or root.get("result") != "Passed" or int(root.get("total", "0")) <= 0:
            raise RuntimeError("NUnit did not report a nonempty passing test run")
        if any(int(root.get(key, "0")) != 0 for key in ("failed", "skipped", "inconclusive")):
            raise RuntimeError("NUnit reports failed, skipped or inconclusive tests")
        cases = root.findall(".//test-case")
        if len(cases) != int(root.get("total")) or any(case.get("result") != "Passed" for case in cases):
            raise RuntimeError("NUnit case results disagree with summary")
        result["tests"] = {key: root.get(key) for key in ("total", "passed", "failed", "skipped", "duration")}
        result["xml_sha256"] = digest(xml)
    else:
        project = OUT / "CleanUnityProject"
        if stage == "Windows":
            folder = project / "Builds/Win64"
            artifact = folder / "XRAI_Studio_Examples.exe"
            if "[XRAI] Win64 Build Result=Succeeded Errors=0" not in log_text:
                raise RuntimeError("Unity Windows build success report is missing")
            required = [artifact, folder / "UnityPlayer.dll", folder / "XRAI_Studio_Examples_Data/globalgamemanagers"]
            if any(not path.is_file() or path.stat().st_size == 0 for path in required):
                raise RuntimeError("Windows player is incomplete")
            with artifact.open("rb") as stream:
                if stream.read(2) != b"MZ":
                    raise RuntimeError("Windows player has no executable header")
        else:
            import zipfile
            folder = project / "Builds/Android"
            artifact = folder / "XRAI_Studio_QuestTest.apk"
            if "[XRAI] Android ARM64 IL2CPP Build Result=Succeeded Errors=0" not in log_text:
                raise RuntimeError("Unity Android build success report is missing")
            with zipfile.ZipFile(artifact) as apk:
                if apk.testzip() is not None:
                    raise RuntimeError("APK CRC validation failed")
                names = apk.namelist()
                if "AndroidManifest.xml" not in names or "lib/arm64-v8a/libil2cpp.so" not in names:
                    raise RuntimeError("APK lacks Android manifest or ARM64 IL2CPP library")
        if artifact.stat().st_mtime < started.timestamp():
            raise RuntimeError("Build artifact predates this invocation")
        result["artifacts"] = [{"path": str(path), "bytes": path.stat().st_size, "sha256": digest(path)}
                               for path in sorted(folder.rglob("*")) if path.is_file()]
        result["device_execution_verified"] = False
    return result


def verify_stage(stage):
    try:
        result = validate_stage(stage)
    except Exception as error:
        result = {"stage": stage, "result": "FAILED_OR_UNVERIFIED", "error": str(error), "completed_utc": utc_now()}
    save_json(OUT / "evidence" / (stage + "-validation.json"), result)
    print(json.dumps(result, indent=2))
    return 0 if result["result"] == "PASSED" else 1


def summarize():
    evidence = OUT / "evidence"
    results = {}
    for platform in STAGES:
        try:
            results[platform] = validate_stage(platform)
        except Exception as error:
            results[platform] = {"result": "FAILED_OR_UNVERIFIED", "error": str(error)}
    try:
        python = read_json(evidence / "python-tests.json")
        if python.get("exit_code") != 0 or python.get("service_source_sha256") != service_source_hashes():
            raise RuntimeError("Python tests failed or service sources changed since testing")
        if python.get("log_sha256") != digest(evidence / "python-tests.log"):
            raise RuntimeError("Python test log is missing or changed")
        log = (evidence / "python-tests.log").read_text(encoding="utf-8")
        match = re.search(r"Ran (\d+) tests? in", log)
        if not match or int(match.group(1)) <= 0 or not re.search(r"(?m)^OK(?: \(skipped=\d+\))?$", log):
            raise RuntimeError("Python log does not contain a nonempty successful test run")
        python["result"] = "PASSED_WITH_SKIPS" if re.search(r"OK \(skipped=[1-9]", log) else "PASSED"
        results["python"] = python
    except Exception as error:
        results["python"] = {"result": "FAILED_OR_UNVERIFIED", "error": str(error)}
    live_candidates = list((evidence / "python-live-all").rglob("pgvector-live-acceptance.json"))
    live_path = max(live_candidates, key=lambda path: path.stat().st_mtime) if live_candidates else None
    if live_path is not None:
        try:
            live = read_json(live_path)
            counts = live.get("vector_tests", {})
            if (live.get("result") != "PASSED" or live.get("test_scope") != "all Python service tests"
                or counts.get("total", 0) <= 0 or any(counts.get(k, 1) != 0 for k in ("failures", "errors", "skipped"))
                or live.get("service_source_sha256") != service_source_hashes()
                or live.get("test_log_sha256") != digest(live_path.parent / "vector-tests.log")):
                raise RuntimeError("Live full-service evidence failed, changed or no longer matches current source")
            results["python_live_all"] = live
        except Exception as error:
            results["python_live_all"] = {"result": "FAILED_OR_UNVERIFIED", "error": str(error)}
    # No inference that a passing suite proves all 124 capabilities or physical devices.
    save_json(OUT / "validation-summary.json", {"production_ready": False, "release_status": "BLOCKED_PENDING_MANDATORY_ACCEPTANCE", "results": results})
    print(json.dumps(results, indent=2))


def bundle():
    import zipfile
    dirty = subprocess.check_output(["git", "diff", "HEAD", "--name-only"], cwd=ROOT, text=True).splitlines()
    untracked = subprocess.check_output(["git", "ls-files", "--others", "--exclude-standard"], cwd=ROOT, text=True).splitlines()
    pending = sorted(set(dirty + untracked) - PROTECTED_ASSETS)
    if pending:
        raise RuntimeError("Commit source before bundling so packages and source archive agree: " + ", ".join(pending))
    manifest = read_json(OUT / "package-manifest.json")
    for item in manifest["packages"]:
        check_archive(item)
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    archive = OUT / ("framework-source-" + commit[:12] + ".tar.gz")
    source = subprocess.check_output(["git", "archive", "--format=tar", "--prefix=xr-ai-studio/", commit], cwd=ROOT)
    with archive.open("wb") as stream, gzip.GzipFile(filename="", fileobj=stream, mode="wb", mtime=0) as compressed:
        compressed.write(source)
    service_bundle = OUT / "optional-services.zip"
    names = subprocess.check_output(["git", "ls-tree", "-r", "--name-only", commit, "Services"], cwd=ROOT, text=True).splitlines()
    with zipfile.ZipFile(service_bundle, "w", compression=zipfile.ZIP_DEFLATED) as target:
        for name in names:
            if not name.startswith("Services/") or Path(name).suffix.lower() not in {".py", ".txt", ".md", ".ps1", ".json"}:
                continue
            payload = subprocess.check_output(["git", "show", commit + ":" + name], cwd=ROOT)
            info = zipfile.ZipInfo(name, date_time=(2026, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            target.writestr(info, payload)
    artifacts = []
    for path in [archive, service_bundle] + [Path(item["path"]) for item in manifest["packages"]]:
        artifacts.append({"path": str(path), "bytes": path.stat().st_size, "sha256": hashlib.sha256(path.read_bytes()).hexdigest()})
    save_json(OUT / "artifact-checksums.json", {"source_commit": commit, "packages_verified_against_source_commit": commit,
              "release_status": "ACCEPTANCE_PENDING_NOT_FOR_PUBLICATION", "artifacts": artifacts})
    print(json.dumps({"source_commit": commit, "artifacts": artifacts}, indent=2))


def distributable_path(name):
    """Reject private/generated material even if accidentally committed or listed as evidence."""
    parts = name.replace("\\", "/").split("/")
    forbidden = {".git", ".aws", ".ssh", ".codex", "__pycache__", "node_modules", "models", "weights", "venv", "userdata", "datasets"}
    if any(part.lower() in forbidden or part.lower().startswith((".env", ".venv")) for part in parts):
        raise RuntimeError("Private or generated material cannot be distributed: " + name)
    if Path(name).suffix.lower() in {".key", ".pem", ".pfx", ".p12", ".onnx", ".pt", ".pth", ".safetensors", ".gguf", ".wav", ".mp3"}:
        raise RuntimeError("Credential/model/private recording cannot be distributed: " + name)
    if any(part in {"..", ""} for part in parts) or name.startswith(("/", "\\")) or ":" in name:
        raise RuntimeError("Unsafe archive member: " + name)
    return name.replace("\\", "/")


def exported_evidence(data):
    """Evidence copies redact local identities and recognized credentials; originals stay local."""
    value = data.decode("utf-8-sig")
    try:
        parsed = json.loads(value)
        def redact_fields(node):
            if isinstance(node, dict):
                return {key: "[REDACTED]" if re.fullmatch(r"(?i)(password|api[_-]?key|access[_-]?token|bearer[_-]?token|secret)", key)
                        else redact_fields(item) for key, item in node.items()}
            if isinstance(node, list):
                return [redact_fields(item) for item in node]
            return node
        value = json.dumps(redact_fields(parsed), indent=2) + "\n"
    except (ValueError, TypeError):
        pass
    value = re.sub(r"(?i)Bearer\s+[A-Za-z0-9._~+/=-]+", "Bearer [REDACTED]", value)
    value = re.sub(r'(?i)((?:password|api[_-]?key|access[_-]?token|secret)\s*[=:]\s*)[^\s,;<>"\']+', r'\1[REDACTED]', value)
    # JSON/XML escaped path forms and plain log paths are both handled.
    for original in (str(ROOT), str(ROOT).replace("\\", "\\\\"), str(ROOT).replace("\\", "/")):
        value = value.replace(original, "[FRAMEWORK_ROOT]")
    value = re.sub(r"(?i)[A-Z]:\\\\Users\\\\[^\\\s\"<>]+", "[LOCAL_USER]", value)
    value = re.sub(r"(?i)[A-Z]:\\Users\\[^\\\s\"<>]+", "[LOCAL_USER]", value)
    value = re.sub(r"(?i)[A-Z]:/Users/[^/\s\"<>]+", "[LOCAL_USER]", value)
    return value.encode("utf-8")


def check_public_text(name, payload):
    if Path(name).suffix.lower() not in {".py", ".cs", ".ps1", ".json", ".md", ".txt", ".xml", ".yaml", ".yml"}:
        return
    value = payload.decode("utf-8-sig", errors="replace")
    if re.search(r"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----|\bAKIA[A-Z0-9]{16}\b|\bsk-(?:proj-)?[A-Za-z0-9_-]{40,}", value):
        raise RuntimeError("Recognized credential in distributable text; review locally: " + name)


def verify_checkpoint_zip(path):
    import zipfile
    with zipfile.ZipFile(path) as archive:
        names = archive.namelist()
        if len(set(names)) != len(names) or archive.testzip() is not None:
            raise RuntimeError("Distribution archive has duplicate members or invalid CRC")
        for name in names:
            distributable_path(name)
        manifest = json.loads(archive.read("DISTRIBUTION_MANIFEST.json"))
        if manifest.get("production_ready") is not False or manifest.get("release_status") != "ACCEPTANCE_PENDING_NOT_FOR_PUBLICATION":
            raise RuntimeError("Checkpoint distribution must remain explicitly pending acceptance")
        expected = {item["path"]: item for item in manifest["files"]}
        if set(names) != set(expected) | {"DISTRIBUTION_MANIFEST.json", "SHA256SUMS.txt"}:
            raise RuntimeError("Distribution archive members disagree with manifest")
        for name, item in expected.items():
            payload = archive.read(name)
            if len(payload) != item["bytes"] or hashlib.sha256(payload).hexdigest() != item["sha256"]:
                raise RuntimeError("Distribution archive member differs from manifest: " + name)
        sums = archive.read("SHA256SUMS.txt").decode("utf-8")
        required_sums = {name: hashlib.sha256(archive.read(name)).hexdigest() for name in expected}
        required_sums["DISTRIBUTION_MANIFEST.json"] = hashlib.sha256(archive.read("DISTRIBUTION_MANIFEST.json")).hexdigest()
        if sums != "".join(value + "  " + name + "\n" for name, value in sorted(required_sums.items())):
            raise RuntimeError("Distribution checksum index is incomplete or inconsistent")
    return manifest


def checkpoint_bundle():
    """Reviewable software checkpoint with exact binaries; this is never a production-release gate."""
    import zipfile
    # Validate before building a distributable; historical exit codes cannot satisfy these gates.
    results = {stage: validate_stage(stage) for stage in STAGES}
    bundle()  # Requires committed source, unchanged package archives and preserved user-prefab policy.
    manifest = read_json(OUT / "package-manifest.json")
    names = {item["name"] for item in manifest["packages"]}
    required = {"com.xrai.toolkit.core", "com.xrai.vrbuilder.toolkit", "com.xrai.xrit.toolkit"}
    if names != required:
        raise RuntimeError("Checkpoint requires exactly the reviewed core, VR Builder and XRIT packages")
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    destination = OUT / ("xr-ai-studio-checkpoint-" + commit[:12] + ".zip")
    temporary = destination.with_suffix(".zip.tmp")
    entries = {}
    evidence_records = []

    def add_file(name, source, expected_sha=None):
        name = distributable_path(name)
        path = Path(source)
        if path.is_symlink() or not path.is_file():
            raise RuntimeError("Distribution source must be an ordinary file: " + str(path))
        sha = digest(path)
        if expected_sha is not None and sha != expected_sha:
            raise RuntimeError("Validated artifact changed before packaging: " + str(path))
        if name in entries:
            raise RuntimeError("Duplicate distribution entry: " + name)
        entries[name] = {"source": path, "sha256": sha, "bytes": path.stat().st_size}

    def add_bytes(name, payload):
        name = distributable_path(name)
        if name in entries:
            raise RuntimeError("Duplicate distribution entry: " + name)
        check_public_text(name, payload)
        entries[name] = {"payload": payload, "sha256": hashlib.sha256(payload).hexdigest(), "bytes": len(payload)}

    source_archive = OUT / ("framework-source-" + commit[:12] + ".tar.gz")
    # Refuse hidden private content in nested source/service/package archives as well.
    for archive in [source_archive] + [Path(item["path"]) for item in manifest["packages"]]:
        with tarfile.open(archive, "r:gz") as source:
            for member in source.getmembers():
                distributable_path(member.name.rstrip("/"))
                if not member.isfile() and not member.isdir():
                    raise RuntimeError("Nested source archive contains a link or special file")
                if member.isfile():
                    check_public_text(member.name, source.extractfile(member).read())
    with zipfile.ZipFile(OUT / "optional-services.zip") as services:
        for name in services.namelist():
            distributable_path(name)
            check_public_text(name, services.read(name))
    add_file("source/" + source_archive.name, source_archive)
    add_file("services/optional-services.zip", OUT / "optional-services.zip")
    for item in manifest["packages"]:
        add_file("packages/" + Path(item["path"]).name, item["path"], item["sha256"])
    for stage, folder_name in (("Windows", "Win64"), ("Android", "Android")):
        build_root = (OUT / "CleanUnityProject/Builds" / folder_name).resolve()
        for item in results[stage]["artifacts"]:
            artifact = Path(item["path"]).resolve()
            if not artifact.is_relative_to(build_root):
                raise RuntimeError("Validated build artifact escapes expected build folder")
            add_file("builds/" + folder_name + "/" + artifact.relative_to(build_root).as_posix(), artifact, item["sha256"])

    committed_names = subprocess.check_output(["git", "ls-tree", "-r", "--name-only", commit], cwd=ROOT, text=True).splitlines()
    for name in committed_names:
        if (name.startswith("Documentation/") and Path(name).suffix.lower() in {".md", ".json"}) or ("/" not in name and Path(name).suffix.lower() == ".md") or name == "LICENSE":
            payload = subprocess.check_output(["git", "show", commit + ":" + name], cwd=ROOT)
            add_bytes("documentation/" + name, payload)

    # Only explicitly reviewed text evidence is exported. Audio, user datasets, model assets,
    # database state, histories and service configuration are never traversed for distribution.
    evidence_paths = [OUT / name for name in ("package-manifest.json", "clean-install-input.json", "artifact-checksums.json")]
    evidence_paths += [OUT / "evidence" / (stage + suffix) for stage in STAGES
                       for suffix in ("-input.json", "-process.json", "-validation.json", ".log")]
    evidence_paths += [OUT / "evidence" / (stage + ".xml") for stage in ("EditMode", "PlayMode")]
    optional_evidence = ("evidence/python-tests.json", "evidence/python-tests.log", "evidence/processing-benchmark.json",
                         "evidence/python-live-all/pgvector-live-acceptance.json", "evidence/python-live-all/vector-tests.log",
                         "evidence/voice/voice-live-acceptance.json", "evidence/native-tools/live-results.json",
                         "evidence/native-tools/protocol-results.json", "evidence/native-tools/scope-and-source-hashes.json",
                         "XritAdapterCompatibility/adapter-input.json", "XritAdapterCompatibility/evidence/adapter-validation.json",
                         "XritAdapterCompatibility/evidence/PlayMode-process.json", "XritAdapterCompatibility/evidence/PlayMode.xml",
                         "XritAdapterCompatibility/evidence/PlayMode.log")
    evidence_paths += [OUT / name for name in optional_evidence if (OUT / name).is_file()]
    for path in evidence_paths:
        payload = exported_evidence(path.read_bytes())
        name = "acceptance/" + path.relative_to(OUT).as_posix()
        add_bytes(name, payload)
        evidence_records.append({"path": name, "original_local_sha256": digest(path),
                                 "distributed_sha256": hashlib.sha256(payload).hexdigest(), "sanitized_copy": True})
    add_bytes("acceptance/checkpoint-gates.json", exported_evidence(json.dumps({"production_ready": False,
        "release_status": "ACCEPTANCE_PENDING_NOT_FOR_PUBLICATION", "software_validation": results,
        "limitation": "Passing software suites/builds do not certify all 124 capabilities, 13 templates, 17 interfaces, four approaches, physical devices or full production hardening."}, indent=2).encode("utf-8")))
    add_bytes("README-CHECKPOINT.md", ("# XR AI Studio software checkpoint\n\n"
        "**ACCEPTANCE PENDING — NOT FOR PUBLICATION. Production readiness is blocked.**\n\n"
        "Source commit: `" + commit + "`. This reviewable checkpoint includes committed source, three installable UPM archives, optional service setup utilities/manifests, and the validated Windows player and Android ARM64 IL2CPP APK.\n\n"
        "The source and binary payloads are exact. Evidence copies redact local user/workspace paths and recognized credentials; their original and exported hashes are listed in DISTRIBUTION_MANIFEST.json. SHA256SUMS.txt covers every payload and the manifest.\n\n"
        "Install core first; install optional adapters only with their prerequisites. See documentation/Documentation and each package's README and notices. Physical device execution and all mandatory capability/template/interface/development-approach acceptance remain separate gates. No remote release is published by this command.\n").encode("utf-8"))
    distribution = {"source_commit": commit, "production_ready": False, "release_status": "ACCEPTANCE_PENDING_NOT_FOR_PUBLICATION",
                    "created_utc": utc_now(), "physical_device_execution_verified": False,
                    "files": [{"path": name, "bytes": item["bytes"], "sha256": item["sha256"]} for name, item in sorted(entries.items())],
                    "evidence_provenance": evidence_records}
    manifest_bytes = (json.dumps(distribution, indent=2) + "\n").encode("utf-8")
    sums = {name: item["sha256"] for name, item in entries.items()}
    sums["DISTRIBUTION_MANIFEST.json"] = hashlib.sha256(manifest_bytes).hexdigest()
    with zipfile.ZipFile(temporary, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6, allowZip64=True) as target:
        for name, item in sorted(entries.items()):
            if "source" in item:
                if digest(item["source"]) != item["sha256"]:
                    raise RuntimeError("Artifact changed during distribution assembly: " + name)
                target.write(item["source"], name)
            else:
                target.writestr(name, item["payload"])
        target.writestr("DISTRIBUTION_MANIFEST.json", manifest_bytes)
        target.writestr("SHA256SUMS.txt", "".join(sha + "  " + name + "\n" for name, sha in sorted(sums.items())))
    verify_checkpoint_zip(temporary)
    temporary.replace(destination)
    record = {"path": str(destination), "bytes": destination.stat().st_size, "sha256": digest(destination),
              "source_commit": commit, "release_status": "ACCEPTANCE_PENDING_NOT_FOR_PUBLICATION", "production_ready": False,
              "archive_members_verified": len(entries) + 2, "manifest_sha256": hashlib.sha256(manifest_bytes).hexdigest()}
    save_json(OUT / "checkpoint-distribution.json", record)
    print(json.dumps(record, indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("package", "init-project", "refresh-project", "test-python", "summarize", "bundle", "checkpoint-bundle", "begin-stage", "verify-stage"))
    parser.add_argument("stage", nargs="?", choices=STAGES)
    args = parser.parse_args()
    command = args.command
    if command in ("begin-stage", "verify-stage"):
        if args.stage is None:
            parser.error("stage is required for " + command)
        sys.exit((begin_stage if command == "begin-stage" else verify_stage)(args.stage) or 0)
    action = {"package": package, "init-project": init_project, "refresh-project": refresh_project,
              "test-python": test_python, "summarize": summarize, "bundle": bundle, "checkpoint-bundle": checkpoint_bundle}[command]
    sys.exit(action() or 0)
