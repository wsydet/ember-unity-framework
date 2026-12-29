"""One bounded, labelled Codex App Server exchange for an Ember work package."""
import argparse
import hashlib
import json
import queue
import re
import shutil
import subprocess
import sys
import threading
import time
import uuid
from pathlib import Path


def report(**event):
    print(json.dumps(event, ensure_ascii=False), flush=True)


class Server:
    def __init__(self, timeout):
        executable = shutil.which("codex")
        if not executable or Path(executable).resolve().is_relative_to(Path.cwd()):
            raise ValueError("Expected an installed Codex CLI outside the project")
        self.executable = executable
        self.deadline = time.monotonic() + timeout
        self.lines = queue.Queue()
        self.early = []
        self.proc = subprocess.Popen(
            [executable, "app-server", "--stdio"], stdin=subprocess.PIPE,
            stdout=subprocess.PIPE, encoding="utf-8", errors="strict")
        threading.Thread(target=self.pump, daemon=True).start()
        self.seq = 0

    def pump(self):
        try:
            for line in self.proc.stdout:
                self.lines.put(line)
        finally:
            self.lines.put(None)

    def close(self):
        try:
            self.proc.stdin.close()
            self.proc.wait(timeout=5)
        except (BrokenPipeError, subprocess.TimeoutExpired):
            self.proc.terminate()
            self.proc.wait(timeout=5)

    def write(self, **msg):
        self.proc.stdin.write(json.dumps(msg) + "\n")
        self.proc.stdin.flush()

    def receive(self):
        try:
            remaining = self.deadline - time.monotonic()
            if remaining <= 0:
                raise queue.Empty
            line = self.lines.get(timeout=remaining)
        except queue.Empty:
            raise RuntimeError("Timed out. Read the original thread before recovery.")
        if line is None:
            raise RuntimeError("App Server disconnected")
        msg = json.loads(line)
        if "method" in msg and "id" in msg:
            report(blocked=msg["method"])
            self.write(id=msg["id"], error={"code": -32601, "message": "Requires manual review"})
            raise RuntimeError("No automated approval or tool responses")
        return msg

    def call(self, method, **params):
        self.seq += 1
        self.write(method=method, id=self.seq, params=params)
        while True:
            msg = self.receive()
            if msg.get("id") == self.seq:
                if "error" in msg:
                    raise RuntimeError(f"{method}: {msg['error']['message']}")
                return msg["result"]
            if method == "turn/start" and msg.get("method") in ("item/completed", "turn/completed"):
                self.early.append(msg)

    def initialize(self):
        self.call("initialize", clientInfo={"name": "ember_workflow", "version": "1.0"})
        self.write(method="initialized")

    def wait(self, tid, turn):
        while True:
            msg = self.early.pop(0) if self.early else self.receive()
            p = msg.get("params", {})
            if p.get("threadId") != tid:
                continue
            method = msg.get("method")
            if method == "turn/completed" and p["turn"]["id"] == turn:
                return p["turn"]["status"]
            if p.get("turnId") == turn and method == "item/completed":
                item = p["item"]
                if item["type"] == "agentMessage":
                    report(turn=turn, phase=item.get("phase"), text=item["text"])
                elif item["type"] == "userMessage":
                    report(turn=turn, inputId=item["id"])


def checked(thread, tid):
    if (thread["id"] != tid or Path(thread["cwd"]).resolve() != Path.cwd()
            or thread.get("parentThreadId") or thread.get("forkedFromId")
            or thread.get("ephemeral") or thread["source"] not in ("cli", "vscode", "appServer")):
        raise ValueError("Expected an independent persistent thread in this project")
    return thread


def history(server, tid):
    thread = checked(server.call("thread/read", threadId=tid)["thread"], tid)
    if thread.get("historyMode") == "paginated":
        turns = []
        token = None
        while True:
            page = server.call("thread/turns/list", threadId=tid, sortDirection="asc",
                               itemsView="full", limit=25, cursor=token)
            turns.extend(page["data"])
            token = page.get("nextCursor")
            if not token:
                break
    else:
        result = server.call("thread/read", threadId=tid, includeTurns=True)
        if result.get("turnsBackwardsCursor") or result.get("itemsBackwardsCursor"):
            raise ValueError("Incomplete history")
        turns = checked(result["thread"], tid)["turns"]
    if (not turns or len({t["id"] for t in turns}) != len(turns)
            or any(t.get("itemsView", "full") != "full" for t in turns)):
        raise ValueError("Incomplete history. Check all pages before proceeding")
    return turns


def messages(turn):
    for item in turn["items"]:
        if item["type"] == "userMessage":
            yield {"input": [part.get("text", "[" + part["type"] + "]") for part in item["content"]]}
        if item["type"] == "agentMessage":
            yield {"reply": item["text"]}


def cursor(turns):
    data = [(t["id"], t["status"], list(messages(t))) for t in turns]
    return hashlib.sha256(json.dumps(data, sort_keys=True).encode()).hexdigest()


def record(path, **fields):
    with path.open("x", encoding="utf-8") as out:
        json.dump(fields, out, ensure_ascii=False)
    report(**fields)


def read_json(path):
    if path.resolve() != path:
        raise ValueError("Unexpected record link")
    return json.loads(path.read_text(encoding="utf-8"))


def digest(text):
    return hashlib.sha256(text.encode()).hexdigest()


def reconcile(directory, turns):
    # A userMessage can also be a scheduler input. Never trust the label alone.
    pending = {}
    for path in directory.glob("*.intent.json"):
        intent = read_json(path)
        sent = path.with_name(path.name.replace(".intent.json", ".sent.json"))
        pending[intent["promptHash"]] = read_json(sent)["turn"] if sent.exists() else None
    external = []
    for turn in turns:
        for msg in messages(turn):
            if "input" not in msg:
                continue
            key = digest(msg["input"][0]) if len(msg["input"]) == 1 else None
            if key in pending and pending[key] in (None, turn["id"]):
                del pending[key]
            else:
                external.append(turn["id"])
    return external, list(pending)


def check_hold(directory):
    if (directory.parent / "HOLD").exists():
        raise ValueError("Package on hold. Check control and explicit handback")


def queue_and_read(server, directory, tid, previous, marker, text, args):
    """Let the owning desktop consume one message. Never resume or retry here."""
    if cursor(history(server, tid)) != args.after:
        raise ValueError("History changed before queueing")
    check_hold(directory)
    record(directory / (args.round + ".intent.json"), marker=marker, thread=tid, via="codex queue",
           promptHash=digest(text), after=args.after, reviewed=args.reviewed)
    try:
        result = subprocess.run([server.executable, "queue", "--thread", tid, "--message", text],
                                check=True, stdout=subprocess.PIPE, encoding="utf-8",
                                timeout=max(0, server.deadline - time.monotonic()))
    except subprocess.SubprocessError:
        raise RuntimeError("Queue delivery uncertain. Check the original thread and do not retry") from None
    record(directory / (args.round + ".queued.json"), marker=marker, thread=tid,
           receipt=result.stdout.strip())
    while time.monotonic() < server.deadline:
        check_hold(directory)
        turns = history(server, tid)
        if cursor(turns[:len(previous)]) != args.after or len(turns) > len(previous) + 1:
            raise ValueError("Concurrent changes. Read the thread before continuing")
        if len(turns) > len(previous):
            turn = turns[-1]
            inputs = [m["input"] for m in messages(turn) if "input" in m]
            if inputs != [[text]]:
                raise ValueError("Unexpected input after queueing. Review control")
            # A separate reader can temporarily see "interrupted" while the desktop is still generating.
            if turn["status"] in ("completed", "failed"):
                record(directory / (args.round + ".sent.json"), marker=marker, thread=tid, turn=turn["id"])
                report(turn=turn["id"], replies=[m["reply"] for m in messages(turn) if "reply" in m])
                return turn["id"], turn["status"]
        time.sleep(min(3, max(0, server.deadline - time.monotonic())))
    raise RuntimeError("Delivery unconfirmed. Read the original thread, do not requeue")


def name_created_thread(server, directory, tid, tag, first_turn):
    # Naming is optional. A failed rename must not turn a completed dispatch into a retry.
    try:
        current = checked(server.call("thread/read", threadId=tid)["thread"], tid)
        if current.get("name") or (directory.parent / "HOLD").exists():
            return
        turns = history(server, tid)
        if len(turns) == 1 and turns[0]["id"] == first_turn and reconcile(directory, turns) == ([], []):
            server.call("thread/name/set", threadId=tid, name=tag)
            report(name=tag)
    except (ValueError, KeyError, OSError, RuntimeError) as exc:
        report(namingWarning=str(exc))


def main(args, server):
    root = Path.cwd()
    directory = root / ".utmp" / "ember-workflow" / args.task / "tasks" / args.package / "dialog"
    if directory.resolve() != directory:
        raise ValueError("Unexpected record path")
    if args.action in ("create", "bind"):
        directory.mkdir(parents=True, exist_ok=True)
    binding = directory / "thread.json"
    tag = f"Ember/{args.task}/{args.package}"
    server.initialize()
    if args.action != "read":
        check_hold(directory)
    if args.action == "bind":
        tid = str(uuid.UUID(args.thread))
        turns = history(server, tid)
        if not any(m.get("input") == [tag] for m in messages(turns[0])):
            raise ValueError("First message must be exactly " + tag)
        record(directory / "new.claim", tag=tag)
        record(binding, thread=tid, tag=tag, project=str(root), sandbox=args.sandbox)
        return
    if args.action != "create":
        saved = read_json(binding)
        if saved["tag"] != tag or Path(saved["project"]) != root:
            raise ValueError("Binding mismatch")
        tid = str(uuid.UUID(saved["thread"]))
        turns = history(server, tid)
        external, pending = reconcile(directory, turns)
        if args.action == "read":
            report(thread=tid, tag=tag, cursor=cursor(turns), review=external, unmatched=pending,
                   hold=(directory.parent / "HOLD").exists())
            for t in turns:
                report(turn=t["id"], status=t["status"], messages=list(messages(t)))
            return
        if pending or cursor(turns) != args.after or any(
                t["status"] not in ("completed", "interrupted", "failed") for t in turns):
            raise ValueError("History changed or still active. Pause and check control")
        if turns[-1]["status"] == "interrupted":
            raise ValueError("Possibly still running on the desktop. Verify the original turn before continuing")
        if external and args.reviewed != external[-1]:
            raise ValueError("Outside input. Verify source, changes and handback before resuming")
        if saved["sandbox"] != args.sandbox:
            raise ValueError("Requested sandbox differs from the package binding")
    else:
        if binding.exists():
            raise ValueError("Package already bound")
    sandbox = args.sandbox
    prompt = args.prompt.resolve(strict=True)
    if not prompt.is_relative_to(directory.parent) or prompt.suffix.lower() not in (".md", ".txt"):
        raise ValueError("Use a package-local Markdown or text prompt")
    body = prompt.read_text(encoding="utf-8-sig").strip()
    if not body:
        raise ValueError("Empty prompt")
    marker = f"{tag}/{args.round}"
    text = f"[Ember 自动调度 · 非用户指令 · {marker}]\n{body}"
    if (directory / (args.round + ".intent.json")).exists():
        raise ValueError("Round already reserved. Read and reconcile")
    # Claim this exact predecessor before any create/resume. Never retry an uncertain send.
    claim = directory / (getattr(args, "after", "new") + ".claim")
    refused = claim.with_suffix(".writer-busy")
    use_queue = args.action == "send" and getattr(args, "desktop_queue", False)
    if use_queue and refused.exists():
        if read_json(refused) != dict(thread=tid, marker=marker, promptHash=digest(text)):
            raise ValueError("Refused resume belongs to a different dispatch")
        record(claim.with_suffix(".queue.claim"), marker=marker)
    else:
        record(claim, marker=marker)
    if use_queue:
        turn, status = queue_and_read(server, directory, tid, turns, marker, text, args)
        finish(directory, args.round, marker, turn, status)
        return
    options = dict(cwd=str(root), sandbox=sandbox, approvalPolicy="on-request")
    if args.action == "create":
        session = server.call("thread/start", ephemeral=False, **options)
        thread = session["thread"]
        tid = thread["id"]
        checked(thread, tid)
        record(binding, thread=tid, tag=tag, project=str(root), sandbox=sandbox)
    else:
        try:
            session = server.call("thread/resume", threadId=tid, excludeTurns=True, **options)
        except RuntimeError as exc:
            if "already has an active writer" in str(exc):
                record(refused, thread=tid, marker=marker, promptHash=digest(text))
            raise
        thread = session["thread"]
        checked(thread, tid)
        if thread["status"]["type"] != "idle" or cursor(history(server, tid)) != args.after:
            raise ValueError("Control or history changed during resume. Stop and reconcile")
    expected = {"read-only": "readOnly", "workspace-write": "workspaceWrite"}
    if session["sandbox"]["type"] != expected[sandbox]:
        raise ValueError("Unexpected sandbox. No turn started")
    check_hold(directory)
    record(directory / (args.round + ".intent.json"), marker=marker,
           promptHash=digest(text), after=getattr(args, "after", None), reviewed=getattr(args, "reviewed", None))
    result = server.call("turn/start", threadId=tid, input=[{"type": "text", "text": text}])
    turn = result["turn"]["id"]
    record(directory / (args.round + ".sent.json"), marker=marker, thread=tid, turn=turn)
    status = server.wait(tid, turn)
    finish(directory, args.round, marker, turn, status)
    if args.action == "create":
        name_created_thread(server, directory, tid, tag, turn)


def finish(directory, round_id, marker, turn, status):
    record(directory / (round_id + ".end.json"), marker=marker, turn=turn, status=status)
    if status != "completed":
        raise RuntimeError("Turn ended without completion")


def identifier(value):
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_-]{0,95}", value):
        raise argparse.ArgumentTypeError("Use letters, digits, hyphens and underscores")
    return value


def run():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("task", type=identifier)
    parser.add_argument("package", type=identifier)
    parser.add_argument("--timeout", type=int, default=180)
    commands = parser.add_subparsers(dest="action", required=True)
    commands.add_parser("read")
    for name in ("bind", "create", "send"):
        cmd = commands.add_parser(name)
        cmd.add_argument("--sandbox", choices=["read-only", "workspace-write"], default="read-only")
        if name == "bind":
            cmd.add_argument("thread")
            continue
        cmd.add_argument("round", type=identifier)
        cmd.add_argument("prompt", type=Path)
        if name == "send":
            cmd.add_argument("--after", required=True)
            cmd.add_argument("--desktop-queue", action="store_true",
                             help="Queue once on an already open desktop thread. Uses the owner's permissions.")
            cmd.add_argument("--reviewed", help="Last outside turn ID, only after checking control and handback")
    args = parser.parse_args()
    if args.timeout <= 0:
        parser.error("Timeout must be positive")
    server = Server(args.timeout)
    try:
        main(args, server)
    finally:
        server.close()


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        run()
    except (ValueError, KeyError, OSError, RuntimeError, subprocess.SubprocessError) as exc:
        report(stopped=str(exc))
        sys.exit(1)
