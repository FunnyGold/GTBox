"""Minimal experimental host controller for the GTBox Godot native bridge.

Wraps the existing self-built injector/DLL; does not modify or get imported by GTBox main app.
See README.md in this directory for the small API. Standard library only (Windows).
"""
from __future__ import annotations

import ctypes
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
INJECTOR = HERE / "out" / "gtbox_inject64.exe"
DLL = HERE / "out" / "gtbox_godot_bridge.dll"
VERIFY = REPO / "tools" / "compat-godot-native" / "verify_bucket.py"


class BridgeError(RuntimeError):
    def __init__(self, message: str, report: dict | None = None):
        super().__init__(message)
        self.report = report


def _read_jsonl(path: Path) -> list[dict]:
    if not path.exists():
        return []
    rows = []
    # Injector/consumer share-read the log while appending; a torn last line is ignored until next poll.
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        try:
            rows.append(json.loads(line))
        except json.JSONDecodeError:
            pass
    return rows


def _read_json(path: Path) -> dict | None:
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError):
        return None


def _pid_alive(pid: int) -> bool | None:
    if os.name != "nt":
        return None
    import ctypes.wintypes as wt
    PROCESS_QUERY_LIMITED_INFORMATION = 0x1000
    k32 = ctypes.WinDLL("kernel32", use_last_error=True)
    k32.OpenProcess.argtypes = [wt.DWORD, wt.BOOL, wt.DWORD]
    k32.OpenProcess.restype = wt.HANDLE
    k32.GetExitCodeProcess.argtypes = [wt.HANDLE, ctypes.POINTER(wt.DWORD)]
    k32.GetExitCodeProcess.restype = wt.BOOL
    k32.CloseHandle.argtypes = [wt.HANDLE]
    h = k32.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, False, pid)
    if not h:
        return False if ctypes.get_last_error() in (0, 87) else None
    try:
        code = wt.DWORD()
        if not k32.GetExitCodeProcess(h, ctypes.byref(code)):
            return None
        return code.value == 259  # STILL_ACTIVE
    finally:
        k32.CloseHandle(h)


class GodotBridgeController:
    """One bridge session: validate bucket -> inject -> health -> stop/unload.

    shortcut: Windows only and fixed three exact release buckets; productization needs
    signed host binaries + Godot-main-thread install/uninstall instead of suspend/suspend-all.
    """

    def __init__(self, game_exe: str | os.PathLike, map_file: str | os.PathLike | None = None,
                 state_dir: str | os.PathLike | None = None, game_args: str = "",
                 observe_ms: int = 3_600_000, ready_timeout_s: float = 20.0):
        self.game_exe = Path(game_exe).resolve()
        if not self.game_exe.is_file():
            raise BridgeError(f"game_exe not found: {self.game_exe}")
        self.map_file = Path(map_file).resolve() if map_file else None
        if self.map_file is not None and not self.map_file.is_file():
            raise BridgeError(f"map_file not found: {self.map_file}")
        if not INJECTOR.is_file() or not DLL.is_file():
            raise BridgeError("injector/DLL missing; run experimental/godot_bridge/build.ps1 first")
        self.state_dir = Path(state_dir).resolve() if state_dir else Path(tempfile.mkdtemp(prefix="gtbox-godot-bridge-"))
        self.state_dir.mkdir(parents=True, exist_ok=True)
        self.receipt = self.state_dir / "receipt.jsonl"
        self.capture = self.state_dir / "capture.jsonl"
        self.report = self.state_dir / "injection.json"
        self.control = self.state_dir / "stop.control"
        self.out_log = self.state_dir / "injector.out.log"
        self.err_log = self.state_dir / "injector.err.log"
        for p in (self.receipt, self.capture, self.report, self.control):
            if p.exists():
                raise BridgeError(f"state_dir already contains {p.name}; use a fresh directory")
        self.game_args = game_args
        self.observe_ms = int(observe_ms)
        self.ready_timeout_s = ready_timeout_s
        self.bucket: str | None = None
        self.proc: subprocess.Popen | None = None
        self._logs = []
        self.last_report: dict | None = None

    def _verify_bucket(self) -> str:
        # Reuse the single existing bucket verifier instead of duplicating hashes/RVAs here.
        result = subprocess.run([sys.executable, str(VERIFY), str(self.game_exe)],
                                capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=60)
        for line in result.stdout.splitlines():
            if line.startswith("bucket="):
                found = line.split()[0].split("=", 1)[1]
                if result.returncode == 0:
                    return found
        raise BridgeError("known_version_bucket_rejected: " + (result.stdout + result.stderr).strip()[-500:])

    def start(self) -> dict:
        if self.proc is not None:
            raise BridgeError("controller already started")
        self.bucket = self._verify_bucket()
        # JustanNPC starts loader work on its primary thread before reaching CreateRemoteThread's LoadLibraryW;
        # suspended injection times out with the remote thread STILL_ACTIVE, so this bucket uses running early injection.
        inject_flag = "--early-inject" if self.bucket == "godot_4_7_0_justan_x64" else "--suspended-inject"
        cmd = [str(INJECTOR), "--exe", str(self.game_exe), "--dll", str(DLL),
               "--receipt", str(self.receipt), "--capture", str(self.capture), "--report", str(self.report),
               "--observe-ms", str(self.observe_ms), inject_flag, "--graceful-unload",
               "--control-file", str(self.control)]
        if self.map_file is not None:
            cmd += ["--map-file", str(self.map_file)]
        if self.game_args:
            cmd += ["--args", self.game_args]
        # Keep stdout/stderr as files for receipt triage; never inherit terminal console.
        self._logs = [open(self.out_log, "wb"), open(self.err_log, "wb")]
        self.proc = subprocess.Popen(cmd, stdout=self._logs[0], stderr=self._logs[1], stdin=subprocess.DEVNULL)
        deadline = time.monotonic() + self.ready_timeout_s
        while True:
            events = _read_jsonl(self.receipt)
            installed = next((e for e in events if e.get("event") == "hooks_installed"), None)
            skipped = next((e for e in events if e.get("event") == "hooks_skipped"), None)
            if installed and installed.get("bucket") == self.bucket:
                return self.health()
            if skipped:
                self._signal_stop()
                try:
                    self.proc.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    pass
                self._close_logs()
                raise BridgeError("hooks_skipped: " + json.dumps(skipped, ensure_ascii=False))
            if self.proc.poll() is not None:
                self._close_logs()
                raise BridgeError(f"injector exited before ready (rc={self.proc.returncode}): {self._log_tail()}")
            if time.monotonic() >= deadline:
                self._signal_stop()
                try:
                    self.proc.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    pass
                self._close_logs()
                raise BridgeError(f"bridge not ready within {self.ready_timeout_s}s: {self._log_tail()}")
            time.sleep(0.05)

    def _signal_stop(self) -> None:
        self.control.write_text("stop\n", encoding="utf-8")

    def _log_tail(self) -> str:
        try:
            return self.err_log.read_text(encoding="utf-8", errors="replace")[-500:]
        except OSError:
            return ""

    def _close_logs(self) -> None:
        for f in self._logs:
            try:
                f.close()
            except OSError:
                pass
        self._logs = []

    def health(self) -> dict:
        """Snapshot; does not block on the game or modify anything."""
        events = _read_jsonl(self.receipt)
        installed = next((e for e in reversed(events) if e.get("event") == "hooks_installed"), None)
        skipped = next((e for e in reversed(events) if e.get("event") == "hooks_skipped"), None)
        pid = installed.get("pid") if installed else (events[0].get("pid") if events else None)
        rc = self.proc.poll() if self.proc else None
        report = _read_json(self.report)
        # A killed injector cannot write a report; still probe the target so callers see the orphan risk.
        target_alive = _pid_alive(pid) if pid and (rc is None or report is None) else None
        if self.proc is None:
            state = "not_started"
        elif rc is None:
            state = "running" if installed and target_alive is not False else ("degraded" if skipped or target_alive is False else "starting")
        elif rc == 0 and report and report.get("module_unloaded") and report.get("alive_after_unload"):
            state = "stopped_clean"
        elif report and report.get("terminated_by_test_harness"):
            state = "stopped_clean"
        else:
            state = "failed"
        return {"state": state, "bucket": installed.get("bucket") if installed else None,
                "pid": pid, "hooks_installed": bool(installed), "skipped_reason": skipped.get("reason") if skipped else None,
                "injector_exit_code": rc, "target_alive": target_alive,
                "report_ready": report is not None, "state_dir": str(self.state_dir)}

    def stop(self, timeout_s: float = 20.0) -> dict:
        """Request early end of observation; injector restores hooks, FreeLibrary and writes report."""
        if self.proc is None:
            raise BridgeError("not started")
        if self.proc.poll() is None:
            self._signal_stop()
            try:
                self.proc.wait(timeout=timeout_s)
            except subprocess.TimeoutExpired:
                raise BridgeError(f"safe stop timed out after {timeout_s}s; injector pid={self.proc.pid} left intact")
        self._close_logs()
        report = _read_json(self.report)
        if report is None:
            raise BridgeError(f"injector exited rc={self.proc.returncode} without report: {self._log_tail()}")
        self.last_report = report
        healthy = (self.proc.returncode == 0 and report.get("module_unloaded") is True
                   and report.get("alive_after_unload") is True and report.get("unload_worker_clean") is True)
        if not healthy:
            raise BridgeError("injector reported failed or unsafe unload", report)
        return report

    def run(self, duration_s: float) -> dict:
        """Convenience for CLI/self-test: start, observe for duration_s, safely stop."""
        self.start()
        try:
            time.sleep(duration_s)
        finally:
            report = self.stop()
        return report

    def __enter__(self):
        self.start()
        return self

    def __exit__(self, exc_type, exc, tb):
        if self.proc is not None and self.proc.poll() is None:
            self.stop()
        return False


def _main(argv: list[str] | None = None) -> int:
    import argparse
    parser = argparse.ArgumentParser(description="GTBox Godot native bridge experimental host controller")
    parser.add_argument("--game", required=True, help="isolated game exe copy")
    parser.add_argument("--map-file", help="UTF-8 mapping file (from=>to per line; hot-reloaded while running)")
    parser.add_argument("--state-dir", help="fresh session directory for receipts/capture/report/logs")
    parser.add_argument("--game-args", default="", help='window arguments, e.g. "--windowed --resolution 1024x576"')
    parser.add_argument("--run-ms", type=int, default=10000, help="observe milliseconds then safe stop")
    args = parser.parse_args(argv)
    try:
        ctl = GodotBridgeController(args.game, args.map_file, args.state_dir, args.game_args)
        print("state_dir:", ctl.state_dir)
        print("starting:", json.dumps(ctl.start(), ensure_ascii=True))
        time.sleep(max(0, args.run_ms) / 1000.0)
        report = ctl.stop()
        summary = {k: report.get(k) for k in ("target_pid", "module_base", "translation_maps_configured",
                    "ring_produced_captured", "ring_consumed_captured", "ring_produced_applied", "ring_consumed_applied",
                    "ring_dropped_full", "map_reload_attempts", "map_reload_success", "alive_after_observe",
                    "unload_worker_clean", "module_unloaded", "alive_after_unload")}
        print("report:", ctl.report)
        print("result:", json.dumps(summary, ensure_ascii=True))
        return 0
    except BridgeError as e:
        print("bridge error:", e, file=sys.stderr)
        if e.report is not None:
            print("report:", json.dumps(e.report, ensure_ascii=True), file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(_main())
