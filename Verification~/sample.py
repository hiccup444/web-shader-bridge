import argparse
from hashlib import sha256
import json
from pathlib import Path
import shutil
import subprocess
import tarfile
import time
import xml.etree.ElementTree as ET


def install(project, package, pipeline, editor_version, urp_version):
    digest = sha256(package.read_bytes()).hexdigest()
    marker = project / "sample-install.json"
    config = {"sha256": digest, "pipeline": pipeline, "editor": editor_version, "urp": urp_version if pipeline == "urp" else None}
    if marker.exists():
        if json.loads(marker.read_text()) != config:
            raise ValueError("Use a fresh project for a different release or pipeline.")
        return
    if project.exists() and any(project.iterdir()):
        raise ValueError("Choose an empty directory for the sample fixture.")
    packages = project / "Packages"
    packages.mkdir(parents=True)
    with tarfile.open(package) as archive:
        name = json.load(archive.extractfile("package/package.json"))["name"]
        for entry in archive:
            root = "package/Verification~/"
            if not entry.isfile() or not entry.name.startswith(root):
                continue
            path = Path(entry.name[len(root):])
            if path.is_absolute() or ".." in path.parts or path.parts[0] not in ("Editor", "PlayerProbe.cs"):
                continue
            target = project / "Assets/Verification" / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(archive.extractfile(entry).read())
    local = name + "-" + digest[:12] + ".tgz"
    shutil.copyfile(package, packages / local)
    deps = {name: "file:" + local, "com.unity.modules.physics": "1.0.0", "com.unity.test-framework": "1.6.0"}
    if pipeline == "urp":
        deps["com.unity.render-pipelines.universal"] = urp_version
    (packages / "manifest.json").write_text(json.dumps({"dependencies": deps, "testables": [name]}, indent=2))
    settings = project / "ProjectSettings"
    settings.mkdir()
    (settings / "ProjectVersion.txt").write_text("m_EditorVersion: " + editor_version + "\n")
    marker.write_text(json.dumps(config, indent=2))
    print("Release SHA-256", digest, flush=True)


def sources(project):
    return {f.relative_to(project).as_posix(): sha256(f.read_bytes()).hexdigest()
            for f in (project / "Assets/Samples").rglob("*") if f.is_file()}


def interrupt(command, project, flags):
    flag = project / "Library/interrupt-web-build"
    ready = flag.with_suffix(".ready")
    flag.parent.mkdir(exist_ok=True)
    ready.unlink(missing_ok=True)
    flag.write_text("interrupt")
    with subprocess.Popen(command, cwd=project, creationflags=flags) as proc:
        try:
            deadline = time.monotonic() + 300
            while not ready.exists():
                if proc.poll() is not None or time.monotonic() >= deadline:
                    raise RuntimeError("The Editor did not reach the build checkpoint.")
                time.sleep(0.25)
            print("Reached the Web build callback. Terminating the fixture Editor.", flush=True)
        finally:
            if proc.poll() is None:
                proc.kill()
            proc.wait(timeout=30)
            flag.unlink(missing_ok=True)
            ready.unlink(missing_ok=True)


def run(args):
    project = args.project.resolve()
    install(project, args.package.resolve(), args.pipeline, args.editor_version, args.urp_version)
    prefix = "Fieldwork.WebShaderBridge.Verification."
    methods = {"import": "ReleaseProbe.Import", "prepare": "ReleaseProbe.Prepare", "extras": "ExtraChecks.Run",
               "missing": "ReleaseProbe.CheckFailure", "compiler": "CompilerFailureProbe.Run",
               "interrupt": "ReleaseProbe.Build", "web": "ReleaseProbe.Build", "repeat": "ReleaseProbe.Build",
               "windows": "ReleaseProbe.Build"}
    snapshot = project / "sample-sources.json"
    flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
    for action in args.actions:
        print(action, flush=True)
        log = project / (action + ".log")
        if snapshot.exists() and sources(project) != json.loads(snapshot.read_text()):
            raise RuntimeError("The imported sample changed before " + action)
        target = "Win64" if action == "windows" else "WebGL"
        cmd = [str(args.editor.resolve()), "-batchmode", "-projectPath", str(project), "-buildTarget", target,
               "-job-worker-count", "4", "-logFile", str(log)]
        if action == "tests":
            report = project / "tests.xml"
            report.unlink(missing_ok=True)
            cmd += ["-runTests", "-testPlatform", "EditMode", "-assemblyNames", "Fieldwork.WebShaderBridge.Editor.Tests",
                    "-testResults", str(report)]
        elif action == "windows-player":
            cmd = [str(project / "Players/Windows/Cards.exe"), "-batchmode", "-force-d3d11", "-logFile", str(log)]
        else:
            cmd += ["-quit", "-executeMethod", prefix + methods[action]]
        if action == "interrupt":
            interrupt(cmd, project, flags)
        else:
            subprocess.run(cmd, cwd=project, creationflags=flags, check=True, timeout=1800)
        if action == "tests":
            root = ET.parse(report).getroot()
            cases = list(root.iter("test-case"))
            if root.get("result") != "Passed" or not cases or any(c.get("result") != "Passed" for c in cases):
                raise RuntimeError("Edit Mode regressions in " + str(report))
        if action == "import":
            hashes = sources(project)
            if not hashes:
                raise RuntimeError("The package sample was not imported.")
            snapshot.write_text(json.dumps(hashes, indent=2))
        if snapshot.exists() and sources(project) != json.loads(snapshot.read_text()):
            raise RuntimeError("The imported sample changed during " + action)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Verify the released Color Cards sample in a disposable project.")
    parser.add_argument("--editor", type=Path, required=True)
    parser.add_argument("--package", type=Path, required=True)
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--pipeline", choices=("builtin", "urp"), required=True)
    parser.add_argument("--editor-version", default="6000.0.65f1")
    parser.add_argument("--urp-version", default="17.0.4")
    parser.add_argument("--actions", nargs="+", choices=("import", "prepare", "tests", "extras", "missing", "compiler", "interrupt",
                                                        "web", "repeat", "windows", "windows-player"), default=("import", "prepare", "tests", "web"))
    run(parser.parse_args())
