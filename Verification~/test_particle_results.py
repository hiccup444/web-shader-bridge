import unittest
from particle_results import CAMERA_CASES, CASES, CONTROLS, SAME, STATE_KEYS, check_camera, check_results, check_states, check_windows, reference_state

class ParticleResultsTests(unittest.TestCase):
    def setUp(self):
        self.lines = [f"PARTICLE_CASE {case} different=0 visible=256 shader=Universal Render Pipeline/Particles/{case.split()[0]} pass=True" for case in sorted(CASES)]
        self.lines.extend(f"PARTICLE_CONTROL {label} changed={0 if label in SAME else 256} pass=True" for label in sorted(CONTROLS))
        self.lines.append("PARTICLE_PAIRS PASS OpenGLES3")

    def test_missing_control_cannot_be_replaced_with_a_duplicate(self):
        self.lines[-2] = self.lines[-3]
        with self.assertRaisesRegex(ValueError, "repeated particle effect"):
            check_results(self.lines, "PASS")

    def test_reported_success_requires_visible_reference_pixels(self):
        self.lines[0] = self.lines[0].replace("visible=256", "visible=0")
        with self.assertRaises(ValueError):
            check_results(self.lines, "PASS")

    def test_counts_cannot_exceed_the_render_target(self):
        self.lines[0] = self.lines[0].replace("visible=256", "visible=12545")
        with self.assertRaises(ValueError):
            check_results(self.lines, "PASS")

    def test_control_checks_pixel_difference(self):
        index = next(i for i, line in enumerate(self.lines) if line.startswith("PARTICLE_CONTROL emission "))
        self.lines[index] = self.lines[index].replace("changed=256", "changed=0")
        with self.assertRaises(ValueError):
            check_results(self.lines, "PASS")

    def test_valid_results_and_all_material_state_rows(self):
        self.assertEqual(len(check_results(self.lines, "PASS")[0]), 22)
        rows = []
        for case in CASES:
            for prop in STATE_KEYS | ({"_Smoothness"} if case.startswith("Lit ") else set()):
                value = "False" if prop.isupper() else "(0.00, 0.00)" if prop.startswith("uv") else "0"
                value = reference_state(case).get(prop, value)
                rows.append(dict(case=case, property=prop, expected=value, converted=value))
        self.assertEqual(check_states(rows), [])
        with self.assertRaisesRegex(ValueError, "Invalid particle state value"):
            check_states([dict(r, expected="", converted="") for r in rows])
        with self.assertRaisesRegex(ValueError, "Incorrect native particle blend"):
            check_states([dict(r, expected="0", converted="0") if r["case"] == "Unlit Subtractive" and r["property"] == "_BlendOp" else r for r in rows])
        rows[-1] = rows[0]
        with self.assertRaisesRegex(ValueError, "repeated particle material property"):
            check_states(rows)

    def test_camera_rejects_silent_missing_depth(self):
        rows = [dict(case=case, texture=texture, expected="False", blocking="False", setting="") for case, (texture, _) in CAMERA_CASES.items()]
        with self.assertRaisesRegex(ValueError, "camera dependency"):
            check_camera(rows)

    def test_desktop_uses_source_shaders_and_one_result(self):
        rows = ["PARTICLE_ORIGINAL " + case + " shader=Particles/Standard " +
                ("Surface" if case.startswith("Lit ") else "Unlit") + " pass=True" for case in CASES]
        rows.append("PARTICLE_ORIGINALS PASS Direct3D11")
        self.assertEqual(len(check_windows(rows)), 22)
        with self.assertRaisesRegex(ValueError, "player result"):
            check_windows(rows + ["PARTICLE_ORIGINALS FAIL Direct3D11"])
        rows[0] = rows[0].replace("Particles/Standard", "URP/Particles")
        with self.assertRaisesRegex(ValueError, "material"):
            check_windows(rows)

if __name__ == "__main__":
    unittest.main()
