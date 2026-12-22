import sys,time,json,os
from pathlib import Path
repo=Path(r"E:\Downloads\DeepSeek\GTBox"); sys.path.insert(0,str(repo/"experimental"/"godot_bridge"))
import controller
from controller import GodotBridgeController,BridgeError
ext=Path(r"E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native"); state=ext/"evidence"/"m13-malformed-hot"; state.mkdir(parents=True,exist_ok=True)
live=state/"live.map"
old="08:00=>[OLD] 08:00 上午\nMonday, 1 September · morning=>[OLD] 9月1日 星期一 上午\nSYSTEM=>[OLD] 系统\n"
new="08:00=>[NEW] 08:00 上午\nMonday, 1 September · morning=>[NEW] 9月1日 星期一 上午\nSYSTEM=>[NEW] 系统\n"
live.write_text(old,encoding="utf-8")
ctl=GodotBridgeController(ext/"m4-mobhent"/"Mobhent.exe",live,state/"session",game_args="--windowed --resolution 1024x576",ready_timeout_s=60)
res={"case":"m13_malformed_hot_reload","steps":[]}; res["start"]=ctl.start(); cap=ctl.capture; errlog=ctl.err_log
def stats():
 txt=cap.read_text(encoding="utf-8",errors="replace") if cap.exists() else ""
 apps=[]
 for l in txt.splitlines():
  try:
   r=json.loads(l)
   if r.get("event")=="text_applied": apps.append(r)
  except: pass
 err=errlog.read_text(encoding="utf-8",errors="replace") if errlog.exists() else ""
 return {"captured":sum(1 for l in txt.splitlines() if '"event":"text_captured"' in l),"applied_total":len(apps),"old_applied":sum(1 for r in apps if "[OLD]" in r.get("text","")),"new_applied":sum(1 for r in apps if "[NEW]" in r.get("text","")),"last_applied":apps[-1]["text"] if apps else None,"rejected_log":err.count("map hot reload rejected"),"applied_log":err.count("map hot reload applied")}
def wait_old(n=3,timeout=25):
 end=time.monotonic()+timeout
 while time.monotonic()<end:
  s=stats()
  if s["old_applied"]>=n: return s
  time.sleep(0.05)
 return stats()
res["valid_initial"]=wait_old(6); print('initial',res["valid_initial"],flush=True)
cases=[
 ("bad_utf8_target",b"08:00=>\xff\xfe\xfd\n"),
 ("missing_arrow",b"08:00 -> no delimiter\n"),
 ("target_contains_arrow",b"08:00=>A=>B\n"),
 ("duplicate_keys","08:00=>重复一\n08:00=>重复二\n".encode("utf-8")),
 ("over_64_entries","".join(f"K{i:02d}=>V{i:02d}\n" for i in range(65)).encode()),
 ("from_128_bytes",("A"*128+ "=>too long from\n").encode("ascii")),
 ("to_256_bytes",b"08:00=>"+b"B"*256+b"\n"),
 ("empty_file",b""),
 ("comment_only",b"# no mappings here\n\n"),
 ("missing_file",None),
]
expected=0
for name,payload in cases:
 before=stats(); expected+=1
 if payload is None: live.unlink(missing_ok=True)
 else: live.write_bytes(payload)
 end=time.monotonic()+5
 while time.monotonic()<end:
  mid=stats()
  if mid["rejected_log"]>=expected: break
  time.sleep(0.05)
 # keep observing old table across a clock tick
 end=time.monotonic()+1.2
 while time.monotonic()<end:
  s=stats()
  if s["old_applied"]>=mid["old_applied"]+2: break
  time.sleep(0.05)
 after=stats(); res["steps"].append({"name":name,"before":before,"after":after,"rejected_delta":after["rejected_log"]-before["rejected_log"],"old_applied_delta":after["old_applied"]-before["old_applied"],"new_applied_delta":after["new_applied"]-before["new_applied"],"health_state":ctl.health()["state"]}); print(name,res["steps"][-1],flush=True)
# recover valid new map
tmp=state/"live.map.tmp"; tmp.write_text(new,encoding="utf-8"); os.replace(tmp,live)
end=time.monotonic()+8
while time.monotonic()<end:
 s=stats()
 if s["new_applied"]>=3: break
 time.sleep(0.05)
res["recovered"]=stats(); print('recovered',res["recovered"],flush=True)
try:
 rep=ctl.stop(timeout_s=20); res["stop_result"]="ok"; res["report"]={k:rep.get(k) for k in ["target_pid","shm_layout_version","ring_produced_captured","ring_consumed_captured","ring_produced_applied","ring_consumed_applied","ring_dropped_full","ring_unconsumed","ring_consumer_bad_events","ring_consumer_write_errors","map_reload_attempts","map_reload_success","map_reload_errors","map_generation","hook_path_avg_us","hook_path_max_us","alive_after_observe","unload_worker_clean","module_unloaded","alive_after_unload","terminated_by_test_harness"]}
except BridgeError as e: res["stop_result"]="BridgeError"; res["stop_error"]=str(e); res["report"]=e.report
res["health_after"]=ctl.health(); receipt=state/"session"/"receipt.jsonl"; hs=None
if receipt.exists():
 for l in receipt.read_text(encoding="utf-8",errors="replace").splitlines():
  try:
   r=json.loads(l)
   if r.get("event")=="hook_stats": hs=r
  except: pass
res["hook_stats"]=hs
(state/"robustness.json").write_text(json.dumps(res,ensure_ascii=False,indent=2),encoding="utf-8"); print('REPORT',json.dumps(res.get("report"),ensure_ascii=False)); print('HOOK',json.dumps({k:hs.get(k) for k in ["produced_applied","pinned_allocations","pinned_reuses","pinned_release_decremented","pinned_release_zero_freed","pinned_release_left_to_engine","retired_total","retired_overflow","map_snapshot_retries"]} if hs else None))
