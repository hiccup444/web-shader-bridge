from hashlib import sha256
import json


def check_sources(project, initial=False):
    roots = [project / "Assets" / name for name in ("ShaderGallery", "Upstream", "UpstreamPresets", "TextMesh Pro")]
    roots.extend(project / "Packages" / name for name in (
        "com.deltation.toon-shader", "com.cyanilux.shadergraph-customlighting",
        "com.coffee.ui-effect", "com.coffee.softmask-for-ugui", "jp.keijiro.noiseshader"))
    hashes = {
        path.relative_to(project).as_posix(): sha256(path.read_bytes()).hexdigest()
        for root in roots for path in sorted(root.rglob("*")) if path.is_file()
    }
    marker = project / "shader-inputs.json"
    if initial:
        marker.write_text(json.dumps(hashes, indent=2))
        print("Recorded", len(hashes), "source files", flush=True)
    elif marker.exists():
        before = json.loads(marker.read_text())
        changed = [name for name in sorted(before.keys() | hashes.keys()) if before.get(name) != hashes.get(name)]
        if changed:
            raise RuntimeError("Source assets changed: " + ", ".join(changed))
        print("Verified", len(hashes), "unchanged source files", flush=True)
