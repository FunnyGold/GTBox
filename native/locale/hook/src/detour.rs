//! 自研最小 x86/x64 内联 Detour 引擎。
//!
//! 做法：在目标函数附近（±2GB 内）分配一个页，写入
//!   [拷贝的原始指令 + E9 跳回] 以及 [FF25 绝对跳板 -> 我们的替换函数]，
//! 再把目标函数头 5 字节改成 `E9 rel32` 指向跳板。
//! 不依赖任何第三方 Hook 库；只支持常见的函数序言，遇到无法安全搬迁的指令会返回错误（由上层记入回执）。

use std::ffi::c_void;

const MEM_COMMIT: u32 = 0x1000;
const MEM_RESERVE: u32 = 0x2000;
const PAGE_EXECUTE_READWRITE: u32 = 0x40;

#[link(name = "kernel32")]
extern "system" {
    fn VirtualAlloc(lpAddress: *mut c_void, dwSize: usize, flAllocationType: u32, flProtect: u32) -> *mut c_void;
    fn VirtualProtect(lpAddress: *mut c_void, dwSize: usize, flNewProtect: u32, lpflOldProtect: *mut u32) -> i32;
    fn FlushInstructionCache(hProcess: *mut c_void, lpBaseAddress: *const c_void, dwSize: usize) -> i32;
    fn GetCurrentProcess() -> *mut c_void;
}

#[derive(Debug)]
struct Insn {
    len: usize,
    /// RIP 相对寻址的 disp32 在本条指令内的偏移（x64）。
    rip_disp: Option<usize>,
    /// 32 位相对 CALL/JMP（E8/E9）的 disp32 在本条指令内的偏移；搬迁时按位移差修正即可。
    rel_disp: Option<usize>,
    /// 其它相对跳转（短跳 / Jcc / 循环）：不能盲目搬迁。
    rel: bool,
}

/// 解码一条 x86/x64 指令的长度。无法识别时返回 None。
fn decode_one(code: &[u8], is64: bool) -> Option<Insn> {
    let mut i = 0usize;
    let mut p66 = false;
    let mut p67 = false;
    let mut rex_w = false;
    loop {
        let b = *code.get(i)?;
        match b {
            0x66 => {
                p66 = true;
                i += 1;
            }
            0x67 => {
                p67 = true;
                i += 1;
            }
            0xF0 | 0xF2 | 0xF3 => i += 1,
            0x2E | 0x36 | 0x3E | 0x26 | 0x64 | 0x65 => i += 1,
            0x40..=0x4F if is64 => {
                rex_w = b & 8 != 0;
                i += 1;
            }
            _ => break,
        }
    }
    let op = *code.get(i)?;
    i += 1;
    let opsize16 = p66 && !rex_w; // 16 位立即数（非 REX.W）
    let imm16or32 = if opsize16 { 2 } else { 4 };

    let mut modrm = false;
    let mut imm: i32 = 0;
    let mut rel = false;
    let mut rel_disp: Option<usize> = None;
    let mut imm8_always = false;

    if op == 0x0F {
        let op2 = *code.get(i)?;
        i += 1;
        match op2 {
            0x05 | 0x0B | 0x31 | 0x77 | 0xA2 | 0xAA | 0x06 | 0x07 | 0x08 | 0x09 | 0x30
            | 0x32 | 0x33 | 0x34 | 0x35 | 0x37 => {}
            0xC8..=0xCF => {}
            0x80..=0x8F => {
                rel = true;
                imm = 4;
            }
            0x00..=0x03 | 0x0D | 0x10..=0x17 | 0x18..=0x1F | 0x20..=0x23 | 0x28..=0x2F
            | 0x40..=0x4F | 0x50..=0x6F | 0x74..=0x76 | 0x7C..=0x7F | 0x90..=0x9F | 0xA3
            | 0xA5 | 0xAB | 0xAD | 0xAE | 0xAF | 0xB0..=0xB7 | 0xBB..=0xBF | 0xC0 | 0xC1
            | 0xC3 | 0xC7 | 0xD0..=0xFF => modrm = true,
            0x70..=0x73 | 0xA4 | 0xAC | 0xBA | 0xC2 | 0xC4 | 0xC5 | 0xC6 => {
                modrm = true;
                imm = 1;
            }
            0x38 => {
                let _op3 = *code.get(i)?;
                i += 1;
                modrm = true;
            }
            0x3A => {
                let _op3 = *code.get(i)?;
                i += 1;
                modrm = true;
                imm = 1;
            }
            _ => return None,
        }
    } else {
        match op {
            0x00..=0x03 | 0x08..=0x0B | 0x10..=0x13 | 0x18..=0x1B | 0x20..=0x23 | 0x28..=0x2B
            | 0x30..=0x33 | 0x38..=0x3B | 0x62 | 0x63 | 0x84..=0x8F | 0xD0..=0xD3 | 0xD8..=0xDF
            | 0xFE | 0xFF => modrm = true,
            0x50..=0x5F | 0x90..=0x99 | 0x9B..=0x9F | 0xA4..=0xA7 | 0xAA..=0xAF
            | 0xC3 | 0xC9 | 0xCB..=0xCF | 0xEC..=0xEF | 0xF1 | 0xF5 | 0xF8..=0xFD => {}
            0x68 => imm = imm16or32,
            0x6A => imm = 1,
            0x69 | 0x81 | 0xC7 => {
                modrm = true;
                imm = imm16or32;
            }
            0x6B | 0x80 | 0x82 | 0x83 | 0xC0 | 0xC1 | 0xC6 => {
                modrm = true;
                imm = 1;
            }
            0x70..=0x7F | 0xE0..=0xE3 | 0xEB => {
                rel = true;
                imm = 1;
            }
            0xE8 | 0xE9 => {
                rel_disp = Some(i); // disp32 紧跟在操作码后
                imm = 4;
            }
            0xA0..=0xA3 => {
                // moffs：默认地址宽度 8(x64)/4(x86)，带 67 前缀时 4/2
                imm = if is64 {
                    if p67 { 4 } else { 8 }
                } else if p67 {
                    2
                } else {
                    4
                };
            }
            0xA8 => imm = 1,
            0xA9 => imm = imm16or32,
            0xB0..=0xB7 => imm = 1,
            0xB8..=0xBF => {
                imm = if rex_w {
                    8
                } else if opsize16 {
                    2
                } else {
                    4
                };
            }
            0xC2 | 0xCA => imm = 2,
            0xC8 => imm = 3,
            0xCD => imm = 1,
            0xE4..=0xE7 => imm = 1,
            0xF6 => {
                modrm = true;
                imm8_always = true;
            }
            0xF7 => {
                modrm = true;
                imm8_always = true;
            }
            _ => return None,
        }
    }

    // ModRM / SIB / displacement
    let mut disp_start: Option<usize> = None;
    let mut rip_candidate = false;
    if modrm {
        let m = *code.get(i)?;
        i += 1;
        let md = m >> 6;
        let rm = m & 7;
        let reg = (m >> 3) & 7;
        if op == 0xF6 && !(reg == 0 || reg == 1) {
            imm8_always = false;
        }
        if op == 0xF7 && !(reg == 0 || reg == 1) {
            imm8_always = false;
        }
        let mut disp_size = 0usize;
        if md != 3 {
            if rm == 4 {
                let sib = *code.get(i)?;
                i += 1;
                let base = sib & 7;
                if md == 0 && base == 5 {
                    disp_size = 4;
                }
            } else if md == 0 && rm == 5 {
                disp_size = 4;
                rip_candidate = true;
            }
            if md == 1 {
                disp_size = 1;
            } else if md == 2 {
                disp_size = 4;
            }
        }
        if disp_size > 0 {
            disp_start = Some(i);
            i += disp_size;
        }
    }

    // 立即数
    let mut imm_size = imm as usize;
    if imm8_always {
        imm_size = if op == 0xF6 { 1 } else { imm16or32 as usize };
    }
    i += imm_size;

    if i > code.len() {
        return None;
    }
    let rip_disp = if rip_candidate && is64 {
        disp_start
    } else {
        None
    };
    // 只有真正的相对分支会影响搬迁；moffs 的 imm 不是相对地址
    if matches!(op, 0xA0..=0xA3) {
        rel = false;
    }
    Some(Insn { len: i, rip_disp, rel_disp, rel })
}

/// 在 target 附近（rel32 可达）分配一页可执行内存。
fn alloc_near(target: *const u8) -> Option<*mut u8> {
    let t = target as usize;
    let gran = 0x10000usize;
    let min_delta = 0x10000usize;
    let max_delta = 0x7000_0000usize;
    let mut delta = min_delta;
    while delta < max_delta {
        let dirs: [isize; 2] = [delta as isize, -(delta as isize)];
        for d in dirs {
            let want = (t as isize).checked_add(d)?;
            if want <= (gran as isize) * 2 {
                continue;
            }
            let addr = ((want as usize) & !(gran - 1)) as *mut c_void;
            let p = unsafe {
                VirtualAlloc(addr, 0x1000, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE)
            };
            if !p.is_null() {
                // 确认 rel32 可达
                let dist = (p as usize).abs_diff(t);
                if dist < max_delta {
                    return Some(p as *mut u8);
                }
                // 极端情况下释放（这里不调用 VirtualFree，避免复杂化；记录为失败继续）
            }
        }
        delta += gran;
    }
    None
}

/// 判断函数入口是否为跳转 thunk，并给出跳转目标；不是则返回 None。
unsafe fn thunk_target(p: *const u8) -> Option<usize> {
    let b = std::slice::from_raw_parts(p, 6);
    if b[0] == 0xE9 {
        let rel = i32::from_le_bytes([b[1], b[2], b[3], b[4]]);
        return Some((p as usize).wrapping_add(5).wrapping_add(rel as isize as usize));
    }
    if b[0] == 0xEB {
        let rel = b[1] as i8 as isize;
        return Some((p as usize).wrapping_add(2).wrapping_add(rel as usize));
    }
    if b[0] == 0xFF && b[1] == 0x25 {
        if cfg!(target_pointer_width = "64") {
            let disp = i32::from_le_bytes([b[2], b[3], b[4], b[5]]);
            let slot = (p as usize + 6).wrapping_add(disp as isize as usize);
            return Some(*(slot as *const usize));
        } else {
            let abs = u32::from_le_bytes([b[2], b[3], b[4], b[5]]) as usize;
            return Some(*(abs as *const usize));
        }
    }
    None
}

/// 安装 detour。成功返回原始函数入口（跳板），失败返回错误文本。
///
/// 安全要求：调用方保证目标函数当前没有被其它线程执行（本组件在进程挂起、
/// 入口点尚未运行时安装）。
pub unsafe fn install(target: *mut u8, replacement: *const u8) -> Result<*const u8, String> {
    let is64 = cfg!(target_pointer_width = "64");
    // 若导出入口是 thunk（E9/EB 相对跳转，或 FF25 间接跳转），沿跳转追到真正实现再 Hook。
    let mut cur = target;
    for _ in 0..6 {
        // 关键：在追 thunk 的途中若已到达「被我们打过补丁的入口」，说明该导出与先前某导出共享实现
        //（例如 GetUserDefaultLangID 跳到已 Hook 的 GetUserDefaultLCID）；必须原地返回，绝不能
        // 顺着我们自己的 E9→relay→Hook 继续追，否则会把 Hook 函数本身再 Hook 一次。
        if PATCHED.lock().unwrap_or_else(|e| e.into_inner()).contains(&(cur as usize)) {
            return Ok(cur as *const u8);
        }
        match thunk_target(cur) {
            Some(next) if next != 0 && next != cur as usize => cur = next as *mut u8,
            _ => break,
        }
    }
    let target = cur;
    // 两个导出可能是同一个实现（如 GetUserDefaultLangID 跳到 GetUserDefaultLCID）：同一入口只打一次补丁。
    if PATCHED.lock().unwrap_or_else(|e| e.into_inner()).contains(&(target as usize)) {
        return Ok(target as *const u8);
    }
    // 读取最多 64 字节原始指令
    let mut code = [0u8; 64];
    std::ptr::copy_nonoverlapping(target, code.as_mut_ptr(), code.len());

    let mut off = 0usize;
    let mut reloc: Vec<usize> = Vec::new();
    let mut any_rel = false;
    while off < 5 {
        let ins = decode_one(&code[off..], is64)
            .ok_or_else(|| format!("解码序言失败 @+{}", off))?;
        if ins.rel {
            any_rel = true;
        }
        // RIP 相对寻址与 rel32 CALL/JMP 使用同一种位移修正（orig_next - new_next）。
        if let Some(d) = ins.rip_disp {
            reloc.push(off + d);
        }
        if let Some(d) = ins.rel_disp {
            reloc.push(off + d);
        }
        off += ins.len;
        if off > 48 {
            return Err("序言过长".into());
        }
    }
    if any_rel {
        return Err("序言含相对分支，拒绝内联 Hook".into());
    }
    let patch_len = off;

    let block = alloc_near(target).ok_or_else(|| "附近没有可用内存页".to_string())?;
    // 布局：trampoline @0（最大 48+5=53 字节），relay @0x80
    let relay_off = 0x80usize;
    {
        let dst = block;
        std::ptr::copy_nonoverlapping(code.as_ptr(), dst, patch_len);
        // RIP 相对修正：trampoline 与目标在 ±2GB 内，差值可放进 i32
        for dpos in reloc {
            let orig_disp = i32::from_le_bytes(code[dpos..dpos + 4].try_into().unwrap());
            let orig_next = target as usize + dpos + 4;
            let new_next = block as usize + dpos + 4;
            let new_disp = orig_disp as isize + (orig_next as isize - new_next as isize);
            if new_disp < i32::MIN as isize || new_disp > i32::MAX as isize {
                return Err("RIP 相对位移无法修正".into());
            }
            std::ptr::write_unaligned(dst.add(dpos) as *mut i32, new_disp as i32);
        }
        // 跳回原函数
        let back_dst = target as usize + patch_len;
        let back_src = block as usize + patch_len + 5;
        let back_rel = (back_dst as isize - back_src as isize) as i32;
        *dst.add(patch_len) = 0xE9;
        std::ptr::write_unaligned(dst.add(patch_len + 1) as *mut i32, back_rel);

        // 绝对跳板 -> replacement
        let relay = block.add(relay_off);
        *relay.add(0) = 0xFF;
        *relay.add(1) = 0x25;
        if is64 {
            // x64：FF 25 00000000 = jmp qword ptr [rip+0]，紧跟 8 字节绝对目标。
            std::ptr::write_unaligned(relay.add(2) as *mut i32, 0);
            std::ptr::write_unaligned(relay.add(6) as *mut u64, replacement as u64);
        } else {
            // x86 注意：FF 25 disp32 是「jmp dword ptr [disp32]」（从内存取目标），不是绝对跳转！
            // 这里用 push imm32; ret 直接跳到替换函数，不读内存、不需要远跳板。
            let target = replacement as usize as u32;
            *relay.add(0) = 0x68;
            std::ptr::write_unaligned(relay.add(1) as *mut u32, target);
            *relay.add(5) = 0xC3;
        }
    }
    FlushInstructionCache(GetCurrentProcess(), block as *const c_void, 0x100);

    // 改写目标入口 5 字节
    let mut old = 0u32;
    if VirtualProtect(target as *mut c_void, 5, PAGE_EXECUTE_READWRITE, &mut old) == 0 {
        return Err("VirtualProtect(目标) 失败".into());
    }
    let hook_rel = (block as usize + relay_off) as isize - (target as usize + 5) as isize;
    if hook_rel < i32::MIN as isize || hook_rel > i32::MAX as isize {
        return Err("跳板超出 rel32 范围".into());
    }
    *target = 0xE9;
    std::ptr::write_unaligned(target.add(1) as *mut i32, hook_rel as i32);
    let mut dummy = 0u32;
    VirtualProtect(target as *mut c_void, 5, old, &mut dummy);
    FlushInstructionCache(GetCurrentProcess(), target as *const c_void, 5);
    PATCHED.lock().unwrap_or_else(|e| e.into_inner()).push(target as usize);

    Ok(block as *const u8)
}

/// 已被本组件打过补丁的最终函数入口（用于 thunk 去重）。
static PATCHED: std::sync::Mutex<Vec<usize>> = std::sync::Mutex::new(Vec::new());
