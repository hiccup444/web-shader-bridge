import unittest
from particle_results import CASES, CONTROLS, SAME, STATE_KEYS, check_results, check_states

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

    def test_control_checks_pixel_difference(self):
        index = next(i for i, line in enumerate(self.lines) if line.startswith("PARTICLE_CONTROL emission "))
        self.lines[index] = self.lines[index].replace("changed=256", "changed=0")
        with self.assertRaises(ValueError):
            check_results(self.lines, "PASS")

    def test_valid_results_and_all_material_state_rows(self):
        self.assertEqual(len(check_results(self.lines, "PASS")[0]), 22)
        rows = [dict(case=case, property=prop, expected="1", converted="1") for case in CASES
                for prop in STATE_KEYS | ({"_Smoothness"} if case.startswith("Lit ") else set())]
        self.assertEqual(check_states(rows), [])
        rows[-1] = rows[0]
        with self.assertRaisesRegex(ValueError, "repeated particle material property"):
            check_states(rows)

if __name__ == "__main__":
    unittest.main()
