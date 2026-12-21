"""Small mock self-check for controller.py (no game or native process is launched)."""
import json
from pathlib import Path
import subprocess
import tempfile
import time
import unittest
from unittest import mock

import controller


class FakePopen:
    launched = []

    def __init__(self, cmd, **kwargs):
        self.cmd = cmd
        self.returncode = None
        self.pid = 4444
        FakePopen.launched.append(cmd)
        self.receipt = Path(cmd[cmd.index("--receipt") + 1])
        self.report = Path(cmd[cmd.index("--report") + 1])
        self.control = Path(cmd[cmd.index("--control-file") + 1])
        self.receipt.write_text(
            json.dumps({"event": "worker_started", "pid": 4321}) + "\n" +
            json.dumps({"event": "hooks_installed", "bucket": "godot_4_6_0_x64", "pid": 4321}) + "\n",
            encoding="utf-8")

    def poll(self):
        if self.control.exists() and self.returncode is None:
            self.report.write_text(json.dumps({
                "target_pid": 4321, "module_unloaded": True, "alive_after_unload": True,
                "unload_worker_clean": True, "alive_after_observe": True,
                "ring_produced_captured": 12, "ring_consumed_captured": 12,
                "ring_produced_applied": 1, "ring_consumed_applied": 1, "ring_dropped_full": 0,
                "translation_maps_configured": [{"from": "Auto", "to": "自动档"}],
            }), encoding="utf-8")
            self.returncode = 0
        return self.returncode

    def wait(self, timeout=None):
        deadline = time.monotonic() + (timeout or 5)
        while self.poll() is None and time.monotonic() < deadline:
            time.sleep(0.01)
        if self.returncode is None:
            raise subprocess.TimeoutExpired(self.cmd, timeout)
        return self.returncode


class ControllerTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        root = Path(self.tmp.name)
        self.game = root / "fake.exe"
        self.map = root / "test.map"
        self.state = root / "session"
        self.game.write_bytes(b"MZ")
        self.map.write_text("Auto=>自动档\n", encoding="utf-8")
        FakePopen.launched.clear()

    def tearDown(self):
        self.tmp.cleanup()

    def _ok_verify(self):
        return mock.Mock(returncode=0, stdout="known_bucket=True\nbucket=godot_4_6_0_x64 known_bucket=True\n", stderr="")

    def test_unknown_bucket_rejected_before_launch(self):
        with mock.patch.object(controller.subprocess, "run", return_value=mock.Mock(returncode=1, stdout="known_bucket=False", stderr="")):
            ctl = controller.GodotBridgeController(self.game, self.map, self.state)
            with self.assertRaisesRegex(controller.BridgeError, "known_version_bucket_rejected"):
                ctl.start()
        self.assertEqual(FakePopen.launched, [])

    def test_missing_map_rejected(self):
        with self.assertRaisesRegex(controller.BridgeError, "map_file not found"):
            controller.GodotBridgeController(self.game, Path(self.tmp.name) / "absent.map", self.state)

    def test_start_health_stop_and_receipt(self):
        with mock.patch.object(controller.subprocess, "run", return_value=self._ok_verify()), \
             mock.patch.object(controller.subprocess, "Popen", FakePopen), \
             mock.patch.object(controller, "_pid_alive", return_value=True):
            ctl = controller.GodotBridgeController(self.game, self.map, self.state, game_args="--windowed", observe_ms=600000)
            ready = ctl.start()
            self.assertEqual(ready["state"], "running")
            self.assertEqual(ready["bucket"], "godot_4_6_0_x64")
            self.assertTrue(ready["hooks_installed"])
            self.assertEqual(ready["pid"], 4321)
            cmd = FakePopen.launched[0]
            self.assertIn("--suspended-inject", cmd)
            self.assertIn("--graceful-unload", cmd)
            self.assertIn("--map-file", cmd)
            self.assertEqual(cmd[cmd.index("--args") + 1], "--windowed")
            self.assertNotIn(self.state / "stop.control", list(self.state.iterdir()))
            report = ctl.stop(timeout_s=2)
            self.assertEqual(report["ring_consumed_applied"], 1)
            self.assertTrue((self.state / "stop.control").exists())
            self.assertEqual(ctl.health()["state"], "stopped_clean")
            self.assertIsNotNone(ctl.last_report)

    def test_skipped_hooks_reported(self):
        class SkipPopen(FakePopen):
            def __init__(self, cmd, **kwargs):
                super().__init__(cmd, **kwargs)
                self.receipt.write_text(json.dumps({"event": "hooks_skipped", "pid": 4321, "reason": "entry_bytes_mismatch"}) + "\n", encoding="utf-8")
        with mock.patch.object(controller.subprocess, "run", return_value=self._ok_verify()), \
             mock.patch.object(controller.subprocess, "Popen", SkipPopen):
            ctl = controller.GodotBridgeController(self.game, self.map, self.state, ready_timeout_s=1)
            with self.assertRaisesRegex(controller.BridgeError, "hooks_skipped"):
                ctl.start()
            self.assertTrue((self.state / "stop.control").exists())


if __name__ == "__main__":
    unittest.main(verbosity=2)
