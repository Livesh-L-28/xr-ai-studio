"""Fresh owned PostgreSQL/pgvector cluster acceptance; never touches existing servers."""
from __future__ import annotations
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import io
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import sys
import tempfile
import time
from types import SimpleNamespace
import unittest


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repository", type=Path, required=True)
    parser.add_argument("--postgres-root", type=Path, required=True,
                        help="Project-owned PostgreSQL installation with pgvector already installed")
    parser.add_argument("--installation-record", type=Path,
                        help="Ownership record for the isolated installation; defaults to <postgres-root>/isolated-installation.json")
    parser.add_argument("--data-dir", type=Path, required=True, help="New empty isolated data directory")
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--port", type=int, default=55432)
    parser.add_argument("--full-service-suite", action="store_true", help="Run every Python service test with the owned live pgvector prerequisite.")
    parser.add_argument("--test-pattern", default="test*.py", help="Affected service test filename pattern; nondefault patterns are reported as partial acceptance.")
    args = parser.parse_args(argv)
    args.repository = args.repository.resolve()
    args.postgres_root = args.postgres_root.resolve()
    args.data_dir = args.data_dir.resolve()
    args.output = args.output.resolve()
    installation_record = (args.installation_record or (args.postgres_root / "isolated-installation.json")).resolve()
    if not installation_record.is_file():
        raise ValueError("Run the isolated setup utility first; an installation ownership/provenance record is required")
    installation = json.loads(installation_record.read_text(encoding="utf-8-sig"))
    if installation.get("installed_postgres_modified") is not False:
        raise ValueError("The selected installation is not recorded as an isolated copy")
    extension_digest = hashlib.sha256((args.postgres_root / "lib/vector.dll").read_bytes()).hexdigest()
    if installation.get("vector_dll_sha256") != extension_digest:
        raise ValueError("The installed vector extension differs from setup provenance; preserving it")
    if args.repository not in args.output.parents or args.output not in args.data_dir.parents:
        raise ValueError("Validation data and evidence must be isolated under a repository validation output directory")
    if args.data_dir.exists() and any(args.data_dir.iterdir()):
        raise ValueError("Refusing to alter an existing data directory")
    if not 1024 <= args.port <= 65535:
        raise ValueError("Choose an unprivileged TCP port")
    with socket.socket() as probe:
        probe.bind(("127.0.0.1", args.port))
    args.output.mkdir(parents=True, exist_ok=True)
    args.data_dir.mkdir(parents=True, exist_ok=True)
    binaries = args.postgres_root / "bin"
    result = {"scope": "four real vector engines plus isolated PostgreSQL restart and concurrency",
              "production_ready": False, "port": args.port,
              "pgvector_source_commit": installation.get("pgvector_source_commit"),
              "vector_dll_sha256": extension_digest,
              "started_utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())}
    def service_source_hashes():
        hashes = {}
        for folder, directories, files in os.walk(args.repository / "Services"):
            directories[:] = [name for name in directories if not name.startswith(".") and name not in {"venv", "models", "__pycache__"}]
            for name in sorted(files):
                if name.endswith(".py"):
                    path = Path(folder) / name
                    hashes[path.relative_to(args.repository).as_posix()] = hashlib.sha256(path.read_bytes()).hexdigest()
        return dict(sorted(hashes.items()))
    if args.full_service_suite:
        result["service_source_sha256"] = service_source_hashes()
    password = secrets.token_urlsafe(32)
    with tempfile.NamedTemporaryFile(dir=args.output, prefix=".init-password-", delete=False) as temporary:
        password_file = Path(temporary.name)
    started = time.monotonic()
    server_started = False
    previous_dsn = os.environ.get("XRAI_PGVECTOR_DSN")
    def control(*extra):
        with (args.output / "pg-control.log").open("ab") as log:
            subprocess.run([str(binaries / "pg_ctl.exe"), "-D", str(args.data_dir), *extra],
                           check=True, stdout=log, stderr=subprocess.STDOUT, timeout=60)
    try:
        password_file.write_text(password + "\n", encoding="utf-8")
        with (args.output / "initdb.log").open("wb") as log:
            subprocess.run([str(binaries / "initdb.exe"), "-D", str(args.data_dir), "-U", "xrai_acceptance",
                            "--auth=scram-sha-256", "--encoding=UTF8", "--locale=C", "--pwfile=" + str(password_file)],
                           check=True, stdout=log, stderr=subprocess.STDOUT, timeout=60)
        password_file.unlink(missing_ok=True)
        # The server listens exclusively on loopback. Its database is separate from the installed service.
        server_started = True
        control("-l", str(args.output / "postgres.log"), "-o", "-h 127.0.0.1 -p %d" % args.port, "-w", "start")
        import psycopg
        dsn = "host=127.0.0.1 port=%d dbname=postgres user=xrai_acceptance password=%s connect_timeout=5" % (args.port, password)
        with psycopg.connect(dsn) as connection:
            connection.execute("CREATE EXTENSION vector")
            result["postgres_version"] = connection.execute("SHOW server_version").fetchone()[0]
            result["pgvector_version"] = connection.execute("SELECT extversion FROM pg_extension WHERE extname='vector'").fetchone()[0]
        sys.path.insert(0, str(args.repository))
        os.environ["XRAI_PGVECTOR_DSN"] = dsn
        from Services.tests.test_vector_service import TestRealVectorStores
        test_log = io.StringIO()
        suite = (unittest.defaultTestLoader.discover(str(args.repository / "Services/tests"), pattern=args.test_pattern)
                 if args.full_service_suite else unittest.defaultTestLoader.loadTestsFromTestCase(TestRealVectorStores))
        result["test_scope"] = ("all Python service tests" if args.test_pattern == "test*.py" else "Python service tests matching " + args.test_pattern) if args.full_service_suite else "four vector engines"
        outcome = unittest.TextTestRunner(stream=test_log, verbosity=2).run(suite)
        (args.output / "vector-tests.log").write_text(test_log.getvalue(), encoding="utf-8")
        result["test_log_sha256"] = hashlib.sha256((args.output / "vector-tests.log").read_bytes()).hexdigest()
        result["vector_tests"] = {"total": outcome.testsRun, "failures": len(outcome.failures),
                                  "errors": len(outcome.errors), "skipped": len(outcome.skipped)}
        if not outcome.wasSuccessful() or outcome.skipped:
            raise RuntimeError("All four vector engine tests must pass without skips")
        import numpy as np
        from Services.xrai_vector_service import PgvectorStore
        store = PgvectorStore(dsn)
        collection = "restart-proof"
        def upsert(index):
            rows = [SimpleNamespace(id=str(index), content="persistent-record-" + str(index),
                                    metadata={"document_id": "concurrency", "chunk_id": str(index)})]
            store.upsert(collection, rows, np.asarray([[1.0, 0.0, 0.0]], dtype=np.float32))
            return len(store.query(collection, np.asarray([1.0, 0.0, 0.0], dtype=np.float32), 20))
        tick = time.monotonic()
        with ThreadPoolExecutor(max_workers=8) as executor:
            list(executor.map(upsert, range(20)))
        hits = store.query(collection, np.asarray([1.0, 0.0, 0.0], dtype=np.float32), 20)
        if len(hits) != 20:
            raise RuntimeError("Concurrent requests lost records")
        result["concurrency"] = {"workers": 8, "upserts": 20, "queries": 21,
                                 "elapsed_seconds": time.monotonic() - tick}
        control("-m", "fast", "-w", "stop")
        server_started = False
        try:
            store.query(collection, np.asarray([1.0, 0.0, 0.0], dtype=np.float32), 20)
        except psycopg.OperationalError:
            result["offline_connection_failed"] = True
        else:
            raise RuntimeError("Database outage did not surface as a connection failure")
        server_started = True
        control("-l", str(args.output / "postgres.log"), "-o", "-h 127.0.0.1 -p %d" % args.port, "-w", "start")
        reloaded = PgvectorStore(dsn)
        restored = reloaded.query(collection, np.asarray([1.0, 0.0, 0.0], dtype=np.float32), 20)
        if len(restored) != 20:
            raise RuntimeError("Database restart lost persisted vector records")
        result["restart_persisted_records"] = len(restored)
        if args.full_service_suite and result["service_source_sha256"] != service_source_hashes():
            raise RuntimeError("Service sources changed while live tests were running")
        result["result"] = "PASSED"
    except Exception as exc:
        result.update({"result": "FAILED", "error_type": type(exc).__name__})
        raise
    finally:
        password_file.unlink(missing_ok=True)
        cleanup_error = None
        if server_started:
            try:
                control("-m", "fast", "-w", "stop")
            except Exception as exc:
                cleanup_error = exc
                result.update({"result": "FAILED", "cleanup_error_type": type(exc).__name__})
        if previous_dsn is None:
            os.environ.pop("XRAI_PGVECTOR_DSN", None)
        else:
            os.environ["XRAI_PGVECTOR_DSN"] = previous_dsn
        result["elapsed_seconds"] = time.monotonic() - started
        (args.output / "pgvector-live-acceptance.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
        print(json.dumps(result, indent=2))
        if cleanup_error is not None:
            raise RuntimeError("Owned validation cluster cleanup failed; inspect pg-control.log") from cleanup_error


if __name__ == "__main__":
    main()
