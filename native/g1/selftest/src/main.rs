//! GTBox G1 自测目标（x86 / x64）：由自研 EarlyInjector 挂起创建并注入 bootstrap DLL 后，
//! 目标进程保持存活一段时间供命名管道认证握手完成，然后正常退出。
//! 仅用于单机离线自测；无游戏逻辑、无网络、无文件写入（marker 路径由测试 harness 显式指定）。

use std::io::Write;
use std::time::{Duration, Instant};

fn main() {
    let pid = std::process::id();
    let arch = if cfg!(target_pointer_width = "64") { "x64" } else { "x86" };
    let sleep_ms = std::env::var("GTBOX_G1_TARGET_MS")
        .ok()
        .and_then(|v| v.parse::<u64>().ok())
        .unwrap_or(6000);
    let marker = std::env::var("GTBOX_G1_TARGET_MARKER").unwrap_or_default();

    println!("== gtbox_g1_target ==\npid={}\narch={}\nsleepMs={}", pid, arch, sleep_ms);
    let _ = std::io::stdout().flush();

    let append_marker = |line: &str| {
        if marker.is_empty() {
            return;
        }
        if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(&marker) {
            let _ = writeln!(f, "{}", line);
        }
    };
    append_marker(&format!("start pid={} arch={} sleepMs={}", pid, arch, sleep_ms));

    let started = Instant::now();
    while started.elapsed() < Duration::from_millis(sleep_ms) {
        std::thread::sleep(Duration::from_millis(50));
    }

    append_marker(&format!("end pid={} arch={} elapsedMs={}", pid, arch, started.elapsed().as_millis()));
    println!("== gtbox_g1_target end ==");
    let _ = std::io::stdout().flush();
}
