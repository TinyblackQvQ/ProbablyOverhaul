import contextlib
import importlib.util
import io
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.dont_write_bytecode = True

spec = importlib.util.spec_from_file_location("checks_runner", Path(__file__).with_name("run-checks.py"))
runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(runner)


class RunnerChecks(unittest.TestCase):
    def test_records_failure_and_runs_the_next_entry(self):
        entries = [
            {"id": "first", "lane": "public", "driver": "python", "path": "first"},
            {"id": "second", "lane": "public", "driver": "python", "path": "second"},
        ]
        with patch.object(runner, "load_manifest", return_value=entries),                 patch.object(runner.sys, "argv", ["run-checks", "--lane", "public"]),                 patch.object(runner.subprocess, "run", side_effect=[
                    subprocess.CompletedProcess([], 19), subprocess.CompletedProcess([], 0)
                ]) as invoked, contextlib.redirect_stdout(io.StringIO()) as output:
            self.assertEqual(runner.main(), 1)
        self.assertEqual(invoked.call_count, 2)
        self.assertIn("| first | failed | exit 19 |", output.getvalue())
        self.assertIn("| second | passed |", output.getvalue())

    def test_managed_never_reports_success_without_refs(self):
        entries = [{"id": "scenes", "lane": "managed", "driver": "validation"}]
        with patch.object(runner, "load_manifest", return_value=entries),                 patch.object(runner.sys, "argv", ["run-checks", "--lane", "managed"]),                 patch.object(runner.subprocess, "run") as invoked, contextlib.redirect_stderr(io.StringIO()) as output:
            self.assertEqual(runner.main(), 2)
        invoked.assert_not_called()
        self.assertIn("checks did not run", output.getvalue())

    def test_manual_entries_are_not_reported_as_passed(self):
        entries = [{"id": "playtest", "lane": "installed", "driver": "external", "reason": "physical device"}]
        with patch.object(runner, "load_manifest", return_value=entries),                 patch.object(runner.sys, "argv", ["run-checks", "--suite", "playtest"]),                 patch.object(runner.subprocess, "run") as invoked, contextlib.redirect_stdout(io.StringIO()) as output:
            self.assertEqual(runner.main(), 1)
        invoked.assert_not_called()
        self.assertIn("| playtest | not-run | physical device |", output.getvalue())

    def test_manifest_validates_real_module_tree(self):
        rows = runner.load_manifest()
        self.assertIn("general/scenes:opening", {entry["id"] for entry in rows})
        self.assertIn("hosts/save-library", {entry["id"] for entry in rows})

    def test_version_snapshots_cannot_become_a_permanent_gate(self):
        row = {"id": "general/temp-parity", "module": "general/temp-parity",
               "lane": "managed", "driver": "validation"}
        with patch.object(runner.json, "loads", return_value=[row]):
            with self.assertRaisesRegex(ValueError, "manual parity lane"):
                runner.load_manifest()

    def test_suite_times_out_without_masking_later_results(self):
        entries = [
            {"id": "first", "lane": "public", "driver": "python", "path": "first", "timeout": 1},
            {"id": "second", "lane": "public", "driver": "python", "path": "second"},
        ]
        with tempfile.TemporaryDirectory() as temp:
            summary = Path(temp) / "report.md"
            with patch.object(runner, "load_manifest", return_value=entries),                     patch.object(runner.sys, "argv", ["run-checks", "--lane", "public", "--summary", str(summary)]),                     patch.object(runner.subprocess, "run", side_effect=[
                        subprocess.TimeoutExpired([], 1), subprocess.CompletedProcess([], 0)
                    ]), contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(runner.main(), 1)
            self.assertIn("| first | failed | timed out |", summary.read_text(encoding="utf-8"))
            self.assertIn("| second | passed |", summary.read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
