import re

DEPTH = {"No feature": False, "Screen Space decals": True, "SSAO": True, "Zero intensity SSAO": False,
         "Late full screen": True, "Early full screen": True}
STAGES = {"native", "package", "depth", "compatibility-depth", "shared-projectors"}

def check_frames(stage, rows):
    if stage not in STAGES:
        raise ValueError("Unknown decal player " + stage)
    if stage in ("depth", "compatibility-depth"):
        found = {}
        for row in rows:
            hit = re.fullmatch(r"DEPTH_SOURCE (.+) expected=(True|False) observed=(True|False) near=(\d+) far=(\d+) spot=RGBA\(.+\)", row)
            if not hit or hit[1] in found or hit[2] != hit[3]:
                raise ValueError("Unexpected depth readback: " + row)
            found[hit[1]] = hit[3] == "True"
        expected = dict(DEPTH)
        expected["Late full screen"] = stage == "depth"
        if found != expected:
            raise ValueError("Unexpected depth providers in " + stage + ": " + repr(found))
        return
    if len(rows) != (2 if stage == "shared-projectors" else 1):
        raise ValueError("Incomplete projector readback for " + stage)
    pixels = re.match(r"^DECAL_PIXELS colored=(\d+) visibleFloor=(\d+) changedAfterHide=(\d+)\b", rows[0])
    if not pixels or min(int(pixels[1]), int(pixels[2])) <= 100 or int(pixels[3]) != 0:
        raise ValueError("The projector visibility control failed: " + rows[0])
    if stage == "shared-projectors":
        both = re.fullmatch(r"DECAL_VARIANT_PIXELS blueOriginal=(\d+) afterHide=(\d+) greenReplacement=(\d+)", rows[1])
        if not both or min(int(both[1]), int(both[3])) <= 100 or int(both[2]) != 0:
            raise ValueError("The shared original and replacement must both draw: " + rows[1])

def check_cases(cases):
    expected = {
        "single asset previews the stock projector", "forward material on projector", "masked projector keeps valid mesh",
        "disabled feature", "shared decal and ordinary mesh", "automatic chooses low on GLES3", "DBuffer has a Web setting repair",
        "projector pass ArbitraryPass / DecalScreenSpaceProjector", "projector pass DecalScreenSpaceProjector / UniversalForward",
        "projector pass DecalScreenSpaceProjector / DecalScreenSpaceProjector", "normal blend selects the actual conditional hardware requirement",
        "runtime prefab keeps projector context", "replacing BAD+LOW preserves the shared original projector",
        "Screen Space quality repair preserves the desktop renderer and DBuffer feature",
    }
    expected.update("screen space blend " + str(level) for level in range(3))
    for compatibility in (False, True):
        for index in range(6):
            available = index in (1, 2, 5) or (index == 4 and not compatibility)
            expected.add(f"transparent depth on renderer {index} compatibility={compatibility} available={available}")
    if len(cases) != len(expected) or set(cases) != {"DECAL_CASE " + case for case in expected}:
        raise ValueError("Incomplete or unexpected projector audit cases.")
