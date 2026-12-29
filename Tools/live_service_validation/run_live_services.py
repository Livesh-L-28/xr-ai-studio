"""Independent Unity acceptance against copied UPM archive and real owned local services."""
from __future__ import annotations
import argparse
from concurrent.futures import ThreadPoolExecutor
from contextlib import ExitStack
import hashlib
import json
import os
from pathlib import Path
import secrets
import shutil
import socket
import subprocess
import sys
import time
import urllib.error
import urllib.request
import xml.etree.ElementTree as ET


def sha256(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def save(path, value):
    Path(path).write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def wait_health(url, process, token=None, timeout=90):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if process.poll() is not None:
            raise RuntimeError("Owned service exited before health acceptance")
        try:
            headers = {"Authorization": "Bearer " + token} if token else {}
            with urllib.request.urlopen(urllib.request.Request(url, headers=headers), timeout=2) as response:
                if response.status == 200:
                    return json.load(response)
        except (OSError, urllib.error.URLError):
            pass
        time.sleep(0.1)
    raise RuntimeError("Owned service failed to become healthy within deadline")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repository", type=Path, required=True)
    parser.add_argument("--core-package", type=Path, required=True)
    parser.add_argument("--expected-package-sha256", required=True)
    parser.add_argument("--llm-model", default="qwen3:4b",
                        help="Installed local Ollama model used for semantic answer acceptance")
    parser.add_argument("--vector-python", type=Path, required=True)
    parser.add_argument("--voice-python", type=Path, required=True)
    parser.add_argument("--voice-models", type=Path, required=True)
    parser.add_argument("--postgres-root", type=Path, required=True)
    parser.add_argument("--postgres-installation-record", type=Path,
                        help="Existing ownership record for an isolated PostgreSQL copy; defaults to <postgres-root>/isolated-installation.json")
    parser.add_argument("--unity", type=Path, default=Path(r"C:\Program Files\Unity\Hub\Editor\6000.3.5f2\Editor\Unity.exe"))
    parser.add_argument("--output", type=Path, required=True, help="New empty isolated validation directory")
    args = parser.parse_args(argv)
    for name in ("repository", "core_package", "vector_python", "voice_python", "voice_models", "postgres_root", "unity", "output"):
        setattr(args, name, getattr(args, name).resolve())
    installation_record_path = (args.postgres_installation_record or
                                (args.postgres_root / "isolated-installation.json")).resolve()
    if sha256(args.core_package) != args.expected_package_sha256:
        raise ValueError("Core archive differs from the explicitly requested immutable snapshot")
    if not args.llm_model.strip():
        raise ValueError("A nonempty installed Ollama model name is required for semantic acceptance")
    if args.output.exists() and any(args.output.iterdir()):
        raise ValueError("Refusing to overwrite previous validation output; choose a new directory")
    installation = json.loads(installation_record_path.read_text(encoding="utf-8-sig"))
    if installation.get("installed_postgres_modified") is not False:
        raise ValueError("PostgreSQL must be a recorded isolated copy")
    if sha256(args.postgres_root / "lib/vector.dll") != installation["vector_dll_sha256"]:
        raise ValueError("pgvector library differs from isolated installation provenance")
    args.output.mkdir(parents=True, exist_ok=True)
    evidence = args.output / "evidence"
    evidence.mkdir()
    project = args.output / "UnityProject"
    for folder in ("Assets/LiveServices/Editor", "Packages", "ProjectSettings", "LocalPackages"):
        (project / folder).mkdir(parents=True, exist_ok=True)
    package = project / "LocalPackages" / args.core_package.name
    shutil.copyfile(args.core_package, package)
    if sha256(package) != args.expected_package_sha256:
        raise RuntimeError("Copied package checksum mismatch")
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.5f2\n", encoding="utf-8")
    modules = ("animation", "audio", "imageconversion", "imgui", "jsonserialize", "ui", "uielements", "unitywebrequest", "unitywebrequestaudio", "physics")
    deps = {"com.xrai.toolkit.core": "file:../LocalPackages/" + package.name,
            "com.unity.test-framework": "1.6.0", "com.unity.nuget.newtonsoft-json": "3.2.1", "com.unity.ugui": "2.0.0"}
    deps.update({"com.unity.modules." + module: "1.0.0" for module in modules})
    save(project / "Packages/manifest.json", {"dependencies": deps})
    assets = Path(__file__).resolve().parent
    test_source = assets / "XraiLiveServiceAcceptanceTests.cs"
    shutil.copyfile(test_source, project / "Assets/LiveServices/Editor" / test_source.name)
    save(project / "Assets/LiveServices/Editor/XRAI.LiveServiceAcceptance.asmdef", {
        "name": "XRAI.LiveServiceAcceptance", "rootNamespace": "XRAI.LiveServices",
        "references": ["XRAI.Toolkit.Runtime", "XRAI.Toolkit.Components", "UnityEngine.TestRunner", "UnityEditor.TestRunner"],
        "includePlatforms": ["Editor"], "overrideReferences": True,
        "precompiledReferences": ["nunit.framework.dll", "Newtonsoft.Json.dll"], "autoReferenced": False,
        "defineConstraints": ["UNITY_INCLUDE_TESTS"], "noEngineReferences": False})
    workflow_document = args.output / "workflow-document.txt"
    workflow_document.write_text("Room inventory: the lantern beside the wooden door is blue. Copper wiring requires protective insulation. Tea is brewed with hot water.\n", encoding="utf-8")
    # Generate original input documents with real writers; the PDF carries a valid text stream/xref.
    from docx import Document
    documents = {}
    docx = Document()
    docx.add_paragraph("The copper switch controls ventilation. The room lantern is blue.")
    documents["docx"] = str(args.output / "source-manual.docx")
    docx.save(documents["docx"])
    documents["html"] = str(args.output / "source-manual.html")
    Path(documents["html"]).write_text("<html><body><p>The copper switch controls ventilation.</p><script>hidden_secret_instruction</script><p>The room lantern is blue.</p></body></html>", encoding="utf-8")
    documents["pdf"] = str(args.output / "source-manual.pdf")
    stream = b"BT /F1 18 Tf 50 700 Td (The copper switch controls ventilation. The lantern is blue.) Tj ET"
    objects = [b"<< /Type /Catalog /Pages 2 0 R >>", b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
               b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
               b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>", b"<< /Length " + str(len(stream)).encode() + b" >>\nstream\n" + stream + b"\nendstream"]
    pdf = bytearray(b"%PDF-1.4\n")
    offsets = [0]
    for index, obj in enumerate(objects, 1):
        offsets.append(len(pdf))
        pdf.extend(str(index).encode() + b" 0 obj\n" + obj + b"\nendobj\n")
    xref = len(pdf)
    pdf.extend(b"xref\n0 6\n0000000000 65535 f \n")
    for offset in offsets[1:]:
        pdf.extend(("%010d 00000 n \n" % offset).encode())
    pdf.extend(b"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n" + str(xref).encode() + b"\n%%EOF\n")
    Path(documents["pdf"]).write_bytes(pdf)
    result = {"result": "FAILED", "production_ready": False, "core_package_sha256": args.expected_package_sha256,
              "test_source_sha256": sha256(test_source), "orchestrator_sha256": sha256(__file__),
              "postgres_installation_record_sha256": sha256(installation_record_path),
              "scope": "independent Unity SDK/workflow/component vector, document parser and voice acceptance with real local services",
              "source_assets_copied": False, "source_project_settings_copied": False,
              "physical_device_tested": False, "microphone_tested": False, "speaker_tested": False,
              "started_utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())}
    result["service_source_sha256"] = {name: sha256(args.repository / name) for name in (
        "Services/xrai_vector_service.py", "Services/xrai_fastapi_service.py", "Services/VoiceServices/voice_server.py")}
    processes = []
    logs = []
    pg_started = False
    pg_data = args.output / "postgres-data"
    pg_password_file = args.output / ".init-password"
    started = time.monotonic()
    pg_password = secrets.token_urlsafe(32)
    token = secrets.token_urlsafe(32)
    ports = set()
    def port():
        while True:
            candidate = free_port()
            if candidate not in ports:
                ports.add(candidate)
                return candidate
    def pg_control(*options):
        with (evidence / "pg-control.log").open("ab") as log:
            subprocess.run([str(args.postgres_root / "bin/pg_ctl.exe"), "-D", str(pg_data), *options],
                           check=True, stdout=log, stderr=subprocess.STDOUT, timeout=60)
    def service(name, python, module, env, service_port):
        log = (evidence / (name + ".log")).open("wb")
        logs.append(log)
        command = [str(python), "-m", "uvicorn", module + ":app", "--host", "127.0.0.1", "--port", str(service_port)]
        process = subprocess.Popen(command, cwd=args.repository, env=env, stdout=log, stderr=subprocess.STDOUT,
                                   creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0)
        processes.append(process)
        return process
    try:
        with urllib.request.urlopen("http://127.0.0.1:11434/api/tags", timeout=10) as response:
            models = [model["name"] for model in json.load(response)["models"]]
        if "all-minilm:22m" not in models or "llama3.2:3b" not in models:
            raise RuntimeError("Actual Ollama embedding and generation models must already be provisioned")
        result["ollama_models"] = models
        pg_password_file.write_text(pg_password + "\n", encoding="utf-8")
        with (evidence / "initdb.log").open("wb") as log:
            subprocess.run([str(args.postgres_root / "bin/initdb.exe"), "-D", str(pg_data), "-U", "xrai_live",
                            "--auth=scram-sha-256", "--encoding=UTF8", "--locale=C", "--pwfile=" + str(pg_password_file)],
                           check=True, stdout=log, stderr=subprocess.STDOUT, timeout=60)
        pg_password_file.unlink(missing_ok=True)
        pg_port = port()
        pg_started = True
        pg_control("-l", str(evidence / "postgres.log"), "-o", "-h 127.0.0.1 -p %d" % pg_port, "-w", "start")
        import psycopg
        dsn = "host=127.0.0.1 port=%d dbname=postgres user=xrai_live password=%s connect_timeout=5" % (pg_port, pg_password)
        with psycopg.connect(dsn) as con:
            con.execute("CREATE EXTENSION vector")
            result["postgres_version"] = con.execute("SHOW server_version").fetchone()[0]
            result["pgvector_version"] = con.execute("SELECT extversion FROM pg_extension WHERE extname='vector'").fetchone()[0]
        vector_urls = {}
        health_jobs = []
        for engine in ("faiss", "chroma", "qdrant", "pgvector"):
            vector_port = port()
            env = os.environ.copy()
            env.update({"XRAI_VECTOR_ENGINE": engine, "XRAI_VECTOR_TOKEN": token,
                        "XRAI_VECTOR_DATA_DIR": str(args.output / "vector-data" / engine), "XRAI_PGVECTOR_DSN": dsn})
            process = service("vector-" + engine, args.vector_python, "Services.xrai_vector_service", env, vector_port)
            vector_urls[engine] = "http://127.0.0.1:%d" % vector_port
            health_jobs.append((vector_urls[engine] + "/health", process, token))
        voice_port = port()
        env = os.environ.copy()
        env.update({"XRAI_VOICE_MODELS_DIR": str(args.voice_models),
                    "XRAI_WHISPER_MODEL": str(args.voice_models / "faster-whisper-tiny.en"), "HF_HUB_OFFLINE": "1"})
        voice = service("voice", args.voice_python, "Services.VoiceServices.voice_server", env, voice_port)
        voice_url = "http://127.0.0.1:%d" % voice_port
        health_jobs.append((voice_url + "/health", voice, None))
        processing_port = port()
        env = os.environ.copy()
        env["XRAI_SERVICE_TOKEN"] = token
        processing = service("processing", args.vector_python, "Services.xrai_fastapi_service", env, processing_port)
        processing_url = "http://127.0.0.1:%d" % processing_port
        health_jobs.append((processing_url + "/health", processing, token))
        with ThreadPoolExecutor(max_workers=6) as pool:
            result["initial_health"] = list(pool.map(lambda entry: wait_health(*entry), health_jobs))
        config = {"vector_urls": vector_urls, "voice_url": voice_url, "embedding_url": "http://127.0.0.1:11434",
                  "embedding_model": "all-minilm:22m", "llm_model": args.llm_model.strip(),
                  "workflow_document": str(workflow_document), "evidence": str(evidence),
                  "processing_url": processing_url, "documents": documents}
        config_path = args.output / "live-config.json"
        save(config_path, config)
        result["services"] = config
        xml_path = evidence / "UnityLiveServices.xml"
        unity_log = evidence / "UnityLiveServices.log"
        command = [str(args.unity), "-batchmode", "-projectPath", str(project), "-runTests", "-testPlatform", "EditMode",
                   "-testFilter", "XRAI.LiveServices", "-testResults", str(xml_path), "-logFile", str(unity_log)]
        unity_env = os.environ.copy()
        unity_env.update({"XRAI_LIVE_CONFIG": str(config_path), "XRAI_LIVE_VECTOR_TOKEN": token})
        with (evidence / "unity-process.log").open("wb") as log:
            unity = subprocess.Popen(command, cwd=args.repository, env=unity_env, stdout=log, stderr=subprocess.STDOUT,
                                     creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0)
            processes.append(unity)
            exit_code = unity.wait(timeout=1800)
        result["unity_exit_code"] = exit_code
        result["unity_arguments"] = command
        if not xml_path.is_file():
            raise RuntimeError("Unity produced no test-result XML")
        xml = ET.parse(xml_path).getroot()
        result["unity_results"] = {key: xml.get(key) for key in ("result", "total", "passed", "failed", "skipped", "duration")}
        if exit_code != 0 or xml.get("result") != "Passed" or int(xml.get("failed", "1")) or int(xml.get("skipped", "1")):
            raise RuntimeError("Unity live-service acceptance failed; inspect XML and logs")
        if int(xml.get("total", "0")) != 9:
            raise RuntimeError("Expected four real vector, two real voice and three real document cases")
        result["result"] = "PASSED"
    except Exception as exc:
        result.update({"result": "FAILED", "error_type": type(exc).__name__, "error": str(exc).replace(pg_password, "[REDACTED]").replace(token, "[REDACTED]")})
        raise
    finally:
        cleanup_errors = []
        pg_password_file.unlink(missing_ok=True)
        for process in reversed(processes):
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=15)
                except subprocess.TimeoutExpired:
                    try:
                        process.kill()
                        process.wait(timeout=10)
                    except Exception as exc:
                        cleanup_errors.append(type(exc).__name__)
        for log in logs:
            log.close()
        if pg_started:
            try:
                pg_control("-m", "fast", "-w", "stop")
            except Exception as exc:
                cleanup_errors.append(type(exc).__name__)
        if cleanup_errors:
            result.update({"result": "FAILED", "cleanup_errors": cleanup_errors})
        result["elapsed_seconds"] = time.monotonic() - started
        result["copied_core_sha256"] = sha256(package)
        save(evidence / "live-service-acceptance.json", result)
        print(json.dumps(result, indent=2))
        if cleanup_errors:
            raise RuntimeError("Owned live-service process cleanup failed; inspect preserved evidence")


if __name__ == "__main__":
    main()
