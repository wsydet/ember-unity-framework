"""Offline regression checks. No Codex process, account, or project fixture."""
import contextlib
import io
import sys
import tempfile
import unittest
import uuid
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / ".agents/skills/ember-dev-workflow/scripts"))
import codex_dialog as dialog


class DialogTests(unittest.TestCase):
    def setUp(self):
        parent = Path.cwd() / ".utmp/ember-workflow"
        parent.mkdir(parents=True, exist_ok=True)
        tmp = tempfile.TemporaryDirectory(prefix="dialog-check-", dir=parent)
        self.addCleanup(tmp.cleanup)
        self.package = Path(tmp.name) / "tasks/P"
        self.package.mkdir(parents=True)
        prompt = self.package / "dispatch.md"
        prompt.write_text("offline fixture", encoding="utf-8")
        self.args = SimpleNamespace(action="create", task=Path(tmp.name).name, package="P",
                                    prompt=prompt, round="r1", sandbox="read-only", reviewed=None)
        self.thread = dict(id=str(uuid.uuid4()), cwd=str(Path.cwd()), source="appServer",
                           status={"type": "idle"}, historyMode="paginated")
        self.turns = []
        self.calls = []
        self.disconnect = False
        self.intervene = False
        self.busy = False
        self.executable = "codex-fixture"
        self.deadline = dialog.time.monotonic() + 15

    def initialize(self):
        pass

    def call(self, method, **params):
        self.calls.append(method)
        if method != "thread/start":
            self.assertEqual(params["threadId"], self.thread["id"])
        if method == "thread/turns/list":
            i = int(params["cursor"] or 0)
            return dict(data=self.turns[i:i+1], nextCursor=str(i+1) if i+1 < len(self.turns) else None)
        if method == "turn/start":
            self.append_input(params["input"])
            if self.disconnect:
                raise RuntimeError("lost response")
            return {"turn": self.turns[-1]}
        if method == "thread/resume" and self.busy:
            raise RuntimeError("thread/resume: thread already has an active writer")
        if method == "thread/resume" and self.intervene:
            self.append_input([])
        if method == "thread/name/set":
            self.thread["name"] = params["name"]
            return {}
        self.assertIn(method, ("thread/read", "thread/start", "thread/resume"))
        return dict(thread=self.thread, sandbox={"type": "readOnly"})

    def append_input(self, parts):
        item = dict(type="userMessage", content=parts)
        self.turns.append(dict(id=str(len(self.turns)+1), items=[item], status="completed"))

    def wait(self, tid, turn):
        return "completed"

    def invoke(self, **changes):
        with contextlib.redirect_stdout(io.StringIO()):
            dialog.main(SimpleNamespace(**{**vars(self.args), **changes}), self)

    def send(self, **changes):
        self.invoke(action="send", after=dialog.cursor(self.turns), **changes)

    def test_duplicate_creation_round_and_old_cursor(self):
        self.invoke()
        self.assertEqual(self.thread["name"], f"Ember/{self.args.task}/P")
        with self.assertRaisesRegex(ValueError, "already bound"):
            self.invoke()
        with self.assertRaisesRegex(ValueError, "already reserved"):
            self.send()
        old = dialog.cursor(self.turns)
        self.send(round="r2")
        with self.assertRaisesRegex(ValueError, "History changed"):
            self.invoke(action="send", after=old, round="r3")
        self.assertEqual(self.calls.count("thread/start"), 1)
        self.assertEqual(len(self.turns), 2)

    def test_hold_and_external_input(self):
        self.invoke()
        self.append_input([])
        with self.assertRaisesRegex(ValueError, "Outside input"):
            self.send(round="r2")
        (self.package / "HOLD").touch()
        self.invoke(action="read")
        with self.assertRaisesRegex(ValueError, "on hold"):
            self.send(round="r2", reviewed="2")
        self.assertNotIn("thread/resume", self.calls)

    def test_change_during_resume(self):
        self.invoke()
        self.intervene = True
        with self.assertRaisesRegex(ValueError, "during resume"):
            self.send(round="r2")
        self.assertEqual(self.calls.count("turn/start"), 1)

    def test_lost_receipt(self):
        self.disconnect = True
        with self.assertRaisesRegex(RuntimeError, "lost response"):
            self.invoke()
        self.assertEqual(dialog.reconcile(self.package / "dialog", self.turns), ([], []))
        with self.assertRaisesRegex(ValueError, "already reserved"):
            self.send()
        self.turns[0]["items"] = []
        with self.assertRaisesRegex(ValueError, "History changed"):
            self.send(round="r2")
        self.assertEqual(self.calls.count("turn/start"), 1)

    def test_manual_binding_and_review(self):
        tag = f"Ember/{self.args.task}/P"
        self.append_input([dict(type="text", text=tag)])
        self.invoke(action="bind", thread=self.thread["id"])
        self.send(reviewed="1")
        self.assertNotIn("thread/start", self.calls)
        self.assertNotIn("thread/name/set", self.calls)
        self.assertEqual(len(self.turns), 2)

    def test_reject_wrong_source(self):
        self.thread["source"] = "exec"
        with self.assertRaisesRegex(ValueError, "independent"):
            self.invoke()
        self.assertNotIn("turn/start", self.calls)

    def test_busy_writer_then_queue_once(self):
        self.invoke()
        self.busy = True
        with self.assertRaisesRegex(RuntimeError, "active writer"):
            self.send(round="r2")

        def consume(command, **kwargs):
            self.assertEqual(command[:-1], [self.executable, "queue", "--thread", self.thread["id"], "--message"])
            self.append_input([dict(type="text", text=command[-1])])
            self.turns[-1]["status"] = "interrupted"
            return SimpleNamespace(stdout="queued")

        def complete(delay):
            self.turns[-1]["status"] = "completed"

        with patch.object(dialog.subprocess, "run", side_effect=consume) as mock, \
                patch.object(dialog.time, "sleep", side_effect=complete):
            with self.assertRaisesRegex(ValueError, "different dispatch"):
                self.send(round="wrong", desktop_queue=True)
            self.send(round="r2", desktop_queue=True)
            with self.assertRaisesRegex(ValueError, "reserved"):
                self.send(round="r2", desktop_queue=True)
            mock.assert_called_once()
        self.assertEqual(dialog.reconcile(self.package / "dialog", self.turns), ([], []))
        self.assertEqual(self.calls.count("turn/start"), 1)

    def test_queue_receipt_is_not_delivery(self):
        self.invoke()
        with patch.object(dialog.subprocess, "run", return_value=SimpleNamespace(stdout="queued")) as mock, \
                patch.object(dialog.time, "sleep", side_effect=lambda _: setattr(self, "deadline", 0)):
            with self.assertRaisesRegex(RuntimeError, "unconfirmed"):
                self.send(round="r2", desktop_queue=True)
            with self.assertRaisesRegex(ValueError, "History changed"):
                self.send(round="r3", desktop_queue=True)
            mock.assert_called_once()
        self.assertFalse((self.package / "dialog/r2.end.json").exists())

    def test_desktop_interruption_pending(self):
        self.invoke()
        self.turns[-1]["status"] = "interrupted"
        with self.assertRaisesRegex(ValueError, "Possibly still running"):
            self.send(round="r2", desktop_queue=True)


if __name__ == "__main__":
    unittest.main()
