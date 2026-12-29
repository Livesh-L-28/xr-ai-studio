"""Regression checks for acceptance evidence integrity; no Unity installation required."""
import importlib.util
import io
import json
from pathlib import Path
import tarfile
import tempfile
import unittest
from unittest.mock import patch
import zipfile
import hashlib

MODULE_PATH = Path(__file__).resolve().parents[1] / "release_validation.py"
if not MODULE_PATH.exists():
    MODULE_PATH = Path(__file__).with_name("release_validation.py")
SPEC = importlib.util.spec_from_file_location("release_validation", MODULE_PATH)
validation = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(validation)


class ReleaseEvidenceTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.out = self.root / "ReleaseValidation/current"
        self.project = self.out / "CleanUnityProject"
        self.addCleanup(patch.stopall)
        patch.object(validation, "ROOT", self.root).start()
        patch.object(validation, "OUT", self.out).start()
        self.folder = self.root / "Packages/com.xrai.toolkit.core"
        self.folder.mkdir(parents=True)
        (self.folder / "package.json").write_text('{"name":"com.xrai.toolkit.core"}')
        (self.folder / "code.cs").write_text("// original source")
        self.archive = self.out / "packages/core.tgz"
        self.archive.parent.mkdir(parents=True)
        with tarfile.open(self.archive, "w:gz") as tar:
            for path in self.folder.iterdir():
                data = path.read_bytes()
                member = tarfile.TarInfo("package/" + path.name)
                member.size = len(data)
                tar.addfile(member, io.BytesIO(data))
        self.item = {"name": "com.xrai.toolkit.core", "path": str(self.archive), "sha256": validation.digest(self.archive)}
        validation.save_json(self.out / "package-manifest.json", {"packages": [self.item]})
        self.copied = self.project / "LocalPackages/core.tgz"
        self.copied.parent.mkdir(parents=True)
        self.copied.write_bytes(self.archive.read_bytes())
        validation.save_json(self.project / "Packages/manifest.json", {"dependencies": {"com.xrai.toolkit.core": "file:../LocalPackages/core.tgz"}})
        validation.save_json(self.out / "clean-install-input.json", {"core_package": self.item})
        self.evidence = self.out / "evidence"

    def stage(self, name="EditMode", xml=None):
        validation.begin_stage(name)
        validation.save_json(self.evidence / (name + "-process.json"), {
            "exit_code": 0, "started_utc": validation.utc_now(),
            "input_sha256": validation.digest(self.evidence / (name + "-input.json"))})
        (self.evidence / (name + ".log")).write_text("Unity exited normally")
        if name in ("EditMode", "PlayMode"):
            (self.evidence / (name + ".xml")).write_text(xml or
                '<test-run result="Passed" total="1" passed="1" failed="0" skipped="0"><test-case result="Passed"/></test-run>')

    def test_fresh_archive_and_complete_test_evidence_pass(self):
        self.stage()
        self.assertEqual(validation.validate_stage("EditMode")["tests"]["passed"], "1")

    def test_source_edit_invalidates_existing_packaged_results(self):
        self.stage()
        (self.folder / "code.cs").write_text("// changed after test")
        with self.assertRaisesRegex(RuntimeError, "current source"):
            validation.validate_stage("EditMode")

    def test_new_unpackaged_source_invalidates_archive(self):
        (self.folder / "new.cs").write_text("// new")
        with self.assertRaisesRegex(RuntimeError, "current source"):
            validation.check_archive(self.item)

    def test_removed_source_invalidates_archive(self):
        (self.folder / "code.cs").unlink()
        with self.assertRaisesRegex(RuntimeError, "current source"):
            validation.check_archive(self.item)

    def test_corrupt_distributed_archive_is_rejected(self):
        self.archive.write_bytes(b"corrupt")
        with self.assertRaisesRegex(RuntimeError, "changed"):
            validation.check_install()

    def test_different_copied_archive_is_rejected(self):
        self.copied.write_bytes(b"old archive")
        with self.assertRaisesRegex(RuntimeError, "identity"):
            validation.check_install()

    def test_source_project_dependency_is_rejected(self):
        validation.save_json(self.project / "Packages/manifest.json", {"dependencies": {"com.xrai.toolkit.core": "file:../../../../Packages/com.xrai.toolkit.core"}})
        with self.assertRaisesRegex(RuntimeError, "isolated archive"):
            validation.check_install()

    def test_exit_zero_without_xml_is_rejected(self):
        self.stage()
        (self.evidence / "EditMode.xml").unlink()
        with self.assertRaisesRegex(RuntimeError, "NUnit XML"):
            validation.validate_stage("EditMode")

    def test_empty_passing_suite_is_rejected(self):
        self.stage(xml='<test-run result="Passed" total="0" passed="0" failed="0"/>')
        with self.assertRaisesRegex(RuntimeError, "nonempty"):
            validation.validate_stage("EditMode")

    def test_summary_cannot_hide_failed_case(self):
        self.stage(xml='<test-run result="Passed" total="1" passed="1" failed="0"><test-case result="Failed"/></test-run>')
        with self.assertRaisesRegex(RuntimeError, "disagree"):
            validation.validate_stage("EditMode")

    def test_skipped_suite_does_not_satisfy_full_acceptance(self):
        self.stage(xml='<test-run result="Passed" total="1" passed="0" skipped="1"><test-case result="Skipped"/></test-run>')
        with self.assertRaisesRegex(RuntimeError, "skipped"):
            validation.validate_stage("EditMode")

    def test_previous_process_record_cannot_satisfy_new_invocation(self):
        self.stage()
        validation.begin_stage("EditMode")
        with self.assertRaisesRegex(RuntimeError, "bound"):
            validation.validate_stage("EditMode")

    def test_windows_success_log_without_player_does_not_pass(self):
        self.stage("Windows")
        (self.evidence / "Windows.log").write_text("[XRAI] Win64 Build Result=Succeeded Errors=0")
        with self.assertRaisesRegex(RuntimeError, "incomplete"):
            validation.validate_stage("Windows")

    def test_android_archive_without_arm64_il2cpp_does_not_pass(self):
        self.stage("Android")
        (self.evidence / "Android.log").write_text("[XRAI] Android ARM64 IL2CPP Build Result=Succeeded Errors=0")
        apk = self.project / "Builds/Android/XRAI_Studio_QuestTest.apk"
        apk.parent.mkdir(parents=True)
        with zipfile.ZipFile(apk, "w") as archive:
            archive.writestr("AndroidManifest.xml", b"manifest")
            archive.writestr("lib/armeabi-v7a/libil2cpp.so", b"wrong architecture")
        with self.assertRaisesRegex(RuntimeError, "ARM64"):
            validation.validate_stage("Android")

    def test_bundle_rejects_uncommitted_source(self):
        with patch.object(validation.subprocess, "check_output", side_effect=["Tools/new.py\n", ""]):
            with self.assertRaisesRegex(RuntimeError, "Commit source"):
                validation.bundle()


class CheckpointDistributionTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.out = self.root / "ReleaseValidation/current"
        self.out.mkdir(parents=True)
        self.addCleanup(patch.stopall)
        patch.object(validation, "ROOT", self.root).start()
        patch.object(validation, "OUT", self.out).start()
        self.commit = "a" * 40
        self.source = self.out / ("framework-source-" + self.commit[:12] + ".tar.gz")
        self.write_tar(self.source, {"xr-ai-studio/Tools/setup.ps1": b"Write-Output ready"})
        self.services = self.out / "optional-services.zip"
        with zipfile.ZipFile(self.services, "w") as archive:
            archive.writestr("Services/install.ps1", "Write-Output ready")
            archive.writestr("Services/dependencies.json", '{"pinned":true}')
        packages = []
        for name in ("com.xrai.toolkit.core", "com.xrai.vrbuilder.toolkit", "com.xrai.xrit.toolkit"):
            path = self.out / "packages" / (name + ".tgz")
            self.write_tar(path, {"package/package.json": json.dumps({"name": name}).encode()})
            packages.append({"name": name, "path": str(path), "sha256": validation.digest(path)})
        validation.save_json(self.out / "package-manifest.json", {"packages": packages})
        validation.save_json(self.out / "clean-install-input.json", {"source_assets_copied": False})
        validation.save_json(self.out / "artifact-checksums.json", {"source_commit": self.commit})
        self.results = {stage: {"result": "PASSED", "stage": stage} for stage in validation.STAGES}
        for stage, folder, name, data in (("Windows", "Win64", "Example.exe", b"MZexact Windows player"),
                                           ("Android", "Android", "Example.apk", b"exact Android APK")):
            path = self.out / "CleanUnityProject/Builds" / folder / name
            path.parent.mkdir(parents=True)
            path.write_bytes(data)
            self.results[stage]["artifacts"] = [{"path": str(path), "bytes": len(data), "sha256": validation.digest(path)}]
        evidence = self.out / "evidence"
        evidence.mkdir()
        for stage in validation.STAGES:
            for suffix in ("-input.json", "-process.json", "-validation.json"):
                validation.save_json(evidence / (stage + suffix), {"stage": stage})
            (evidence / (stage + ".log")).write_text("user C:\\Users\\private-user\\file Bearer secret-value")
        for stage in ("EditMode", "PlayMode"):
            (evidence / (stage + ".xml")).write_text('<test-run result="Passed" path="' + str(self.root) + '"/>')
        patch.object(validation, "bundle").start()
        patch.object(validation, "validate_stage", side_effect=lambda stage: self.results[stage]).start()
        def git_output(args, **kwargs):
            if args[1] == "rev-parse": return self.commit + "\n"
            if args[1] == "ls-tree": return "LICENSE\nREADME.md\nDocumentation/INSTALL.md\n"
            if args[1] == "show": return b"committed documentation bytes"
            raise AssertionError(args)
        patch.object(validation.subprocess, "check_output", side_effect=git_output).start()

    @staticmethod
    def write_tar(path, members):
        path.parent.mkdir(parents=True, exist_ok=True)
        with tarfile.open(path, "w:gz") as archive:
            for name, data in members.items():
                info = tarfile.TarInfo(name)
                info.size = len(data)
                archive.addfile(info, io.BytesIO(data))

    def test_reviewable_checkpoint_contains_exact_binaries_packages_services_and_checksums(self):
        validation.checkpoint_bundle()
        path = self.out / ("xr-ai-studio-checkpoint-" + self.commit[:12] + ".zip")
        manifest = validation.verify_checkpoint_zip(path)
        self.assertFalse(manifest["production_ready"])
        self.assertEqual("ACCEPTANCE_PENDING_NOT_FOR_PUBLICATION", manifest["release_status"])
        with zipfile.ZipFile(path) as archive:
            self.assertEqual(b"MZexact Windows player", archive.read("builds/Win64/Example.exe"))
            self.assertEqual(b"exact Android APK", archive.read("builds/Android/Example.apk"))
            self.assertEqual(3, len([name for name in archive.namelist() if name.startswith("packages/")]))
            self.assertEqual(self.services.read_bytes(), archive.read("services/optional-services.zip"))
            log = archive.read("acceptance/evidence/Windows.log")
            self.assertNotIn(b"private-user", log)
            self.assertNotIn(b"secret-value", log)
            self.assertIn(b"[REDACTED]", log)
            evidence = next(item for item in manifest["evidence_provenance"] if item["path"].endswith("Windows.log"))
            self.assertNotEqual(evidence["original_local_sha256"], evidence["distributed_sha256"])

    def test_changed_build_payload_fails_before_distribution_is_written(self):
        artifact = Path(self.results["Windows"]["artifacts"][0]["path"])
        artifact.write_bytes(b"changed after validation")
        with self.assertRaisesRegex(RuntimeError, "changed before packaging"):
            validation.checkpoint_bundle()
        self.assertFalse(list(self.out.glob("xr-ai-studio-checkpoint*.zip")))

    def test_mandatory_stage_failure_stops_checkpoint_packaging(self):
        with patch.object(validation, "validate_stage", side_effect=RuntimeError("Android provenance invalid")):
            with self.assertRaisesRegex(RuntimeError, "Android provenance"):
                validation.checkpoint_bundle()
        self.assertFalse(list(self.out.glob("xr-ai-studio-checkpoint*.zip")))

    def test_nested_source_archive_cannot_smuggle_private_environment(self):
        self.write_tar(self.source, {"xr-ai-studio/Services/.env": b"secret"})
        with self.assertRaisesRegex(RuntimeError, "Private or generated"):
            validation.checkpoint_bundle()

    def test_credential_and_weight_paths_are_rejected(self):
        for name in ("Services/model.onnx", "Services/models/voice.bin", "Services/.venv/pyvenv.cfg", "../outside.txt", "secret.pem"):
            with self.subTest(name=name):
                with self.assertRaises(RuntimeError): validation.distributable_path(name)

    def test_nested_committed_credentials_are_rejected_without_echoing_secret(self):
        self.write_tar(self.source, {"xr-ai-studio/config.json": b'{"secret":"-----BEGIN ' + b'PRIVATE KEY-----"}'})
        with self.assertRaisesRegex(RuntimeError, "Recognized credential") as error:
            validation.checkpoint_bundle()
        self.assertNotIn("BEGIN " + "PRIVATE KEY", str(error.exception))

    def test_sanitized_xml_and_json_remain_parseable_without_user_or_credentials(self):
        import xml.etree.ElementTree as ET
        xml = ('<root path="' + str(self.root) + '\\file"/>').encode()
        parsed = ET.fromstring(validation.exported_evidence(xml))
        self.assertIn("[FRAMEWORK_ROOT]", parsed.attrib["path"])
        payload = json.dumps({"api_key": "sensitive", "path": "C:\\Users\\private-user\\test"}).encode()
        exported = json.loads(validation.exported_evidence(payload))
        self.assertEqual("[REDACTED]", exported["api_key"])
        self.assertNotIn("private-user", exported["path"])

    def test_repacked_tampered_member_fails_manifest_verification(self):
        validation.checkpoint_bundle()
        original = next(self.out.glob("xr-ai-studio-checkpoint*.zip"))
        corrupt = self.out / "corrupt.zip"
        with zipfile.ZipFile(original) as source, zipfile.ZipFile(corrupt, "w") as target:
            for name in source.namelist():
                target.writestr(name, b"tampered" if name.endswith("Example.exe") else source.read(name))
        with self.assertRaisesRegex(RuntimeError, "differs from manifest"):
            validation.verify_checkpoint_zip(corrupt)


if __name__ == "__main__":
    unittest.main()
