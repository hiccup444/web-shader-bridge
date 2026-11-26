import argparse
from collections import Counter
import csv
from hashlib import sha256
from io import StringIO
import json
from pathlib import Path
import re
import tarfile
import tempfile
from zipfile import ZIP_DEFLATED, ZipFile


SUITES = {
    "gallery": ("corpus", "stress"),
    "community": ("community",),
}
REPORTS = {
    "corpus": ("shader-corpus.tsv", "Corpus", ("shader", "variant"), {"builtin": 58, "urp": 95}),
    "stress": ("variant-matrix.tsv", "Stress", ("shader", "keywords"), {"builtin": 344, "urp": 432}),
    "community": ("community-results.tsv", "CommunityMatrix", ("shader", "keywords", "pass"), {"builtin": 84, "urp": 47}),
}
EXPECTED = {"keep", "convert", "fallback", "declared-fallback", "web-only"}
CANONICAL = "compiler-cases.tsv"
CUTOFF = "historical/cutoff/compiler-cases.tsv"
LEGACY_COLUMNS = ("pipeline", "suite", "shader", "keywords", "pass", "expected", "observed")
PROVENANCE = ("pipeline", "fixture_suite", "action", "project", "editor", "urp_version", "raw_report", "raw_row")


def arguments():
    parser = argparse.ArgumentParser(description="Validate and archive six compiler reports from RealShaders~/verify.py.")
    parser.add_argument("--package", required=True, type=Path, help="Exact release tarball installed in all projects.")
    for pipeline in ("builtin", "urp"):
        for suite in SUITES:
            parser.add_argument(f"--{pipeline}-{suite}", required=True, type=Path, help="Completed fixture project directory.")
    parser.add_argument("--receipts", type=Path, help="Optional runner receipts named <project directory>.json.")
    parser.add_argument("--base", type=Path, help="Existing evidence ZIP whose entries should be preserved.")
    parser.add_argument("--output", required=True, type=Path, help="Destination evidence ZIP.")
    return parser, parser.parse_args()


def load_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def read_tsv(content, path, required):
    reader = csv.DictReader(StringIO(content.decode("utf-8-sig"), newline=""), delimiter="\t", strict=True)
    fields = reader.fieldnames or []
    if not set(required).issubset(fields) or len(set(fields)) != len(fields) or "" in fields:
        raise ValueError(f"Unexpected TSV columns in {path}")
    rows = list(reader)
    if any(None in row or None in row.values() for row in rows):
        raise ValueError(f"TSV has a row with the wrong number of fields in {path}")
    return fields, rows


def tables(project, pipeline, suite, package, digest, receipts, files):
    project = project.resolve()
    identity_path = project / "fixture-project.json"
    identity = load_json(identity_path)
    if identity["pipeline"] != pipeline or identity["suite"] != suite:
        raise ValueError(f"Fixture identity does not match --{pipeline}-{suite}: {project}")
    dependencies = load_json(project / "Packages/manifest.json")["dependencies"]
    reference = dependencies.get(package, "")
    if not reference.startswith("file:"):
        raise ValueError(f"Fixture must install the release tarball: {project}")
    installed = (project / "Packages" / reference.removeprefix("file:")).resolve()
    if sha256(installed.read_bytes()).hexdigest() != digest:
        raise ValueError(f"Fixture tarball SHA-256 differs from --package: {installed}")

    prefix = f"compiler/{pipeline}/{suite}/"
    files[prefix + identity_path.name] = identity_path.read_bytes()
    if receipts is not None:
        receipt_path = receipts / f"{project.name}.json"
        receipt = load_json(receipt_path)
        steps = receipt["actions"]
        if isinstance(steps, str):
            steps = steps.split()
        if (receipt["project"] != project.name or receipt["sha256"] != digest or
                any(receipt[k] != identity[k] for k in ("editor", "pipeline", "suite")) or
                not set(SUITES[suite]).issubset(steps)):
            raise ValueError(f"Runner receipt does not match fixture or archive: {receipt_path}")
        files[prefix + "runner-receipt.json"] = receipt_path.read_bytes()

    editor = identity["editor"]
    urp = dependencies.get("com.unity.render-pipelines.universal", "")
    if bool(urp) != (pipeline == "urp"):
        raise ValueError(f"Pipeline dependency does not match fixture: {project}")
    for action in SUITES[suite]:
        filename, method, keys, expected_counts = REPORTS[action]
        archive_name = prefix + filename
        report = project / filename
        content = report.read_bytes()
        diagnostic = "issue" if action == "stress" else "detail"
        fields, rows = read_tsv(content, report, (*keys, "expected", "decision", diagnostic))
        if set(fields).intersection((*PROVENANCE, "suite", "observed")):
            raise ValueError(f"TSV columns overlap evidence provenance in {report}")
        files[archive_name] = content

        log_path = project / f"{action}.log"
        log_bytes = log_path.read_bytes()
        log = log_bytes.decode("utf-8-sig", errors="replace")
        if f"ComplexFixture.{method}" not in log or installed.name not in log or f"Version is '{editor} " not in log:
            raise ValueError(f"Unity log does not identify the editor, compiler action and pinned tarball: {log_path}")
        exits = re.findall(r"Application will terminate with return code (-?\d+)", log)
        logged_exit = int(exits[-1]) if exits else None

        actual = {tuple(row[key] for key in keys): row["expected"] for row in rows}
        matches = sum(row["decision"] == row["expected"] and row["expected"] in EXPECTED for row in rows)
        predicted = expected_counts[pipeline]
        matches_plan = True
        if action == "community":
            plan = project / "community-cases.tsv"
            plan_bytes = plan.read_bytes()
            _, planned = read_tsv(plan_bytes, plan, (*keys, "pipeline", "expected"))
            applicable = [row for row in planned if row["pipeline"] in ("both", pipeline)]
            expected = {tuple(row[key] for key in keys): row["expected"] for row in applicable}
            matches_plan = actual == expected and len(expected) == len(applicable) == predicted
            files[prefix + "community-cases.tsv"] = plan_bytes

        complete = len(rows) == len(actual) == matches == predicted and logged_exit == 0 and matches_plan
        provenance = dict(pipeline=pipeline, fixture_suite=suite, action=action, project=project.name,
                          editor=editor, urp_version=urp, raw_report=archive_name)
        summary = dict(provenance, suite=suite, expected_rows=predicted, recorded_rows=len(rows), distinct_rows=len(actual),
                       matched_rows=matches, decisions=dict(Counter(row["decision"] for row in rows)), complete=complete,
                       raw_sha256=sha256(content).hexdigest(), columns=fields, unity_log_sha256=sha256(log_bytes).hexdigest(),
                       unity_exit_code=logged_exit)
        if action == "community":
            summary["matches_pinned_cases"] = matches_plan
        merged = []
        for number, row in enumerate(rows, 2):
            record = dict(provenance, suite=action, raw_row=number, observed=row["decision"], **row)
            record.setdefault("keywords", row.get("variant", ""))
            merged.append(record)
        yield summary, merged


def write_archive(output, base, files):
    if output.exists() and (base is None or (base.resolve() != output.resolve() and base.read_bytes() != output.read_bytes())):
        raise ValueError(f"Destination already exists. Use it as --base or choose another path: {output}")
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as scratch:
        archive = Path(scratch) / "evidence.zip"
        pending = dict(files)
        with ZipFile(archive, "w", compression=ZIP_DEFLATED, compresslevel=9) as destination:
            if base is not None:
                with ZipFile(base) as existing:
                    if len(set(existing.namelist())) != len(existing.namelist()):
                        raise ValueError(f"Existing archive has duplicate entries: {base}")
                    legacy = False
                    if CANONICAL in existing.namelist():
                        old = existing.read(CANONICAL)
                        header = next(csv.reader(StringIO(old.decode("utf-8-sig")), delimiter="\t"), [])
                        legacy = old != pending[CANONICAL] and tuple(header) == LEGACY_COLUMNS
                        if legacy:
                            if CUTOFF not in existing.namelist():
                                pending[CUTOFF] = old
                            elif existing.read(CUTOFF) != old:
                                raise ValueError(f"Output would replace existing evidence entry {CUTOFF}")
                    for entry in existing.infolist():
                        if legacy and entry.filename == CANONICAL:
                            continue
                        data = existing.read(entry)
                        if entry.filename in pending and pending.pop(entry.filename) != data:
                            raise ValueError(f"Output would replace existing evidence entry {entry.filename}")
                        destination.writestr(entry, data)
            for name, data in sorted(pending.items()):
                destination.writestr(name, data)
        with ZipFile(archive) as verification:
            if verification.testzip() is not None:
                raise ValueError(f"Evidence ZIP failed its integrity check: {archive}")
        archive.replace(output)


def main():
    parser, args = arguments()
    try:
        digest = sha256(args.package.read_bytes()).hexdigest()
        with tarfile.open(args.package) as package:
            package_manifest = json.load(package.extractfile("package/package.json"))
        files, summaries, rows = {}, [], []
        for pipeline in ("builtin", "urp"):
            for suite in SUITES:
                project = getattr(args, f"{pipeline}_{suite}")
                for summary, entries in tables(project, pipeline, suite, package_manifest["name"], digest, args.receipts, files):
                    summaries.append(summary)
                    rows.extend(entries)
        columns = list(dict.fromkeys((*LEGACY_COLUMNS, *PROVENANCE, *(key for report in summaries for key in report["columns"]))))
        stream = StringIO(newline="")
        writer = csv.DictWriter(stream, columns, delimiter="\t", lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
        files[CANONICAL] = stream.getvalue().encode("utf-8")
        complete = all(report["complete"] for report in summaries)
        coverage = dict(package=package_manifest["name"], version=package_manifest["version"], sha256=digest,
                        canonical_report=CANONICAL, complete=complete, recorded_rows=len(rows), expected_rows=sum(r["expected_rows"] for r in summaries),
                        matched_rows=sum(r["matched_rows"] for r in summaries), reports=summaries)
        files["compiler/manifest.json"] = (json.dumps(coverage, indent=2) + "\n").encode("utf-8")
        write_archive(args.output, args.base, files)
    except (OSError, ValueError, KeyError, csv.Error) as error:
        parser.exit(2, f"{parser.prog}: {error}\n")
    print(f"Recorded {coverage['recorded_rows']} of {coverage['expected_rows']} compiler rows, "
          f"{coverage['matched_rows']} matched. Evidence: {args.output}")
    return 0 if complete else 1


if __name__ == "__main__":
    raise SystemExit(main())
