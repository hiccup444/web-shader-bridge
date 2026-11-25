import argparse
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha1
import json
from pathlib import Path
from urllib.parse import quote
from urllib.request import Request, urlopen

parser = argparse.ArgumentParser(description="Fetch the shader fixtures listed in sources.json.")
parser.add_argument("destination", type=Path)
args = parser.parse_args()
pins = json.loads(Path(__file__).with_name("sources.json").read_text(encoding="ascii"))

def fetch(item):
    dest, url, expected = item
    if dest.exists():
        data = dest.read_bytes()
    else:
        request = Request(url, headers={"User-Agent": "WebShaderBridge-Verification"})
        with urlopen(request, timeout=60) as stream:
            data = stream.read()
    digest = sha1(b"blob " + str(len(data)).encode("ascii") + b"\0" + data).hexdigest()
    if digest != expected:
        raise ValueError("Git blob mismatch: " + str(dest))
    if not dest.exists():
        dest.parent.mkdir(parents=True, exist_ok=True)
        temp = dest.with_name(dest.name + ".part")
        temp.write_bytes(data)
        temp.replace(dest)

for key, project in pins.items():
    files = []
    for group in ("upstream", "presets"):
        for name, digest in project.get(group, {}).items():
            dest = args.destination / group / key / name
            url = "https://raw.githubusercontent.com/{}/{}/{}".format(project["repository"],project["revision"],quote(name))
            files.append((dest,url,digest))
    with ThreadPoolExecutor(6) as workers:
        list(workers.map(fetch,files))
    print(project["repository"], project["revision"], len(files), flush=True)
