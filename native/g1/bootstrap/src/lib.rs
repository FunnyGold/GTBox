//! GTBox G1 原生 bootstrap DLL（x86 / x64，自研）。
//!
//! 由 GTBox 自研 EarlyInjector 在 CREATE_SUSPENDED + 入口闸门下注入。DllMain 只做最小初始化并
//! 启动工作线程；工作线程读取注入器传入的会话环境变量，连接托管侧 `BridgePipeServer` 的命名管道，
//! 按 `BridgeProtocol` 的 GTB1 帧 + HMAC-SHA256 依次完成 `ping` / `capabilities` / `shutdown`，
//! 并把结果写入状态 JSON（仅状态，不含密钥）。
//!
//! 安全边界：密钥只来自进程环境变量 `GTBOX_G1_KEY`（由注入器在创建目标进程时传入），
//! 不落盘、不写日志；状态文件只记录阶段、响应码与能力字节数。仅用于单机离线自有程序。

#![allow(non_snake_case, non_camel_case_types)]

use core::ffi::c_void;
use std::time::{Duration, Instant, SystemTime, UNIX_EPOCH};

const FRAME_HEADER_BYTES: usize = 16;
const MAX_FRAME_BYTES: usize = 16 * 1024;
const REQUEST_TYPE: u8 = 1;
const RESPONSE_TYPE: u8 = 2;
const PROTOCOL_VERSION: i32 = 1;
const CONNECT_TIMEOUT_MS: u64 = 2500;

const REQUEST_DOMAIN: &[u8] = b"gtbox.bridge.v1.request-auth\0";
const RESPONSE_DOMAIN: &[u8] = b"gtbox.bridge.v1.response-auth\0";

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
    fn CreateFileW(
        lpFileName: *const u16,
        dwDesiredAccess: u32,
        dwShareMode: u32,
        lpSecurityAttributes: *const c_void,
        dwCreationDisposition: u32,
        dwFlagsAndAttributes: u32,
        hTemplateFile: *mut c_void,
    ) -> *mut c_void;
    fn ReadFile(
        hFile: *mut c_void,
        lpBuffer: *mut u8,
        nNumberOfBytesToRead: u32,
        lpNumberOfBytesRead: *mut u32,
        lpOverlapped: *mut c_void,
    ) -> i32;
    fn WriteFile(
        hFile: *mut c_void,
        lpBuffer: *const u8,
        nNumberOfBytesToWrite: u32,
        lpNumberOfBytesWritten: *mut u32,
        lpOverlapped: *mut c_void,
    ) -> i32;
    fn CreateEventW(
        lpEventAttributes: *const c_void,
        bManualReset: i32,
        bInitialState: i32,
        lpName: *const u16,
    ) -> *mut c_void;
    fn SetEvent(hEvent: *mut c_void) -> i32;
    fn Sleep(dwMilliseconds: u32);
    fn GetLastError() -> u32;
}

#[link(name = "bcrypt")]
extern "system" {
    fn BCryptGenRandom(
        hAlgorithm: *mut c_void,
        pbBuffer: *mut u8,
        cbBuffer: u32,
        dwFlags: u32,
    ) -> i32;
}

static ATTACHED: std::sync::atomic::AtomicBool = std::sync::atomic::AtomicBool::new(false);

// ────────────────────────────── 协议编码 / 验签 ──────────────────────────────

fn append_utf8_field(buf: &mut Vec<u8>, value: &str) {
    let bytes = value.as_bytes();
    buf.extend_from_slice(&(bytes.len() as u32).to_be_bytes());
    buf.extend_from_slice(bytes);
}

// ────────────────────────────── 自带 SHA-256 / HMAC-SHA256（零第三方依赖） ──────────────────────────────

const SHA256_K: [u32; 64] = [
    0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
    0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
    0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
    0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
    0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
    0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
    0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
    0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
];

fn sha256(data: &[u8]) -> [u8; 32] {
    let mut h: [u32; 8] = [
        0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a,
        0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19,
    ];
    let bit_len = (data.len() as u64).wrapping_mul(8);
    let mut msg = Vec::with_capacity(data.len() + 72);
    msg.extend_from_slice(data);
    msg.push(0x80);
    while msg.len() % 64 != 56 {
        msg.push(0);
    }
    msg.extend_from_slice(&bit_len.to_be_bytes());
    for chunk in msg.chunks_exact(64) {
        let mut w = [0u32; 64];
        for i in 0..16 {
            w[i] = u32::from_be_bytes([chunk[4 * i], chunk[4 * i + 1], chunk[4 * i + 2], chunk[4 * i + 3]]);
        }
        for i in 16..64 {
            let s0 = w[i - 15].rotate_right(7) ^ w[i - 15].rotate_right(18) ^ (w[i - 15] >> 3);
            let s1 = w[i - 2].rotate_right(17) ^ w[i - 2].rotate_right(19) ^ (w[i - 2] >> 10);
            w[i] = w[i - 16].wrapping_add(s0).wrapping_add(w[i - 7]).wrapping_add(s1);
        }
        let (mut a, mut b, mut c, mut d, mut e, mut f, mut g, mut hh) =
            (h[0], h[1], h[2], h[3], h[4], h[5], h[6], h[7]);
        for i in 0..64 {
            let s1 = e.rotate_right(6) ^ e.rotate_right(11) ^ e.rotate_right(25);
            let ch = (e & f) ^ ((!e) & g);
            let t1 = hh.wrapping_add(s1).wrapping_add(ch).wrapping_add(SHA256_K[i]).wrapping_add(w[i]);
            let s0 = a.rotate_right(2) ^ a.rotate_right(13) ^ a.rotate_right(22);
            let maj = (a & b) ^ (a & c) ^ (b & c);
            let t2 = s0.wrapping_add(maj);
            hh = g;
            g = f;
            f = e;
            e = d.wrapping_add(t1);
            d = c;
            c = b;
            b = a;
            a = t1.wrapping_add(t2);
        }
        h[0] = h[0].wrapping_add(a);
        h[1] = h[1].wrapping_add(b);
        h[2] = h[2].wrapping_add(c);
        h[3] = h[3].wrapping_add(d);
        h[4] = h[4].wrapping_add(e);
        h[5] = h[5].wrapping_add(f);
        h[6] = h[6].wrapping_add(g);
        h[7] = h[7].wrapping_add(hh);
    }
    let mut out = [0u8; 32];
    for i in 0..8 {
        out[4 * i..4 * i + 4].copy_from_slice(&h[i].to_be_bytes());
    }
    out
}

fn hmac_sha256_bytes(key: &[u8], message: &[u8]) -> [u8; 32] {
    let mut block = [0u8; 64];
    if key.len() > 64 {
        block[..32].copy_from_slice(&sha256(key));
    } else {
        block[..key.len()].copy_from_slice(key);
    }
    let mut inner = Vec::with_capacity(64 + message.len());
    for byte in block.iter() {
        inner.push(byte ^ 0x36);
    }
    inner.extend_from_slice(message);
    let inner_hash = sha256(&inner);
    let mut outer = Vec::with_capacity(64 + 32);
    for byte in block.iter() {
        outer.push(byte ^ 0x5c);
    }
    outer.extend_from_slice(&inner_hash);
    sha256(&outer)
}

fn hex_encode(bytes: &[u8]) -> String {
    const HEX: &[u8; 16] = b"0123456789abcdef";
    let mut out = String::with_capacity(bytes.len() * 2);
    for b in bytes {
        out.push(HEX[(b >> 4) as usize] as char);
        out.push(HEX[(b & 0x0f) as usize] as char);
    }
    out
}

fn hex_decode(text: &str) -> Result<Vec<u8>, ()> {
    let bytes = text.as_bytes();
    if bytes.len() % 2 != 0 {
        return Err(());
    }
    fn nibble(c: u8) -> Option<u8> {
        match c {
            b'0'..=b'9' => Some(c - b'0'),
            b'a'..=b'f' => Some(c - b'a' + 10),
            b'A'..=b'F' => Some(c - b'A' + 10),
            _ => None,
        }
    }
    let mut out = Vec::with_capacity(bytes.len() / 2);
    for pair in bytes.chunks_exact(2) {
        let hi = nibble(pair[0]).ok_or(())?;
        let lo = nibble(pair[1]).ok_or(())?;
        out.push((hi << 4) | lo);
    }
    Ok(out)
}

fn hmac_sha256(key: &[u8], canonical: &[u8]) -> Vec<u8> {
    hmac_sha256_bytes(key, canonical).to_vec()
}

fn request_mac(
    key: &[u8],
    session_id: &str,
    nonce: &str,
    operation: &str,
    payload: &str,
    timestamp_unix_ms: i64,
    sequence: i64,
) -> Vec<u8> {
    let mut canonical = Vec::with_capacity(128);
    canonical.extend_from_slice(REQUEST_DOMAIN);
    append_utf8_field(&mut canonical, session_id);
    append_utf8_field(&mut canonical, nonce);
    append_utf8_field(&mut canonical, operation);
    append_utf8_field(&mut canonical, payload);
    canonical.extend_from_slice(&timestamp_unix_ms.to_be_bytes());
    canonical.extend_from_slice(&sequence.to_be_bytes());
    hmac_sha256(key, &canonical)
}

#[allow(clippy::too_many_arguments)]
fn response_mac(
    key: &[u8],
    version: i32,
    session_id: &str,
    nonce: &str,
    code: &str,
    payload: &str,
    sequence: i64,
    ok: bool,
) -> Vec<u8> {
    let mut canonical = Vec::with_capacity(128);
    canonical.extend_from_slice(RESPONSE_DOMAIN);
    append_utf8_field(&mut canonical, session_id);
    append_utf8_field(&mut canonical, nonce);
    append_utf8_field(&mut canonical, code);
    append_utf8_field(&mut canonical, payload);
    canonical.extend_from_slice(&version.to_be_bytes());
    canonical.extend_from_slice(&sequence.to_be_bytes());
    canonical.push(if ok { 1 } else { 0 });
    hmac_sha256(key, &canonical)
}

fn constant_time_eq(a: &[u8], b: &[u8]) -> bool {
    if a.len() != b.len() {
        return false;
    }
    let mut diff = 0u8;
    for (x, y) in a.iter().zip(b.iter()) {
        diff |= x ^ y;
    }
    diff == 0
}

fn now_unix_ms() -> i64 {
    match SystemTime::now().duration_since(UNIX_EPOCH) {
        Ok(d) => d.as_millis() as i64,
        Err(_) => 0,
    }
}

fn random_nonce() -> Option<String> {
    let mut buf = [0u8; 16];
    // BCRYPT_USE_SYSTEM_PREFERRED_RNG = 0x00000002
    let status = unsafe { BCryptGenRandom(std::ptr::null_mut(), buf.as_mut_ptr(), 16, 0x2) };
    if status < 0 {
        return None;
    }
    Some(hex_encode(&buf))
}

// ────────────────────────────── 轻量 JSON 编解码 ──────────────────────────────
// 不引入 serde/serde_json：gnullvm 目标下 proc-macro/build-script 需要宿主 MSVC 链接器，
// 而协议响应是扁平对象（字符串/整数/布尔/空值），自包含解析可保持构建零额外工具链依赖。

fn json_quote(value: &str) -> String {
    let mut out = String::with_capacity(value.len() + 2);
    out.push('"');
    for ch in value.chars() {
        match ch {
            '"' => out.push_str("\\\""),
            '\\' => out.push_str("\\\\"),
            '\n' => out.push_str("\\n"),
            '\r' => out.push_str("\\r"),
            '\t' => out.push_str("\\t"),
            c if (c as u32) < 0x20 => out.push_str(&format!("\\u{:04x}", c as u32)),
            c => out.push(c),
        }
    }
    out.push('"');
    out
}

enum JsonValue {
    Str(String),
    Int(i64),
    Bool(bool),
    Null,
    Other,
}

struct JsonParser<'a> {
    bytes: &'a [u8],
    pos: usize,
}

impl<'a> JsonParser<'a> {
    fn new(bytes: &'a [u8]) -> Self {
        Self { bytes, pos: 0 }
    }

    fn skip_ws(&mut self) {
        while self.pos < self.bytes.len() && matches!(self.bytes[self.pos], b' ' | b'\t' | b'\r' | b'\n') {
            self.pos += 1;
        }
    }

    fn peek(&self) -> Option<u8> {
        self.bytes.get(self.pos).copied()
    }

    fn parse_hex4(&mut self) -> Result<u32, String> {
        if self.pos + 4 > self.bytes.len() {
            return Err("truncated \\u escape".to_string());
        }
        let text = std::str::from_utf8(&self.bytes[self.pos..self.pos + 4])
            .map_err(|_| "invalid \\u escape".to_string())?;
        let value = u32::from_str_radix(text, 16).map_err(|_| "invalid \\u escape".to_string())?;
        self.pos += 4;
        Ok(value)
    }

    fn parse_string(&mut self) -> Result<String, String> {
        if self.peek() != Some(b'"') {
            return Err("expected string".to_string());
        }
        self.pos += 1;
        let mut out = String::new();
        loop {
            let b = self.peek().ok_or_else(|| "unterminated string".to_string())?;
            self.pos += 1;
            match b {
                b'"' => return Ok(out),
                b'\\' => {
                    let esc = self.peek().ok_or_else(|| "unterminated escape".to_string())?;
                    self.pos += 1;
                    match esc {
                        b'"' => out.push('"'),
                        b'\\' => out.push('\\'),
                        b'/' => out.push('/'),
                        b'b' => out.push('\u{0008}'),
                        b'f' => out.push('\u{000c}'),
                        b'n' => out.push('\n'),
                        b'r' => out.push('\r'),
                        b't' => out.push('\t'),
                        b'u' => {
                            let first = self.parse_hex4()?;
                            let code = if (0xD800..=0xDBFF).contains(&first) {
                                if self.peek() != Some(b'\\') {
                                    return Err("lone high surrogate".to_string());
                                }
                                self.pos += 1;
                                if self.peek() != Some(b'u') {
                                    return Err("lone high surrogate".to_string());
                                }
                                self.pos += 1;
                                let second = self.parse_hex4()?;
                                if !(0xDC00..=0xDFFF).contains(&second) {
                                    return Err("invalid low surrogate".to_string());
                                }
                                0x10000 + ((first - 0xD800) << 10) + (second - 0xDC00)
                            } else {
                                first
                            };
                            let ch = char::from_u32(code).ok_or_else(|| "invalid code point".to_string())?;
                            out.push(ch);
                        }
                        _ => return Err("unsupported escape".to_string()),
                    }
                }
                c if c < 0x20 => return Err("raw control char in string".to_string()),
                c if c < 0x80 => out.push(c as char),
                _ => {
                    // 非 ASCII：回退到按 UTF-8 字符解码，保留原始索引。
                    let start = self.pos - 1;
                    let width = if b >= 0xF0 {
                        4
                    } else if b >= 0xE0 {
                        3
                    } else if b >= 0xC0 {
                        2
                    } else {
                        return Err("invalid UTF-8 lead byte".to_string());
                    };
                    if start + width > self.bytes.len() {
                        return Err("truncated UTF-8".to_string());
                    }
                    let s = std::str::from_utf8(&self.bytes[start..start + width])
                        .map_err(|_| "invalid UTF-8".to_string())?;
                    out.push_str(s);
                    self.pos = start + width;
                }
            }
        }
    }

    fn parse_value(&mut self) -> Result<JsonValue, String> {
        self.skip_ws();
        match self.peek() {
            Some(b'"') => Ok(JsonValue::Str(self.parse_string()?)),
            Some(b'{') | Some(b'[') => {
                // 协议响应不应包含嵌套容器；消费到匹配的 } / ] 后标记为 Other。
                let open = self.peek().unwrap();
                let close = if open == b'{' { b'}' } else { b']' };
                let mut depth = 0usize;
                let mut in_str = false;
                let mut escape = false;
                while let Some(c) = self.peek() {
                    self.pos += 1;
                    if in_str {
                        if escape {
                            escape = false;
                        } else if c == b'\\' {
                            escape = true;
                        } else if c == b'"' {
                            in_str = false;
                        }
                    } else if c == b'"' {
                        in_str = true;
                    } else if c == open {
                        depth += 1;
                    } else if c == close {
                        depth -= 1;
                        if depth == 0 {
                            return Ok(JsonValue::Other);
                        }
                    }
                }
                Err("unterminated nested value".to_string())
            }
            Some(b't') => {
                if self.bytes[self.pos..].starts_with(b"true") {
                    self.pos += 4;
                    Ok(JsonValue::Bool(true))
                } else {
                    Err("bad literal".to_string())
                }
            }
            Some(b'f') => {
                if self.bytes[self.pos..].starts_with(b"false") {
                    self.pos += 5;
                    Ok(JsonValue::Bool(false))
                } else {
                    Err("bad literal".to_string())
                }
            }
            Some(b'n') => {
                if self.bytes[self.pos..].starts_with(b"null") {
                    self.pos += 4;
                    Ok(JsonValue::Null)
                } else {
                    Err("bad literal".to_string())
                }
            }
            Some(c) if c == b'-' || c.is_ascii_digit() => {
                let start = self.pos;
                if c == b'-' {
                    self.pos += 1;
                }
                while matches!(self.peek(), Some(d) if d.is_ascii_digit()) {
                    self.pos += 1;
                }
                if matches!(self.peek(), Some(b'.') | Some(b'e') | Some(b'E')) {
                    // 浮点/指数不是协议整数字段；消费并标记 Other。
                    while matches!(self.peek(), Some(d) if d.is_ascii_digit() || d == b'.' || d == b'e' || d == b'E' || d == b'+' || d == b'-') {
                        self.pos += 1;
                    }
                    return Ok(JsonValue::Other);
                }
                let text = std::str::from_utf8(&self.bytes[start..self.pos]).map_err(|_| "bad number".to_string())?;
                Ok(JsonValue::Int(text.parse::<i64>().map_err(|_| "bad integer".to_string())?))
            }
            _ => Err("unexpected JSON token".to_string()),
        }
    }

    fn parse_flat_object(&mut self) -> Result<Vec<(String, JsonValue)>, String> {
        self.skip_ws();
        if self.peek() != Some(b'{') {
            return Err("response root is not an object".to_string());
        }
        self.pos += 1;
        let mut entries = Vec::new();
        self.skip_ws();
        if self.peek() == Some(b'}') {
            self.pos += 1;
            return Ok(entries);
        }
        loop {
            self.skip_ws();
            let key = self.parse_string()?;
            self.skip_ws();
            if self.peek() != Some(b':') {
                return Err("missing ':'".to_string());
            }
            self.pos += 1;
            let value = self.parse_value()?;
            entries.push((key, value));
            self.skip_ws();
            match self.peek() {
                Some(b',') => {
                    self.pos += 1;
                }
                Some(b'}') => {
                    self.pos += 1;
                    break;
                }
                _ => return Err("expected ',' or '}'".to_string()),
            }
        }
        self.skip_ws();
        if self.pos != self.bytes.len() {
            return Err("trailing bytes after response JSON".to_string());
        }
        Ok(entries)
    }
}

// ────────────────────────────── 管道 I/O ──────────────────────────────

const INVALID_HANDLE_VALUE: *mut c_void = -1isize as *mut c_void;

fn connect_pipe(pipe_name: &str) -> Result<*mut c_void, (String, String)> {
    let full = format!("\\\\.\\pipe\\{}", pipe_name);
    let wide: Vec<u16> = full.encode_utf16().chain(std::iter::once(0)).collect();
    let deadline = Instant::now() + Duration::from_millis(CONNECT_TIMEOUT_MS);
    loop {
        // GENERIC_READ | GENERIC_WRITE, no sharing, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL
        let handle = unsafe {
            CreateFileW(
                wide.as_ptr(),
                0xC000_0000,
                0,
                std::ptr::null(),
                3,
                0x80,
                std::ptr::null_mut(),
            )
        };
        if handle != INVALID_HANDLE_VALUE && !handle.is_null() {
            return Ok(handle);
        }
        let last_err = unsafe { GetLastError() };
        if Instant::now() >= deadline {
            return Err((
                "ConnectFailed".to_string(),
                format!("CreateFileW pipe failed after {} ms; win32={}", CONNECT_TIMEOUT_MS, last_err),
            ));
        }
        unsafe { Sleep(20) };
    }
}

fn write_all(handle: *mut c_void, bytes: &[u8]) -> Result<(), (String, String)> {
    let mut offset = 0usize;
    while offset < bytes.len() {
        let mut written = 0u32;
        let chunk = &bytes[offset..];
        let ok = unsafe {
            WriteFile(
                handle,
                chunk.as_ptr(),
                chunk.len() as u32,
                &mut written,
                std::ptr::null_mut(),
            )
        };
        if ok == 0 || written == 0 {
            let err = unsafe { GetLastError() };
            return Err(("WriteFailed".to_string(), format!("WriteFile failed; win32={}", err)));
        }
        offset += written as usize;
    }
    Ok(())
}

fn read_exact(handle: *mut c_void, buf: &mut [u8]) -> Result<(), (String, String)> {
    let mut offset = 0usize;
    while offset < buf.len() {
        let mut got = 0u32;
        let ok = unsafe {
            ReadFile(
                handle,
                buf[offset..].as_mut_ptr(),
                (buf.len() - offset) as u32,
                &mut got,
                std::ptr::null_mut(),
            )
        };
        if ok == 0 {
            let err = unsafe { GetLastError() };
            return Err(("ReadFailed".to_string(), format!("ReadFile failed; win32={}", err)));
        }
        if got == 0 {
            return Err(("ReadFailed".to_string(), "pipe closed by peer (EOF)".to_string()));
        }
        offset += got as usize;
    }
    Ok(())
}

fn encode_frame(frame_type: u8, payload: &[u8]) -> Result<Vec<u8>, (String, String)> {
    if payload.len() > MAX_FRAME_BYTES - FRAME_HEADER_BYTES {
        return Err(("FrameError".to_string(), "request payload exceeds protocol frame limit".to_string()));
    }
    let mut frame = Vec::with_capacity(FRAME_HEADER_BYTES + payload.len());
    frame.extend_from_slice(b"GTB1");
    frame.push(PROTOCOL_VERSION as u8);
    frame.push(frame_type);
    frame.extend_from_slice(&0u16.to_le_bytes()); // flags
    frame.extend_from_slice(&(payload.len() as u32).to_le_bytes());
    frame.extend_from_slice(&0u32.to_le_bytes()); // reserved
    frame.extend_from_slice(payload);
    Ok(frame)
}

fn read_frame(handle: *mut c_void) -> Result<Vec<u8>, (String, String)> {
    let mut header = [0u8; FRAME_HEADER_BYTES];
    read_exact(handle, &mut header)?;
    if &header[0..4] != b"GTB1" {
        return Err(("FrameError".to_string(), "bad frame magic".to_string()));
    }
    if header[4] != PROTOCOL_VERSION as u8 {
        return Err(("FrameError".to_string(), format!("bad frame version {}", header[4])));
    }
    if header[5] != RESPONSE_TYPE {
        return Err(("FrameError".to_string(), format!("unexpected frame type {}", header[5])));
    }
    let flags = u16::from_le_bytes([header[6], header[7]]);
    let length = u32::from_le_bytes([header[8], header[9], header[10], header[11]]);
    let reserved = u32::from_le_bytes([header[12], header[13], header[14], header[15]]);
    if flags != 0 || reserved != 0 {
        return Err(("FrameError".to_string(), "non-zero flags/reserved in frame header".to_string()));
    }
    if length as usize > MAX_FRAME_BYTES - FRAME_HEADER_BYTES {
        return Err(("FrameError".to_string(), format!("response payload too large: {}", length)));
    }
    let mut body = vec![0u8; length as usize];
    read_exact(handle, &mut body)?;
    Ok(body)
}

// ────────────────────────────── 认证请求 / 响应校验 ──────────────────────────────

struct Response {
    version: i32,
    session_id: String,
    nonce: String,
    sequence: i64,
    ok: bool,
    code: String,
    payload: String,
}

fn do_request(
    handle: *mut c_void,
    key: &[u8],
    session_id: &str,
    sequence: i64,
    operation: &str,
    payload: &str,
) -> Result<(Response, usize), (String, String, String)> {
    let nonce = random_nonce().ok_or_else(|| {
        ("NonceFailed".to_string(), "BCryptGenRandom failed".to_string(), operation.to_string())
    })?;
    let ts = now_unix_ms();
    let mac = request_mac(key, session_id, &nonce, operation, payload, ts, sequence);
    let body = format!(
        "{{\"v\":{},\"sid\":{},\"nonce\":{},\"ts\":{},\"seq\":{},\"op\":{},\"payload\":{},\"mac\":{}}}",
        PROTOCOL_VERSION,
        json_quote(session_id),
        json_quote(&nonce),
        ts,
        sequence,
        json_quote(operation),
        json_quote(payload),
        json_quote(&hex_encode(&mac)),
    )
    .into_bytes();
    let frame = encode_frame(REQUEST_TYPE, &body).map_err(|(stage, err)| (stage, err, operation.to_string()))?;
    write_all(handle, &frame).map_err(|(stage, err)| (stage, err, operation.to_string()))?;
    let raw = read_frame(handle).map_err(|(stage, err)| (stage, err, operation.to_string()))?;
    let entries = JsonParser::new(&raw)
        .parse_flat_object()
        .map_err(|e| ("JsonError".to_string(), format!("response JSON decode failed: {}", e), operation.to_string()))?;
    let mut version_opt = None;
    let mut sid_opt = None;
    let mut nonce_opt = None;
    let mut seq_opt = None;
    let mut ok_opt = None;
    let mut code_opt = None;
    let mut payload_opt = None;
    let mut mac_opt = None;
    for (key, value) in entries {
        match (key.as_str(), value) {
            ("v", JsonValue::Int(n)) if version_opt.is_none() => version_opt = Some(n),
            ("sid", JsonValue::Str(s)) if sid_opt.is_none() => sid_opt = Some(s),
            ("nonce", JsonValue::Str(s)) if nonce_opt.is_none() => nonce_opt = Some(s),
            ("seq", JsonValue::Int(n)) if seq_opt.is_none() => seq_opt = Some(n),
            ("ok", JsonValue::Bool(b)) if ok_opt.is_none() => ok_opt = Some(b),
            ("code", JsonValue::Str(s)) if code_opt.is_none() => code_opt = Some(s),
            ("payload", JsonValue::Str(s)) if payload_opt.is_none() => payload_opt = Some(s),
            ("mac", JsonValue::Str(s)) if mac_opt.is_none() => mac_opt = Some(s),
            (_, _) => {
                return Err((
                    "JsonError".to_string(),
                    "response JSON has duplicate/unknown field or wrong type".to_string(),
                    operation.to_string(),
                ))
            }
        }
    }
    let version = version_opt.ok_or_else(|| {
        ("JsonError".to_string(), "response missing integer v".to_string(), operation.to_string())
    })? as i32;
    let response = Response {
        version,
        session_id: sid_opt.unwrap_or_default(),
        nonce: nonce_opt.unwrap_or_default(),
        sequence: seq_opt.unwrap_or(-1),
        ok: ok_opt.unwrap_or(false),
        code: code_opt.unwrap_or_default(),
        payload: payload_opt.unwrap_or_default(),
    };
    let provided_mac_text = mac_opt.unwrap_or_default();
    if response.version != PROTOCOL_VERSION
        || response.session_id != session_id
        || response.nonce != nonce
        || response.sequence != sequence
        || response.code.len() > 64
        || response.payload.len() > 4096
        || provided_mac_text.len() != 64
    {
        return Err((
            "UnexpectedResponse".to_string(),
            format!(
                "response envelope mismatch for op={} (v={}, seq={}, codeLen={}, payloadLen={})",
                operation,
                response.version,
                response.sequence,
                response.code.len(),
                response.payload.len()
            ),
            operation.to_string(),
        ));
    }
    let provided_mac = hex_decode(&provided_mac_text).map_err(|_| {
        ("ResponseMacInvalid".to_string(), "response mac is not valid hex".to_string(), operation.to_string())
    })?;
    let expected = response_mac(
        key,
        response.version,
        &response.session_id,
        &response.nonce,
        &response.code,
        &response.payload,
        response.sequence,
        response.ok,
    );
    if !constant_time_eq(&provided_mac, &expected) {
        // 密钥不匹配时，服务端的拒绝响应会用正确的会话密钥签名，因此这里必然验签失败。
        // 不读取/采信未通过认证的 code 字段。
        return Err((
            "ResponseMacInvalid".to_string(),
            format!("response HMAC mismatch for op={} (wrong session key or tampered response)", operation),
            operation.to_string(),
        ));
    }
    let payload_len = response.payload.len();
    Ok((response, payload_len))
}

struct Handshake {
    ping: bool,
    capabilities: bool,
    command: bool,
    command_payload: String,
    shutdown: bool,
    capabilities_payload: String,
    capabilities_bytes: usize,
}

fn handshake(
    handle: *mut c_void,
    key: &[u8],
    session_id: &str,
    bridge_command: bool,
    bridge_args: &str,
) -> Result<Handshake, (String, String, String)> {
    let mut result = Handshake {
        ping: false,
        capabilities: false,
        command: false,
        command_payload: String::new(),
        shutdown: false,
        capabilities_payload: String::new(),
        capabilities_bytes: 0,
    };

    // 1. ping -> pong
    let (resp, _) = do_request(handle, key, session_id, 1, "ping", "")?;
    if !resp.ok || resp.code != "ok" || resp.payload != "pong" {
        return Err((
            "UnexpectedResponse".to_string(),
            format!("ping rejected/unexpected: ok={} code={}", resp.ok, resp.code),
            "ping".to_string(),
        ));
    }
    result.ping = true;

    // 2. capabilities -> 能力清单 JSON
    let (resp, bytes) = do_request(handle, key, session_id, 2, "capabilities", "")?;
    if !resp.ok || resp.code != "ok" {
        return Err((
            "UnexpectedResponse".to_string(),
            format!("capabilities rejected/unexpected: ok={} code={}", resp.ok, resp.code),
            "capabilities".to_string(),
        ));
    }
    let caps = resp.payload;
    if !(caps.contains("\"protocol\":\"gtbox.bridge.v1\"")
        && caps.contains("\"ping\"")
        && caps.contains("\"capabilities\"")
        && caps.contains("\"shutdown\""))
    {
        return Err((
            "UnexpectedPayload".to_string(),
            "capabilities payload missing expected protocol/operations".to_string(),
            "capabilities".to_string(),
        ));
    }
    result.capabilities = true;
    result.capabilities_bytes = bytes;
    result.capabilities_payload = caps;

    // 3. 可选真实桥行为：command(g1.echo) -> echo:<args>（仅 GTBOX_G1_BRIDGE_CMD=1 时；默认保持旧 3 步）
    let mut next_seq = 3i64;
    if bridge_command {
        let command_payload = format!(
            "{{\"name\":\"g1.echo\",\"args\":{}}}",
            json_quote(bridge_args)
        );
        let (resp, _) = do_request(handle, key, session_id, 3, "command", &command_payload)?;
        let expected = format!("echo:{}", bridge_args);
        if !resp.ok || resp.code != "ok" || resp.payload != expected {
            return Err((
                "UnexpectedResponse".to_string(),
                format!(
                    "command(g1.echo) rejected/unexpected: ok={} code={}",
                    resp.ok, resp.code
                ),
                "command".to_string(),
            ));
        }
        result.command = true;
        result.command_payload = resp.payload;
        next_seq = 4;
    }

    // 4. shutdown -> 受理
    let (resp, _) = do_request(handle, key, session_id, next_seq, "shutdown", "")?;
    if !resp.ok || resp.code != "ok" || resp.payload != "shutdown" {
        return Err((
            "UnexpectedResponse".to_string(),
            format!("shutdown rejected/unexpected: ok={} code={}", resp.ok, resp.code),
            "shutdown".to_string(),
        ));
    }
    result.shutdown = true;
    Ok(result)
}

// ────────────────────────────── 状态文件 / 工作线程 ──────────────────────────────

struct Status {
    arch: &'static str,
    pid: u32,
    stage: String,
    error: Option<String>,
    failed_operation: Option<String>,
    ping: &'static str,
    capabilities: &'static str,
    command: &'static str,
    command_payload: Option<String>,
    shutdown: &'static str,
    capabilities_bytes: usize,
    capabilities_payload: Option<String>,
    stop_event_signaled: bool,
    elapsed_ms: u64,
}

impl Status {
    fn new(arch: &'static str, pid: u32) -> Self {
        Self {
            arch,
            pid,
            stage: "init".to_string(),
            error: None,
            failed_operation: None,
            ping: "pending",
            capabilities: "pending",
            command: "skipped",
            command_payload: None,
            shutdown: "pending",
            capabilities_bytes: 0,
            capabilities_payload: None,
            stop_event_signaled: false,
            elapsed_ms: 0,
        }
    }

    fn to_json(&self) -> String {
        let error = self.error.as_deref().map(json_quote).unwrap_or_else(|| "null".to_string());
        let failed_operation = self
            .failed_operation
            .as_deref()
            .map(json_quote)
            .unwrap_or_else(|| "null".to_string());
        let capabilities_payload = self
            .capabilities_payload
            .as_deref()
            .map(json_quote)
            .unwrap_or_else(|| "null".to_string());
        let command_payload = self
            .command_payload
            .as_deref()
            .map(json_quote)
            .unwrap_or_else(|| "null".to_string());
        format!(
            "{{\"v\":1,\"arch\":{},\"pid\":{},\"stage\":{},\"error\":{},\"failedOperation\":{},\"ping\":{},\"capabilities\":{},\"command\":{},\"commandPayload\":{},\"shutdown\":{},\"capabilitiesBytes\":{},\"capabilitiesPayload\":{},\"stopEventSignaled\":{},\"elapsedMs\":{}}}",
            json_quote(self.arch),
            self.pid,
            json_quote(&self.stage),
            error,
            failed_operation,
            json_quote(self.ping),
            json_quote(self.capabilities),
            json_quote(self.command),
            command_payload,
            json_quote(self.shutdown),
            self.capabilities_bytes,
            capabilities_payload,
            if self.stop_event_signaled { "true" } else { "false" },
            self.elapsed_ms,
        )
    }
}

fn write_status(path: &str, status: &Status) {
    if path.is_empty() {
        return;
    }
    let text = status.to_json();
    let tmp = format!("{}.tmp", path);
    if std::fs::write(&tmp, text.as_bytes()).is_ok() {
        let _ = std::fs::rename(&tmp, path);
        if !std::path::Path::new(path).exists() {
            let _ = std::fs::write(path, text.as_bytes());
        }
    } else {
        let _ = std::fs::write(path, text.as_bytes());
    }
}

unsafe extern "system" fn worker(_arg: *mut c_void) -> u32 {
    let started = Instant::now();
    let pid = std::process::id();
    let arch = if cfg!(target_pointer_width = "64") { "x64" } else { "x86" };
    let pipe = std::env::var("GTBOX_G1_PIPE").unwrap_or_default();
    let session_id = std::env::var("GTBOX_G1_SESSION").unwrap_or_default();
    let key_hex = std::env::var("GTBOX_G1_KEY").unwrap_or_default();
    let status_path = std::env::var("GTBOX_G1_STATUS").unwrap_or_default();
    let graceful = std::env::var("GTBOX_G1_GRACEFUL").map(|v| v == "1").unwrap_or(false);
    let bridge_command = std::env::var("GTBOX_G1_BRIDGE_CMD").map(|v| v == "1").unwrap_or(false);
    let bridge_args_raw = std::env::var("GTBOX_G1_BRIDGE_ARGS").unwrap_or_else(|_| "gtbox-g1".to_string());
    let bridge_args: String = bridge_args_raw.chars().take(256).collect();

    let mut status = Status::new(arch, pid);
    let finish = |status: &mut Status, path: &str, started: Instant| {
        status.elapsed_ms = started.elapsed().as_millis() as u64;
        write_status(path, status);
    };

    if pipe.is_empty() || session_id.is_empty() || key_hex.is_empty() {
        status.stage = "MissingEnv".to_string();
        status.error = Some("GTBOX_G1_PIPE / GTBOX_G1_SESSION / GTBOX_G1_KEY required".to_string());
        finish(&mut status, &status_path, started);
        return 0;
    }
    let key = match hex_decode(&key_hex) {
        Ok(k) if k.len() == 32 => k,
        _ => {
            status.stage = "BadKey".to_string();
            status.error = Some("GTBOX_G1_KEY must be 64 hex chars (32 bytes)".to_string());
            finish(&mut status, &status_path, started);
            return 0;
        }
    };

    // 生命周期闭环（Round97）：仅当宿主显式启用 GTBOX_G1_GRACEFUL=1 时创建自测目标的停止事件。
    // 由 bootstrap 先创建，避免目标主线程仍被入口闸门挂起时的事件创建竞态；shutdown 成功后置位并
    // 保持句柄一小段时间，让目标主线程启动后能打开同一事件并立即优雅退出。真实目标忽略此变量/事件。
    let stop_event = if graceful && !session_id.is_empty() {
        let name = format!("Local\\GTBox.G1.Stop.{}", session_id);
        let wide: Vec<u16> = name.encode_utf16().chain(std::iter::once(0)).collect();
        unsafe { CreateEventW(std::ptr::null(), 1, 0, wide.as_ptr()) }
    } else {
        std::ptr::null_mut()
    };

    let handle = match connect_pipe(&pipe) {
        Ok(h) => h,
        Err((stage, error)) => {
            status.stage = stage;
            status.error = Some(error);
            finish(&mut status, &status_path, started);
            if !stop_event.is_null() {
                unsafe { CloseHandle(stop_event) };
            }
            return 0;
        }
    };

    let outcome = handshake(handle, &key, &session_id, bridge_command, &bridge_args);
    unsafe { CloseHandle(handle) };

    let mut signal_stop_event = false;
    match outcome {
        Ok(result) => {
            status.stage = "ok".to_string();
            status.ping = if result.ping { "ok" } else { "failed" };
            status.capabilities = if result.capabilities { "ok" } else { "failed" };
            status.command = if result.command { "ok" } else { "skipped" };
            status.command_payload = if result.command { Some(result.command_payload) } else { None };
            status.shutdown = if result.shutdown { "ok" } else { "failed" };
            status.capabilities_bytes = result.capabilities_bytes;
            status.capabilities_payload = Some(result.capabilities_payload);
            if !stop_event.is_null() {
                status.stop_event_signaled = true;
                signal_stop_event = true;
            }
        }
        Err((stage, error, operation)) => {
            // 只有确定通过认证响应后才可能进入 Rejected/UnexpectedPayload 等阶段；
            // 已完成的操作按请求顺序回填，失败操作显式标记。
            match operation.as_str() {
                "ping" => status.ping = "failed",
                "capabilities" => {
                    status.ping = "ok";
                    status.capabilities = "failed";
                }
                "command" => {
                    status.ping = "ok";
                    status.capabilities = "ok";
                    status.command = "failed";
                }
                "shutdown" => {
                    status.ping = "ok";
                    status.capabilities = "ok";
                    if bridge_command {
                        status.command = "ok";
                    }
                    status.shutdown = "failed";
                }
                _ => {}
            }
            status.stage = stage;
            status.error = Some(error);
            status.failed_operation = Some(operation);
        }
    }
    // 关键顺序：先原子写状态文件，再置位停止事件。否则目标可能在状态文件落盘前退出，
    // 进程终止会连带杀死本 worker，导致宿主看不到成功握手状态。
    finish(&mut status, &status_path, started);
    if signal_stop_event && !stop_event.is_null() {
        unsafe { SetEvent(stop_event) };
    }
    if !stop_event.is_null() {
        if signal_stop_event {
            // 保持事件对象存活，供目标主线程启动后 OpenEventW/WaitForSingleObject 立即观察到已置位。
            unsafe { Sleep(1500) };
        }
        unsafe { CloseHandle(stop_event) };
    }
    0
}

unsafe fn on_attach(hinst: *mut c_void) {
    if ATTACHED.swap(true, std::sync::atomic::Ordering::SeqCst) {
        return;
    }
    DisableThreadLibraryCalls(hinst);
    let thread = CreateThread(
        std::ptr::null(),
        0,
        worker,
        std::ptr::null_mut(),
        0,
        std::ptr::null_mut(),
    );
    if !thread.is_null() {
        CloseHandle(thread);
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

/// 导出探测：供外部/测试验证 bootstrap DLL 已加载。
#[no_mangle]
pub extern "system" fn GTBoxG1BootstrapVersion() -> *const u8 {
    b"gtbox-g1-bootstrap/0.1.0\0".as_ptr()
}
