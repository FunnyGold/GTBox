//! GTBox G1 自测目标（x86 / x64）：由自研 EarlyInjector 挂起创建并注入 bootstrap DLL 后，
//! 目标进程保持存活一段时间供命名管道认证握手完成，然后正常退出。
//! 仅用于单机离线自测；无游戏逻辑、无网络、无文件写入（marker 路径由测试 harness 显式指定）。

use std::io::Write;
use std::time::{Duration, Instant};

#[link(name = "kernel32")]
extern "system" {
    fn OpenEventW(dwDesiredAccess: u32, bInheritHandle: i32, lpName: *const u16) -> *mut core::ffi::c_void;
    fn WaitForSingleObject(hHandle: *mut core::ffi::c_void, dwMilliseconds: u32) -> u32;
    fn CloseHandle(hObject: *mut core::ffi::c_void) -> i32;
    fn Sleep(dwMilliseconds: u32);
}

fn main() {
    let pid = std::process::id();
    let arch = if cfg!(target_pointer_width = "64") { "x64" } else { "x86" };
    let sleep_ms = std::env::var("GTBOX_G1_TARGET_MS")
        .ok()
        .and_then(|v| v.parse::<u64>().ok())
        .unwrap_or(6000);
    let marker = std::env::var("GTBOX_G1_TARGET_MARKER").unwrap_or_default();
    let graceful = std::env::var("GTBOX_G1_GRACEFUL").map(|v| v == "1").unwrap_or(false);
    let session = std::env::var("GTBOX_G1_SESSION").unwrap_or_default();

    println!("== gtbox_g1_target ==\npid={}\narch={}\nsleepMs={}\ngraceful={}", pid, arch, sleep_ms, graceful);
    let _ = std::io::stdout().flush();

    let append_marker = |line: &str| {
        if marker.is_empty() {
            return;
        }
        if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(&marker) {
            let _ = writeln!(f, "{}", line);
        }
    };
    append_marker(&format!("start pid={} arch={} sleepMs={} graceful={}", pid, arch, sleep_ms, graceful));

    let started = Instant::now();
    let mut stop_reason = "timeout";
    let mut opened = false;
    if graceful && !session.is_empty() {
        // bootstrap 在注入时先创建事件；目标主线程启动后短暂重试打开，避免启动时序竞态。
        let name = format!("Local\\GTBox.G1.Stop.{}", session);
        let wide: Vec<u16> = name.encode_utf16().chain(std::iter::once(0)).collect();
        let mut event_handle = std::ptr::null_mut();
        for _ in 0..100 {
            event_handle = unsafe { OpenEventW(0x0010_0000, 0, wide.as_ptr()) };
            if !event_handle.is_null() {
                break;
            }
            unsafe { Sleep(10) };
        }
        if !event_handle.is_null() {
            opened = true;
            let rc = unsafe { WaitForSingleObject(event_handle, sleep_ms as u32) };
            unsafe { CloseHandle(event_handle) };
            stop_reason = if rc == 0 { "event" } else { "timeout" };
        } else {
            stop_reason = "fallback";
        }
    }
    if !opened {
        let mut remaining = sleep_ms;
        while remaining > 0 {
            let chunk = remaining.min(50);
            unsafe { Sleep(chunk as u32) };
            remaining -= chunk;
        }
    }

    append_marker(&format!("end pid={} arch={} stop={} elapsedMs={}", pid, arch, stop_reason, started.elapsed().as_millis()));
    println!("== gtbox_g1_target end ==");
    let _ = std::io::stdout().flush();
}
