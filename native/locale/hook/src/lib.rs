//! GTBox.Locale 自研日区启动 Hook DLL（x86 / x64）。
//!
//! 由 GTBox 自己的启动器在 CREATE_SUSPENDED 状态下注入：DllMain(DLL_PROCESS_ATTACH)
//! 里安装全部 NLS/时区/格式化/ANSI 转换 Hook，然后启动工作线程把「进程内实际读取到
//! 的值」写成回执 JSON（路径与令牌由启动器通过环境变量传入）。之后启动器才恢复主线程。
//!
//! 独立实现；不包含、不调用、不依赖任何 Locale Emulator 文件/代码/配置。

#![allow(non_snake_case, non_camel_case_types)]

mod detour;
mod hooks;
mod receipt;

use core::ffi::c_void;
use std::sync::atomic::{AtomicBool, Ordering};

pub const GTBOX_LOCALE_HOOK_VERSION: &str = "0.1.0";

#[link(name = "kernel32")]
extern "system" {
    fn DisableThreadLibraryCalls(hLibModule: *mut c_void) -> i32;
    fn CreateThread(
        lpThreadAttributes: *const c_void,
        dwStackSize: usize,
        lpStartAddress: unsafe extern "system" fn(*mut c_void) -> u32,
        lpParameter: *mut c_void,
        dwCreationFlags: u32,
        lpThreadId: *mut u32,
    ) -> *mut c_void;
    fn CloseHandle(hObject: *mut c_void) -> i32;
    fn GetModuleFileNameW(hModule: *mut c_void, lpFilename: *mut u16, nSize: u32) -> u32;
    fn Sleep(dwMilliseconds: u32);
    fn GetLastError() -> u32;
}

pub fn to_wide(s: &str) -> Vec<u16> {
    s.encode_utf16().collect()
}

pub fn to_wide_z(s: &str) -> Vec<u16> {
    let mut v = to_wide(s);
    v.push(0);
    v
}

pub unsafe fn c_str_len(p: *const u8) -> usize {
    let mut n = 0usize;
    while *p.add(n) != 0 {
        n += 1;
    }
    n
}

struct WorkerCtx {
    hinst: usize,
    hook_count: usize,
    hook_failures: Vec<String>,
    token: String,
    receipt_path: String,
}

static ATTACHED: AtomicBool = AtomicBool::new(false);

unsafe extern "system" fn worker(arg: *mut c_void) -> u32 {
    let log_path = std::env::var("GTBOX_OWN_LOCALE_LOG").unwrap_or_default();
    if !log_path.is_empty() {
        use std::io::Write;
        if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(&log_path) {
            let _ = writeln!(f, "worker start");
        }
    }
    let ctx = Box::from_raw(arg as *mut WorkerCtx);
    // 稍等片刻让 DLL 加载与目标主线程的早期初始化稳定。
    Sleep(20);
    let mut dllbuf = [0u16; 520];
    let n = GetModuleFileNameW(ctx.hinst as *mut c_void, dllbuf.as_mut_ptr(), dllbuf.len() as u32) as usize;
    let dll_path = String::from_utf16_lossy(&dllbuf[..n.min(dllbuf.len())]);
    let arch = if cfg!(target_pointer_width = "64") { "x64" } else { "x86" };
    let json = receipt::collect(&dll_path, arch, ctx.hook_count, &ctx.hook_failures, &ctx.token);
    if !log_path.is_empty() {
        use std::io::Write;
        if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(&log_path) {
            let _ = writeln!(f, "collect done len={}", json.len());
        }
    }
    if !ctx.receipt_path.is_empty() {
        let tmp = format!("{}.tmp", ctx.receipt_path);
        if std::fs::write(&tmp, json.as_bytes()).is_ok() {
            let _ = std::fs::rename(&tmp, &ctx.receipt_path);
            if !std::path::Path::new(&ctx.receipt_path).exists() {
                let _ = std::fs::write(&ctx.receipt_path, json.as_bytes());
            }
        } else {
            let _ = std::fs::write(&ctx.receipt_path, json.as_bytes());
        }
    }
    0
}

unsafe fn on_attach(hinst: *mut c_void) {
    if ATTACHED.swap(true, Ordering::SeqCst) {
        return;
    }
    DisableThreadLibraryCalls(hinst);
    let log_path = std::env::var("GTBOX_OWN_LOCALE_LOG").unwrap_or_default();
    if !log_path.is_empty() {
        let _ = std::fs::write(&log_path, format!("attach start pid={} arch={}\n", std::process::id(), if cfg!(target_pointer_width = "64") { "x64" } else { "x86" }));
    }
    let (ok, fails) = hooks::install_all();
    if !log_path.is_empty() {
        use std::io::Write;
        if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(&log_path) {
            let _ = writeln!(f, "install done ok={} fails={:?}", ok, fails);
        }
    }
    let token = std::env::var("GTBOX_OWN_LOCALE_TOKEN").unwrap_or_default();
    let receipt_path = std::env::var("GTBOX_OWN_LOCALE_RECEIPT").unwrap_or_default();
    let ctx = Box::new(WorkerCtx {
        hinst: hinst as usize,
        hook_count: ok,
        hook_failures: fails,
        token,
        receipt_path,
    });
    let ptr = Box::into_raw(ctx);
    let h = CreateThread(std::ptr::null(), 0, worker, ptr as *mut c_void, 0, std::ptr::null_mut());
    if !log_path.is_empty() {
        use std::io::Write;
        if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(&log_path) {
            let _ = writeln!(f, "CreateThread handle={:?} err={}", h, GetLastError());
        }
    }
    if h.is_null() {
        drop(Box::from_raw(ptr));
    } else {
        CloseHandle(h);
    }
}

#[no_mangle]
pub extern "system" fn DllMain(hinst: *mut c_void, reason: u32, _reserved: *mut c_void) -> i32 {
    if reason == 1 {
        // DLL_PROCESS_ATTACH
        unsafe { on_attach(hinst) };
    }
    1
}

/// 导出探测：供外部验证 DLL 已加载（返回版本字符串指针，静态生命周期）。
#[no_mangle]
pub extern "system" fn GTBoxLocaleHookVersion() -> *const u8 {
    b"gtbox-locale-hook/0.1.0\0".as_ptr()
}
