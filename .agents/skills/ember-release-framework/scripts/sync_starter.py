"""Install a verified published Starter into the current user's Unity Hub."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import stat
import subprocess
import tarfile
import tempfile

from build_starter import NAME, git, read_json
from release_metadata import version
from test_build_starter import verify


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def require_published(repo, remote, branch, number):
    commit = git(repo, "rev-parse", "HEAD")
    refs = [f"refs/heads/{branch}", f"refs/tags/v{number}^{{}}"]
    lines = git(repo, "ls-remote", "--exit-code", "--", remote, *refs)
    actual = {ref: sha for sha, ref in (line.split() for line in lines.splitlines())}
    if actual != dict.fromkeys(refs, commit):
        raise ValueError("Remote branch and annotated tag must both point to HEAD")
    return commit


def check_path(path):
    attrs = path.lstat()
    if path.is_symlink() or getattr(attrs, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        raise ValueError(f"Refusing linked Starter path: {path}")


def installed(root):
    matches = []
    for folder in root.glob("Ember Starter *"):
        if not folder.is_dir():
            continue
        check_path(folder)
        number = folder.name.removeprefix("Ember Starter ")
        path = folder / f"{NAME}-{number}.tgz"
        if not path.exists():
            continue
        version(number)
        check_path(path)
        with tarfile.open(path, "r:gz") as archive:
            meta = json.load(archive.extractfile("package/package.json"))
        if meta.get("name") != NAME or meta.get("version") != number:
            raise ValueError(f"Unexpected package identity: {path}")
        matches.append((number, path))
    if len(matches) > 1:
        raise ValueError("Multiple managed Starter installations, kept all copies")
    return matches[0] if matches else (None, None)


def confirm_with_preview(target, confirm):
    # EmberCanvas.Offline() in RuntimeBlueprint/Editor/EmberCanvas.Paint.cs.
    preview = target.with_suffix(".png")
    original = Path(__file__).with_name("starter-preview.png")
    if preview.exists() or preview.is_symlink():
        check_path(preview)
        if digest(preview) != digest(original):
            raise FileExistsError(f"Preserving custom preview: {preview}")
        confirm(target)
        return False
    with tempfile.TemporaryDirectory(dir=target.parent) as scratch:
        pending = Path(scratch) / "preview.pending"
        shutil.copyfile(original, pending)
        pending.rename(preview)
        try:
            confirm(target)
        except BaseException:
            preview.rename(pending)
            raise
    return True


def sync(root, source, number, expected, confirm):
    version(number)
    root.mkdir(parents=True, exist_ok=True)
    check_path(root)
    previous, old = installed(root)
    folder = root / f"Ember Starter {number}"
    target = folder / f"{NAME}-{number}.tgz"
    if old:
        if version(previous) > version(number):
            raise ValueError("Refusing Starter downgrade")
        if previous == number:
            if digest(old) != expected:
                raise ValueError("Same version with different bytes, kept installed archive")
            added = confirm_with_preview(target, confirm)
            return "preview-added" if added else "unchanged", target, None
    folder.mkdir(exist_ok=True)
    check_path(folder)
    if any(folder.iterdir()):
        raise FileExistsError(f"Expected empty Starter destination: {folder}")
    backup = old.with_suffix(".tgz.bak") if old else None
    if backup and (backup.exists() or backup.is_symlink()):
        raise FileExistsError(backup)
    with tempfile.TemporaryDirectory(dir=folder) as scratch:
        pending = Path(scratch) / "starter.pending"
        shutil.copyfile(source, pending)
        if digest(pending) != expected:
            raise ValueError("Starter copy checksum mismatch")
        # Publish first so an interrupted copy cannot remove the last usable template.
        pending.rename(target)
        moved = False
        try:
            if old:
                old.rename(backup)
                moved = True
            confirm_with_preview(target, confirm)
        except BaseException:
            if moved:
                backup.rename(old)
            target.rename(pending)
            raise
    return "updated" if old else "installed", target, backup


def hub(cli, *args):
    return subprocess.check_output([cli, "templates", *args], encoding="utf-8-sig", timeout=60).strip()


def confirm_hub(cli, editor, number, target):
    result = json.loads(hub(cli, "list", "--editor", editor, "--custom", "--json"))
    entries = [item for item in result["data"] if item.get("name") == NAME]
    if not result.get("success") or len(entries) != 1:
        raise ValueError("Hub must list exactly one Ember Starter for this editor")
    item = entries[0]
    if (item.get("version") != number or item.get("unity") != editor or
            item.get("status") != "READY" or item.get("type") != "CUSTOM" or
            Path(item["tar"]) != target or not item.get("previewImage")):
        raise ValueError(f"Hub did not confirm {target}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--remote", required=True)
    parser.add_argument("--branch", required=True)
    parser.add_argument("--cli", default="unity")
    parser.add_argument("--third-party", type=Path)
    parser.add_argument("--archive", type=Path)
    args = parser.parse_args()
    repo = Path.cwd()
    number = read_json(repo, "HEAD", "Packages/com.ember/package.json")["version"]
    version(number)
    commit = require_published(repo, args.remote, args.branch, number)
    editor = read_json(repo, commit, f"Packages/com.ember/Dependencies~/release-{number}.json")["unityBaseline"]
    source = args.archive or repo / "upm-stage" / f"{NAME}-{number}.tgz"
    expected = digest(source)
    if not __debug__:
        raise RuntimeError("Archive validation requires assertions")
    verify(source, repo, args.third_party or repo.parent / "ember-thirdparty-upm")
    if git(repo, "rev-parse", "HEAD") != commit:
        raise RuntimeError("HEAD changed during verification")
    root = Path(hub(args.cli, "location"))
    if not root.is_absolute() or root == Path(root.anchor):
        raise ValueError(f"Unexpected Hub template location: {root}")
    status, target, backup = sync(root, source, number, expected,
                                  lambda path: confirm_hub(args.cli, editor, number, path))
    print(status, target, "SHA256", expected, "backup", backup)


if __name__ == "__main__":
    main()
