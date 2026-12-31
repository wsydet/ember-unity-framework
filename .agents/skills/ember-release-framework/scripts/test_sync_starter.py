"""Exercise release-to-Hub file transitions without creating Unity projects."""
from pathlib import Path
import tarfile
import tempfile
import unittest
from unittest.mock import Mock, patch

from build_starter import NAME, put
from sync_starter import confirm_hub, digest, require_published, sync


class StarterSyncTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name) / "templates"
        self.confirm = Mock()

    def install(self, number, confirm=None, expected=None):
        source = self.root.parent / f"{number}.tgz"
        if not source.exists():
            with tarfile.open(source, "w:gz") as archive:
                put(archive, "package/package.json", {"name": NAME, "version": number})
        return sync(self.root, source, number, expected or digest(source), confirm or self.confirm)

    def test_upgrade_preserves_backup_and_rerun_only_checks(self):
        status, old, _ = self.install("0.37.7")
        self.assertEqual(status, "installed")
        original = digest(old)
        other = self.root / "other.tgz"
        other.write_bytes(b"unrelated")
        status, target, backup = self.install("0.37.8")
        self.assertEqual(status, "updated")
        self.assertEqual(digest(backup), original)
        self.assertFalse(old.exists())
        self.assertEqual(list(self.root.rglob(f"{NAME}*.tgz")), [target])
        self.assertEqual(self.install("0.37.8"), ("unchanged", target, None))
        self.confirm.assert_called_with(target)
        self.assertEqual(other.read_bytes(), b"unrelated")

    def test_failed_hub_check_restores_old_or_removes_first_install(self):
        fail = Mock(side_effect=ValueError("not listed"))
        with self.assertRaisesRegex(ValueError, "not listed"):
            self.install("1.0.0", fail)
        self.assertFalse(list(self.root.rglob("*.tgz")))
        self.assertFalse(list(self.root.rglob("*.png")))
        _, old, _ = self.install("1.0.0")
        original = digest(old)
        with self.assertRaisesRegex(ValueError, "not listed"):
            self.install("1.0.1", fail)
        self.assertEqual(list(self.root.rglob("*.tgz")), [old])
        self.assertEqual(digest(old), original)
        self.assertEqual(self.install("1.0.1")[0], "updated")

    def test_add_preview_to_existing_release_preserves_archive_and_custom_art(self):
        _, target, _ = self.install("0.37.7")
        preview = target.with_suffix(".png")
        image = preview.read_bytes()
        self.assertTrue(image.startswith(b"\x89PNG"))
        preview.unlink()
        stamp = target.stat().st_mtime_ns
        self.assertEqual(self.install("0.37.7")[0], "preview-added")
        self.assertEqual(preview.read_bytes(), image)
        self.assertEqual(target.stat().st_mtime_ns, stamp)
        preview.write_bytes(b"custom")
        with self.assertRaises(FileExistsError):
            self.install("0.37.7")
        self.assertEqual(preview.read_bytes(), b"custom")

    def test_refuse_downgrade_corruption_or_backup_collision(self):
        _, old, _ = self.install("1.0.1")
        original = digest(old)
        with self.assertRaises(ValueError):
            self.install("1.0.0")
        for number in ("1.0.1", "1.0.2"):
            with self.assertRaises(ValueError):
                self.install(number, expected="wrong")
        old.with_suffix(".tgz.bak").write_bytes(b"keep")
        with self.assertRaises(FileExistsError):
            self.install("1.0.2")
        self.assertEqual(digest(old), original)

    @patch("sync_starter.git")
    def test_requires_both_remote_refs(self, git):
        git.side_effect = ["abc", "abc refs/heads/main\ndef refs/tags/v1.0.0^{}"]
        with self.assertRaises(ValueError):
            require_published(self.root, "origin", "main", "1.0.0")

    @patch("sync_starter.hub")
    def test_reject_duplicate_entries(self, hub):
        hub.return_value = '{"success":true,"data":[{"name":"%s"},{"name":"%s"}]}' % (NAME, NAME)
        with self.assertRaises(ValueError):
            confirm_hub("unity", "6000.5.4f1", "1.0.0", self.root)


if __name__ == "__main__":
    unittest.main()
