import sys,time,json,os
from pathlib import Path
repo=Path(r"E:\Downloads\DeepSeek\GTBox"); sys.path.insert(0,str(repo/"experimental"/"godot_bridge"))
import controller
from controller import GodotBridgeController,BridgeError
ext=Path(r"E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native"); ev=ext/"evidence"/"m13"; state=ext/"evidence"/"m13-hot-churn"
base=[l.split("=>",1) for l in (ev/"mobhent-full64.map").read_text(encoding="utf-8").splitlines() if l]
assert len(base)==64
live=state/"live.map"
def variant(seq):
    prefix=f"[R{seq:05d}] "
    return "".join(k+">=>"[:0]+"=>"+prefix+t+"\n" for k,t in base)
# Write literal key=>target (the expression above keeps exactly one arrow).
def write_variant(seq):
    prefix=f"[R{seq:05d}] "
    txt="".join(k+"=>"+prefix+t+"\n" for k,t in base)
    tmp=state/"live.map.tmp"; tmp.write_bytes(txt.encode("utf-8")); os.replace(tmp,live)
write_variant(0)
ctl=GodotBridgeController(ext/"m4-mobhent"/"Mobhent.exe",live,state/"session",game_args="--windowed --resolution 1024x576",ready_timeout_s=60)
try:
 h=ctl.start(); (state/"ready.json").write_text(json.dumps({"ready":True,"health":h}),encoding="utf-8"); print("ready",h,flush=True)
 start=time.monotonic(); seq=0; target_seconds=420.0
 while time.monotonic()-start < target_seconds:
  seq+=1; write_variant(seq)
  if seq%100==0:
   print("writes",seq,"elapsed",round(time.monotonic()-start,1),flush=True)
  time.sleep(0.20)
 print("writes done",seq,"elapsed",round(time.monotonic()-start,1),flush=True)
 rep=ctl.stop(timeout_s=20); health=ctl.health()
 receipt=state/"session"/"receipt.jsonl"; hs=None
 if receipt.exists():
  for l in receipt.read_text(encoding="utf-8",errors="replace").splitlines():
   try:
    r=json.loads(l)
    if r.get("event")=="hook_stats": hs=r
   except: pass
 result={"ok":True,"duration_s":round(time.monotonic()-start,1),"map_writes":seq,"map_entries":64,"report":rep,"health":health,"hook_stats":hs,"receipt_exists":receipt.exists()}
 (state/"result.json").write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding="utf-8")
 print("RESULT",json.dumps({k:result[k] for k in ["ok","duration_s","map_writes","map_entries"]},ensure_ascii=False),flush=True)
 print("REPORT",json.dumps({k:rep.get(k) for k in ["target_pid","shm_layout_version","ring_produced_captured","ring_consumed_captured","ring_produced_applied","ring_consumed_applied","ring_dropped_full","ring_unconsumed","ring_consumer_bad_events","ring_consumer_write_errors","map_reload_attempts","map_reload_success","map_reload_errors","map_generation","hook_path_avg_us","hook_path_max_us","alive_after_observe","unload_worker_clean","module_unloaded","alive_after_unload"]}),flush=True)
 print("HOOK",json.dumps({k:hs.get(k) for k in ["capture_events","produced_applied","pinned_allocations","pinned_reuses","pinned_release_decremented","pinned_release_zero_freed","pinned_release_left_to_engine","retired_total","retired_overflow","map_snapshot_retries"]} if hs else None),flush=True)
except Exception as e:
 (state/"error.json").write_text(json.dumps({"error":repr(e),"report":getattr(e,"report",None)},ensure_ascii=False,indent=2),encoding="utf-8"); print("ERROR",repr(e),flush=True); sys.exit(1)
