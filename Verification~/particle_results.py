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

def check_states(rows):
    expected = {(case, prop) for case in CASES for prop in STATE_KEYS}
    expected.update((case, "_Smoothness") for case in CASES if case.startswith("Lit "))
    observed = {(row["case"], row["property"]) for row in rows}
    if len(rows) != len(expected) or observed != expected:
        raise ValueError("Missing or repeated particle material property.")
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
        if shader != target or int(visible) <= 100 or (int(different) <= 16) != (passed == "True"):
            raise ValueError(line)
        if passed == "False":
            failed.add(case)
    for line in controls:
        match = re.fullmatch(r"PARTICLE_CONTROL (.+) changed=(\d+) pass=True", line)
        if not match:
            raise ValueError(line)
        label, count = match.groups()
        if not (int(count) <= 16 if label in SAME else int(count) > 100):
            raise ValueError(line)
    if outcome == "PASS" and failed or outcome == "FAIL" and "Unlit Fade" not in failed:
        raise ValueError("Unexpected particle result for " + outcome + ": " + str(sorted(failed)))
    markers = [line for line in lines if line.startswith("PARTICLE_PAIRS ")]
    if markers != ["PARTICLE_PAIRS " + outcome + " OpenGLES3"]:
        raise ValueError("Unexpected particle player result: " + str(markers))
    return cases, controls
