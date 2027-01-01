"""Small negative controls. No Unity project or template files are written."""
from pathlib import Path
import runpy
import unittest
from io import StringIO
from unittest.mock import Mock

ROOT = Path(__file__).resolve().parents[1]
delivery = runpy.run_path(str(ROOT / "check-template-git-delivery.py"))
results = runpy.run_path(str(ROOT / "check-unity-results.py"))


class FrameworkQuality(unittest.TestCase):
    def test_changed_snapshot(self):
        entries = {"base/Assets/config": "a", "child/ParentSnapshot~/Assets/config": "b"}
        with self.assertRaisesRegex(ValueError, "child.*config"):
            delivery["check_parent"](entries, "child", "base")

    def test_missing_results(self):
        with self.assertRaisesRegex(ValueError, "Missing EF1 results"):
            results["check_jobs"]([])

    def test_mixed_core_builds(self):
        rows = (ROOT / "ef2-startup.tsv").read_text(encoding="utf-8").splitlines()
        mixed = []
        for row in rows:
            fields = row.split("\t")
            if fields[2] == "True":
                fields[1] = "5963b7ea-86f1-45ee-9408-f4a3ebdbe0c2"
            mixed.append("\t".join(fields))
        path = Mock()
        path.open.return_value = StringIO("\n".join(mixed))
        with self.assertRaisesRegex(ValueError, "mixed Core MVID"):
            results["measure"](path)

    def test_extra_scans(self):
        with self.assertRaisesRegex(ValueError, "Regression explicit=False scans"):
            results["compare"]({"False": (3, 2, 5)}, {"False": (4, 1, 4)})


if __name__ == "__main__":
    unittest.main()
