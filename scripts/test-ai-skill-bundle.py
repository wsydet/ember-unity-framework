"""Small CLI fixtures for the skill bundle builder; requires Git and PowerShell.

Creates only new repositories under the supplied .utmp directory, retains logs,
and never stages, commits, checks out, or changes Git settings in the real repo.
"""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import uuid


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--work-dir", type=Path)
    parser.add_argument("--shell", action="append", dest="shells")
    parser.add_argument("--text-comparison-only", action="store_true", help="Run only generation, baseline Check, and legacy Unicode/CRLF comparisons.")
    args = parser.parse_args()
    repo = Path(__file__).resolve().parent.parent
    work = (args.work_dir or repo / ".utmp" / ("skill-bundle-tests-" + uuid.uuid4().hex)).resolve()
    if not work.is_relative_to(repo / ".utmp") or work.exists():
        parser.error("Use a new directory inside this repository's .utmp directory.")
    for parent in work.parents:
        if parent == repo:
            break
        if parent.is_symlink() or (parent.exists() and getattr(parent.stat(), "st_file_attributes", 0) & 1024):
            parser.error("Fixture directory ancestors must not be links or junctions.")
    work.mkdir(parents=True)
    (work / "empty-gitconfig").write_text("", encoding="utf-8")
    env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
    env.update(GIT_CONFIG_GLOBAL=str(work / "empty-gitconfig"), GIT_CONFIG_NOSYSTEM="1", GIT_TERMINAL_PROMPT="0")
    shells = args.shells or [s for s in ("pwsh", "powershell") if shutil.which(s)]
    if not shells:
        parser.error("Install PowerShell 7 (pwsh), or Windows PowerShell 5.1.")
    results = []
    invocation = 0

    def run(cwd, command):
        return subprocess.run(command, cwd=cwd, env=env, capture_output=True, timeout=30)

    def git(cwd, *command):
        p = run(cwd, ["git", *command])
        if p.returncode:
            raise AssertionError((command, p.stdout, p.stderr))
        return p.stdout

    def configure(path, autocrlf):
        git(path, "config", "core.autocrlf", autocrlf)
        git(path, "config", "user.name", "Bundle Fixture")
        git(path, "config", "user.email", "fixture@example.invalid")

    def invoke(path, shell, label, ok=True, check=True, message=None):
        nonlocal invocation
        invocation += 1
        command = [shell, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(path / "scripts/build-ai-skill-bundle.ps1")]
        if check:
            command.append("-Check")
        p = run(path, command)
        log = f"{invocation:02d}-{shell}-{label}.txt"
        (work / log).write_bytes(p.stdout + p.stderr)
        passed = (p.returncode == 0) == ok and (not message or message.encode() in p.stdout + p.stderr)
        results.append(dict(shell=shell, case=label, exitCode=p.returncode, expectedSuccess=ok, passed=passed, log=log))
        (work / "results.json").write_text(json.dumps(results, indent=2) + "\n", encoding="utf-8")
        if not passed:
            raise AssertionError((label, p.returncode, (p.stdout + p.stderr).decode("utf-8", errors="replace")))
        print(f"PASS {shell}: {label}", flush=True)

    def output(path):
        base = path / "Packages/com.ember/AISkills~"
        return {p.relative_to(base).as_posix(): p.read_bytes() for p in base.rglob("*") if p.is_file()}

    seed = work / "source repository"
    seed.mkdir()
    git(seed, "init", "-q")
    configure(seed, "false")
    (seed / "scripts").mkdir()
    (seed / "Packages/com.ember").mkdir(parents=True)
    (seed / "Packages/com.ember/package.json").write_bytes(b'{"name":"com.ember","version":"0.0.0"}\n')
    shutil.copyfile(repo / "scripts/build-ai-skill-bundle.ps1", seed / "scripts/build-ai-skill-bundle.ps1")
    attrs = """.agents/skills/demo/*.bin -text
.agents/skills/demo/invalid.md -text
.agents/skills/demo/locked.txt -text
/Packages/com.ember/AISkills~/** -text -filter -working-tree-encoding
"""
    (seed / ".gitattributes").write_bytes(attrs.encode())
    (seed / ".gitignore").write_bytes(b"/.utmp/\n/.agents/skills/demo/linked/\n")
    source = seed / ".agents/skills"
    (source / "demo").mkdir(parents=True)
    catalog = {"schemaVersion": 1, "skills": [{"id": "demo", "displayName": "示例"}]}
    (source / "catalog.json").write_bytes((json.dumps(catalog, ensure_ascii=False) + "\n").encode())
    source_files = {
        "demo/SKILL.md": "# Sample\n中文\n".encode(),
        "demo/bom.md": b"\xef\xbb\xbfline\nnext\n",
        "demo/说明 O'Reilly.md": "# Unicode path and apostrophe\n".encode(),
        "demo/data.bin": b"\x00\xff\r\n\x80\n\r\x00",
        "demo/valid-utf8.bin": b"alpha\r\nbeta\r\n",
        "demo/invalid.md": b"\xffinvalid\r\n",
        "demo/locked.txt": b"explicit binary\r\n",
    }
    for rel, content in source_files.items():
        (source / rel).write_bytes(content)
    git(seed, "add", "--", ".agents", "scripts", "Packages/com.ember/package.json", ".gitattributes", ".gitignore")
    git(seed, "commit", "-qm", "fixture: committed skill source")
    source_commit = git(seed, "rev-parse", "HEAD").decode().strip()
    canonical = None

    for shell in shells:
        pair = []
        for autocrlf in (("false",) if args.text_comparison_only else ("false", "true")):
            clone = work / f"{shell} checkout {autocrlf}"
            git(work, "clone", "--local", "--config", f"core.autocrlf={autocrlf}", "-q", seed.as_posix(), clone.as_posix())
            configure(clone, autocrlf)
            actual_text = (clone / ".agents/skills/demo/SKILL.md").read_bytes()
            assert (b"\r\n" in actual_text) == (autocrlf == "true")
            invoke(clone, shell, f"generate-{autocrlf}", check=False)
            invoke(clone, shell, f"check-{autocrlf}")
            files = output(clone)
            manifest = json.loads(files["bundle.json"])
            assert manifest["sourceCommit"] == source_commit
            for item in manifest["files"]:
                assert hashlib.sha256(files["skills/" + item["path"]]).hexdigest() == item["sha256"]
            for rel, content in source_files.items():
                assert files["skills/" + rel] == content, rel
            if canonical is None:
                canonical = files
            assert files == canonical, "Generated bytes differ between checkout settings or PowerShell versions"
            pair.append(clone)

        if args.text_comparison_only:
            checked = pair[0]
        else:
            packaged = pair[0]
            git(packaged, "add", "--", "Packages/com.ember/AISkills~")
            git(packaged, "commit", "-qm", "fixture: package canonical bundle")
            checked = work / f"{shell} packaged CRLF checkout"
            git(work, "clone", "--local", "--config", "core.autocrlf=true", "-q", packaged.as_posix(), checked.as_posix())
            configure(checked, "true")
            assert output(checked) == canonical, "Generated output was altered on checkout"
            invoke(checked, shell, "generated-committed-then-CRLF-checkout")

        bundle = checked / "Packages/com.ember/AISkills~"
        manifest_path = bundle / "bundle.json"
        manifest_bytes = manifest_path.read_bytes()
        manifest = json.loads(manifest_bytes)

        def restore_bundle():
            for rel, data in canonical.items():
                (bundle / rel).write_bytes(data)

        def replace_manifest_hash(rel, content):
            data = json.loads(manifest_bytes)
            for item in data["files"]:
                if item["path"] == rel:
                    item["sha256"] = hashlib.sha256(content).hexdigest()
            manifest_path.write_bytes(json.dumps(data, ensure_ascii=False).encode())

        # Update raw hashes to isolate the source-equivalence check, rather than
        # succeeding only because the earlier artifact-integrity check rejects.
        unicode_cases = [
            ("bom-removed", "demo/bom.md", b"line\r\nnext\r\n"),
            ("bom-added", "demo/SKILL.md", b"\xef\xbb\xbf" + source_files["demo/SKILL.md"].replace(b"\n", b"\r\n")),
            ("soft-hyphen-added", "demo/SKILL.md", source_files["demo/SKILL.md"].replace(b"Sample", "Sam\u00adple".encode())),
        ]
        for label, rel, changed in unicode_cases:
            (bundle / "skills" / rel).write_bytes(changed)
            replace_manifest_hash(rel, changed)
            invoke(checked, shell, label, False, message="Bundle source differs")
            restore_bundle()
        legacy = json.loads(manifest_bytes)
        for rel in ("demo/bom.md", "demo/SKILL.md"):
            changed = source_files[rel].replace(b"\n", b"\r\n")
            (bundle / "skills" / rel).write_bytes(changed)
            for item in legacy["files"]:
                if item["path"] == rel:
                    item["sha256"] = hashlib.sha256(changed).hexdigest()
        manifest_path.write_bytes(json.dumps(legacy, ensure_ascii=False).encode())
        invoke(checked, shell, "CRLF-only-with-BOM-preserved")
        restore_bundle()
        if args.text_comparison_only:
            continue

        skill = checked / ".agents/skills/demo/SKILL.md"
        original_skill = skill.read_bytes()
        skill.write_bytes(original_skill + b"changed\n")
        invoke(checked, shell, "dirty-source", False, message="Commit generic skill source")
        skill.write_bytes(original_skill)
        extra_source = checked / ".agents/skills/demo/untracked.txt"
        extra_source.write_bytes(b"untracked\n")
        invoke(checked, shell, "untracked-source", False, message="Commit generic skill source")
        extra_source.unlink()

        text_bundle = bundle / "skills/demo/SKILL.md"
        text_bundle.write_bytes(text_bundle.read_bytes() + b"tamper\n")
        invoke(checked, shell, "tampered-bundle", False, message="Bundle content changed")
        restore_bundle()
        text_bundle.unlink()
        invoke(checked, shell, "missing-bundle-file", False, message="missing or extra")
        restore_bundle()
        extra_bundle = bundle / "extra.txt"
        extra_bundle.write_bytes(b"unexpected\n")
        invoke(checked, shell, "extra-bundle-file", False, message="missing or extra")
        extra_bundle.unlink()

        for rel in ("demo/valid-utf8.bin", "demo/data.bin", "demo/invalid.md", "demo/locked.txt"):
            attributes = checked / ".gitattributes"
            saved_attributes = attributes.read_bytes()
            if rel == "demo/valid-utf8.bin":
                # Exercise the non-text extension rule even without explicit -text.
                attributes.write_bytes(saved_attributes + b"\n.agents/skills/demo/valid-utf8.bin !text\n")
                assert b": unspecified" in git(checked, "check-attr", "text", "--", ".agents/skills/" + rel)
            changed = source_files[rel].replace(b"\r\n", b"\n")
            (bundle / "skills" / rel).write_bytes(changed)
            replace_manifest_hash(rel, changed)
            try:
                invoke(checked, shell, "binary-newline-" + Path(rel).name, False, message="Bundle source differs")
            finally:
                attributes.write_bytes(saved_attributes)
            restore_bundle()

        # Emulate an old builder copying CRLF text. Its manifest still protects
        # exact original bundle bytes, while the source remains committed LF.
        legacy = json.loads(manifest_bytes)
        for rel in ("catalog.json", "demo/SKILL.md", "demo/说明 O'Reilly.md"):
            target = bundle / "skills" / rel
            changed = target.read_bytes().replace(b"\n", b"\r\n")
            target.write_bytes(changed)
            for item in legacy["files"]:
                if item["path"] == rel:
                    item["sha256"] = hashlib.sha256(changed).hexdigest()
        manifest_path.write_bytes(json.dumps(legacy, ensure_ascii=False).encode())
        invoke(checked, shell, "legacy-text-CRLF")
        text_bundle.write_bytes(text_bundle.read_bytes() + b"semantic change\r\n")
        invoke(checked, shell, "legacy-tamper-raw-hash", False, message="Bundle content changed")
        restore_bundle()
        changed = source_files["demo/SKILL.md"] + b"semantic change\n"
        text_bundle.write_bytes(changed)
        replace_manifest_hash("demo/SKILL.md", changed)
        invoke(checked, shell, "text-change-even-with-updated-manifest", False, message="Bundle source differs")
        restore_bundle()

        bad = dict(manifest, sourceCommit="0" * 40)
        manifest_path.write_bytes(json.dumps(bad).encode())
        invoke(checked, shell, "nonexistent-source-commit", False)
        restore_bundle()

        if os.name == "nt":
            target = work / f"{shell} junction target"
            target.mkdir()
            for location, label in [(checked / ".agents/skills/demo/linked", "source-junction"), (bundle / "skills/linked", "bundle-junction")]:
                p = run(work, ["cmd", "/d", "/c", "mklink", "/J", str(location), str(target)])
                assert p.returncode == 0, p.stderr
                try:
                    invoke(checked, shell, label, False, message="Linked")
                finally:
                    os.rmdir(location)  # Remove only this fixture junction, never its target.
        else:
            target = work / f"{shell} link target"
            target.mkdir()
            location = checked / ".agents/skills/demo/linked"
            location.symlink_to(target, target_is_directory=True)
            try:
                invoke(checked, shell, "source-symlink", False, message="Linked")
            finally:
                location.unlink()

        skill.write_bytes(original_skill + b"committed change\n")
        git(checked, "add", "--", ".agents/skills/demo/SKILL.md")
        git(checked, "commit", "-qm", "fixture: changed skill source")
        invoke(checked, shell, "committed-source-stale-bundle", False, message="Recorded bundle source differs")
        bad_catalog = checked / ".agents/skills/catalog.json"
        bad_catalog.write_bytes(json.dumps({"schemaVersion": 1, "skills": [{"id": "../escape"}]}).encode())
        git(checked, "add", "--", ".agents/skills/catalog.json")
        git(checked, "commit", "-qm", "fixture: invalid skill path")
        invoke(checked, shell, "catalog-path-traversal", False, message="Invalid or duplicate generic skill ID")

    summary = {"passed": True, "checks": len(results), "shells": shells, "fixtureSourceCommit": source_commit, "generatedFiles": len(canonical), "mode": "text-comparison-only" if args.text_comparison_only else "full-related-regression", "crossShellBytesIdentical": True, "crossCheckoutBytesTested": not args.text_comparison_only, "fixtureDirectory": str(work)}
    (work / "summary.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(summary, indent=2), flush=True)


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        import traceback
        traceback.print_exc()
        print(f"FAIL: {error}", file=sys.stderr)
        sys.exit(1)
