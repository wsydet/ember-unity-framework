#!/usr/bin/env python3
"""Check logical template directories in a release commit or candidate Git tree."""
import argparse
import json
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[1]
PREFIX = "Packages/com.ember/Templates~/"


def git(*args, data=None):
    return subprocess.check_output(["git", *args], cwd=ROOT, input=data)


def inventory(revision):
    commit = git("rev-parse", "--verify", "--end-of-options", revision + "^{tree}").strip().decode()
    index = {}
    for entry in git("ls-tree", "-rz", commit, "--", PREFIX).split(b"\0"):
        if not entry:
            continue
        header, path = entry.split(b"\t", 1)
        mode, kind, oid = header.split()
        if kind != b"blob" or mode == b"120000":
            raise ValueError(f"Unexpected Git entry: {path}")
        index[path.decode()[len(PREFIX):]] = oid
    # The release tree, not files created by Unity in the developer's checkout.
    ids = sorted({oid for path, oid in index.items()
                  if path.endswith(".meta") or path.count("/") == 1 and path.endswith(".json")})
    if not ids:
        raise ValueError(f"No templates in {commit}")
    data = git("cat-file", "--batch", data=b"\n".join(ids) + b"\n")
    blobs = {}
    pos = 0
    for oid in ids:
        end = data.index(b"\n", pos)
        actual, kind, size = data[pos:end].split()
        if actual != oid or kind != b"blob":
            raise ValueError(f"Invalid Git object: {oid}")
        pos = end + 1 + int(size)
        blobs[oid] = data[end + 1:pos]
        pos += 1
    return index, blobs


def check(index, blobs, prefix, seal):
    files = {path[len(prefix):]: oid for path, oid in index.items() if path.startswith(prefix)}
    physical = {path[:match.start()] for path in files for match in re.finditer("/", path)}
    folders = {path[:-5] for path, oid in files.items() if path.endswith(".meta")
               and re.search(r"^folderAsset:[^\S\n]*yes[^\S\n]*$", blobs[oid].decode("utf-8-sig"), re.M)}
    if folders.intersection(files):
        raise ValueError(f"{prefix} directory metadata targets a file")
    for label, actual, expected in (
            ("files", set(files), [entry["path"] for entry in seal["files"]]),
            ("directories", physical | folders, seal["directories"])):
        if len(actual) != len(expected) or actual != set(expected):
            raise ValueError(f"{prefix} {label} mismatch: {sorted(actual ^ set(expected))[:10]}")
    missing = len(folders - physical)
    print(f"{prefix} {len(files)} files, {missing} virtual folders")
    return missing


def check_parent(index, name, parent_id):
    prefix = f"{name}/ParentSnapshot~/Assets/"
    for path, oid in index.items():
        if not path.startswith(prefix):
            continue
        relative = path[len(prefix):]
        if index.get(f"{parent_id}/Assets/{relative}") != oid:
            raise ValueError(f"{name} parent snapshot differs from {parent_id}: {relative}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("revision", nargs="?", default="HEAD")
    index, blobs = inventory(parser.parse_args().revision)

    def metadata(path):
        return json.loads(blobs[index[path]].decode("utf-8-sig"))

    total = 0
    names = sorted({path.split("/")[0] for path in index if "/" in path})
    for name in names:
        info = metadata(name + "/template.json")
        seal = metadata(name + "/seal-manifest.json")
        if (seal["templateId"], seal["templateVersion"], seal["treeHash"]) != (
                name, info["version"], info["versionedContentHash"]):
            raise ValueError(f"{name} seal identity mismatch")
        if info["id"] != name or info["contentHash"] != seal["treeHash"]:
            raise ValueError(f"{name} unsealed template or wrong ID")
        total += check(index, blobs, name + "/Assets/", seal)
        if info.get("parentId"):
            parent = metadata(info["parentId"] + "/seal-manifest.json")
            if (parent["templateVersion"], parent["treeHash"]) != (
                    info["parentVersion"], info["parentContentHash"]):
                raise ValueError(f"{name} parent snapshot does not reference the released parent")
            total += check(index, blobs, name + "/ParentSnapshot~/Assets/", parent)
            check_parent(index, name, info["parentId"])
    print(f"PASS: {len(names)} templates, {total} virtual folders including parent snapshots")


if __name__ == "__main__":
    main()
