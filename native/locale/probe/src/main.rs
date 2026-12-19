//! GTBox 自研日区启动「原生探针」（x86 / x64 控制台程序）。
//! 由 GTBox 自己的启动器注入 Hook DLL 后运行；直接运行时输出的是系统原始值，可作对照。
//! 探针会真实调用代码页、区域信息、日期/货币格式、时区/本地时间和 Shift-JIS(CreateFileA) 路径。

use std::ffi::c_void;

type BOOL = i32;

#[repr(C)]
#[derive(Clone, Copy, Default)]
struct SYSTEMTIME {
    wYear: u16,
    wMonth: u16,
    wDayOfWeek: u16,
    wDay: u16,
    wHour: u16,
    wMinute: u16,
    wSecond: u16,
    wMilliseconds: u16,
}

#[repr(C)]
#[derive(Clone, Copy)]
struct TIME_ZONE_INFORMATION {
    Bias: i32,
    StandardName: [u16; 32],
    StandardDate: SYSTEMTIME,
    StandardBias: i32,
    DaylightName: [u16; 32],
    DaylightDate: SYSTEMTIME,
    DaylightBias: i32,
}

#[link(name = "kernel32")]
extern "system" {
    fn GetACP() -> u32;
    fn GetOEMCP() -> u32;
    fn GetUserDefaultLCID() -> u32;
    fn GetSystemDefaultLCID() -> u32;
    fn GetUserDefaultLangID() -> u16;
    fn GetUserDefaultUILanguage() -> u16;
    fn GetLocaleInfoW(lcid: u32, lctype: u32, data: *mut u16, cch: i32) -> i32;
    fn GetLocaleInfoA(lcid: u32, lctype: u32, data: *mut u8, cch: i32) -> i32;
    fn MultiByteToWideChar(cp: u32, flags: u32, src: *const u8, cb: i32, dst: *mut u16, cch: i32) -> i32;
    fn WideCharToMultiByte(cp: u32, flags: u32, src: *const u16, cch: i32, dst: *mut u8, cb: i32, def: *const u8, used: *mut i32) -> i32;
    fn GetTimeZoneInformation(out: *mut TIME_ZONE_INFORMATION) -> u32;
    fn GetLocalTime(out: *mut SYSTEMTIME);
    fn GetSystemTime(out: *mut SYSTEMTIME);
    fn GetDateFormatW(lcid: u32, flags: u32, date: *const SYSTEMTIME, fmt: *const u16, out: *mut u16, cch: i32) -> i32;
    fn GetTimeFormatW(lcid: u32, flags: u32, st: *const SYSTEMTIME, fmt: *const u16, out: *mut u16, cch: i32) -> i32;
    fn GetCurrencyFormatW(lcid: u32, flags: u32, value: *const u16, fmt: *const c_void, out: *mut u16, cch: i32) -> i32;
    fn GetCurrentDirectoryW(n: u32, buf: *mut u16) -> u32;
    fn CreateDirectoryA(path: *const u8, sa: *const c_void) -> BOOL;
    fn CreateFileA(name: *const u8, access: u32, share: u32, sa: *const c_void, disp: u32, flags: u32, template: *mut c_void) -> *mut c_void;
    fn CreateFileW(name: *const u16, access: u32, share: u32, sa: *const c_void, disp: u32, flags: u32, template: *mut c_void) -> *mut c_void;
    fn WriteFile(h: *mut c_void, buf: *const u8, n: u32, written: *mut u32, overlapped: *mut c_void) -> BOOL;
    fn ReadFile(h: *mut c_void, buf: *mut u8, n: u32, read: *mut u32, overlapped: *mut c_void) -> BOOL;
    fn GetFileAttributesW(name: *const u16) -> u32;
    fn CloseHandle(h: *mut c_void) -> BOOL;
    fn GetLastError() -> u32;
}

unsafe fn read_wide_z(p: *const u16) -> String {
    let mut v = Vec::new();
    let mut i = 0;
    while *p.add(i) != 0 && i < 2048 {
        v.push(*p.add(i));
        i += 1;
    }
    String::from_utf16_lossy(&v)
}

fn wide(s: &str) -> Vec<u16> {
    let mut v: Vec<u16> = s.encode_utf16().collect();
    v.push(0);
    v
}

unsafe fn li_w(lcid: u32, lctype: u32) -> String {
    let mut b = [0u16; 256];
    let n = GetLocaleInfoW(lcid, lctype, b.as_mut_ptr(), 256);
    if n <= 1 {
        return format!("<rc={}>", n);
    }
    String::from_utf16_lossy(&b[..(n - 1) as usize])
}

fn main() {
    unsafe { run() }
}

unsafe fn run() {
    println!("== gtbox_locale_probe ==");
    println!("pid={}", std::process::id());
    println!("arch={}", if cfg!(target_pointer_width = "64") { "x64" } else { "x86" });
    println!("getAcp={}", GetACP());
    println!("getOemCp={}", GetOEMCP());
    println!("userDefaultLCID=0x{:04x}", GetUserDefaultLCID());
    println!("systemDefaultLCID=0x{:04x}", GetSystemDefaultLCID());
    println!("userDefaultLangID=0x{:04x}", GetUserDefaultLangID());
    println!("userDefaultUILanguage=0x{:04x}", GetUserDefaultUILanguage());
    println!("localeInfoW_nativeLangName={}", li_w(0x0400, 0x0000_0004));
    println!("localeInfoW_dayName1={}", li_w(0x0400, 0x0000_002A));
    println!("localeInfoW_0409_currency={}", li_w(0x0409, 0x0000_0014));
    println!("localeInfoW_0409_shortDate={}", li_w(0x0409, 0x0000_001F));
    let mut ab = [0u8; 256];
    let an = GetLocaleInfoA(0x0409, 0x0000_002A, ab.as_mut_ptr(), 256);
    let mut a_hex = String::new();
    for b in &ab[..(if an > 1 { an - 1 } else { 0 }) as usize] {
        a_hex.push_str(&format!("{:02x}", b));
    }
    println!("localeInfoA_0409_dayName1Hex={}", a_hex);

    // 代码页转换：CP_ACP 应把「日本語」转成 CP932 字节 93 FA 96 7B 8C EA
    let sample = [0x65E5u16, 0x672C, 0x8A9E];
    let mut cp = [0u8; 32];
    let n = WideCharToMultiByte(0, 0, sample.as_ptr(), 3, cp.as_mut_ptr(), 32, std::ptr::null(), std::ptr::null_mut());
    let mut cp_hex = String::new();
    for b in &cp[..(if n > 0 { n } else { 0 }) as usize] {
        cp_hex.push_str(&format!("{:02x}", b));
    }
    println!("wc2mbAcp_日本語_hex={}", cp_hex);
    let mut wb = [0u16; 16];
    let wn = MultiByteToWideChar(0, 0, cp.as_ptr(), n, wb.as_mut_ptr(), 16);
    println!("mb2wcAcp_roundtrip={}", if wn == 3 { String::from_utf16_lossy(&wb[..3]) } else { format!("<rc={}>", wn) });

    // 时区 / 本地时间
    let mut tzi: TIME_ZONE_INFORMATION = std::mem::zeroed();
    let rc = GetTimeZoneInformation(&mut tzi);
    println!("getTimeZoneInformation_rc={}", rc);
    println!("tzBias={}", tzi.Bias);
    println!("tzStandardName={}", read_wide_z(tzi.StandardName.as_ptr()));
    println!("tzDaylightName={}", read_wide_z(tzi.DaylightName.as_ptr()));
    let mut local = SYSTEMTIME::default();
    GetLocalTime(&mut local);
    let mut utc = SYSTEMTIME::default();
    GetSystemTime(&mut utc);
    println!("getLocalTime={:04}-{:02}-{:02}T{:02}:{:02}:{:02}", local.wYear, local.wMonth, local.wDay, local.wHour, local.wMinute, local.wSecond);
    println!("getSystemTime={:04}-{:02}-{:02}T{:02}:{:02}:{:02}", utc.wYear, utc.wMonth, utc.wDay, utc.wHour, utc.wMinute, utc.wSecond);

    // 日期 / 时间 / 货币格式
    let mut fmt = [0u16; 256];
    let n = GetDateFormatW(0x0400, 1, &local, std::ptr::null(), fmt.as_mut_ptr(), 256);
    println!("getDateFormatW_user_shortDate={}", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));
    let n = GetDateFormatW(0x0400, 2, &local, std::ptr::null(), fmt.as_mut_ptr(), 256);
    println!("getDateFormatW_user_longDate={}", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));
    let n = GetTimeFormatW(0x0400, 0, &local, std::ptr::null(), fmt.as_mut_ptr(), 256);
    println!("getTimeFormatW_user_time={}", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));
    let money = wide("1234.5");
    let n = GetCurrencyFormatW(0x0409, 0, money.as_ptr(), std::ptr::null(), fmt.as_mut_ptr(), 256);
    println!("getCurrencyFormatW_0409_1234_5={}", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));

    // Shift-JIS / CP932 路径：用纯 ANSI API 创建目录与文件，再用 Unicode API 读回验证
    // 目录名：日本語_テスト(dir bytes)  文件名：結果.txt
    let dir_ansi: Vec<u8> = vec![
        0x93, 0xFA, 0x96, 0x7B, 0x8C, 0xEA, 0x5F, 0x83, 0x65, 0x83, 0x58, 0x83, 0x67,
    ];
    let dir_name = "日本語_テスト";
    let mut cw = [0u16; 520];
    let cl = GetCurrentDirectoryW(520, cw.as_mut_ptr()) as usize;
    let cwd = String::from_utf16_lossy(&cw[..cl]);
    let mut dir_ansi_z = dir_ansi.clone();
    dir_ansi_z.push(0);
    let cd = CreateDirectoryA(dir_ansi_z.as_ptr(), std::ptr::null());
    println!("createDirectoryA_sjis_rc={}", cd);
    println!("createDirectoryA_sjis_lastError={}", GetLastError());

    let mut file_ansi: Vec<u8> = dir_ansi.clone();
    file_ansi.push(0x5C);
    file_ansi.extend_from_slice(&[0x8C, 0x8B, 0x89, 0xCA]); // 結果
    file_ansi.extend_from_slice(b".txt");
    let mut file_ansi_z = file_ansi.clone();
    file_ansi_z.push(0);
    let h = CreateFileA(file_ansi_z.as_ptr(), 0x4000_0000, 0, std::ptr::null(), 2, 0x80, std::ptr::null_mut());
    let mut create_a_ok = 0;
    let mut readback = String::new();
    if h as isize != -1 && !h.is_null() {
        create_a_ok = 1;
        let payload = "GTBox probe: ANSI(CreateFileA) で日本語パスを作成\n";
        let mut written: u32 = 0;
        WriteFile(h, payload.as_ptr(), payload.len() as u32, &mut written, std::ptr::null_mut());
        CloseHandle(h);
    }
    println!("createFileA_sjis_ok={}", create_a_ok);
    let wdir = format!("{}\\{}\\結果.txt", cwd, dir_name);
    let wdir_z = wide(&wdir);
    let attrs = GetFileAttributesW(wdir_z.as_ptr());
    println!("getFileAttributesW_unicode_ok={}", if attrs != 0xFFFF_FFFF { 1 } else { 0 });
    let hw = CreateFileW(wdir_z.as_ptr(), 0x8000_0000, 0, std::ptr::null(), 3, 0x80, std::ptr::null_mut());
    if hw as isize != -1 && !hw.is_null() {
        let mut buf = [0u8; 256];
        let mut got: u32 = 0;
        if ReadFile(hw, buf.as_mut_ptr(), 256, &mut got, std::ptr::null_mut()) != 0 {
            readback = String::from_utf8_lossy(&buf[..got as usize]).trim().to_string();
        }
        CloseHandle(hw);
    }
    println!("readBack_via_CreateFileW={}", readback);
    println!("== probe end ==");
}
