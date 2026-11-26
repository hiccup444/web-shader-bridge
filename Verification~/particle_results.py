import math
import re

MODES = ("Opaque", "Cutout", "Fade", "Premultiplied", "Additive", "Subtractive", "Multiply")
EFFECTS = {"flipbook", "soft particles", "camera fade", "subtractive tint", "emission", "distortion"}
CASES = {f"{shader} {mode}" for shader in ("Lit", "Unlit") for mode in MODES}
CASES.update("Unlit Fade " + label for label in EFFECTS | {"stored emission off"})
CASES.add("Lit Fade custom queue and UV")
SAME = {"stored emission off", "stock particle UVs", "soft beyond fade range"}
CONTROLS = EFFECTS | SAME | {"reverse subtract against additive"} | {mode + " against opaque" for mode in MODES[1:]}

STATE_KEYS = set("_Surface _Blend _AlphaClip _ZWrite _SrcBlend _DstBlend _BlendOp _FlipbookBlending _ColorMode".split())
STATE_KEYS.update("_SURFACE_TYPE_TRANSPARENT _ALPHATEST_ON _ALPHAPREMULTIPLY_ON _ALPHAMODULATE_ON".split())
STATE_KEYS.update("_FLIPBOOKBLENDING_ON _SOFTPARTICLES_ON _FADING_ON _EMISSION _DISTORTION_ON".split())
STATE_KEYS.update(("renderQueue", "renderType", "uvScale", "uvOffset"))

CAMERA_CASES = {
    "soft edges need depth": ("_CameraDepthTexture", "m_RequireDepthTexture"),
    "depth available": ("_CameraDepthTexture", ""),
    "distortion needs opaque color": ("_CameraOpaqueTexture", "m_RequireOpaqueTexture"),
    "opaque color available": ("_CameraOpaqueTexture", ""),
    "stock URP soft edges need depth": ("_CameraDepthTexture", "m_RequireDepthTexture"),
    "distance fade uses camera position": ("_CameraDepthTexture", ""),
    "ordinary fade leaves color unread": ("_CameraOpaqueTexture", ""),
}

def check_camera(rows):
    if len(rows) != len(CAMERA_CASES) or {row["case"] for row in rows} != CAMERA_CASES.keys():
        raise ValueError("Missing or repeated particle camera case.")
    for row in rows:
        texture, setting = CAMERA_CASES[row["case"]]
        flag = str(bool(setting))
        if (row["texture"], row["expected"], row["blocking"], row["setting"]) != (texture, flag, flag, setting):
            raise ValueError("Unexpected camera dependency: " + row["case"])

def check_windows(lines):
    rows = [s for s in lines if s.startswith("PARTICLE_ORIGINAL ")]
    expected = {"PARTICLE_ORIGINAL " + case + " shader=Particles/Standard " +
                ("Surface" if case.startswith("Lit ") else "Unlit") + " pass=True" for case in CASES}
    if len(rows) != len(expected) or set(rows) != expected:
        raise ValueError("Unexpected original particle material in Windows player.")
    if [s for s in lines if s.startswith("PARTICLE_ORIGINALS ")] != ["PARTICLE_ORIGINALS PASS Direct3D11"]:
        raise ValueError("Unexpected Windows particle player result.")
    return rows

def reference_state(case):
    index = MODES.index(case.split()[1])
    return {"_Surface": str(int(index >= 2)), "_AlphaClip": str(int(index == 1)), "_ZWrite": str(int(index <= 1)),
            "_Blend": str((0, 0, 0, 1, 2, 2, 3)[index]), "_BlendOp": str(2 if index == 5 else 0),
            "renderType": ("Opaque", "TransparentCutout")[index] if index <= 1 else "Transparent"}

def valid_value(prop, value):
    if not value:
        return False
    if prop.isupper():
        return value in ("True", "False")
    if prop == "renderType":
        return value in ("Opaque", "TransparentCutout", "Transparent")
    if prop in ("uvScale", "uvOffset"):
        return re.fullmatch(r"\(-?\d+(?:\.\d+)?, -?\d+(?:\.\d+)?\)", value) is not None
    try:
        return math.isfinite(float(value))
    except ValueError:
        return False

def check_states(rows):
    expected = {(case, prop) for case in CASES for prop in STATE_KEYS}
    expected.update((case, "_Smoothness") for case in CASES if case.startswith("Lit "))
    observed = {(row["case"], row["property"]) for row in rows}
    if len(rows) != len(expected) or observed != expected:
        raise ValueError("Missing or repeated particle material property.")
    for row in rows:
        prop = row["property"]
        if not all(valid_value(prop, row[k]) for k in ("expected", "converted")):
            raise ValueError("Invalid particle state value: " + str(row))
        reference = reference_state(row["case"])
        if prop in reference and row["expected"] != reference[prop]:
            raise ValueError("Incorrect native particle blend state: " + str(row))
    return [row for row in rows if row["expected"] != row["converted"]]

def check_results(lines, outcome):
    if outcome not in ("PASS", "FAIL"):
        raise ValueError(outcome)
    cases = [line for line in lines if line.startswith("PARTICLE_CASE ")]
    controls = [line for line in lines if line.startswith("PARTICLE_CONTROL ")]
    if len(cases) != len(CASES) or {s[14:].split(" different=")[0] for s in cases} != CASES:
        raise ValueError("Missing or repeated particle material comparison.")
    if len(controls) != len(CONTROLS) or {s[17:].split(" changed=")[0] for s in controls} != CONTROLS:
        raise ValueError("Missing or repeated particle effect control.")
    failed = set()
    for line in cases:
        match = re.fullmatch(r"PARTICLE_CASE (.+) different=(\d+) visible=(\d+) shader=(.+) pass=(True|False)", line)
        if not match:
            raise ValueError(line)
        case, different, visible, shader, passed = match.groups()
        target = "Universal Render Pipeline/Particles/" + case.split()[0]
        if shader != target or not 100 < int(visible) <= 112 * 112 or int(different) > 112 * 112 or (int(different) <= 16) != (passed == "True"):
            raise ValueError(line)
        if passed == "False":
            failed.add(case)
    for line in controls:
        match = re.fullmatch(r"PARTICLE_CONTROL (.+) changed=(\d+) pass=True", line)
        if not match:
            raise ValueError(line)
        label, count = match.groups()
        if int(count) > 112 * 112 or not (int(count) <= 16 if label in SAME else int(count) > 100):
            raise ValueError(line)
    if outcome == "PASS" and failed or outcome == "FAIL" and "Unlit Fade" not in failed:
        raise ValueError("Unexpected particle result for " + outcome + ": " + str(sorted(failed)))
    markers = [line for line in lines if line.startswith("PARTICLE_PAIRS ")]
    if markers != ["PARTICLE_PAIRS " + outcome + " OpenGLES3"]:
        raise ValueError("Unexpected particle player result: " + str(markers))
    return cases, controls
