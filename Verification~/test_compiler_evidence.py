import csv
from io import BytesIO, StringIO
import json
from pathlib import Path
import subprocess
import sys
import tarfile
import tempfile
import unittest
from zipfile import ZipFile


class CompilerEvidenceTests(unittest.TestCase):
    def setUp(self):
        self.scratch = tempfile.TemporaryDirectory()
        self.addCleanup(self.scratch.cleanup)
        self.root = Path(self.scratch.name)
        self.archive = self.root / "release.tgz"
        manifest = json.dumps({"name": "com.test.fixture", "version": "1.0.0"}).encode()
        with tarfile.open(self.archive, "w:gz") as package:
            member = tarfile.TarInfo("package/package.json")
            member.size = len(manifest)
            package.addfile(member, BytesIO(manifest))
        self.output = self.root / "evidence.zip"
        self.cmd = [sys.executable, str(Path(__file__).with_name("assemble-compiler-evidence.py")),
                    "--package", str(self.archive), "--output", str(self.output)]
        for pipeline, counts in (("builtin", (58, 344, 84)), ("urp", (95, 432, 47))):
            for suite in ("gallery", "community"):
                project = self.root / (pipeline + "-" + suite)
                packages = project / "Packages"
                packages.mkdir(parents=True)
                self.cmd.extend(["--" + project.name, str(project)])
                release = packages / self.archive.name
                release.write_bytes(self.archive.read_bytes())
                deps = {"com.test.fixture": "file:" + release.name}
                if pipeline == "urp":
                    deps["com.unity.render-pipelines.universal"] = "17.0.4"
                (packages / "manifest.json").write_text(json.dumps({"dependencies": deps}))
                (project / "fixture-project.json").write_text(json.dumps(
                    {"pipeline": pipeline, "suite": suite, "editor": "6000.0.65f1"}))
                if suite == "gallery":
                    self.fixture(project, "corpus", "Corpus", "shader-corpus.tsv", counts[0])
                    self.fixture(project, "stress", "Stress", "variant-matrix.tsv", counts[1])
                else:
                    self.fixture(project, "community", "CommunityMatrix", "community-results.tsv", counts[2])

    def fixture(self, project, action, method, filename, count):
        keys = ["shader", "variant" if action == "corpus" else "keywords"]
        if action == "community":
            keys.append("pass")
        lines = ["\t".join(keys + ["expected", "decision", "issue" if action == "stress" else "detail"])]
        plan = ["\t".join(["pipeline", *keys, "expected"])]
        for i in range(count):
            case = ["Shader", "KEY_" + str(i)] + (["1"] if action == "community" else [])
            lines.append("\t".join([*case, "keep", "keep", "compiled"]))
            plan.append("\t".join(["both", *case, "keep"]))
        (project / filename).write_text("\n".join(lines) + "\n")
        if action == "community":
            (project / "community-cases.tsv").write_text("\n".join(plan) + "\n")
        (project / (action + ".log")).write_text(
            f"Version is '6000.0.65f1 (test)'\n{self.archive.name}\nComplexFixture.{method}\n"
            "Application will terminate with return code 0\n")

    def test_corrected_table_and_raw_reports_survive_merge(self):
        old = self.root / "cutoff.zip"
        header = "pipeline\tsuite\tshader\tkeywords\tpass\texpected\tobserved\n"
        with ZipFile(old, "w") as archive:
            archive.writestr("compiler-cases.tsv", header + "urp\tcommunity\tShader\tA\t0\tkeep\tkeep\n")
        proc = subprocess.run([*self.cmd, "--base", str(old)], capture_output=True, text=True)
        self.assertEqual(proc.returncode, 0, proc.stderr)
        with ZipFile(self.output) as archive:
            summary = json.loads(archive.read("compiler/manifest.json"))
            rows = list(csv.DictReader(StringIO(archive.read("compiler-cases.tsv").decode()), delimiter="\t"))
            self.assertTrue(summary["complete"])
            self.assertEqual(len(rows), 1060)
            self.assertEqual(len(summary["reports"]), 6)
            raw_reports = {r["raw_report"]: archive.read(r["raw_report"]).decode().splitlines() for r in summary["reports"]}
            for row in rows:
                raw = raw_reports[row["raw_report"]]
                self.assertIn("compiled", raw[int(row["raw_row"]) - 1])
            self.assertIn("historical/cutoff/compiler-cases.tsv", archive.namelist())

    def test_compiler_regression_fails_with_a_full_row_count(self):
        table = self.root / "builtin-gallery/shader-corpus.tsv"
        table.write_text(table.read_text().replace("keep\tkeep", "keep\tfallback", 1))
        proc = subprocess.run(self.cmd, capture_output=True, text=True)
        self.assertEqual(proc.returncode, 1, proc.stderr)
        with ZipFile(self.output) as archive:
            summary = json.loads(archive.read("compiler/manifest.json"))
            self.assertFalse(summary["complete"])
            self.assertEqual((summary["recorded_rows"], summary["matched_rows"]), (1060, 1059))

    def test_partial_or_duplicate_run_cannot_report_success(self):
        table = self.root / "urp-gallery/variant-matrix.tsv"
        lines = table.read_text().splitlines()
        table.write_text("\n".join([lines[0], lines[1], *lines[1:-2]]) + "\n")
        proc = subprocess.run(self.cmd, capture_output=True, text=True)
        self.assertEqual(proc.returncode, 1, proc.stderr)
        with ZipFile(self.output) as archive:
            summary = json.loads(archive.read("compiler/manifest.json"))
            self.assertFalse(summary["complete"])
            failed, = [r for r in summary["reports"] if not r["complete"]]
            self.assertEqual((failed["recorded_rows"], failed["distinct_rows"]), (431, 430))


if __name__ == "__main__":
    unittest.main()
