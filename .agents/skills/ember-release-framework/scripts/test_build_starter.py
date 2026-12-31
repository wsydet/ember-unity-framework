"""Check a built archive without extracting a project or installing the template."""
import argparse
import gzip
import hashlib
import json
from pathlib import Path
import tarfile

from build_starter import DATA, GIT_FILES, LOCAL, NAME, OPENUPM, collect, git


def verify_package(stream, source):
    repo, sha, path, _ = source
    tree = git(repo, "-c", "core.quotepath=false", "ls-tree", "-rz", f"{sha}:{path}")
    expected = {}
    for row in tree.rstrip("\0").split("\0"):
        header, filename = row.split("\t", 1)
        expected["package/" + filename] = header.split()[2]
    with gzip.GzipFile(fileobj=stream) as gz, tarfile.open(fileobj=gz, mode="r|", bufsize=262144) as package:
        for member in package:
            assert member.isfile(), member.name
            digest = hashlib.sha1(f"blob {member.size}\0".encode())
            with package.extractfile(member) as content:
                for chunk in iter(lambda: content.read(262144), b""):
                    digest.update(chunk)
            assert expected.pop(member.name) == digest.hexdigest(), member.name
        while gz.read(262144):
            pass  # Check the gzip trailer too.
    assert not expected, list(expected)[:5]


def verify(file, repo, third):
    assert set(LOCAL) == {"com.ember", "com.sirenix.odin-inspector", "com.demigiant.dotween",
                          "com.neuecc.unirx", "com.borodar.rainbow-folders",
                          "com.borodar.rainbow-hierarchy", "com.flyingworm.consolepro",
                          "com.coplaydev.unity-mcp"}
    sources, registry, unity = collect(repo, third)
    deps = registry.copy()
    packages = {}
    for name in LOCAL:
        target = f"EmberPackages/{name}-{sources[name][3]}.tgz"
        deps[name] = "file:" + target
        packages[DATA + "Packages/" + target] = name
    expected = set(packages) | {"package/package.json", DATA + "Assets",
                                DATA + ".gitignore", DATA + ".gitattributes",
                                DATA + "ProjectSettings/ProjectSettings.asset",
                                DATA + "Packages/manifest.json"}
    with gzip.open(file) as gz, tarfile.open(fileobj=gz, mode="r|", bufsize=262144) as archive:
        for entry in archive:
            if entry.name.casefold() == (DATA + "ProjectSettings/ProjectVersion.txt").casefold():
                raise ValueError("Unity requires ProjectSettings/ProjectVersion.txt to be omitted")
            expected.remove(entry.name)
            if entry.name == DATA + "Assets":
                assert entry.isdir()
                continue
            assert entry.isfile()
            stream = archive.extractfile(entry)
            if entry.name in (DATA + ".gitignore", DATA + ".gitattributes"):
                assert stream.read() == GIT_FILES[entry.name.removeprefix(DATA)]
            elif entry.name in packages:
                name = packages[entry.name]
                verify_package(stream, sources[name])
                print("OK", name, sources[name][3])
            elif entry.name == "package/package.json":
                meta = json.load(stream)
                assert meta["host"] == "hub" and meta["type"] == "template"
                assert (meta["name"], meta["version"]) == (NAME, sources["com.ember"][3])
                assert meta["unity"] == unity and "unityRelease" not in meta
                assert meta["dependencies"] == registry
            elif entry.name.endswith("/manifest.json"):
                assert json.load(stream) == {"scopedRegistries": OPENUPM, "dependencies": deps}
            else:
                player = stream.read()
                assert b"activeInputHandler: 1" in player and b"productGUID" not in player
        while gz.read(262144):
            pass
    assert not expected, expected
    print("OK Hub metadata, consumer manifest, settings and committed package bytes")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run without -O to enable assertions")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("--repo", type=Path, default=Path.cwd())
    parser.add_argument("--third-party", type=Path)
    args = parser.parse_args()
    verify(args.archive, args.repo, args.third_party or args.repo.resolve().parent / "ember-thirdparty-upm")
