"""Build the internal Ember Starter Hub template from committed release inputs."""
import argparse
import gzip
import hashlib
import io
import json
from pathlib import Path
import re
import subprocess
import tarfile
import tempfile

from release_metadata import REQUIRED_EDITOR, version as parse_release_version


NAME = "com.ember.template.starter"
DATA = "package/ProjectData~/"
GIT_FILES = {
    ".gitignore": b"""# Unity-generated files and local settings
/[Ll]ibrary/
/[Tt]emp/
/[Oo]bj/
/[Ll]ogs/
/[Uu]ser[Ss]ettings/
/[Bb]uild/
/[Bb]uilds/
/[Mm]emoryCaptures/
/[Rr]ecordings/
/.utmp/
/.vs/
/.idea/
/.vscode/
/*.csproj
/*.sln
/*.slnx
/*.user
/*.unityproj
/*.pidb
/*.booproj
/*.suo
/*.apk
/*.aab
/*.unitypackage
/crashlytics-build.properties
/sysinfo.txt
/.env
/.env.*
!/.env.example
.DS_Store
Thumbs.db
*.keystore
*.jks
*.pfx
*.p12

# Local UPM dependencies are required on every checkout.
!/Packages/EmberPackages/*.tgz
""",
    ".gitattributes": b"""* text=auto
*.cs text eol=lf
*.meta text eol=lf
*.json text eol=lf
*.asmdef text eol=lf
*.unity text=auto eol=lf
*.prefab text=auto eol=lf
*.asset text=auto eol=lf
*.tgz binary
/Packages/EmberPackages/com.ember-*.tgz filter=lfs diff=lfs merge=lfs -text
""",
}
MCP = "com.coplaydev.unity-mcp"
MCP_REPO = "https://github.com/CoplayDev/unity-mcp.git"
MCP_VERSION = "10.3.0"
MCP_COMMIT = "aa5fc638d623f56178d50329d9ad8c541a57fe66"
THIRD_PARTY = ("com.sirenix.odin-inspector", "com.demigiant.dotween", "com.neuecc.unirx",
               *(name for name in REQUIRED_EDITOR if name != MCP))
LOCAL = ("com.ember", *THIRD_PARTY, MCP)
VERSION = r"\d+\.\d+\.\d+(?:-[\w.-]+)?"
OPENUPM = [{"name": "OpenUPM", "url": "https://package.openupm.com",
            "scopes": ["com.github-glitchenzo", "com.neuecc"]}]
PLAYER = b"""%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!129 &1
PlayerSettings:
  m_ObjectHideFlags: 0
  serializedVersion: 29
  activeInputHandler: 1
"""


def git(repo, *args):
    return subprocess.check_output(["git", "-C", repo, *args]).decode("utf-8-sig").strip()


def read_json(repo, tree, path):
    return json.loads(git(repo, "show", f"{tree}:{path}"))


def mcp_source(repo, url):
    if url != f"{MCP_REPO}?path=/MCPForUnity#v{MCP_VERSION}":
        raise ValueError("Unexpected Unity MCP source; review tag and pinned commit")
    # Bare object cache only. Never check out a Unity project or package mutable Library files.
    cache = repo / "upm-stage" / "unity-mcp.git"
    if not cache.exists():
        subprocess.run(["git", "init", "--bare", "--quiet", cache], check=True)
    if git(cache, "rev-parse", "--is-bare-repository") != "true":
        raise ValueError("Expected bare Unity MCP object cache")
    tag = f"refs/tags/v{MCP_VERSION}"
    if subprocess.run(["git", "-C", cache, "show-ref", "--verify", "--quiet", tag]).returncode:
        git(cache, "fetch", "--depth=1", "--no-tags", MCP_REPO, f"{tag}:{tag}")
    if git(cache, "rev-parse", "--verify", tag + "^{commit}") != MCP_COMMIT:
        raise ValueError("Unexpected Unity MCP commit")
    return cache, MCP_COMMIT, "MCPForUnity", MCP_VERSION


def collect(repo, third):
    commit = git(repo, "rev-parse", "HEAD")
    root = "Packages/com.ember"
    framework = read_json(repo, commit, root + "/package.json")
    version = framework["version"]
    parse_release_version(version)
    base = root + "/Dependencies~/"
    release = read_json(repo, commit, base + f"release-{version}.json")
    if (release["frameworkVersion"], release["frameworkTag"], release["manifest"]) != (
            version, "v" + version, f"manifest-{version}.json"):
        raise ValueError("Release declaration does not match package.json")
    manifest = read_json(repo, commit, base + release["manifest"])
    if manifest.get("scopedRegistries") != OPENUPM:
        raise ValueError("Unexpected OpenUPM configuration")
    deps = manifest["dependencies"]
    if deps["com.ember"] != f"https://github.com/wsydet/ember-unity-framework.git?path=/{root}#v{version}":
        raise ValueError("Unexpected framework source")
    sources = {"com.ember": (repo, commit, root, version)}
    for name in THIRD_PARTY:
        item, = [p for p in release["thirdPartyPackages"] if p["name"] == name]
        tag = item["tag"]
        if (not re.fullmatch(r"[\w.-]+", tag) or item["path"] != name or
                deps[name] != f"{release['thirdPartyRepository']}?path=/{name}#{tag}"):
            raise ValueError(f"Unexpected source for {name}")
        sha = git(third, "rev-parse", "--verify", f"refs/tags/{tag}^{{commit}}")
        sources[name] = (third, sha, name, item["version"])
    sources[MCP] = mcp_source(repo, deps[MCP])
    registry = {k: v for k, v in deps.items() if k.startswith("com.unity.")}
    if not registry or any(not re.fullmatch(VERSION, v) for v in registry.values()):
        raise ValueError("Expected Unity Registry versions")
    for name, (directory, sha, path, expected) in sources.items():
        package = read_json(directory, sha, path + "/package.json")
        if (package["name"], package["version"]) != (name, expected) or not re.fullmatch(VERSION, expected):
            raise ValueError(f"Unexpected package identity for {name}")
        for dep in package.get("dependencies", {}):
            if dep not in sources and dep not in registry:
                raise ValueError(f"Missing dependency {dep} for {name}")
    unity = release["unityBaseline"]
    if not re.fullmatch(r"\d+\.\d+\.\d+[abfp]\d+", unity):
        raise ValueError(unity)
    return sources, registry, unity


def add(archive, path, stream):
    entry = tarfile.TarInfo(path)
    entry.size = stream.tell()
    stream.seek(0)
    archive.addfile(entry, stream)


def put(archive, path, content):
    if isinstance(content, dict):
        content = (json.dumps(content, indent=2) + "\n").encode()
    stream = io.BytesIO(content)
    stream.seek(0, 2)
    add(archive, path, stream)


def pack(stream, repo, sha, path):
    # Rewrap a Git tree without checking out any files or embedding machine metadata.
    cmd = ["git", "-C", repo, "-c", "core.autocrlf=false", "archive", "--format=tar",
           "--prefix=package/", f"{sha}:{path}"]
    with subprocess.Popen(cmd, stdout=subprocess.PIPE) as proc, \
            tarfile.open(fileobj=proc.stdout, mode="r|", bufsize=262144) as src, \
            gzip.GzipFile(filename="", fileobj=stream, mode="wb", compresslevel=1, mtime=0) as gz, \
            tarfile.open(fileobj=gz, mode="w") as dst:
        for member in src:
            if member.isdir():
                continue
            parts = member.name.lower().split("/")
            if (not member.isfile() or parts[0] != "package" or "\\" in member.name
                    or set(parts) & {"..", ".git", ".npmrc", ".upmconfig.toml", ".env", ".git-credentials"}
                    or member.name.lower().endswith((".pfx", ".pem", ".key", ".keystore"))):
                raise ValueError(f"Unsafe entry: {member.name}")
            entry = tarfile.TarInfo(member.name)
            entry.size = member.size
            entry.mode = member.mode & 0o755
            dst.addfile(entry, src.extractfile(member))
    if proc.returncode:
        raise subprocess.CalledProcessError(proc.returncode, cmd)


def build(output, sources, registry, unity, scratch=None):
    version = sources["com.ember"][3]
    deps = registry.copy()
    with gzip.GzipFile(filename="", fileobj=output, mode="wb", compresslevel=0, mtime=0) as gz, \
            tarfile.open(fileobj=gz, mode="w") as archive:
        put(archive, "package/package.json", {
            "name": NAME, "version": version, "displayName": "Ember Starter",
            "description": "Ember Framework with Odin Inspector, DOTween and UniRx. Internal use only.",
            "type": "template", "host": "hub", "unity": unity,
            "dependencies": registry,
        })
        assets = tarfile.TarInfo(DATA + "Assets/")
        assets.type = tarfile.DIRTYPE
        assets.mode = 0o755
        archive.addfile(assets)
        for filename, content in GIT_FILES.items():
            put(archive, DATA + filename, content)
        # Unity creates ProjectVersion.txt itself and rejects templates carrying it.
        put(archive, DATA + "ProjectSettings/ProjectSettings.asset", PLAYER)
        for name in LOCAL:
            repo, sha, path, number = sources[name]
            target = f"EmberPackages/{name}-{number}.tgz"
            deps[name] = "file:" + target
            with tempfile.TemporaryFile(dir=scratch) as stream:
                pack(stream, repo, sha, path)
                add(archive, DATA + "Packages/" + target, stream)
        put(archive, DATA + "Packages/manifest.json", {"scopedRegistries": OPENUPM, "dependencies": deps})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, default=Path.cwd())
    parser.add_argument("--third-party", type=Path)
    parser.add_argument("--output-dir", type=Path)
    args = parser.parse_args()
    repo = args.repo.resolve()
    sources, registry, unity = collect(repo, args.third_party or repo.parent / "ember-thirdparty-upm")
    target = args.output_dir or repo / "upm-stage"
    target.mkdir(parents=True, exist_ok=True)
    dest = target / f"{NAME}-{sources['com.ember'][3]}.tgz"
    for name, (_, sha, _, version) in sources.items():
        print(name, version, sha, flush=True)
    with tempfile.TemporaryDirectory(dir=target) as scratch:
        candidate = Path(scratch) / dest.name
        with candidate.open("wb") as output:
            build(output, sources, registry, unity, scratch)
        with candidate.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        if dest.exists():
            with dest.open("rb") as stream:
                if hashlib.file_digest(stream, "sha256").hexdigest() != digest:
                    raise FileExistsError(f"Refusing to overwrite {dest}")
        else:
            candidate.rename(dest)
    print(dest, "SHA256", digest)


if __name__ == "__main__":
    main()
