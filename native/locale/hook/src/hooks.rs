//! GTBox 自研日区运行时 Hook 集合（独立实现，行为参考 Windows NLS 的公开语义）。
//!
//! 目标进程内把 kernelbase/ntdll/user32 的相关 NLS/时区/格式化/ANSI 转换入口
//! 内联替换为下列实现；每个实现都保留并调用原始函数作为回退/转换内核。
//! 只使用 Windows 自身 API，不调用、不复制、不依赖任何第三方区域启动器。

#![allow(non_snake_case)]

use crate::detour;
use core::ffi::c_void;
use core::sync::atomic::{AtomicUsize, Ordering};

pub type BOOL = i32;

// ---------------------------------------------------------------- 基础类型

#[repr(C)]
#[derive(Clone, Copy, Default)]
pub struct SYSTEMTIME {
    pub wYear: u16,
    pub wMonth: u16,
    pub wDayOfWeek: u16,
    pub wDay: u16,
    pub wHour: u16,
    pub wMinute: u16,
    pub wSecond: u16,
    pub wMilliseconds: u16,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct FILETIME {
    pub dwLowDateTime: u32,
    pub dwHighDateTime: u32,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct TIME_ZONE_INFORMATION {
    pub Bias: i32,
    pub StandardName: [u16; 32],
    pub StandardDate: SYSTEMTIME,
    pub StandardBias: i32,
    pub DaylightName: [u16; 32],
    pub DaylightDate: SYSTEMTIME,
    pub DaylightBias: i32,
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct DYNAMIC_TIME_ZONE_INFORMATION {
    pub TZI: TIME_ZONE_INFORMATION,
    pub TimeZoneKeyName: [u16; 128],
    pub DynamicDaylightTimeDisabled: u8,
}

#[repr(C)]
pub struct CPINFO {
    pub MaxCharSize: u32,
    pub DefaultChar: [u8; 2],
    pub LeadByte: [u8; 12],
}

#[repr(C)]
pub struct CPINFOEXW {
    pub MaxCharSize: u32,
    pub DefaultChar: [u8; 2],
    pub LeadByte: [u8; 12],
    pub UnicodeDefaultChar: u16,
    pub CodePage: u32,
    pub CodePageName: [u16; 260],
}

#[repr(C)]
pub struct CPINFOEXA {
    pub MaxCharSize: u32,
    pub DefaultChar: [u8; 2],
    pub LeadByte: [u8; 12],
    pub UnicodeDefaultChar: u16,
    pub CodePage: u32,
    pub CodePageName: [u8; 260],
}

#[repr(C)]
pub struct UNICODE_STRING {
    pub Length: u16,
    pub MaximumLength: u16,
    pub Buffer: *mut u16,
}

#[repr(C)]
pub struct ANSI_STRING {
    pub Length: u16,
    pub MaximumLength: u16,
    pub Buffer: *mut u8,
}

// ---------------------------------------------------------------- 原始 API 导入

#[link(name = "kernel32")]
extern "system" {
    fn GetModuleHandleW(lpModuleName: *const u16) -> *mut c_void;
    fn GetProcAddress(hModule: *mut c_void, lpProcName: *const u8) -> *const c_void;
    fn GetCurrentProcess() -> *mut c_void;
    fn GetProcessHeap() -> *mut c_void;
}

#[link(name = "ntdll")]
extern "system" {
    fn RtlAllocateHeap(heap: *mut c_void, flags: u32, size: usize) -> *mut c_void;
}

// ---------------------------------------------------------------- 常量与小工具

const CP_932: u32 = 932;
const JA_JP: [u16; 6] = [b'j' as u16, b'a' as u16, b'-' as u16, b'J' as u16, b'P' as u16, 0];

#[inline]
fn map_cp(cp: u32) -> u32 {
    // CP_ACP=0, CP_OEMCP=1, CP_THREAD_ACP=3 都映射到 932；显式代码页保持原样。
    match cp {
        0 | 1 | 3 => CP_932,
        other => other,
    }
}

#[inline]
fn map_lcid(lcid: u32) -> u32 {
    match lcid {
        0x0400 | 0x0800 | 0x0409 | 0x0C00 | 0x1000 | 0x1400 => 0x0411,
        other => other,
    }
}

unsafe fn is_default_or_en(name: *const u16) -> bool {
    if name.is_null() {
        return true;
    }
    let mut i = 0;
    let mut chars = [0u16; 8];
    loop {
        let c = *name.add(i);
        if c == 0 || i >= 7 {
            break;
        }
        chars[i] = c;
        i += 1;
    }
    if i == 0 {
        return true; // 空串等价于 LOCALE_NAME_USER_DEFAULT
    }
    let c0 = chars[0] | 0x20;
    let c1 = chars[1] | 0x20;
    if c0 == b'e' as u16 && c1 == b'n' as u16 {
        // "en" / "en-US" / "en-GB" 等都改为 ja-JP；"eng" 之类极少见，同样按英文处理。
        return i == 2 || chars[2] == b'-' as u16;
    }
    false
}

unsafe fn map_name(name: *const u16) -> *const u16 {
    if is_default_or_en(name) {
        JA_JP.as_ptr()
    } else {
        name
    }
}

unsafe fn write_ja(cch: i32, buf: *mut u16) -> i32 {
    if cch < JA_JP.len() as i32 || buf.is_null() {
        return 0;
    }
    std::ptr::copy_nonoverlapping(JA_JP.as_ptr(), buf, JA_JP.len());
    JA_JP.len() as i32
}

#[inline]
unsafe fn orig<T: Copy>(slot: &AtomicUsize) -> T {
    let v = slot.load(Ordering::Relaxed);
    std::mem::transmute_copy::<usize, T>(&v)
}

// 原始函数槽位（由 install_all 在 DllMain 里填充）
static O_GETACP: AtomicUsize = AtomicUsize::new(0);
static O_GETOEMCP: AtomicUsize = AtomicUsize::new(0);
static O_ISVALIDCODEPAGE: AtomicUsize = AtomicUsize::new(0);
static O_GETCPINFO: AtomicUsize = AtomicUsize::new(0);
static O_GETCPINFOEXW: AtomicUsize = AtomicUsize::new(0);
static O_GETCPINFOEXA: AtomicUsize = AtomicUsize::new(0);
static O_ISDBCSLEADBYTE: AtomicUsize = AtomicUsize::new(0);
static O_ISDBCSLEADBYTEEX: AtomicUsize = AtomicUsize::new(0);
static O_MB2WC: AtomicUsize = AtomicUsize::new(0);
static O_WC2MB: AtomicUsize = AtomicUsize::new(0);
static O_GETLOCALEINFOW: AtomicUsize = AtomicUsize::new(0);
static O_GETLOCALEINFOA: AtomicUsize = AtomicUsize::new(0);
static O_GETLOCALEINFOEXW: AtomicUsize = AtomicUsize::new(0);
static O_GETUSERDEFAULTLCID: AtomicUsize = AtomicUsize::new(0);
static O_GETSYSTEMDEFAULTLCID: AtomicUsize = AtomicUsize::new(0);
static O_GETTHREADLOCALE: AtomicUsize = AtomicUsize::new(0);
static O_SETTHREADLOCALE: AtomicUsize = AtomicUsize::new(0);
static O_GETUSERDEFAULTLANGID: AtomicUsize = AtomicUsize::new(0);
static O_GETSYSTEMDEFAULTLANGID: AtomicUsize = AtomicUsize::new(0);
static O_GETUSERDEFAULTUILANGUAGE: AtomicUsize = AtomicUsize::new(0);
static O_GETSYSTEMDEFAULTUILANGUAGE: AtomicUsize = AtomicUsize::new(0);
static O_GETTHREADUILANGUAGE: AtomicUsize = AtomicUsize::new(0);
static O_SETTHREADUILANGUAGE: AtomicUsize = AtomicUsize::new(0);
static O_GETUSERDEFAULTLOCALENAME: AtomicUsize = AtomicUsize::new(0);
static O_GETSYSTEMDEFAULTLOCALENAME: AtomicUsize = AtomicUsize::new(0);
static O_LOCALENAMETOLCID: AtomicUsize = AtomicUsize::new(0);
static O_LCIDTOLOCALENAME: AtomicUsize = AtomicUsize::new(0);
static O_ISVALIDLOCALE: AtomicUsize = AtomicUsize::new(0);
static O_GETTHREADPREFERREDUILANGUAGES: AtomicUsize = AtomicUsize::new(0);
static O_GETUSERPREFERREDUILANGUAGES: AtomicUsize = AtomicUsize::new(0);
static O_GETSYSTEMPREFERREDUILANGUAGES: AtomicUsize = AtomicUsize::new(0);
static O_GETUSERGEOID: AtomicUsize = AtomicUsize::new(0);
static O_GETTIMEZONEINFORMATION: AtomicUsize = AtomicUsize::new(0);
static O_GETDYNAMICTIMEZONEINFORMATION: AtomicUsize = AtomicUsize::new(0);
static O_GETTIMEZONEINFORMATIONFORYEAR: AtomicUsize = AtomicUsize::new(0);
static O_SYSTEMTIMETOTZSPECIFICLOCALTIME: AtomicUsize = AtomicUsize::new(0);
static O_TZSPECIFICLOCALTIMETOSYSTEMTIME: AtomicUsize = AtomicUsize::new(0);
static O_GETLOCALTIME: AtomicUsize = AtomicUsize::new(0);
static O_GETDATEFORMATW: AtomicUsize = AtomicUsize::new(0);
static O_GETDATEFORMATA: AtomicUsize = AtomicUsize::new(0);
static O_GETDATEFORMATEX: AtomicUsize = AtomicUsize::new(0);
static O_GETTIMEFORMATW: AtomicUsize = AtomicUsize::new(0);
static O_GETTIMEFORMATA: AtomicUsize = AtomicUsize::new(0);
static O_GETTIMEFORMATEX: AtomicUsize = AtomicUsize::new(0);
static O_GETNUMBERFORMATW: AtomicUsize = AtomicUsize::new(0);
static O_GETNUMBERFORMATA: AtomicUsize = AtomicUsize::new(0);
static O_GETNUMBERFORMATEX: AtomicUsize = AtomicUsize::new(0);
static O_GETCURRENCYFORMATW: AtomicUsize = AtomicUsize::new(0);
static O_GETCURRENCYFORMATA: AtomicUsize = AtomicUsize::new(0);
static O_GETCURRENCYFORMATEX: AtomicUsize = AtomicUsize::new(0);
static O_COMPARESTRINGW: AtomicUsize = AtomicUsize::new(0);
static O_COMPARESTRINGA: AtomicUsize = AtomicUsize::new(0);
static O_COMPARESTRINGEX: AtomicUsize = AtomicUsize::new(0);
static O_LCMAPSTRINGW: AtomicUsize = AtomicUsize::new(0);
static O_LCMAPSTRINGA: AtomicUsize = AtomicUsize::new(0);
static O_LCMAPSTRINGEX: AtomicUsize = AtomicUsize::new(0);
static O_GETSYSTEMMETRICS: AtomicUsize = AtomicUsize::new(0);
static O_RTLANSISTRINGTOUNICODESTRING: AtomicUsize = AtomicUsize::new(0);
static O_RTLUNICODESTRINGTOANSISTRING: AtomicUsize = AtomicUsize::new(0);

// 未被 Hook 的辅助 API（直接导入，用于时区算术）
#[link(name = "kernel32")]
extern "system" {
    fn SystemTimeToFileTime(lpSystemTime: *const SYSTEMTIME, lpFileTime: *mut FILETIME) -> i32;
    fn FileTimeToSystemTime(lpFileTime: *const FILETIME, lpSystemTime: *mut SYSTEMTIME) -> i32;
    fn GetSystemTime(lpSystemTime: *mut SYSTEMTIME);
}

// ---------------------------------------------------------------- 代码页

unsafe extern "system" fn hook_getacp() -> u32 {
    CP_932
}
unsafe extern "system" fn hook_getoemcp() -> u32 {
    CP_932
}
unsafe extern "system" fn hook_isvalidcodepage(cp: u32) -> i32 {
    if map_cp(cp) == CP_932 {
        return 1;
    }
    orig::<unsafe extern "system" fn(u32) -> i32>(&O_ISVALIDCODEPAGE)(cp)
}
unsafe extern "system" fn hook_getcpinfo(cp: u32, out: *mut CPINFO) -> i32 {
    orig::<unsafe extern "system" fn(u32, *mut CPINFO) -> i32>(&O_GETCPINFO)(map_cp(cp), out)
}
unsafe extern "system" fn hook_getcpinfoexw(cp: u32, flags: u32, out: *mut CPINFOEXW) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *mut CPINFOEXW) -> i32>(&O_GETCPINFOEXW)(map_cp(cp), flags, out)
}
unsafe extern "system" fn hook_getcpinfoexa(cp: u32, flags: u32, out: *mut CPINFOEXA) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *mut CPINFOEXA) -> i32>(&O_GETCPINFOEXA)(map_cp(cp), flags, out)
}
unsafe extern "system" fn hook_isdbcsleadbyteex(cp: u32, b: u8) -> i32 {
    orig::<unsafe extern "system" fn(u32, u8) -> i32>(&O_ISDBCSLEADBYTEEX)(map_cp(cp), b)
}
unsafe extern "system" fn hook_isdbcsleadbyte(b: u8) -> i32 {
    orig::<unsafe extern "system" fn(u32, u8) -> i32>(&O_ISDBCSLEADBYTEEX)(CP_932, b)
}
unsafe extern "system" fn hook_mb2wc(
    cp: u32,
    flags: u32,
    src: *const u8,
    cb_src: i32,
    dst: *mut u16,
    cch_dst: i32,
) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *const u8, i32, *mut u16, i32) -> i32>(&O_MB2WC)(
        map_cp(cp), flags, src, cb_src, dst, cch_dst,
    )
}
unsafe extern "system" fn hook_wc2mb(
    cp: u32,
    flags: u32,
    src: *const u16,
    cch_src: i32,
    dst: *mut u8,
    cb_dst: i32,
    def_char: *const u8,
    used_def: *mut i32,
) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *const u16, i32, *mut u8, i32, *const u8, *mut i32) -> i32>(
        &O_WC2MB,
    )(map_cp(cp), flags, src, cch_src, dst, cb_dst, def_char, used_def)
}

// ---------------------------------------------------------------- 区域信息

unsafe extern "system" fn hook_getlocaleinfow(lcid: u32, lctype: u32, data: *mut u16, cch: i32) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *mut u16, i32) -> i32>(&O_GETLOCALEINFOW)(
        map_lcid(lcid), lctype, data, cch,
    )
}

unsafe extern "system" fn hook_getlocaleinfoa(lcid: u32, lctype: u32, data: *mut u8, cch: i32) -> i32 {
    let lc = map_lcid(lcid);
    if lctype & 0x2000_0000 != 0 {
        // LOCALE_RETURN_NUMBER：数值直写，原样交给原始 A 实现
        return orig::<unsafe extern "system" fn(u32, u32, *mut u8, i32) -> i32>(&O_GETLOCALEINFOA)(lc, lctype, data, cch);
    }
    let ow = orig::<unsafe extern "system" fn(u32, u32, *mut u16, i32) -> i32>(&O_GETLOCALEINFOW);
    let cv = orig::<unsafe extern "system" fn(u32, u32, *const u16, i32, *mut u8, i32, *const u8, *mut i32) -> i32>(
        &O_WC2MB,
    );
    let n = ow(lc, lctype, std::ptr::null_mut(), 0);
    if n <= 0 {
        return n;
    }
    let mut w = vec![0u16; n as usize];
    let got = ow(lc, lctype, w.as_mut_ptr(), n);
    if got <= 0 {
        return got;
    }
    // got 含结尾 NUL
    let chars = (got - 1) as usize;
    let bytes = cv(CP_932, 0, w.as_ptr(), chars as i32, std::ptr::null_mut(), 0, std::ptr::null(), std::ptr::null_mut());
    if bytes <= 0 {
        return 0;
    }
    let needed = bytes + 1;
    if data.is_null() || cch == 0 {
        return needed;
    }
    if cch < needed {
        return 0;
    }
    let written = cv(CP_932, 0, w.as_ptr(), chars as i32, data, cch - 1, std::ptr::null(), std::ptr::null_mut());
    if written <= 0 {
        return 0;
    }
    *data.add(written as usize) = 0;
    written + 1
}

unsafe extern "system" fn hook_getlocaleinfoexw(name: *const u16, lctype: u32, data: *mut u16, cch: i32) -> i32 {
    orig::<unsafe extern "system" fn(*const u16, u32, *mut u16, i32) -> i32>(&O_GETLOCALEINFOEXW)(
        map_name(name), lctype, data, cch,
    )
}

// 注意：这几个返回 u32 的常量 Hook 必须用 black_box 阻止 LLVM 把函数体与返回 u16 的
// 常量 Hook 做 ICF 合并（否则合并后的 `mov ax, imm; ret` 会让 u32 调用者读到高位垃圾）。
unsafe extern "system" fn hook_getuserdefaultlcid() -> u32 {
    std::hint::black_box(0x0411u32)
}
unsafe extern "system" fn hook_getsysdefaultlcid() -> u32 {
    std::hint::black_box(0x0411u32)
}
unsafe extern "system" fn hook_getthreadlocale() -> u32 {
    std::hint::black_box(0x0411u32)
}
unsafe extern "system" fn hook_setthreadlocale(_lcid: u32) -> i32 {
    1
}
unsafe extern "system" fn hook_getuserdefaultlangid() -> u16 {
    0x0411
}
unsafe extern "system" fn hook_getsysdefaultlangid() -> u16 {
    0x0411
}
unsafe extern "system" fn hook_getuserdefaultuilanguage() -> u16 {
    0x0411
}
unsafe extern "system" fn hook_getsysdefaultuilanguage() -> u16 {
    0x0411
}
unsafe extern "system" fn hook_getthreaduilanguage() -> u16 {
    0x0411
}
unsafe extern "system" fn hook_setthreaduilanguage(_lang: u16) -> u16 {
    0x0411
}
unsafe extern "system" fn hook_getuserdefaultlocalename(buf: *mut u16, cch: i32) -> i32 {
    write_ja(cch, buf)
}
unsafe extern "system" fn hook_getsysdefaultlocalename(buf: *mut u16, cch: i32) -> i32 {
    write_ja(cch, buf)
}
unsafe extern "system" fn hook_localenametolcid(name: *const u16, flags: u32) -> u32 {
    if is_default_or_en(name) {
        0x0411
    } else {
        orig::<unsafe extern "system" fn(*const u16, u32) -> u32>(&O_LOCALENAMETOLCID)(name, flags)
    }
}
unsafe extern "system" fn hook_lcidtolocalename(lcid: u32, buf: *mut u16, cch: i32, flags: u32) -> i32 {
    orig::<unsafe extern "system" fn(u32, *mut u16, i32, u32) -> i32>(&O_LCIDTOLOCALENAME)(map_lcid(lcid), buf, cch, flags)
}
unsafe extern "system" fn hook_isvalidlocale(lcid: u32, flags: u32) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32) -> i32>(&O_ISVALIDLOCALE)(map_lcid(lcid), flags)
}
unsafe extern "system" fn write_multisz(count: *mut u32, buf: *mut u16, size: *mut u32) -> i32 {
    // "ja-JP\0\0" 共 7 个 WCHAR
    const NEED: u32 = 7;
    if !count.is_null() {
        *count = 1;
    }
    if size.is_null() {
        return 0;
    }
    // MUI 语义：缓冲区为 NULL（或容量为 0）时是“查询所需大小”，应返回成功并写出 *size；
    // 只有给出了非空但容量不足的缓冲区才返回 FALSE。.NET Framework 依赖这一语义。
    if buf.is_null() {
        *size = NEED;
        return 1;
    }
    let cap = *size;
    *size = NEED;
    if cap < NEED {
        return 0; // 缓冲区不足：API 返回 FALSE，调用方按 *size 重新分配
    }
    let data: [u16; 7] = [b'j' as u16, b'a' as u16, b'-' as u16, b'J' as u16, b'P' as u16, 0, 0];
    std::ptr::copy_nonoverlapping(data.as_ptr(), buf, 7);
    1
}
// 注意：三个 Get*PreferredUILanguages 的正确签名都是 (DWORD flags, PULONG count, PWSTR buf, PULONG size)。
// 之前漏了首个 flags 参数，导致 .NET 文化/资源查找时写坏指针（AV）。
unsafe extern "system" fn hook_getthreadpreferred(_flags: u32, count: *mut u32, buf: *mut u16, size: *mut u32) -> i32 {
    write_multisz(count, buf, size)
}
unsafe extern "system" fn hook_getuserpreferred(_flags: u32, count: *mut u32, buf: *mut u16, size: *mut u32) -> i32 {
    write_multisz(count, buf, size)
}
unsafe extern "system" fn hook_getsyspreferred(_flags: u32, count: *mut u32, buf: *mut u16, size: *mut u32) -> i32 {
    write_multisz(count, buf, size)
}
unsafe extern "system" fn hook_getusergeoid(_geoclass: u32) -> u32 {
    104 // 日本
}

// ---------------------------------------------------------------- 时区 / 本地时间

/// 东京：UTC+9，无夏令时。Bias = UTC - local = -540 分钟。
const TOKYO_BIAS_MIN: i64 = -540;

fn fill_tokyo_tz(tz: &mut TIME_ZONE_INFORMATION) {
    *tz = unsafe { std::mem::zeroed() };
    tz.Bias = -540;
    let std_name = crate::to_wide("東京 (標準時)");
    let dst_name = crate::to_wide("東京 (夏時間)");
    for (i, c) in std_name.iter().take(31).enumerate() {
        tz.StandardName[i] = *c;
    }
    for (i, c) in dst_name.iter().take(31).enumerate() {
        tz.DaylightName[i] = *c;
    }
}

unsafe extern "system" fn hook_gettimezoneinformation(out: *mut TIME_ZONE_INFORMATION) -> u32 {
    if !out.is_null() {
        fill_tokyo_tz(&mut *out);
    }
    1 // TIME_ZONE_ID_STANDARD
}
unsafe extern "system" fn hook_getdynamictimezoneinformation(out: *mut DYNAMIC_TIME_ZONE_INFORMATION) -> u32 {
    if !out.is_null() {
        let d = &mut *out;
        *d = std::mem::zeroed();
        fill_tokyo_tz(&mut d.TZI);
        let key = crate::to_wide("Tokyo Standard Time");
        for (i, c) in key.iter().take(127).enumerate() {
            d.TimeZoneKeyName[i] = *c;
        }
        d.DynamicDaylightTimeDisabled = 0;
    }
    1
}
unsafe extern "system" fn hook_gettimezoneinformationforyear(
    _year: u16,
    _dyn_tz: *mut DYNAMIC_TIME_ZONE_INFORMATION,
    out: *mut TIME_ZONE_INFORMATION,
) -> i32 {
    if !out.is_null() {
        fill_tokyo_tz(&mut *out);
    }
    1
}

unsafe fn shift_systemtime(st: *const SYSTEMTIME, out: *mut SYSTEMTIME, minutes: i64) -> i32 {
    if st.is_null() || out.is_null() {
        return 0;
    }
    let mut ft = FILETIME { dwLowDateTime: 0, dwHighDateTime: 0 };
    let mut input = *st;
    input.wDayOfWeek = 0;
    if SystemTimeToFileTime(&input, &mut ft) == 0 {
        return 0;
    }
    let mut v = (((ft.dwHighDateTime as u64) << 32) | ft.dwLowDateTime as u64) as i64;
    v += minutes * 60 * 10_000_000;
    if v < 0 {
        return 0;
    }
    ft.dwLowDateTime = v as u32;
    ft.dwHighDateTime = (v >> 32) as u32;
    FileTimeToSystemTime(&ft, out)
}

unsafe extern "system" fn hook_systemtimetotzspecificlocaltime(
    tz: *const TIME_ZONE_INFORMATION,
    utc: *const SYSTEMTIME,
    local: *mut SYSTEMTIME,
) -> i32 {
    if tz.is_null() {
        shift_systemtime(utc, local, -TOKYO_BIAS_MIN) // +540
    } else {
        orig::<unsafe extern "system" fn(*const TIME_ZONE_INFORMATION, *const SYSTEMTIME, *mut SYSTEMTIME) -> i32>(
            &O_SYSTEMTIMETOTZSPECIFICLOCALTIME,
        )(tz, utc, local)
    }
}
unsafe extern "system" fn hook_tzspecificlocaltimetosystemtime(
    tz: *const TIME_ZONE_INFORMATION,
    local: *const SYSTEMTIME,
    utc: *mut SYSTEMTIME,
) -> i32 {
    if tz.is_null() {
        shift_systemtime(local, utc, TOKYO_BIAS_MIN) // -540
    } else {
        orig::<unsafe extern "system" fn(*const TIME_ZONE_INFORMATION, *const SYSTEMTIME, *mut SYSTEMTIME) -> i32>(
            &O_TZSPECIFICLOCALTIMETOSYSTEMTIME,
        )(tz, local, utc)
    }
}
unsafe extern "system" fn hook_getlocaltime(out: *mut SYSTEMTIME) {
    let mut utc = SYSTEMTIME::default();
    GetSystemTime(&mut utc);
    shift_systemtime(&utc, out, -TOKYO_BIAS_MIN);
}

// ---------------------------------------------------------------- 日期 / 时间 / 数字格式

/// 通用 " W 版本实现 → CP932 ANSI 缓冲" 适配器（用于 GetDateFormatA 等）。
unsafe fn wide_result_to_ansi(
    mut call_w: impl FnMut(*mut u16, i32) -> i32,
    out: *mut u8,
    cch: i32,
) -> i32 {
    let mut buf = [0u16; 512];
    let n = call_w(buf.as_mut_ptr(), buf.len() as i32);
    if n <= 0 {
        return 0;
    }
    let chars = (n - 1) as usize;
    let cv = orig::<unsafe extern "system" fn(u32, u32, *const u16, i32, *mut u8, i32, *const u8, *mut i32) -> i32>(
        &O_WC2MB,
    );
    let bytes = cv(CP_932, 0, buf.as_ptr(), chars as i32, std::ptr::null_mut(), 0, std::ptr::null(), std::ptr::null_mut());
    if bytes <= 0 {
        return 0;
    }
    let needed = bytes + 1;
    if out.is_null() || cch == 0 {
        return needed;
    }
    if cch < needed {
        return 0;
    }
    let written = cv(CP_932, 0, buf.as_ptr(), chars as i32, out, cch - 1, std::ptr::null(), std::ptr::null_mut());
    if written <= 0 {
        return 0;
    }
    *out.add(written as usize) = 0;
    written + 1
}

/// 把 CP932 ANSI 模板转成宽字符串；失败返回 None。
unsafe fn ansi_opt_to_wide(p: *const u8) -> Option<Vec<u16>> {
    if p.is_null() {
        return None;
    }
    let len = crate::c_str_len(p) + 1;
    let mut w = vec![0u16; len + 1];
    let n = orig::<unsafe extern "system" fn(u32, u32, *const u8, i32, *mut u16, i32) -> i32>(&O_MB2WC)(
        CP_932, 0, p, len as i32, w.as_mut_ptr(), (len + 1) as i32,
    );
    if n <= 0 {
        return None;
    }
    w.truncate(n as usize);
    Some(w)
}

unsafe extern "system" fn hook_getdateformatw(
    lcid: u32,
    flags: u32,
    date: *const SYSTEMTIME,
    fmt: *const u16,
    out: *mut u16,
    cch: i32,
) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *const SYSTEMTIME, *const u16, *mut u16, i32) -> i32>(&O_GETDATEFORMATW)(
        map_lcid(lcid), flags, date, fmt, out, cch,
    )
}
unsafe extern "system" fn hook_getdateformata(
    lcid: u32,
    flags: u32,
    date: *const SYSTEMTIME,
    fmt: *const u8,
    out: *mut u8,
    cch: i32,
) -> i32 {
    let wfmt = ansi_opt_to_wide(fmt);
    let ow = orig::<unsafe extern "system" fn(u32, u32, *const SYSTEMTIME, *const u16, *mut u16, i32) -> i32>(&O_GETDATEFORMATW);
    wide_result_to_ansi(
        |b, n| ow(map_lcid(lcid), flags, date, wfmt.as_ref().map(|v| v.as_ptr()).unwrap_or(std::ptr::null()), b, n),
        out,
        cch,
    )
}
unsafe extern "system" fn hook_getdateformatex(
    name: *const u16,
    flags: u32,
    date: *const SYSTEMTIME,
    fmt: *const u16,
    out: *mut u16,
    cch: i32,
    cal: *const u16,
) -> i32 {
    orig::<unsafe extern "system" fn(*const u16, u32, *const SYSTEMTIME, *const u16, *mut u16, i32, *const u16) -> i32>(
        &O_GETDATEFORMATEX,
    )(map_name(name), flags, date, fmt, out, cch, cal)
}
unsafe extern "system" fn hook_gettimeformatw(
    lcid: u32,
    flags: u32,
    st: *const SYSTEMTIME,
    fmt: *const u16,
    out: *mut u16,
    cch: i32,
) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *const SYSTEMTIME, *const u16, *mut u16, i32) -> i32>(&O_GETTIMEFORMATW)(
        map_lcid(lcid), flags, st, fmt, out, cch,
    )
}
unsafe extern "system" fn hook_gettimeformata(
    lcid: u32,
    flags: u32,
    st: *const SYSTEMTIME,
    fmt: *const u8,
    out: *mut u8,
    cch: i32,
) -> i32 {
    let wfmt = ansi_opt_to_wide(fmt);
    let ow = orig::<unsafe extern "system" fn(u32, u32, *const SYSTEMTIME, *const u16, *mut u16, i32) -> i32>(&O_GETTIMEFORMATW);
    wide_result_to_ansi(
        |b, n| ow(map_lcid(lcid), flags, st, wfmt.as_ref().map(|v| v.as_ptr()).unwrap_or(std::ptr::null()), b, n),
        out,
        cch,
    )
}
unsafe extern "system" fn hook_gettimeformatex(
    name: *const u16,
    flags: u32,
    st: *const SYSTEMTIME,
    fmt: *const u16,
    out: *mut u16,
    cch: i32,
) -> i32 {
    orig::<unsafe extern "system" fn(*const u16, u32, *const SYSTEMTIME, *const u16, *mut u16, i32) -> i32>(&O_GETTIMEFORMATEX)(
        map_name(name), flags, st, fmt, out, cch,
    )
}

unsafe fn ansiz_to_wide_z(p: *const u8) -> Option<Vec<u16>> {
    if p.is_null() {
        return None;
    }
    let len = crate::c_str_len(p) + 1;
    let mut w = vec![0u16; len + 2];
    let cv = orig::<unsafe extern "system" fn(u32, u32, *const u8, i32, *mut u16, i32) -> i32>(&O_MB2WC);
    let n = cv(CP_932, 0, p, len as i32, w.as_mut_ptr(), (len + 2) as i32);
    if n <= 0 {
        return None;
    }
    w.truncate(n as usize);
    Some(w)
}

unsafe extern "system" fn hook_getnumberformatw(
    lcid: u32,
    flags: u32,
    value: *const u16,
    fmt: *const c_void,
    out: *mut u16,
    cch: i32,
) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *const u16, *const c_void, *mut u16, i32) -> i32>(&O_GETNUMBERFORMATW)(
        map_lcid(lcid), flags, value, fmt, out, cch,
    )
}
unsafe extern "system" fn hook_getnumberformata(
    lcid: u32,
    flags: u32,
    value: *const u8,
    fmt: *const c_void,
    out: *mut u8,
    cch: i32,
) -> i32 {
    if !fmt.is_null() {
        return orig::<unsafe extern "system" fn(u32, u32, *const u8, *const c_void, *mut u8, i32) -> i32>(&O_GETNUMBERFORMATA)(
            map_lcid(lcid), flags, value, fmt, out, cch,
        );
    }
    let wv = match ansiz_to_wide_z(value) {
        Some(v) => v,
        None => return 0,
    };
    let ow = orig::<unsafe extern "system" fn(u32, u32, *const u16, *const c_void, *mut u16, i32) -> i32>(&O_GETNUMBERFORMATW);
    wide_result_to_ansi(|b, n| ow(map_lcid(lcid), flags, wv.as_ptr(), std::ptr::null(), b, n), out, cch)
}
unsafe extern "system" fn hook_getnumberformatex(
    name: *const u16,
    flags: u32,
    value: *const u16,
    fmt: *const c_void,
    out: *mut u16,
    cch: i32,
) -> i32 {
    orig::<unsafe extern "system" fn(*const u16, u32, *const u16, *const c_void, *mut u16, i32) -> i32>(&O_GETNUMBERFORMATEX)(
        map_name(name), flags, value, fmt, out, cch,
    )
}
unsafe extern "system" fn hook_getcurrencyformatw(
    lcid: u32,
    flags: u32,
    value: *const u16,
    fmt: *const c_void,
    out: *mut u16,
    cch: i32,
) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *const u16, *const c_void, *mut u16, i32) -> i32>(&O_GETCURRENCYFORMATW)(
        map_lcid(lcid), flags, value, fmt, out, cch,
    )
}
unsafe extern "system" fn hook_getcurrencyformata(
    lcid: u32,
    flags: u32,
    value: *const u8,
    fmt: *const c_void,
    out: *mut u8,
    cch: i32,
) -> i32 {
    if !fmt.is_null() {
        return orig::<unsafe extern "system" fn(u32, u32, *const u8, *const c_void, *mut u8, i32) -> i32>(&O_GETCURRENCYFORMATA)(
            map_lcid(lcid), flags, value, fmt, out, cch,
        );
    }
    let wv = match ansiz_to_wide_z(value) {
        Some(v) => v,
        None => return 0,
    };
    let ow = orig::<unsafe extern "system" fn(u32, u32, *const u16, *const c_void, *mut u16, i32) -> i32>(&O_GETCURRENCYFORMATW);
    wide_result_to_ansi(|b, n| ow(map_lcid(lcid), flags, wv.as_ptr(), std::ptr::null(), b, n), out, cch)
}
unsafe extern "system" fn hook_getcurrencyformatex(
    name: *const u16,
    flags: u32,
    value: *const u16,
    fmt: *const c_void,
    out: *mut u16,
    cch: i32,
) -> i32 {
    orig::<unsafe extern "system" fn(*const u16, u32, *const u16, *const c_void, *mut u16, i32) -> i32>(&O_GETCURRENCYFORMATEX)(
        map_name(name), flags, value, fmt, out, cch,
    )
}

// ---------------------------------------------------------------- 比较 / 映射 / 字符类型

unsafe extern "system" fn hook_comparestringw(
    lcid: u32,
    flags: u32,
    s1: *const u16,
    c1: i32,
    s2: *const u16,
    c2: i32,
) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *const u16, i32, *const u16, i32) -> i32>(&O_COMPARESTRINGW)(
        map_lcid(lcid), flags, s1, c1, s2, c2,
    )
}

/// CP932 ANSI → UTF-16（cch = -1 表示 NUL 结尾）。
unsafe fn ansi_to_wide_cch(src: *const u8, cch: i32) -> Option<Vec<u16>> {
    let cv = orig::<unsafe extern "system" fn(u32, u32, *const u8, i32, *mut u16, i32) -> i32>(&O_MB2WC);
    if src.is_null() {
        return None;
    }
    if cch == 0 {
        return Some(Vec::new());
    }
    let bytes = if cch < 0 { crate::c_str_len(src) + 1 } else { cch as usize };
    let n = cv(CP_932, 0, src, bytes as i32, std::ptr::null_mut(), 0);
    if n <= 0 {
        return None;
    }
    let mut w = vec![0u16; n as usize];
    let got = cv(CP_932, 0, src, bytes as i32, w.as_mut_ptr(), n);
    if got <= 0 {
        return None;
    }
    w.truncate(got as usize);
    Some(w)
}

unsafe extern "system" fn hook_comparestringa(
    lcid: u32,
    flags: u32,
    s1: *const u8,
    c1: i32,
    s2: *const u8,
    c2: i32,
) -> i32 {
    let w1 = match ansi_to_wide_cch(s1, c1) {
        Some(v) => v,
        None => return 0,
    };
    let w2 = match ansi_to_wide_cch(s2, c2) {
        Some(v) => v,
        None => return 0,
    };
    let ow = orig::<unsafe extern "system" fn(u32, u32, *const u16, i32, *const u16, i32) -> i32>(&O_COMPARESTRINGW);
    let n1 = if c1 < 0 { -1 } else { w1.len() as i32 };
    let n2 = if c2 < 0 { -1 } else { w2.len() as i32 };
    ow(map_lcid(lcid), flags, w1.as_ptr(), n1, w2.as_ptr(), n2)
}

unsafe extern "system" fn hook_comparestringex(
    name: *const u16,
    flags: u32,
    s1: *const u16,
    c1: i32,
    s2: *const u16,
    c2: i32,
    version: *const c_void,
    reserved: *const c_void,
    sysloc: *const c_void,
) -> i32 {
    orig::<unsafe extern "system" fn(*const u16, u32, *const u16, i32, *const u16, i32, *const c_void, *const c_void, *const c_void) -> i32>(
        &O_COMPARESTRINGEX,
    )(map_name(name), flags, s1, c1, s2, c2, version, reserved, sysloc)
}

unsafe extern "system" fn hook_lcmapstringw(
    lcid: u32,
    flags: u32,
    src: *const u16,
    cch_src: i32,
    dst: *mut u16,
    cch_dst: i32,
) -> i32 {
    orig::<unsafe extern "system" fn(u32, u32, *const u16, i32, *mut u16, i32) -> i32>(&O_LCMAPSTRINGW)(
        map_lcid(lcid), flags, src, cch_src, dst, cch_dst,
    )
}

unsafe extern "system" fn hook_lcmapstringex(
    name: *const u16,
    flags: u32,
    src: *const u16,
    cch_src: i32,
    dst: *mut u16,
    cch_dst: i32,
    version: *const c_void,
    reserved: *const c_void,
    sysloc: *const c_void,
) -> i32 {
    orig::<unsafe extern "system" fn(*const u16, u32, *const u16, i32, *mut u16, i32, *const c_void, *const c_void, *const c_void) -> i32>(
        &O_LCMAPSTRINGEX,
    )(map_name(name), flags, src, cch_src, dst, cch_dst, version, reserved, sysloc)
}

unsafe extern "system" fn hook_lcmapstringa(
    lcid: u32,
    flags: u32,
    src: *const u8,
    cch_src: i32,
    dst: *mut u8,
    cch_dst: i32,
) -> i32 {
    // 排序键（LCMAP_SORTKEY）直接回退原始实现，避免破坏二进制排序键语义。
    if flags & 0x0000_0400 != 0 {
        return orig::<unsafe extern "system" fn(u32, u32, *const u8, i32, *mut u8, i32) -> i32>(&O_LCMAPSTRINGA)(
            map_lcid(lcid), flags, src, cch_src, dst, cch_dst,
        );
    }
    let w = match ansi_to_wide_cch(src, cch_src) {
        Some(v) => v,
        None => return 0,
    };
    let ow = orig::<unsafe extern "system" fn(u32, u32, *const u16, i32, *mut u16, i32) -> i32>(&O_LCMAPSTRINGW);
    let cch_w = if cch_src < 0 { -1 } else { w.len() as i32 };
    let n = ow(map_lcid(lcid), flags, w.as_ptr(), cch_w, std::ptr::null_mut(), 0);
    if n <= 0 {
        return 0;
    }
    let mut buf = vec![0u16; n as usize + 1];
    let got = ow(map_lcid(lcid), flags, w.as_ptr(), cch_w, buf.as_mut_ptr(), n);
    if got <= 0 {
        return 0;
    }
    let cv = orig::<unsafe extern "system" fn(u32, u32, *const u16, i32, *mut u8, i32, *const u8, *mut i32) -> i32>(
        &O_WC2MB,
    );
    let bytes = cv(CP_932, 0, buf.as_ptr(), got, std::ptr::null_mut(), 0, std::ptr::null(), std::ptr::null_mut());
    if bytes <= 0 {
        return 0;
    }
    if dst.is_null() || cch_dst == 0 {
        return bytes;
    }
    if cch_dst < bytes {
        return 0;
    }
    cv(CP_932, 0, buf.as_ptr(), got, dst, cch_dst, std::ptr::null(), std::ptr::null_mut())
}

// ---------------------------------------------------------------- 系统指标

unsafe extern "system" fn hook_getsystemmetrics(index: i32) -> i32 {
    if index == 42 {
        return 1; // SM_DBCSENABLED
    }
    orig::<unsafe extern "system" fn(i32) -> i32>(&O_GETSYSTEMMETRICS)(index)
}

// ---------------------------------------------------------------- Rtl ANSI/Unicode 转换（Shift-JIS 路径的底层）

unsafe extern "system" fn hook_rtl_ansi_to_unicode(
    dst: *mut UNICODE_STRING,
    src: *const ANSI_STRING,
    alloc: u8,
) -> i32 {
    if dst.is_null() || src.is_null() {
        return -1073741811i32 /* STATUS_INVALID_PARAMETER */; // STATUS_INVALID_PARAMETER
    }
    let s = &*src;
    let bytes = s.Length as usize;
    let bytes_in = if bytes == 0 || s.Buffer.is_null() { 0 } else { bytes };
    let cv = orig::<unsafe extern "system" fn(u32, u32, *const u8, i32, *mut u16, i32) -> i32>(&O_MB2WC);
    let chars_needed: usize = if bytes_in == 0 {
        0
    } else {
        let n = cv(CP_932, 0, s.Buffer, bytes_in as i32, std::ptr::null_mut(), 0);
        if n <= 0 {
            return -1073741811i32 /* STATUS_INVALID_PARAMETER */;
        }
        n as usize
    };
    let total_bytes = (chars_needed + 1) * 2;
    if total_bytes > u16::MAX as usize {
        return -1073741562i32 /* STATUS_STRING_TOO_LONG */; // STATUS_STRING_TOO_LONG 的近似错误
    }
    let d = &mut *dst;
    let target: *mut u16;
    if alloc != 0 {
        let buf = RtlAllocateHeap(GetProcessHeap(), 0, total_bytes) as *mut u16;
        if buf.is_null() {
            return -1073741801i32 /* STATUS_NO_MEMORY */; // STATUS_NO_MEMORY
        }
        d.Buffer = buf;
        d.MaximumLength = total_bytes as u16;
        target = buf;
    } else {
        if d.MaximumLength < total_bytes as u16 {
            return -2147483643i32 /* STATUS_BUFFER_OVERFLOW */; // STATUS_BUFFER_OVERFLOW
        }
        target = d.Buffer;
        if target.is_null() && total_bytes > 2 {
            return -1073741811i32 /* STATUS_INVALID_PARAMETER */;
        }
    }
    if bytes_in > 0 && !target.is_null() {
        cv(CP_932, 0, s.Buffer, bytes_in as i32, target, chars_needed as i32);
    }
    if !target.is_null() {
        *target.add(chars_needed) = 0;
    }
    d.Length = (chars_needed * 2) as u16;
    0
}

unsafe extern "system" fn hook_rtl_unicode_to_ansi(
    dst: *mut ANSI_STRING,
    src: *const UNICODE_STRING,
    alloc: u8,
) -> i32 {
    if dst.is_null() || src.is_null() {
        return -1073741811i32 /* STATUS_INVALID_PARAMETER */;
    }
    let s = &*src;
    let wchars = (s.Length / 2) as usize;
    let cv = orig::<unsafe extern "system" fn(u32, u32, *const u16, i32, *mut u8, i32, *const u8, *mut i32) -> i32>(
        &O_WC2MB,
    );
    let bytes_needed: usize = if wchars == 0 || s.Buffer.is_null() {
        0
    } else {
        let n = cv(CP_932, 0, s.Buffer, wchars as i32, std::ptr::null_mut(), 0, std::ptr::null(), std::ptr::null_mut());
        if n <= 0 {
            return -1073741811i32 /* STATUS_INVALID_PARAMETER */;
        }
        n as usize
    };
    let total_bytes = bytes_needed + 1;
    if total_bytes > u16::MAX as usize {
        return -1073741562i32 /* STATUS_STRING_TOO_LONG */;
    }
    let d = &mut *dst;
    let target: *mut u8;
    if alloc != 0 {
        let buf = RtlAllocateHeap(GetProcessHeap(), 0, total_bytes) as *mut u8;
        if buf.is_null() {
            return -1073741801i32 /* STATUS_NO_MEMORY */;
        }
        d.Buffer = buf;
        d.MaximumLength = total_bytes as u16;
        target = buf;
    } else {
        if d.MaximumLength < total_bytes as u16 {
            return -2147483643i32 /* STATUS_BUFFER_OVERFLOW */;
        }
        target = d.Buffer;
        if target.is_null() && total_bytes > 1 {
            return -1073741811i32 /* STATUS_INVALID_PARAMETER */;
        }
    }
    if wchars > 0 && !target.is_null() {
        cv(CP_932, 0, s.Buffer, wchars as i32, target, bytes_needed as i32, std::ptr::null(), std::ptr::null_mut());
    }
    if !target.is_null() {
        *target.add(bytes_needed) = 0;
    }
    d.Length = bytes_needed as u16;
    0
}

// ---------------------------------------------------------------- 安装

/// 返回值：1=成功安装；0=该 Windows 版本没有此导出（跳过，不计失败）；-1=安装失败（记入失败列表）。
unsafe fn hook_api(module: &str, name: &str, repl: *const c_void, slot: &AtomicUsize, failures: &mut Vec<String>) -> i32 {
    // 诊断/兼容开关：环境变量 GTBOX_OWN_LOCALE_SKIP 用逗号列出要跳过的导出名或模块名。
    if let Ok(skip) = std::env::var("GTBOX_OWN_LOCALE_SKIP") {
        if !skip.is_empty() && skip.split(',').any(|x| x == name || x == module) {
            return 0;
        }
    }
    let mw = crate::to_wide_z(module);
    // GetProcAddress 只接受 ANSI 导出名（LPCSTR），必须传单字节 NUL 结尾串，不能传 UTF-16。
    let mut nb = name.as_bytes().to_vec();
    nb.push(0);
    let mut addr: *const c_void = std::ptr::null();
    let hmod = GetModuleHandleW(mw.as_ptr());
    if !hmod.is_null() {
        addr = GetProcAddress(hmod, nb.as_ptr());
    }
    if addr.is_null() && module != "kernel32.dll" {
        // 某些系统上 NLS 导出只在 kernel32（转发或真实实现），回退查找一次。
        let alt = crate::to_wide_z("kernel32.dll");
        let hm = GetModuleHandleW(alt.as_ptr());
        if !hm.is_null() {
            addr = GetProcAddress(hm, nb.as_ptr());
        }
    }
    if addr.is_null() {
        return 0; // 此系统不存在该导出：跳过，不算 Hook 失败
    }
    match detour::install(addr as *mut u8, repl as *const u8) {
        Ok(orig_addr) => {
            slot.store(orig_addr as usize, Ordering::Relaxed);
            1
        }
        Err(e) => {
            failures.push(format!("{}!{}: {}", module, name, e));
            -1
        }
    }
}

/// 安装全部 Hook，返回 (成功数, 失败列表)。
pub unsafe fn install_all() -> (usize, Vec<String>) {
    let mut f: Vec<String> = Vec::new();
    let mut ok = 0usize;
    macro_rules! kb {
        ($name:literal, $hook:ident, $slot:ident) => {
            if hook_api("kernelbase.dll", $name, $hook as *const () as *const c_void, &$slot, &mut f) > 0 {
                ok += 1;
            }
        };
    }
    macro_rules! in_mod {
        ($mod_:literal, $name:literal, $hook:ident, $slot:ident) => {
            if hook_api($mod_, $name, $hook as *const () as *const c_void, &$slot, &mut f) > 0 {
                ok += 1;
            }
        };
    }
    kb!("GetACP", hook_getacp, O_GETACP);
    kb!("GetOEMCP", hook_getoemcp, O_GETOEMCP);
    kb!("IsValidCodePage", hook_isvalidcodepage, O_ISVALIDCODEPAGE);
    kb!("GetCPInfo", hook_getcpinfo, O_GETCPINFO);
    kb!("GetCPInfoExW", hook_getcpinfoexw, O_GETCPINFOEXW);
    kb!("GetCPInfoExA", hook_getcpinfoexa, O_GETCPINFOEXA);
    kb!("IsDBCSLeadByte", hook_isdbcsleadbyte, O_ISDBCSLEADBYTE);
    kb!("IsDBCSLeadByteEx", hook_isdbcsleadbyteex, O_ISDBCSLEADBYTEEX);
    kb!("MultiByteToWideChar", hook_mb2wc, O_MB2WC);
    kb!("WideCharToMultiByte", hook_wc2mb, O_WC2MB);
    kb!("GetLocaleInfoW", hook_getlocaleinfow, O_GETLOCALEINFOW);
    kb!("GetLocaleInfoA", hook_getlocaleinfoa, O_GETLOCALEINFOA);
    kb!("GetLocaleInfoEx", hook_getlocaleinfoexw, O_GETLOCALEINFOEXW);
    kb!("GetUserDefaultLCID", hook_getuserdefaultlcid, O_GETUSERDEFAULTLCID);
    kb!("GetSystemDefaultLCID", hook_getsysdefaultlcid, O_GETSYSTEMDEFAULTLCID);
    kb!("GetThreadLocale", hook_getthreadlocale, O_GETTHREADLOCALE);
    kb!("SetThreadLocale", hook_setthreadlocale, O_SETTHREADLOCALE);
    kb!("GetUserDefaultLangID", hook_getuserdefaultlangid, O_GETUSERDEFAULTLANGID);
    kb!("GetSystemDefaultLangID", hook_getsysdefaultlangid, O_GETSYSTEMDEFAULTLANGID);
    kb!("GetUserDefaultUILanguage", hook_getuserdefaultuilanguage, O_GETUSERDEFAULTUILANGUAGE);
    kb!("GetSystemDefaultUILanguage", hook_getsysdefaultuilanguage, O_GETSYSTEMDEFAULTUILANGUAGE);
    kb!("GetThreadUILanguage", hook_getthreaduilanguage, O_GETTHREADUILANGUAGE);
    kb!("SetThreadUILanguage", hook_setthreaduilanguage, O_SETTHREADUILANGUAGE);
    kb!("GetUserDefaultLocaleName", hook_getuserdefaultlocalename, O_GETUSERDEFAULTLOCALENAME);
    kb!("GetSystemDefaultLocaleName", hook_getsysdefaultlocalename, O_GETSYSTEMDEFAULTLOCALENAME);
    kb!("LocaleNameToLCID", hook_localenametolcid, O_LOCALENAMETOLCID);
    kb!("LCIDToLocaleName", hook_lcidtolocalename, O_LCIDTOLOCALENAME);
    kb!("IsValidLocale", hook_isvalidlocale, O_ISVALIDLOCALE);
    kb!("GetThreadPreferredUILanguages", hook_getthreadpreferred, O_GETTHREADPREFERREDUILANGUAGES);
    kb!("GetUserPreferredUILanguages", hook_getuserpreferred, O_GETUSERPREFERREDUILANGUAGES);
    kb!("GetSystemPreferredUILanguages", hook_getsyspreferred, O_GETSYSTEMPREFERREDUILANGUAGES);
    kb!("GetUserGeoID", hook_getusergeoid, O_GETUSERGEOID);
    kb!("GetTimeZoneInformation", hook_gettimezoneinformation, O_GETTIMEZONEINFORMATION);
    kb!("GetDynamicTimeZoneInformation", hook_getdynamictimezoneinformation, O_GETDYNAMICTIMEZONEINFORMATION);
    kb!("GetTimeZoneInformationForYear", hook_gettimezoneinformationforyear, O_GETTIMEZONEINFORMATIONFORYEAR);
    kb!("SystemTimeToTzSpecificLocalTime", hook_systemtimetotzspecificlocaltime, O_SYSTEMTIMETOTZSPECIFICLOCALTIME);
    kb!("TzSpecificLocalTimeToSystemTime", hook_tzspecificlocaltimetosystemtime, O_TZSPECIFICLOCALTIMETOSYSTEMTIME);
    kb!("GetLocalTime", hook_getlocaltime, O_GETLOCALTIME);
    kb!("GetDateFormatW", hook_getdateformatw, O_GETDATEFORMATW);
    kb!("GetDateFormatA", hook_getdateformata, O_GETDATEFORMATA);
    kb!("GetDateFormatEx", hook_getdateformatex, O_GETDATEFORMATEX);
    kb!("GetTimeFormatW", hook_gettimeformatw, O_GETTIMEFORMATW);
    kb!("GetTimeFormatA", hook_gettimeformata, O_GETTIMEFORMATA);
    kb!("GetTimeFormatEx", hook_gettimeformatex, O_GETTIMEFORMATEX);
    kb!("GetNumberFormatW", hook_getnumberformatw, O_GETNUMBERFORMATW);
    kb!("GetNumberFormatA", hook_getnumberformata, O_GETNUMBERFORMATA);
    kb!("GetNumberFormatEx", hook_getnumberformatex, O_GETNUMBERFORMATEX);
    kb!("GetCurrencyFormatW", hook_getcurrencyformatw, O_GETCURRENCYFORMATW);
    kb!("GetCurrencyFormatA", hook_getcurrencyformata, O_GETCURRENCYFORMATA);
    kb!("GetCurrencyFormatEx", hook_getcurrencyformatex, O_GETCURRENCYFORMATEX);
    kb!("CompareStringW", hook_comparestringw, O_COMPARESTRINGW);
    kb!("CompareStringA", hook_comparestringa, O_COMPARESTRINGA);
    kb!("CompareStringEx", hook_comparestringex, O_COMPARESTRINGEX);
    kb!("LCMapStringW", hook_lcmapstringw, O_LCMAPSTRINGW);
    kb!("LCMapStringA", hook_lcmapstringa, O_LCMAPSTRINGA);
    kb!("LCMapStringEx", hook_lcmapstringex, O_LCMAPSTRINGEX);
    in_mod!("user32.dll", "GetSystemMetrics", hook_getsystemmetrics, O_GETSYSTEMMETRICS);
    in_mod!("ntdll.dll", "RtlAnsiStringToUnicodeString", hook_rtl_ansi_to_unicode, O_RTLANSISTRINGTOUNICODESTRING);
    in_mod!("ntdll.dll", "RtlUnicodeStringToAnsiString", hook_rtl_unicode_to_ansi, O_RTLUNICODESTRINGTOANSISTRING);
    (ok, f)
}
