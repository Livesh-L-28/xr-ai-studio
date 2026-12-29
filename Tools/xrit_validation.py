"""Prepare and verify isolated copied-package XRIT adapter compatibility.

Run prepare once, or prepare --refresh after source changes; then run run_xrit_validation.ps1.
This verifies software event integration, never physical device compatibility or release readiness.
"""
from pathlib import Path
import argparse
from datetime import datetime, timezone
import hashlib
import importlib.util
import json
import re
import shutil
import tarfile
import uuid
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "ReleaseValidation/current/XritAdapterCompatibility"


def validator():
    spec = importlib.util.spec_from_file_location("release_validation", ROOT / "Tools/release_validation.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    module.OUT = OUT
    return module


def prepare(refresh=False):
    tool = validator()
    project = OUT / "CleanUnityProject"
    manifest_path = project / "Packages/manifest.json"
    exists = manifest_path.exists()
    if exists and not refresh:
        raise RuntimeError("Compatibility project exists; pass --refresh to explicitly snapshot current source")
    prior = OUT / "adapter-input.json"
    if prior.exists():
        history = OUT / "evidence/history" / ("inputs-" + uuid.uuid4().hex)
        history.mkdir(parents=True)
        shutil.copyfile(prior, history / prior.name)
    tool.package()
    (tool.refresh_project if exists else tool.init_project)()
    manifest = tool.read_json(manifest_path)
    packages = tool.read_json(OUT / "package-manifest.json")["packages"]
    adapter = next(item for item in packages if item["name"] == "com.xrai.xrit.toolkit")
    target = project / "LocalPackages" / ("com.xrai.xrit.toolkit-" + adapter["sha256"][:16] + ".tgz")
    shutil.copyfile(adapter["path"], target)
    manifest["dependencies"][adapter["name"]] = "file:../LocalPackages/" + target.name
    manifest["dependencies"]["com.unity.xr.interaction.toolkit"] = "3.0.11"
    manifest["testables"] = ["com.xrai.xrit.toolkit"]
    tool.save_json(manifest_path, manifest)
    active = [project / "Packages" / manifest["dependencies"][name][5:]
              for name in ("com.xrai.toolkit.core", "com.xrai.xrit.toolkit")]
    tool.save_json(OUT / "adapter-input.json", {
        "created_utc": tool.utc_now(), "scope": "XRIT adapter engine integration; no physical device execution",
        "source_assets_copied": False, "source_settings_copied": False, "packages": packages,
        "project_manifest_sha256": tool.digest(manifest_path),
        "copied_tarballs": [{"path": str(path.resolve()), "sha256": tool.digest(path)} for path in active]})
    print(project)


def verify():
    tool = validator()
    evidence = OUT / "evidence"
    project = OUT / "CleanUnityProject"
    inputs = tool.read_json(OUT / "adapter-input.json")
    process = tool.read_json(evidence / "PlayMode-process.json")
    if process.get("exit_code") != 0 or process.get("input_sha256") != tool.digest(OUT / "adapter-input.json"):
        raise RuntimeError("Test process failed or is not bound to these package inputs")
    if inputs["project_manifest_sha256"] != tool.digest(project / "Packages/manifest.json"):
        raise RuntimeError("Project manifest changed after snapshot")
    for item in inputs["copied_tarballs"]:
        if tool.digest(item["path"]) != item["sha256"]:
            raise RuntimeError("Copied package changed: " + item["path"])
    xml = evidence / "PlayMode.xml"
    log = evidence / "PlayMode.log"
    started = datetime.fromisoformat(process["started_utc"].replace("Z", "+00:00"))
    if min(xml.stat().st_mtime, log.stat().st_mtime) < started.timestamp():
        raise RuntimeError("Test outputs predate the process invocation")
    run = ET.parse(xml).getroot()
    cases = run.findall(".//test-case")
    if run.get("result") != "Passed" or int(run.get("total", "0")) <= 0:
        raise RuntimeError("Adapter tests did not report a nonempty passing run")
    if any(int(run.get(key, "0")) != 0 for key in ("failed", "skipped", "inconclusive")):
        raise RuntimeError("Adapter tests contain failed/skipped/inconclusive checks")
    if len(cases) != int(run.get("total")) or any(case.get("result") != "Passed" for case in cases):
        raise RuntimeError("Adapter test cases disagree with the suite summary")
    log_text = log.read_text(encoding="utf-8-sig", errors="replace")
    installed = []
    for name in ("com.xrai.toolkit.core", "com.xrai.xrit.toolkit"):
        item = next(item for item in inputs["packages"] if item["name"] == name)
        copied = next(Path(copy["path"]) for copy in inputs["copied_tarballs"] if copy["sha256"] == item["sha256"])
        locations = re.findall(r"^\s+" + re.escape(name) + r"@[^\r\n]+? \(location: ([^\r\n]+)\)\s*$", log_text, re.MULTILINE)
        if not locations:
            raise RuntimeError("Installed package location is absent from the Unity log: " + name)
        cache = Path(locations[-1]).resolve()
        if not cache.is_relative_to((project / "Library/PackageCache").resolve()):
            raise RuntimeError("Unity package location escapes the isolated cache")
        with tarfile.open(copied, "r:gz") as archive:
            for member in archive.getmembers():
                if not member.isfile() or not member.name.startswith("package/"):
                    raise RuntimeError("Unexpected archive member")
                source = (cache / member.name[len("package/"):]).resolve()
                payload = archive.extractfile(member).read()
                if not source.is_relative_to(cache):
                    raise RuntimeError("Installed package member escapes its cache")
                if member.name == "package/package.json":
                    # UPM parses local manifests, normalizes JSON and inserts its cache fingerprint.
                    actual_manifest = tool.read_json(source)
                    fingerprint = actual_manifest.pop("_fingerprint", None)
                    if not isinstance(fingerprint, str) or not re.fullmatch(r"[0-9a-f]{32}", fingerprint):
                        raise RuntimeError("Unexpected UPM cache fingerprint")
                    if actual_manifest != json.loads(payload.decode("utf-8-sig")):
                        raise RuntimeError("Installed package manifest values differ from snapshot")
                    continue
                if tool.digest(source) != hashlib.sha256(payload).hexdigest():
                    raise RuntimeError("Installed package source differs from the tested archive: " + member.name)
        installed.append({"name": name, "sha256": item["sha256"], "installed_cache": str(cache)})
    resolved = tool.read_json(project / "Packages/packages-lock.json")["dependencies"]
    source_matches = {}
    for name in ("com.xrai.toolkit.core", "com.xrai.xrit.toolkit"):
        try:
            tool.check_archive(next(item for item in inputs["packages"] if item["name"] == name))
            source_matches[name] = True
        except Exception:
            source_matches[name] = False
    summary = {"result": "PASSED_SNAPSHOT_COMPATIBILITY", "production_ready": False,
               "physical_device_execution_verified": False,
               "completed_utc": datetime.now(timezone.utc).isoformat(),
               "tests": {key: run.get(key) for key in ("total", "passed", "failed", "skipped", "duration")},
               "tested_packages": installed, "current_source_matches_snapshot": source_matches,
               "installed_manifest_verification": "Original JSON values match; UPM-inserted _fingerprint and JSON formatting are explicitly allowed.",
               "resolved_dependencies": resolved, "packages_lock_sha256": tool.digest(project / "Packages/packages-lock.json"),
               "xml_sha256": tool.digest(xml), "log_sha256": tool.digest(log),
               "prior_failures": "Preserved initial missing test assembly reference and inappropriate EditMode lifecycle run; corrected and verified in PlayMode.",
               "scope": "Real XRInteractionManager hover/select/grab/lifecycle/session integration against copied package snapshots; rerun against final core snapshot before final release acceptance."}
    tool.save_json(evidence / "adapter-validation.json", summary)
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("prepare", "verify"))
    parser.add_argument("--refresh", action="store_true")
    args = parser.parse_args()
    try:
        prepare(args.refresh) if args.command == "prepare" else verify()
    except Exception as error:
        if args.command == "verify":
            validator().save_json(OUT / "evidence/adapter-validation.json", {"result": "FAILED_OR_UNVERIFIED", "error": str(error)})
        parser.exit(1, str(error) + "\n")
