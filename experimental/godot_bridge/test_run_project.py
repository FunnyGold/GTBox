"""Self-check for run_project.py orchestration using fake controllers (no real process launched)."""
import json
from pathlib import Path
import tempfile
import unittest

import controller
import run_project


class DummyProc:
    def __init__(self):
        self.returncode = None
        self.pid = 4242

    def poll(self):
        return self.returncode


def make_fake(**attrs):
    class FakeController:
        instances = []
        baseline_texts = ["Hello"]
        live_applied = 1
        fail_start_stage = None
        leave_proc_on_start_failure = False
        fail_stop_stage = None
        fail_stop_report = None

        def __init__(self, game_exe, map_file=None, state_dir=None, game_args="", **kwargs):
            self.game_exe = Path(game_exe)
            self.map_file = Path(map_file) if map_file else None
            self.state_dir = Path(state_dir)
            self.state_dir.mkdir(parents=True, exist_ok=True)
            self.capture = self.state_dir / "capture.jsonl"
            self.report = self.state_dir / "injection.json"
            self.game_args = game_args
            self.stage = "baseline" if map_file is None else "live"
            self.proc = None
            self.stop_calls = 0
            type(self).instances.append(self)

        def start(self):
            if type(self).fail_start_stage == self.stage:
                if type(self).leave_proc_on_start_failure:
                    self.proc = DummyProc()  # e.g. controller.start timed out while its child is still exiting
                raise controller.BridgeError(f"fake {self.stage} start failure")
            self.proc = DummyProc()
            if self.stage == "baseline":
                rows = [json.dumps({"event": "text_captured", "text": text}, ensure_ascii=False)
                        for text in type(self).baseline_texts]
                self.capture.write_text("\n".join(rows) + ("\n" if rows else ""), encoding="utf-8")
            return {"state": "running", "bucket": "fake_bucket", "pid": 1234, "hooks_installed": True,
                    "target_alive": True, "report_ready": False}

        def stop(self, timeout_s=20.0):
            self.stop_calls += 1
            if type(self).fail_stop_stage == self.stage:
                self.proc.returncode = 1
                rep = type(self).fail_stop_report
                if rep is not None:
                    self.report.write_text(json.dumps(rep), encoding="utf-8")
                raise controller.BridgeError(f"fake {self.stage} stop failure", rep)
            self.proc.returncode = 0
            applied = type(self).live_applied if self.stage == "live" else 0
            captured = len(type(self).baseline_texts) if self.stage == "baseline" else applied
            rep = {"target_pid": 1234, "ring_produced_captured": captured, "ring_consumed_captured": captured,
                   "ring_produced_applied": applied, "ring_consumed_applied": applied, "ring_dropped_full": 0,
                   "alive_after_observe": True, "unload_worker_clean": True, "module_unloaded": True,
                   "alive_after_unload": True}
            self.report.write_text(json.dumps(rep), encoding="utf-8")
            return rep

        def health(self):
            return {"state": "failed" if self.proc is not None and self.proc.returncode else "running"}

    for k, v in attrs.items():
        setattr(FakeController, k, v)
    return FakeController


class RunProjectTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)
        self.project = self.root / "test.project.json"
        self.game = self.root / "fake.exe"
        self.game.write_bytes(b"MZ")
        self.write_project([{"Original": "Hello", "Translated": "你好"}])
        self.sleeps = []

    def tearDown(self):
        self.tmp.cleanup()

    def write_project(self, segments):
        self.project.write_text(json.dumps({"GameTitle": "fixture", "EngineId": "godot", "Revision": 1,
                                            "SourceLang": "en", "TargetLang": "zh-CN", "Segments": segments},
                                           ensure_ascii=False), encoding="utf-8")

    def run_it(self, name="run", fake=None, **kwargs):
        out = self.root / name
        fake = fake or make_fake()
        kwargs.setdefault("observe_seconds", 3.0)
        kwargs.setdefault("sleep_fn", self.sleeps.append)
        code, summary = run_project.run_pipeline(self.project, self.game, out,
                                                 controller_cls=fake, **kwargs)
        return code, summary, out, fake

    def test_success_two_stage_clean_summary_and_artifacts(self):
        fake = make_fake(baseline_texts=["Hello", "Noise"], live_applied=1)
        code, summary, out, _ = self.run_it(fake=fake)
        self.assertEqual(code, run_project.EXIT_OK)
        self.assertTrue(summary["ok"])
        self.assertEqual(summary["status"], "ok")
        self.assertEqual(self.sleeps, [3.0, 3.0])
        self.assertEqual(len(fake.instances), 2)
        base, live = fake.instances
        self.assertEqual((base.stage, base.map_file, base.stop_calls), ("baseline", None, 1))
        self.assertEqual((live.stage, live.stop_calls), ("live", 1))
        self.assertEqual(live.map_file, out / "generated.map")
        self.assertEqual(base.state_dir, out / "baseline")
        self.assertEqual(live.state_dir, out / "live")
        self.assertEqual((out / "generated.map").read_bytes(), "Hello=>你好\n".encode("utf-8"))
        self.assertTrue((out / "baseline" / "capture.jsonl").is_file())
        self.assertTrue((out / "map-report.json").is_file())
        saved = json.loads((out / "summary.json").read_text(encoding="utf-8"))
        self.assertEqual(saved, summary)
        self.assertEqual(summary["baseline"]["source"], "captured")
        self.assertTrue(summary["baseline"]["stopped_clean"])
        self.assertEqual(summary["map"]["entries"], 1)
        self.assertEqual(summary["map"]["selected"], [{"key": "Hello", "observed_captured_count": 1}])
        self.assertEqual(summary["live"]["applied"], 1)
        self.assertTrue(summary["live"]["stopped_clean"])
        self.assertEqual(summary["totals"]["applied"], 1)
        self.assertEqual(summary["errors"], [])

    def test_bad_project_rejected_before_any_launch(self):
        fake = make_fake()
        for name, payload in [("bad-json", "{not json"), ("bad-schema", '{"Segments": 3}')]:
            self.project.write_text(payload, encoding="utf-8")
            code, summary, out, _ = self.run_it(name=name, fake=fake)
            self.assertEqual(code, run_project.EXIT_INPUT)
            self.assertFalse(summary["ok"])
            self.assertEqual(summary["status"], "input_error")
            self.assertTrue(summary["errors"][0].startswith("bad project:"))
            self.assertTrue((out / "summary.json").is_file())
        self.assertEqual(fake.instances, [])
        self.assertEqual(self.sleeps, [])

    def test_excluded_only_project_exit3_without_launch(self):
        self.write_project([
            {"Original": "Old", "Translated": "旧译文", "Excluded": True},
            {"Original": "Broken", "Translated": "失败旧译", "Failed": True},
        ])
        fake = make_fake()
        code, summary, out, _ = self.run_it(name="excluded-only", fake=fake)
        self.assertEqual(code, run_project.EXIT_NO_MAP)
        self.assertFalse(summary["ok"])
        self.assertEqual(summary["status"], "no_eligible_entries")
        self.assertEqual(summary["project_info"]["eligible_unique_keys"], 0)
        self.assertEqual(fake.instances, [])
        self.assertEqual(self.sleeps, [])
        self.assertFalse((out / "generated.map").exists())

    def test_zero_observed_matches_stops_baseline_never_starts_live(self):
        fake = make_fake(baseline_texts=["ZZZ", "Not in project"])
        code, summary, out, _ = self.run_it(name="zero-observed", fake=fake)
        self.assertEqual(code, run_project.EXIT_NO_MAP)
        self.assertFalse(summary["ok"])
        self.assertEqual(summary["status"], "no_observed_matches")
        self.assertEqual(len(fake.instances), 1)
        self.assertEqual(fake.instances[0].stage, "baseline")
        self.assertEqual(fake.instances[0].stop_calls, 1)
        self.assertTrue(summary["baseline"]["stopped_clean"])
        self.assertEqual(summary["map"]["entries"], 0)
        self.assertEqual(summary["live"], {})
        self.assertEqual((out / "generated.map").read_bytes(), b"")
        self.assertFalse((out / "live").exists())
        self.assertEqual(self.sleeps, [3.0])

    def test_reused_baseline_skips_baseline_controller(self):
        baseline = self.root / "existing-baseline.jsonl"
        rows = [{"event": "text_captured", "text": "Hello"}, {"event": "text_captured", "text": "Hello"},
                {"event": "text_applied", "text": "忽略"}, {"event": "text_captured", "text": "Noise"}]
        baseline.write_text("\n".join(json.dumps(r, ensure_ascii=False) for r in rows) + "\n", encoding="utf-8")
        fake = make_fake(live_applied=2)
        code, summary, out, _ = self.run_it(name="reused", fake=fake, baseline_capture=baseline)
        self.assertEqual(code, run_project.EXIT_OK)
        self.assertEqual(len(fake.instances), 1)
        self.assertEqual(fake.instances[0].stage, "live")
        self.assertEqual(self.sleeps, [3.0])
        self.assertEqual(summary["baseline"]["source"], "reused")
        self.assertEqual(summary["baseline"]["capture"], str(baseline.resolve()))
        self.assertIsNone(summary["baseline"]["stopped_clean"])
        self.assertEqual(summary["map"]["selected"], [{"key": "Hello", "observed_captured_count": 2}])
        self.assertEqual(summary["live"]["applied"], 2)

    def test_bridge_errors_fail_closed_and_cleanup_attempted(self):
        # baseline start failure: exit1, no live launch
        fake = make_fake(fail_start_stage="baseline")
        code, summary, _, _ = self.run_it(name="base-start-fail", fake=fake)
        self.assertEqual((code, summary["status"], summary["ok"]), (1, "baseline_failed", False))
        self.assertEqual(len(fake.instances), 1)
        self.assertEqual(fake.instances[0].stop_calls, 0)
        self.assertIn("baseline BridgeError", summary["errors"][-1])
        # live start failure: baseline was clean, exit1, not success
        fake = make_fake(fail_start_stage="live")
        code, summary, _, _ = self.run_it(name="live-start-fail", fake=fake)
        self.assertEqual((code, summary["status"], summary["ok"]), (1, "live_failed", False))
        self.assertEqual([(x.stage, x.stop_calls) for x in fake.instances], [("baseline", 1), ("live", 0)])
        self.assertTrue(summary["baseline"]["stopped_clean"])
        self.assertFalse(summary["live"]["stopped_clean"])
        # live stop BridgeError (unsafe report): exit1 with report, never claimed clean/success
        unsafe = {"alive_after_observe": False, "unload_worker_clean": False, "module_unloaded": False,
                  "alive_after_unload": False, "ring_produced_applied": 1}
        fake = make_fake(fail_stop_stage="live", fail_stop_report=unsafe)
        code, summary, _, _ = self.run_it(name="live-stop-fail", fake=fake)
        self.assertEqual((code, summary["status"], summary["ok"]), (1, "live_failed", False))
        self.assertEqual(fake.instances[-1].stop_calls, 1)   # fake proc exited with error; no blind retry loop
        self.assertFalse(summary["live"]["stopped_clean"])
        self.assertEqual(summary["live"]["report"]["unload_worker_clean"], False)
        self.assertIn("live BridgeError", summary["errors"][-1])

    def test_clean_but_zero_applied_is_exit4_not_success(self):
        fake = make_fake(baseline_texts=["Hello"], live_applied=0)
        code, summary, _, _ = self.run_it(name="zero-applied", fake=fake)
        self.assertEqual(code, run_project.EXIT_NO_APPLIED)
        self.assertFalse(summary["ok"])
        self.assertEqual(summary["status"], "no_applied")
        self.assertEqual(len(fake.instances), 2)
        self.assertTrue(all(x.stop_calls == 1 for x in fake.instances))
        self.assertTrue(summary["baseline"]["stopped_clean"])
        self.assertTrue(summary["live"]["stopped_clean"])
        self.assertEqual(summary["live"]["applied"], 0)
        self.assertIn("applied==0", summary["errors"][-1])

    def test_start_failure_with_live_child_still_requests_cleanup(self):
        fake = make_fake(fail_start_stage="baseline", leave_proc_on_start_failure=True)
        code, summary, _, _ = self.run_it(name="start-fail-live-child", fake=fake)
        self.assertEqual((code, summary["status"], summary["ok"]), (1, "baseline_failed", False))
        self.assertEqual(len(fake.instances), 1)
        self.assertEqual(fake.instances[0].stop_calls, 1)   # _cleanup waited on the still-live child
        self.assertEqual(fake.instances[0].proc.returncode, 0)

    def test_output_dir_nonempty_not_overwritten_and_bad_inputs(self):
        out = self.root / "occupied"
        out.mkdir()
        (out / "summary.json").write_text("sentinel", encoding="utf-8")
        fake = make_fake()
        code, summary = run_project.run_pipeline(self.project, self.game, out, controller_cls=fake,
                                                 sleep_fn=self.sleeps.append)
        self.assertEqual(code, run_project.EXIT_INPUT)
        self.assertEqual(summary["status"], "input_error")
        self.assertEqual((out / "summary.json").read_text(encoding="utf-8"), "sentinel")
        codes = []
        for i, seconds in enumerate([0.0, -1.0, float("nan"), float("inf")]):
            code, summary = run_project.run_pipeline(self.project, self.game, self.root / f"bad-seconds-{i}",
                                                     observe_seconds=seconds, controller_cls=fake,
                                                     sleep_fn=self.sleeps.append)
            codes.append((code, summary["status"]))
        self.assertEqual(codes, [(2, "input_error")] * 4)
        missing = self.root / "absent.project.json"
        code, summary = run_project.run_pipeline(missing, self.game, self.root / "missing-project",
                                                 controller_cls=fake, sleep_fn=self.sleeps.append)
        self.assertEqual((code, summary["status"]), (2, "input_error"))
        self.assertEqual(fake.instances, [])


if __name__ == "__main__":
    unittest.main(verbosity=2)
