import unittest

from observations import check_frames

class ProjectorReadbacks(unittest.TestCase):
    def test_substitution_requires_both_projectors(self):
        visible = "DECAL_PIXELS colored=1600 visibleFloor=8928 changedAfterHide=0"
        shared = "DECAL_VARIANT_PIXELS blueOriginal=288 afterHide=0 greenReplacement=1600"
        check_frames("shared-projectors", [visible, shared])
        for lost in ([visible], [visible, shared.replace("288", "0")], [visible, shared.replace("afterHide=0", "afterHide=288")]):
            with self.subTest(rows=lost), self.assertRaises(ValueError):
                check_frames("shared-projectors", lost)

    def test_late_depth_depends_on_the_active_renderer(self):
        modes = {"No feature": False, "Screen Space decals": True, "SSAO": True, "Zero intensity SSAO": False,
                 "Early full screen": True, "Late full screen": True}
        rows = [f"DEPTH_SOURCE {name} expected={ready} observed={ready} near=596 far=8620 spot=RGBA(0, 255, 0, 255)"
                for name, ready in modes.items()]
        check_frames("depth", rows)
        with self.assertRaises(ValueError):
            check_frames("compatibility-depth", rows)
        with self.assertRaises(ValueError):
            check_frames("depth", rows[:-1] + [rows[0]])

if __name__ == "__main__":
    unittest.main()
