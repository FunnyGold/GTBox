"""Experimental two-stage orchestrator: GTBox project -> baseline capture -> map -> live apply.

Standard library only. Uses the existing controller + project_to_map; does not modify GTBox main app.
Exit codes: 0 applied>0 and clean; 1 BridgeError/runtime failure; 2 bad inputs/project;
            3 no usable map (no eligible entries or no observed matches; live stage not started);
            4 live stage clean but applied==0.
shortcut: baseline is a timed, non-interactive observation window; drive a game's menus externally
or reuse an existing baseline capture via --baseline. No service/UI automation is built here.
"""
from __future__ import annotations

import argparse
import json
import math
import os
from pathlib import Path
import sys
import time

import controller as controller_mod
import project_to_map

EXIT_OK = 0
EXIT_RUNTIME = 1
EXIT_INPUT = 2
EXIT_NO_MAP = 3
EXIT_NO_APPLIED = 4

_REPORT_KEYS = (
    "target_pid", "bucket", "requested_suspended_injection", "hooks_bootstrap_seen_before_resume",
    "primary_thread_resumed", "translation_maps_configured", "ring_produced_captured",
    "ring_consumed_captured", "ring_produced_applied", "ring_consumed_applied", "ring_dropped_full",
    "ring_unconsumed", "ring_consumer_bad_events", "ring_consumer_write_errors", "map_reload_attempts",
    "map_reload_success", "map_reload_errors", "alive_after_observe", "unload_worker_clean",
    "module_unloaded", "alive_after_unload", "terminated_by_test_harness",
)


def _write_atomic(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(path.name + ".tmp")
    tmp.write_bytes(text.encode("utf-8"))
    os.replace(tmp, path)


def _write_json(path: Path, obj: dict) -> None:
    _write_atomic(path, json.dumps(obj, ensure_ascii=False, indent=2) + "\n")


def _report_view(report: dict | None) -> dict | None:
    if not isinstance(report, dict):
        return None
    return {k: report.get(k) for k in _REPORT_KEYS if k in report}


def _cleanup(ctl, timeout_s: float = 20.0) -> None:
    """Best-effort request to stop a live injector; never pretends it succeeded."""
    proc = getattr(ctl, "proc", None)
    if proc is not None and proc.poll() is None:
        try:
            ctl.stop(timeout_s=timeout_s)
        except Exception:
            pass


def _observe(ctl, seconds: float, sleep_fn, stop_timeout: float):
    """Start controller, observe for finite seconds, then ask it to stop cleanly.

    On any exception after start, request stop once more; failures are raised as BridgeError/other.
    """
    try:
        health = ctl.start()
        sleep_fn(seconds)
        report = ctl.stop(timeout_s=stop_timeout)
        return health, report
    except BaseException:
        # Even when start() raised (e.g. ready timeout left a child still exiting), request stop once more.
        _cleanup(ctl, stop_timeout)
        raise


def _new_controller(controller_cls, game_exe: Path, map_file: Path | None, state_dir: Path, game_args: str):
    # Keep all existing controller defaults (verify_bucket, Justan auto-early, suspend others, observe loop).
    return controller_cls(game_exe=game_exe, map_file=map_file, state_dir=state_dir, game_args=game_args)


def run_pipeline(project_path, game_exe, output_dir, baseline_capture=None,
                 observe_seconds: float = 12.0, game_args: str = "",
                 controller_cls=None, sleep_fn=time.sleep, stop_timeout_s: float = 20.0):
    """Run preflight -> baseline capture (or reuse) -> map generation -> live apply.

    Returns (exit_code, summary_dict). Summary is also written atomically to output_dir/summary.json.
    """
    controller_cls = controller_cls or controller_mod.GodotBridgeController
    project_path = Path(project_path).resolve()
    game_exe = Path(game_exe).resolve()
    output_dir = Path(output_dir).resolve()
    summary: dict = {
        "schema": 1, "tool": "experimental/godot_bridge/run_project.py", "ok": False,
        "status": "input_error", "exit_code": EXIT_INPUT, "project": str(project_path),
        "game": str(game_exe), "output_dir": str(output_dir), "observe_seconds": observe_seconds,
        "baseline": {}, "map": {}, "live": {}, "errors": [],
    }

    def finish(status: str, code: int, error: str | None = None):
        summary["status"] = status
        summary["exit_code"] = code
        summary["ok"] = code == EXIT_OK
        if error:
            summary["errors"].append(error)
        try:
            _write_json(output_dir / "summary.json", summary)
        except OSError as e:
            summary["errors"].append(f"summary write failed: {e}")
        return code, summary

    if output_dir.exists():
        if not output_dir.is_dir():
            return finish("input_error", EXIT_INPUT, "output_dir exists and is not a directory")
        if any(output_dir.iterdir()):
            # Do not overwrite an existing run/evidence directory.
            summary.update(status="input_error", exit_code=EXIT_INPUT, ok=False,
                           errors=["output_dir is not empty; use a fresh run directory"])
            return EXIT_INPUT, summary
    else:
        try:
            output_dir.mkdir(parents=True)
        except OSError as e:
            return finish("input_error", EXIT_INPUT, f"cannot create output_dir: {e}")
    if not math.isfinite(observe_seconds) or observe_seconds <= 0:
        return finish("input_error", EXIT_INPUT, "observe_seconds must be > 0")
    if not project_path.is_file():
        return finish("input_error", EXIT_INPUT, f"project not found: {project_path}")
    if not game_exe.is_file():
        return finish("input_error", EXIT_INPUT, f"game_exe not found: {game_exe}")
    baseline_path = Path(baseline_capture).resolve() if baseline_capture else None
    if baseline_path is not None and not baseline_path.is_file():
        return finish("input_error", EXIT_INPUT, f"baseline capture not found: {baseline_path}")

    # Preflight reads/validates the project before launching anything; malformed JSON/schema -> exit 2.
    try:
        _, preflight = project_to_map.generate(project_path, None)
    except (OSError, ValueError, TypeError, KeyError) as e:
        return finish("input_error", EXIT_INPUT, f"bad project: {e}")
    summary["project_info"] = {"file": str(project_path), **preflight["project"],
                               "segments": preflight["project_segments"],
                               "semantic_valid_segments": preflight["semantic_valid_segments"],
                               "eligible_unique_keys": preflight["eligible_unique_keys"]}
    if preflight["eligible_unique_keys"] == 0:
        summary["baseline"] = {"source": "reused" if baseline_path else "not_started"}
        summary["map"] = {"entries": 0, "report": str(output_dir / "map-report.json")}
        return finish("no_eligible_entries", EXIT_NO_MAP,
                      "no eligible native map entries (all Excluded/Failed/invalid); live stage not started")

    # Stage 1: timed observation-only controller, or reuse an existing real baseline capture.
    if baseline_path is not None:
        capture_path = baseline_path
        summary["baseline"] = {"source": "reused", "capture": str(capture_path), "controller_started": False,
                               "stopped_clean": None}
    else:
        baseline_dir = output_dir / "baseline"
        base_view = {"source": "captured", "state_dir": str(baseline_dir), "controller_started": False,
                     "stopped_clean": False}
        summary["baseline"] = base_view
        try:
            ctl = _new_controller(controller_cls, game_exe, None, baseline_dir, game_args)
            base_view["controller_started"] = True
            health, report = _observe(ctl, observe_seconds, sleep_fn, stop_timeout_s)
            base_view["start_health"] = health
            base_view["report"] = _report_view(report)
            base_view["stopped_clean"] = True
            capture_path = Path(ctl.capture).resolve()
            base_view["capture"] = str(capture_path)
            if not capture_path.is_file():
                return finish("baseline_failed", EXIT_RUNTIME, f"baseline capture missing: {capture_path}")
            base_view["report_file"] = str(ctl.report)
        except controller_mod.BridgeError as e:
            base_view["report"] = _report_view(e.report)
            try:
                base_view["health_after_error"] = ctl.health()
            except Exception:
                pass
            return finish("baseline_failed", EXIT_RUNTIME, f"baseline BridgeError: {e}")
        except Exception as e:
            return finish("baseline_failed", EXIT_RUNTIME, f"baseline failed: {type(e).__name__}: {e}")

    # Stage 2: generate map strictly from project entries observed in baseline capture.
    map_path = output_dir / "generated.map"
    map_report_path = output_dir / "map-report.json"
    try:
        map_text, stats = project_to_map.generate(project_path, capture_path)
        _write_atomic(map_path, map_text)
        _write_json(map_report_path, stats)
    except (OSError, ValueError, TypeError, KeyError) as e:
        return finish("map_generation_failed", EXIT_RUNTIME, f"map generation failed: {type(e).__name__}: {e}")
    summary["map"] = {"path": str(map_path), "report": str(map_report_path), "entries": stats["map_entries"],
                      "eligible_unique_keys": stats["eligible_unique_keys"],
                      "selected": [{"key": x["key"], "observed_captured_count": x.get("observed_captured_count", 0)}
                                   for x in stats["selected"]],
                      "capture": stats["capture"]}
    if stats["map_entries"] < 1:
        return finish("no_observed_matches", EXIT_NO_MAP,
                      "0 observed project matches; generated empty map and did not start live stage")

    # Stage 3: only now launch a new controller instance against a fresh empty state_dir.
    live_dir = output_dir / "live"
    live_view = {"state_dir": str(live_dir), "controller_started": False, "stopped_clean": False,
                 "map_entries": stats["map_entries"]}
    summary["live"] = live_view
    try:
        live = _new_controller(controller_cls, game_exe, map_path, live_dir, game_args)
        live_view["controller_started"] = True
        health, report = _observe(live, observe_seconds, sleep_fn, stop_timeout_s)
        live_view["start_health"] = health
        live_view["report"] = _report_view(report)
        live_view["report_file"] = str(live.report)
        live_view["stopped_clean"] = True
        produced = int(report.get("ring_produced_applied") or 0)
        consumed = int(report.get("ring_consumed_applied") or 0)
        live_view["applied"] = produced
        if produced != consumed:
            return finish("applied_count_mismatch", EXIT_RUNTIME,
                          f"applied counters differ produced={produced} consumed={consumed}")
        if produced <= 0:
            return finish("no_applied", EXIT_NO_APPLIED,
                          "live stage clean but applied==0; not reported as success")
        summary["totals"] = {
            "project_segments": stats["project_segments"], "eligible_unique_keys": stats["eligible_unique_keys"],
            "map_entries": stats["map_entries"], "captured": report.get("ring_produced_captured"),
            "consumed": report.get("ring_consumed_captured"), "applied": produced,
            "dropped_full": report.get("ring_dropped_full"),
        }
        return finish("ok", EXIT_OK)
    except controller_mod.BridgeError as e:
        live_view["report"] = _report_view(e.report)
        try:
            live_view["health_after_error"] = live.health()
        except Exception:
            pass
        return finish("live_failed", EXIT_RUNTIME, f"live BridgeError: {e}")
    except Exception as e:
        return finish("live_failed", EXIT_RUNTIME, f"live failed: {type(e).__name__}: {e}")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="GTBox project -> baseline capture -> map -> live apply (experimental)")
    parser.add_argument("--project", required=True, help="GTBox TranslationProject JSON (read-only)")
    parser.add_argument("--game", required=True, help="isolated game exe copy")
    parser.add_argument("--output-dir", required=True, help="fresh directory for this run's evidence")
    parser.add_argument("--baseline", help="reuse existing real baseline capture.jsonl (skip baseline launch)")
    parser.add_argument("--observe-seconds", type=float, default=12.0, help="timed observation window per launched stage (default 12)")
    parser.add_argument("--game-args", default="", help='window args, e.g. "--windowed --resolution 1024x576"')
    args = parser.parse_args(argv)
    code, summary = run_pipeline(args.project, args.game, args.output_dir,
                                 baseline_capture=args.baseline, observe_seconds=args.observe_seconds,
                                 game_args=args.game_args)
    print(json.dumps({"ok": summary["ok"], "status": summary["status"], "exit_code": code,
                      "baseline_source": summary.get("baseline", {}).get("source"),
                      "map_entries": summary.get("map", {}).get("entries"),
                      "live_applied": summary.get("live", {}).get("applied"),
                      "live_stopped_clean": summary.get("live", {}).get("stopped_clean"),
                      "errors": summary.get("errors", [])}, ensure_ascii=True))
    return code


if __name__ == "__main__":
    raise SystemExit(main())
