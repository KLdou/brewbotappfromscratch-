"""Real-process monitor smoke tests; stdlib only, no live mailbox or database."""
import concurrent.futures
from datetime import datetime
import hashlib
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import threading
import time
import unittest
import uuid

REPO = Path(__file__).resolve().parents[2]
SCRIPT = REPO / "scripts" / "wait-agent-mailbox.ps1"
SHELL = shutil.which("powershell") or shutil.which("pwsh")
RUN = REPO / ".artifacts" / "agent-mailbox-tests" / uuid.uuid4().hex


def publish(path, value):
    temp = path.with_suffix("." + uuid.uuid4().hex + ".tmp")
    temp.write_text(json.dumps(value), encoding="utf-8")
    os.replace(temp, path)


class MonitorTests(unittest.TestCase):
    def setUp(self):
        self.root = RUN / self._testMethodName
        self.control = self.root / ".agent-exchange"
        self.control.mkdir(parents=True)
        self.session = {"policy_version": 2, "session_id": "session-a", "executor": "antigravity", "transport": "file"}
        self.mailbox = {
            "protocol_version": 1, "sequence": 6, "task_id": "task-a",
            "worktree": str(self.root), "state": "RUNNING", "sender": "Gemini",
            "recipient": "Gemini", "report_path": str(self.root / "report.md"), "result": None,
        }

    def result(self):
        self.mailbox.update(sequence=7, state="RESULT", recipient="Codex")
        self.mailbox["result"] = {
            "outcome": "completed", "commands_stopped": True,
            "report_path": self.mailbox["report_path"],
        }

    def run_monitor(self, expected_exit, role="Codex", change=None, timeout=1, poll_interval=1,
                    process_timeout=20):
        publish(self.control / "session.json", self.session)
        publish(self.control / "mailbox.json", self.mailbox)
        before = hashlib.sha256((self.control / "mailbox.json").read_bytes()).hexdigest()
        command = [SHELL, "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", str(SCRIPT),
                   "-Worktree", str(self.root), "-SessionId", "session-a", "-Role", role,
                   "-AfterSequence", "6"]
        if timeout is not None:
            command += ["-TimeoutSeconds", str(timeout)]
        command += ["-TaskId" if role == "Codex" else "-PreviousTaskId", "task-a"]
        if change and poll_interval is not None:
            command += ["-PollIntervalSeconds", str(poll_interval)]
        process = subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        errors = []

        def update_after_first_poll():
            try:
                deadline = time.monotonic() + 10
                while time.monotonic() < deadline:
                    if list((self.control / "watchers").glob("*.json")):
                        change()
                        return
                    if process.poll() is not None:
                        raise AssertionError("Monitor exited before first heartbeat")
                    time.sleep(0.02)
                raise AssertionError("No heartbeat before producer deadline")
            except BaseException as failure:
                errors.append(failure)

        producer = threading.Thread(target=update_after_first_poll) if change else None
        if producer:
            producer.start()
        try:
            output, stderr = process.communicate(timeout=process_timeout)
        finally:
            if process.poll() is None:
                process.kill()
                process.communicate()
            if producer:
                producer.join(timeout=12)
        self.assertFalse(errors, repr(errors))
        self.assertEqual(expected_exit, process.returncode, output + stderr)
        event = json.loads(output)
        if expected_exit == 1:
            reasons = {
                "test_gemini_rejects_reused_ready_task_id": "ReusedTaskId",
                "test_wrong_session_is_rejected": "UnexpectedSession",
                "test_wrong_transport_is_rejected": "UnexpectedSession",
                "test_unsupported_session_policy_is_rejected": "UnexpectedSession",
                "test_wrong_task_is_rejected": "UnexpectedTask",
                "test_wrong_worktree_is_rejected": "UnexpectedWorktree",
                "test_sequence_regression_is_rejected": "InvalidSequence",
                "test_regression_after_a_newer_observation_is_rejected": "InvalidSequence",
                "test_unsupported_protocol_is_rejected": "UnsupportedProtocol",
                "test_result_without_stopped_confirmation_is_rejected": "CommandsNotStopped",
                "test_wrong_result_report_path_is_rejected": "UnexpectedReportPath",
                "test_wrong_result_recipient_is_rejected": "UnexpectedResultRole",
                "test_malformed_json_fails_without_echoing_contents": "UnreadableControl",
            }
            self.assertEqual(reasons[self._testMethodName], event["reason"])
        if not change:
            self.assertEqual(before, hashlib.sha256((self.control / "mailbox.json").read_bytes()).hexdigest())
        self.assertFalse((self.control / "writer.lock").exists())
        return event

    def test_result_returns_metadata_without_prompt(self):
        self.result()
        self.mailbox["prompt"] = "DO_NOT_ECHO_PROMPT"
        self.mailbox["result"]["message"] = "DO_NOT_ECHO_MESSAGE"
        event = self.run_monitor(0)
        self.assertEqual("RESULT", event["event"])
        self.assertEqual(7, event["sequence"])
        self.assertNotIn("DO_NOT_ECHO", json.dumps(event))

    def test_delayed_result_is_detected_inside_one_process(self):
        def change():
            self.result()
            publish(self.control / "mailbox.json", self.mailbox)
        self.assertEqual("RESULT", self.run_monitor(0, change=change, timeout=5)["event"])

    def test_default_ten_second_poll_detects_delayed_event(self):
        def change():
            self.result()
            publish(self.control / "mailbox.json", self.mailbox)
        event = self.run_monitor(0, change=change, timeout=15, poll_interval=None)
        self.assertEqual("RESULT", event["event"])
        self.assertEqual(10, event["poll_interval_seconds"])
        self.assertGreaterEqual(event["elapsed_seconds"], 9)
        self.assertLess(event["elapsed_seconds"], 15)

    def test_gemini_waits_for_new_ready_task(self):
        self.mailbox.update(sequence=9, task_id="task-b", state="READY", sender="Codex", recipient="Gemini")
        self.assertEqual("READY", self.run_monitor(0, role="Gemini")["event"])

    def assert_one_hour_deadline(self):
        heartbeat = json.loads(next((self.control / "watchers").glob("*.json")).read_text(encoding="utf-8-sig"))
        duration = datetime.fromisoformat(heartbeat["deadline_at_utc"]) - datetime.fromisoformat(heartbeat["started_at_utc"])
        self.assertEqual(3600, duration.total_seconds())

    def test_codex_default_one_hour_returns_result_early(self):
        self.result()
        self.assertEqual("RESULT", self.run_monitor(0, timeout=None)["event"])
        self.assert_one_hour_deadline()

    def test_gemini_default_one_hour_returns_ready_early(self):
        self.mailbox.update(sequence=9, task_id="task-b", state="READY", sender="Codex", recipient="Gemini")
        self.assertEqual("READY", self.run_monitor(0, role="Gemini", timeout=None)["event"])
        self.assert_one_hour_deadline()

    def test_explicit_one_hour_can_be_stopped_early(self):
        event = self.run_monitor(3, change=lambda: (self.control / "STOP").touch(), timeout=3600)
        self.assertEqual("STOP", event["event"])
        self.assert_one_hour_deadline()

    def test_default_wait_survives_old_fifty_second_timeout(self):
        def change():
            time.sleep(51)
            self.result()
            publish(self.control / "mailbox.json", self.mailbox)
        event = self.run_monitor(0, change=change, timeout=None, process_timeout=75)
        self.assertEqual("RESULT", event["event"])
        self.assertGreaterEqual(event["elapsed_seconds"], 51)
        self.assert_one_hour_deadline()

    def test_gemini_rejects_reused_ready_task_id(self):
        self.mailbox.update(sequence=9, state="READY", sender="Codex", recipient="Gemini")
        self.assertEqual("ERROR", self.run_monitor(1, role="Gemini")["event"])

    def test_stale_result_does_not_match(self):
        self.result()
        self.mailbox["sequence"] = 6
        self.assertEqual("TIMEOUT", self.run_monitor(2)["event"])

    def test_timeout_heartbeat_records_default_interval_and_stops(self):
        self.assertEqual("TIMEOUT", self.run_monitor(2)["event"])
        heartbeat = json.loads(next((self.control / "watchers").glob("*.json")).read_text(encoding="utf-8-sig"))
        self.assertEqual(10, heartbeat["poll_interval_seconds"])
        self.assertFalse(heartbeat["active"])
        self.assertEqual("TIMEOUT", heartbeat["event"])
        self.assertGreater(heartbeat["pid"], 0)

    def test_wrong_session_is_rejected(self):
        self.session["session_id"] = "other-session"
        self.assertEqual("ERROR", self.run_monitor(1)["event"])

    def test_wrong_transport_is_rejected(self):
        self.session["transport"] = "manual"
        self.assertEqual("ERROR", self.run_monitor(1)["event"])

    def test_unsupported_session_policy_is_rejected(self):
        self.session["policy_version"] = 1
        self.assertEqual("ERROR", self.run_monitor(1)["event"])

    def test_regression_after_a_newer_observation_is_rejected(self):
        self.mailbox["sequence"] = 8
        def regress():
            self.result()
            publish(self.control / "mailbox.json", self.mailbox)
        self.assertEqual("ERROR", self.run_monitor(1, change=regress, timeout=5)["event"])

    def test_wrong_task_is_rejected(self):
        self.mailbox["task_id"] = "task-b"
        self.assertEqual("ERROR", self.run_monitor(1)["event"])

    def test_wrong_worktree_is_rejected(self):
        self.mailbox["worktree"] = str(self.root.parent)
        self.assertEqual("ERROR", self.run_monitor(1)["event"])

    def test_sequence_regression_is_rejected(self):
        self.mailbox["sequence"] = 5
        self.assertEqual("ERROR", self.run_monitor(1)["event"])

    def test_unsupported_protocol_is_rejected(self):
        self.mailbox["protocol_version"] = 2
        self.assertEqual("ERROR", self.run_monitor(1)["event"])

    def test_result_without_stopped_confirmation_is_rejected(self):
        self.result()
        self.mailbox["result"]["commands_stopped"] = False
        self.assertEqual("ERROR", self.run_monitor(1)["event"])

    def test_wrong_result_report_path_is_rejected(self):
        self.result()
        self.mailbox["result"]["report_path"] = str(self.root / "other.md")
        self.assertEqual("ERROR", self.run_monitor(1)["event"])

    def test_wrong_result_recipient_is_rejected(self):
        self.result()
        self.mailbox["recipient"] = "Gemini"
        self.assertEqual("ERROR", self.run_monitor(1)["event"])

    def test_incomplete_result_is_delivered_for_review(self):
        self.result()
        self.mailbox["result"]["outcome"] = "incomplete"
        self.assertEqual("incomplete", self.run_monitor(0)["outcome"])

    def test_stop_takes_priority_over_invalid_session(self):
        self.session["session_id"] = "other-session"
        (self.control / "STOP").touch()
        self.assertEqual("STOP", self.run_monitor(3)["event"])

    def test_delayed_stop_is_detected(self):
        self.assertEqual("STOP", self.run_monitor(3, change=lambda: (self.control / "STOP").touch(), timeout=5)["event"])

    def test_terminal_blocked_returns_control(self):
        self.mailbox.update(sequence=7, state="BLOCKED", recipient="User")
        self.assertEqual("BLOCKED", self.run_monitor(4)["event"])

    def test_malformed_json_fails_without_echoing_contents(self):
        def corrupt():
            (self.control / "mailbox.json").write_text("{DO_NOT_ECHO", encoding="utf-8")
        event = self.run_monitor(1, change=corrupt, timeout=5)
        self.assertEqual("ERROR", event["event"])
        self.assertNotIn("DO_NOT_ECHO", json.dumps(event))


if __name__ == "__main__":
    if not SHELL:
        raise SystemExit("PowerShell is required; no skipped/fallback proof")
    RUN.mkdir(parents=True)
    started = time.monotonic()
    names = unittest.defaultTestLoader.getTestCaseNames(MonitorTests)
    workers = os.cpu_count() or 1

    def run_case(name):
        stream = io.StringIO()
        result = unittest.TextTestRunner(stream=stream, verbosity=2).run(MonitorTests(name))
        return name, result.wasSuccessful(), stream.getvalue()

    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        results = list(pool.map(run_case, names))
    for _, _, output in results:
        print(output, end="")
    evidence = {"logical_processors": workers, "max_workers": workers, "cases": len(results),
                "passed": sum(ok for _, ok, _ in results), "elapsed_seconds": round(time.monotonic() - started, 3),
                "artifact_directory": str(RUN)}
    (RUN / "summary.json").write_text(json.dumps(evidence, indent=2), encoding="utf-8")
    print(json.dumps(evidence))
    raise SystemExit(0 if all(ok for _, ok, _ in results) else 1)
