//! 进程内回执：Hook 安装完成后，由目标进程内的工作线程通过**真实的系统 API 导入**
//! 重新读取实际值并写成 JSON。GTBox 只有收到并校验这份回执才允许显示成功。
//! 这里所有读取都走导入表（会命中已被内联替换的 kernelbase/ntdll 入口），因此
//! 回执验证的是「Hook 真的生效」，而不是把常量抄一遍。

#![allow(non_snake_case)]

use crate::hooks::*;
use std::slice;

#[link(name = "kernel32")]
extern "system" {
    fn GetACP() -> u32;
    fn GetOEMCP() -> u32;
    fn IsValidCodePage(cp: u32) -> i32;
    fn GetCPInfo(cp: u32, out: *mut CPINFO) -> i32;
    fn IsDBCSLeadByte(b: u8) -> i32;
    fn MultiByteToWideChar(cp: u32, flags: u32, src: *const u8, cb: i32, dst: *mut u16, cch: i32) -> i32;
    fn WideCharToMultiByte(cp: u32, flags: u32, src: *const u16, cch: i32, dst: *mut u8, cb: i32, def: *const u8, used: *mut i32) -> i32;
    fn GetLocaleInfoW(lcid: u32, lctype: u32, data: *mut u16, cch: i32) -> i32;
    fn GetLocaleInfoA(lcid: u32, lctype: u32, data: *mut u8, cch: i32) -> i32;
    fn GetLocaleInfoEx(name: *const u16, lctype: u32, data: *mut u16, cch: i32) -> i32;
    fn GetUserDefaultLCID() -> u32;
    fn GetSystemDefaultLCID() -> u32;
    fn GetThreadLocale() -> u32;
    fn GetUserDefaultLangID() -> u16;
    fn GetSystemDefaultLangID() -> u16;
    fn GetUserDefaultUILanguage() -> u16;
    fn GetSystemDefaultUILanguage() -> u16;
    fn GetThreadUILanguage() -> u16;
    fn GetUserDefaultLocaleName(buf: *mut u16, cch: i32) -> i32;
    fn GetSystemDefaultLocaleName(buf: *mut u16, cch: i32) -> i32;
    fn LocaleNameToLCID(name: *const u16, flags: u32) -> u32;
    fn LCIDToLocaleName(lcid: u32, buf: *mut u16, cch: i32, flags: u32) -> i32;
    fn GetTimeZoneInformation(out: *mut TIME_ZONE_INFORMATION) -> u32;
    fn GetDynamicTimeZoneInformation(out: *mut DYNAMIC_TIME_ZONE_INFORMATION) -> u32;
    fn GetLocalTime(out: *mut SYSTEMTIME);
    fn GetSystemTime(out: *mut SYSTEMTIME);
    fn GetDateFormatW(lcid: u32, flags: u32, date: *const SYSTEMTIME, fmt: *const u16, out: *mut u16, cch: i32) -> i32;
    fn GetDateFormatA(lcid: u32, flags: u32, date: *const SYSTEMTIME, fmt: *const u8, out: *mut u8, cch: i32) -> i32;
    fn GetDateFormatEx(name: *const u16, flags: u32, date: *const SYSTEMTIME, fmt: *const u16, out: *mut u16, cch: i32, cal: *const u16) -> i32;
    fn GetTimeFormatW(lcid: u32, flags: u32, st: *const SYSTEMTIME, fmt: *const u16, out: *mut u16, cch: i32) -> i32;
    fn GetTimeFormatEx(name: *const u16, flags: u32, st: *const SYSTEMTIME, fmt: *const u16, out: *mut u16, cch: i32) -> i32;
    fn GetCurrencyFormatW(lcid: u32, flags: u32, value: *const u16, fmt: *const core::ffi::c_void, out: *mut u16, cch: i32) -> i32;
    fn GetNumberFormatW(lcid: u32, flags: u32, value: *const u16, fmt: *const core::ffi::c_void, out: *mut u16, cch: i32) -> i32;
    fn CompareStringW(lcid: u32, flags: u32, s1: *const u16, c1: i32, s2: *const u16, c2: i32) -> i32;
    fn CompareStringEx(name: *const u16, flags: u32, s1: *const u16, c1: i32, s2: *const u16, c2: i32, version: *const core::ffi::c_void, reserved: *const core::ffi::c_void, sysloc: *const core::ffi::c_void) -> i32;
    fn SystemTimeToFileTime(st: *const SYSTEMTIME, ft: *mut FILETIME) -> i32;
    fn CreateFileA(name: *const u8, access: u32, share: u32, sa: *const core::ffi::c_void, disp: u32, flags: u32, template: *mut core::ffi::c_void) -> *mut core::ffi::c_void;
    fn WriteFile(h: *mut core::ffi::c_void, buf: *const u8, n: u32, written: *mut u32, overlapped: *mut core::ffi::c_void) -> i32;
    fn GetFileAttributesW(name: *const u16) -> u32;
    fn CloseHandle(h: *mut core::ffi::c_void) -> i32;
    fn GetModuleHandleW(name: *const u16) -> *mut core::ffi::c_void;
    fn GetProcAddress(h: *mut core::ffi::c_void, name: *const u8) -> *const core::ffi::c_void;
}

#[link(name = "ntdll")]
extern "system" {
    fn RtlAnsiStringToUnicodeString(dst: *mut UNICODE_STRING, src: *const ANSI_STRING, alloc: u8) -> i32;
    fn RtlUnicodeStringToAnsiString(dst: *mut ANSI_STRING, src: *const UNICODE_STRING, alloc: u8) -> i32;
    fn RtlFreeUnicodeString(s: *mut UNICODE_STRING);
    fn RtlFreeAnsiString(s: *mut ANSI_STRING);
}

fn esc(s: &str) -> String {
    let mut o = String::with_capacity(s.len() + 2);
    o.push('"');
    for c in s.chars() {
        match c {
            '"' => o.push_str("\\\""),
            '\\' => o.push_str("\\\\"),
            '\n' => o.push_str("\\n"),
            '\r' => o.push_str("\\r"),
            '\t' => o.push_str("\\t"),
            c if (c as u32) < 0x20 => o.push_str(&format!("\\u{:04x}", c as u32)),
            c => o.push(c),
        }
    }
    o.push('"');
    o
}
fn hexs(b: &[u8]) -> String {
    let mut s = String::with_capacity(b.len() * 2);
    for x in b {
        s.push_str(&format!("{:02x}", x));
    }
    s
}
fn hex_wide(w: &[u16]) -> String {
    let mut s = String::new();
    for x in w {
        s.push_str(&format!("{:04x}", x));
    }
    s
}

unsafe fn read_wide_z(p: *const u16) -> String {
    let mut v: Vec<u16> = Vec::new();
    if p.is_null() {
        return String::new();
    }
    let mut i = 0usize;
    while *p.add(i) != 0 && i < 4096 {
        v.push(*p.add(i));
        i += 1;
    }
    String::from_utf16_lossy(&v)
}

unsafe fn cp932_to_rust(bytes: &[u8]) -> String {
    if bytes.is_empty() {
        return String::new();
    }
    let n = MultiByteToWideChar(932, 0, bytes.as_ptr(), bytes.len() as i32, std::ptr::null_mut(), 0);
    if n <= 0 {
        return String::new();
    }
    let mut w = vec![0u16; n as usize];
    MultiByteToWideChar(932, 0, bytes.as_ptr(), bytes.len() as i32, w.as_mut_ptr(), n);
    String::from_utf16_lossy(&w)
}

unsafe fn wide_buf_to_cp932(w: *const u16, chars: usize) -> Vec<u8> {
    if chars == 0 {
        return Vec::new();
    }
    let n = WideCharToMultiByte(932, 0, w, chars as i32, std::ptr::null_mut(), 0, std::ptr::null(), std::ptr::null_mut());
    if n <= 0 {
        return Vec::new();
    }
    let mut b = vec![0u8; n as usize];
    WideCharToMultiByte(932, 0, w, chars as i32, b.as_mut_ptr(), n, std::ptr::null(), std::ptr::null_mut());
    b
}

/// 调 GetLocaleInfoW 读字符串型值。
unsafe fn li_w(lcid: u32, lctype: u32) -> String {
    let mut buf = [0u16; 256];
    let n = GetLocaleInfoW(lcid, lctype, buf.as_mut_ptr(), 256);
    if n <= 1 {
        return format!("<GetLocaleInfoW rc={}>", n);
    }
    String::from_utf16_lossy(&buf[..(n - 1) as usize])
}
unsafe fn li_a_hex(lcid: u32, lctype: u32) -> (String, String) {
    let mut buf = [0u8; 512];
    let n = GetLocaleInfoA(lcid, lctype, buf.as_mut_ptr(), 512);
    if n <= 1 {
        return (format!("<rc={}>", n), String::new());
    }
    let bytes = &buf[..(n - 1) as usize];
    (hexs(bytes), cp932_to_rust(bytes))
}

unsafe fn mark(tag: &str) {
    if let Ok(lp) = std::env::var("GTBOX_OWN_LOCALE_LOG") {
        if !lp.is_empty() {
            use std::io::Write;
            if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(&lp) {
                let _ = writeln!(f, "receipt mark: {}", tag);
            }
        }
    }
}

pub unsafe fn collect(hook_dll: &str, arch: &str, hook_count: usize, hook_failures: &[String], token: &str) -> String {
    let pid = std::process::id();
    mark("enter");
    let mut j: Vec<String> = Vec::new();
    macro_rules! kv {
        ($k:literal, $v:expr) => {
            j.push(format!("{}:{}", esc($k), $v))
        };
    }
    macro_rules! ks {
        ($k:literal, $v:expr) => {
            j.push(format!("{}:{}", esc($k), esc(&$v)))
        };
    }

    kv!("schema", 1);
    kv!("pid", pid);
    ks!("token", token);
    ks!("arch", arch.to_string());
    ks!("hookDll", hook_dll.to_string());
    kv!("hookCount", hook_count);
    let fails_json: Vec<String> = hook_failures.iter().map(|s| esc(s)).collect();
    kv!("hookFailures", format!("[{}]", fails_json.join(",")));

    // --- 代码页 / 转换
    mark("before-acp");
    let acp = GetACP();
    mark("getacp-done");
    let oem = GetOEMCP();
    mark("getoemcp-done");
    kv!("getAcp", acp);
    kv!("getOemCp", oem);
    kv!("isValidCodePage932", IsValidCodePage(932));
    mark("isvalidcp-done");
    let mut cpi = std::mem::zeroed::<CPINFO>();
    let cpi_ok = GetCPInfo(0, &mut cpi) != 0;
    mark("getcpinfo-done");
    kv!("getCpInfoAcpOk", if cpi_ok { 1 } else { 0 });
    kv!("getCpInfoMaxCharSize", if cpi_ok { cpi.MaxCharSize as i64 } else { -1 });
    ks!("getCpInfoLeadBytesHex", hexs(if cpi_ok { &cpi.LeadByte[..] } else { &cpi.LeadByte[..0] }));
    mark("before-isdbcs");
    kv!("isDbcsLeadByte0x82", IsDBCSLeadByte(0x82));
    kv!("isDbcsLeadByte0x41", IsDBCSLeadByte(0x41));
    mark("isdbcs-done");

    mark("cpinfo-done");
    let sample: [u16; 3] = [0x65E5, 0x672C, 0x8A9E]; // 日本語
    let mut ansi = [0u8; 32];
    let ansi_n = WideCharToMultiByte(0, 0, sample.as_ptr(), 3, ansi.as_mut_ptr(), 32, std::ptr::null(), std::ptr::null_mut());
    let ansi_slice = if ansi_n > 0 { &ansi[..ansi_n as usize] } else { &ansi[..0] };
    ks!("wc2mbAcpJapaneseHex", hexs(ansi_slice));
    let mut back = [0u16; 16];
    let back_n = MultiByteToWideChar(0, 0, ansi_slice.as_ptr(), ansi_n, back.as_mut_ptr(), 16);
    ks!("mb2wcAcpRoundTrip", if back_n == 3 { String::from_utf16_lossy(&back[..3]) } else { format!("<rc={}>", back_n) });
    mark("wc2mb-mb2wc-done");
    let mut oemb = [0u8; 32];
    let oem_n = WideCharToMultiByte(1, 0, sample.as_ptr(), 3, oemb.as_mut_ptr(), 32, std::ptr::null(), std::ptr::null_mut());
    ks!("wc2mbOemJapaneseHex", hexs(if oem_n > 0 { &oemb[..oem_n as usize] } else { &oemb[..0] }));

    mark("cp-conversions-done");
    // --- LCID / 语言 / 区域名
    // 通过导入表实际调用（kernel32 → kernelbase 已被内联替换）。
    let lcid_user = GetUserDefaultLCID();
    let lcid_user_again = GetUserDefaultLCID();
    kv!("getUserDefaultLCID", lcid_user);
    kv!("getUserDefaultLCID_secondCall", lcid_user_again);
    kv!("getSystemDefaultLCID", GetSystemDefaultLCID());
    kv!("getThreadLocale", GetThreadLocale());
    kv!("getUserDefaultLangID", GetUserDefaultLangID());
    kv!("getSystemDefaultLangID", GetSystemDefaultLangID());
    kv!("getUserDefaultUILanguage", GetUserDefaultUILanguage());
    kv!("getSystemDefaultUILanguage", GetSystemDefaultUILanguage());
    kv!("getThreadUILanguage", GetThreadUILanguage());
    let mut nb = [0u16; 85];
    let un_n = GetUserDefaultLocaleName(nb.as_mut_ptr(), 85);
    ks!("getUserDefaultLocaleName", String::from_utf16_lossy(&nb[..(un_n.max(1) - 1) as usize]));
    let mut sb = [0u16; 85];
    let sn_n = GetSystemDefaultLocaleName(sb.as_mut_ptr(), 85);
    ks!("getSystemDefaultLocaleName", String::from_utf16_lossy(&sb[..(sn_n.max(1) - 1) as usize]));
    kv!("localeNameToLCID_jaJP", LocaleNameToLCID(crate::to_wide_z("ja-JP").as_ptr(), 0));
    let mut ln = [0u16; 85];
    let lnn = LCIDToLocaleName(0x0409, ln.as_mut_ptr(), 85, 0);
    ks!("lcidToLocaleName_0409", String::from_utf16_lossy(&ln[..(lnn.max(1) - 1) as usize]));

    // --- GetLocaleInfo 实际读取
    ks!("localeInfoW_user_nativeLangName", li_w(0x0400, 0x0000_0004));
    ks!("localeInfoW_user_dayName1", li_w(0x0400, 0x0000_002A));
    ks!("localeInfoW_0409_currency", li_w(0x0409, 0x0000_0014));
    ks!("localeInfoW_0409_shortDate", li_w(0x0409, 0x0000_001F));
    ks!("localeInfoW_0409_defaultAnsiCodePage", li_w(0x0409, 0x0000_1004));
    let mut exbuf = [0u16; 256];
    let exn = GetLocaleInfoEx(std::ptr::null(), 0x0000_0014, exbuf.as_mut_ptr(), 256);
    ks!("localeInfoEx_nameNull_currency", String::from_utf16_lossy(&exbuf[..(exn.max(1) - 1) as usize]));
    let (a_hex, a_txt) = li_a_hex(0x0409, 0x0000_002A);
    ks!("localeInfoA_0409_dayName1Hex", a_hex);
    ks!("localeInfoA_0409_dayName1Decoded", a_txt);

    mark("locale-info-done");
    // --- 日期 / 时间 / 数字格式（读实际本地时间）
    let mut local = SYSTEMTIME::default();
    GetLocalTime(&mut local);
    let mut utc = SYSTEMTIME::default();
    GetSystemTime(&mut utc);
    let mut fmt = [0u16; 256];
    let n = GetDateFormatW(0x0400, 1, &local, std::ptr::null(), fmt.as_mut_ptr(), 256);
    ks!("getDateFormatW_user_shortDate", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));
    let n = GetDateFormatW(0x0400, 2, &local, std::ptr::null(), fmt.as_mut_ptr(), 256);
    ks!("getDateFormatW_user_longDate", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));
    let n = GetTimeFormatW(0x0400, 0, &local, std::ptr::null(), fmt.as_mut_ptr(), 256);
    ks!("getTimeFormatW_user_time", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));
    let mut ab = [0u8; 256];
    let n = GetDateFormatA(0x0409, 1, &local, std::ptr::null(), ab.as_mut_ptr(), 256);
    ks!("getDateFormatA_0409_shortDateHex", hexs(if n > 1 { &ab[..(n - 1) as usize] } else { &ab[..0] }));
    ks!("getDateFormatA_0409_shortDateDecoded", cp932_to_rust(if n > 1 { &ab[..(n - 1) as usize] } else { &ab[..0] }));
    let n = GetDateFormatEx(crate::to_wide_z("ja-JP").as_ptr(), 2, &local, std::ptr::null(), fmt.as_mut_ptr(), 256, std::ptr::null());
    ks!("getDateFormatEx_jaJP_longDate", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));
    let n = GetTimeFormatEx(crate::to_wide_z("ja-JP").as_ptr(), 0, &local, std::ptr::null(), fmt.as_mut_ptr(), 256);
    ks!("getTimeFormatEx_jaJP_time", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));
    let money = crate::to_wide_z("1234.5");
    let n = GetCurrencyFormatW(0x0409, 0, money.as_ptr(), std::ptr::null(), fmt.as_mut_ptr(), 256);
    ks!("getCurrencyFormatW_0409_1234_5", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));
    let num = crate::to_wide_z("1234567.89");
    let n = GetNumberFormatW(0x0409, 0, num.as_ptr(), std::ptr::null(), fmt.as_mut_ptr(), 256);
    ks!("getNumberFormatW_0409_1234567_89", String::from_utf16_lossy(&fmt[..(n.max(1) - 1) as usize]));
    let cmp = CompareStringW(0x0409, 0, [0x3042u16].as_ptr(), 1, [0x3044u16].as_ptr(), 1);
    kv!("compareStringW_0409_hiragana", cmp);
    let cmp2 = CompareStringEx(std::ptr::null(), 0, [0x3042u16].as_ptr(), 1, [0x3044u16].as_ptr(), 1, std::ptr::null(), std::ptr::null(), std::ptr::null());
    kv!("compareStringEx_null_hiragana", cmp2);

    mark("formats-done");
    // --- 时区 / 本地时间差
    let mut tzi: TIME_ZONE_INFORMATION = std::mem::zeroed();
    let tzr = GetTimeZoneInformation(&mut tzi);
    kv!("getTimeZoneInformation_rc", tzr);
    kv!("tzBias", tzi.Bias);
    kv!("tzStandardBias", tzi.StandardBias);
    kv!("tzDaylightBias", tzi.DaylightBias);
    ks!("tzStandardName", read_wide_z(tzi.StandardName.as_ptr()));
    ks!("tzDaylightName", read_wide_z(tzi.DaylightName.as_ptr()));
    kv!("tzStandardDateIsZero", if tzi.StandardDate.wYear == 0 && tzi.StandardDate.wMonth == 0 { 1 } else { 0 });
    let mut dtzi: DYNAMIC_TIME_ZONE_INFORMATION = std::mem::zeroed();
    let dzr = GetDynamicTimeZoneInformation(&mut dtzi);
    kv!("getDynamicTimeZoneInformation_rc", dzr);
    ks!("dynamicTzKeyName", read_wide_z(dtzi.TimeZoneKeyName.as_ptr()));
    kv!("dynamicTzBias", dtzi.TZI.Bias);
    let mut lf = FILETIME { dwLowDateTime: 0, dwHighDateTime: 0 };
    let mut uf = FILETIME { dwLowDateTime: 0, dwHighDateTime: 0 };
    SystemTimeToFileTime(&local, &mut lf);
    SystemTimeToFileTime(&utc, &mut uf);
    let lv = ((lf.dwHighDateTime as u64) << 32 | lf.dwLowDateTime as u64) as i64;
    let uv = ((uf.dwHighDateTime as u64) << 32 | uf.dwLowDateTime as u64) as i64;
    kv!("localMinusUtcMinutes", (lv - uv) / 600_000_000i64);
    ks!("getLocalTime_wall", format!("{:04}-{:02}-{:02}T{:02}:{:02}:{:02}", local.wYear, local.wMonth, local.wDay, local.wHour, local.wMinute, local.wSecond));
    ks!("getSystemTime_wall", format!("{:04}-{:02}-{:02}T{:02}:{:02}:{:02}", utc.wYear, utc.wMonth, utc.wDay, utc.wHour, utc.wMinute, utc.wSecond));

    mark("tz-done");
    // --- Rtl ANSI<->Unicode 直接读取
    let rtl_src = crate::to_wide("日本語_パス");
    let rtl_bytes = wide_buf_to_cp932(rtl_src.as_ptr(), rtl_src.len());
    let mut astr = ANSI_STRING { Length: rtl_bytes.len() as u16, MaximumLength: rtl_bytes.len() as u16, Buffer: rtl_bytes.as_ptr() as *mut u8 };
    let mut ustr = UNICODE_STRING { Length: 0, MaximumLength: 0, Buffer: std::ptr::null_mut() };
    let rc1 = RtlAnsiStringToUnicodeString(&mut ustr, &astr, 1);
    let rtl_back = if rc1 == 0 && !ustr.Buffer.is_null() {
        String::from_utf16_lossy(slice::from_raw_parts(ustr.Buffer, (ustr.Length / 2) as usize))
    } else {
        format!("<rc={:#x}>", rc1 as u32)
    };
    kv!("rtlAnsiToUnicode_rc", rc1);
    ks!("rtlAnsiToUnicode_result", rtl_back.clone());
    if rc1 == 0 && !ustr.Buffer.is_null() {
        RtlFreeUnicodeString(&mut ustr);
    }
    let mut astr2 = ANSI_STRING { Length: 0, MaximumLength: 0, Buffer: std::ptr::null_mut() };
    let usrc = crate::to_wide("日本語_パス");
    let mut us = UNICODE_STRING { Length: (usrc.len() * 2) as u16, MaximumLength: (usrc.len() * 2) as u16, Buffer: usrc.as_ptr() as *mut u16 };
    let rc2 = RtlUnicodeStringToAnsiString(&mut astr2, &us, 1);
    let abytes = if rc2 == 0 && !astr2.Buffer.is_null() {
        slice::from_raw_parts(astr2.Buffer, astr2.Length as usize).to_vec()
    } else {
        Vec::new()
    };
    kv!("rtlUnicodeToAnsi_rc", rc2);
    ks!("rtlUnicodeToAnsi_hex", hexs(&abytes));
    ks!("rtlUnicodeToAnsi_decoded", cp932_to_rust(&abytes));
    if rc2 == 0 && !astr2.Buffer.is_null() {
        RtlFreeAnsiString(&mut astr2);
    }
    let _ = &mut astr;
    let _ = &mut us;

    mark("rtl-done");
    // --- Shift-JIS/CP932 路径：通过 ANSI 文件 API 实际创建并读回
    let mut create_a_ok = 0i64;
    let mut attrs_ok = 0i64;
    let mut ansi_path_hex = String::new();
    let mut readback = String::new();
    let workdir = std::env::var("GTBOX_OWN_LOCALE_WORKDIR").unwrap_or_default();
    if !workdir.is_empty() {
        let wpath = format!("{}\\日本語_受領.txt", workdir);
        let wpath_z = crate::to_wide_z(&wpath);
        let wpath_wide = crate::to_wide(&wpath);
        let bytes = wide_buf_to_cp932(wpath_wide.as_ptr(), wpath_wide.len());
        let mut ansi_z = bytes.clone();
        ansi_z.push(0);
        ansi_path_hex = hexs(&bytes);
        let h = CreateFileA(ansi_z.as_ptr(), 0x4000_0000 /* GENERIC_WRITE */, 0, std::ptr::null(), 2 /* CREATE_ALWAYS */, 0x80 /* NORMAL */, std::ptr::null_mut());
        if h as isize != -1 && !h.is_null() {
            create_a_ok = 1;
            let payload = b"GTBox own-locale ANSI path receipt\n";
            let mut written: u32 = 0;
            WriteFile(h, payload.as_ptr(), payload.len() as u32, &mut written, std::ptr::null_mut());
            CloseHandle(h);
        }
        let attrs = GetFileAttributesW(wpath_z.as_ptr());
        if attrs != 0xFFFF_FFFF {
            attrs_ok = 1;
            readback = std::fs::read_to_string(&wpath).unwrap_or_default().trim().to_string();
        }
    }
    kv!("ansiCreateFileOk", create_a_ok);
    kv!("ansiPathFileAttrsOk", attrs_ok);
    ks!("ansiPathHex", ansi_path_hex);
    ks!("ansiPathReadback", readback);

    mark("ansi-path-done");
    format!("{{{}}}", j.join(","))
}
