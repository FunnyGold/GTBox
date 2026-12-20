// GTBox Godot 原生桥 clean-room POC：最小 x64 模块加载/回调/卸载回执。
// 仅使用 Win32 API，不依赖第三方库。不执行任何游戏逻辑修改。
#include <windows.h>
#include <winternl.h>
#include <tlhelp32.h>
#include <cstdio>

static HMODULE g_self = nullptr;
static HANDLE g_stop_event = nullptr;
static HANDLE g_worker = nullptr;
static volatile LONG g_worker_done = 0;
static volatile LONG g_probe_calls = 0;
static wchar_t g_dll_path[MAX_PATH]{};
static wchar_t g_receipt_path[MAX_PATH]{};
static wchar_t g_capture_path[MAX_PATH]{};

// ---- 自研最小 x64 内联 detour（仅本 POC 的三个已验证入口）----
// 目标函数前 14~19 字节均为无 RIP 相对寻址的序言；搬迁到独立跳板后绝对跳回。
// 不复制第三方 hook 库。若入口字节/版本不匹配则 fail-closed，不写目标内存。
struct HookSlot {
    const char* name;
    const char* ticket;
    DWORD rva;
    const unsigned char* expected;
    size_t expected_len; // >=14，且正好是完整指令边界
    unsigned char saved[32];
    BYTE* trampoline;
    volatile LONG calls;
    volatile LONG installed;
};
static volatile LONG g_in_hook = 0;
static volatile LONG g_hook_active = 0;
static volatile LONG g_hook_guard = 0;
static volatile LONG g_capture_events = 0;
static BYTE* g_hook_page = nullptr;

static const unsigned char kAddPrologue[] = { 0x41,0x57,0x41,0x56,0x41,0x55,0x41,0x54,0x55,0x57,0x56,0x53,0x48,0x81,0xEC,0xC8,0x00,0x00,0x00 };
static const unsigned char kAppendPrologue[] = { 0x41,0x57,0x41,0x56,0x41,0x55,0x41,0x54,0x55,0x57,0x56,0x53,0x48,0x81,0xEC,0xF8,0x02,0x00,0x00 };
static const unsigned char kSetPrologue[] = { 0x53,0x48,0x83,0xEC,0x30,0x49,0x89,0xD0,0x48,0x8B,0x12,0x48,0x89,0xCB };
static const unsigned char kLabelSetPrologue[] = { 0x41,0x56,0x57,0x56,0x53,0x48,0x83,0xEC,0x48,0x48,0x89,0xCB,0x48,0x8D,0x89,0xD8,0x07,0x00,0x00 };
static HookSlot g_hooks[4] = {
    { "RichTextLabel::add_text", "add_text", 0x17c1070, kAddPrologue, sizeof(kAddPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::append_text", "append_text", 0x17d88d0, kAppendPrologue, sizeof(kAppendPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::set_text", "set_text", 0x17e1ed0, kSetPrologue, sizeof(kSetPrologue), {}, nullptr, 0, 0 },
    { "Label::set_text", "label_set_text", 0x170be30, kLabelSetPrologue, sizeof(kLabelSetPrologue), {}, nullptr, 0, 0 },
};

// 已知目标：Godot 4.6.0 x64 release 模板（pone.exe 104,437,248 B，PE ImageBase 0x140000000）。
// 运行时只按 RVA 定位；不依赖 ASLR 后的固定基址。
static const DWORD kGodot460ImageSize = 105877504u;

static void json_escape(const wchar_t* in, wchar_t* out, size_t cap) {
    size_t j = 0;
    if (!cap) return;
    for (size_t i = 0; in && in[i] && j + 8 < cap; ++i) {
        wchar_t c = in[i];
        if (c == L'\\' || c == L'"') { out[j++] = L'\\'; out[j++] = c; }
        else if (c == L'\n') { out[j++] = L'\\'; out[j++] = L'n'; }
        else if (c == L'\r') { out[j++] = L'\\'; out[j++] = L'r'; }
        else if (c < 0x20) { out[j++] = L' '; }
        else out[j++] = c;
    }
    out[j] = 0;
}

static void append_line(const wchar_t* line) {
    HANDLE f = CreateFileW(g_receipt_path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE,
                           nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (f == INVALID_HANDLE_VALUE) return;
    DWORD written = 0;
    int n = WideCharToMultiByte(CP_UTF8, 0, line, -1, nullptr, 0, nullptr, nullptr);
    if (n > 1) {
        char* u = (char*)HeapAlloc(GetProcessHeap(), 0, (SIZE_T)n);
        if (u) {
            WideCharToMultiByte(CP_UTF8, 0, line, -1, u, n, nullptr, nullptr);
            WriteFile(f, u, (DWORD)(n - 1), &written, nullptr);
            WriteFile(f, "\n", 1, &written, nullptr);
            HeapFree(GetProcessHeap(), 0, u);
        }
    }
    CloseHandle(f);
}

static void emit_event(const wchar_t* event, const wchar_t* extra = L"") {
    wchar_t esc_path[MAX_PATH * 2]{};
    wchar_t line[4096]{};
    json_escape(g_dll_path, esc_path, MAX_PATH * 2 - 2);
    ULONGLONG tick = GetTickCount64();
    swprintf(line, 4096,
        L"{\"schema\":1,\"event\":\"%s\",\"pid\":%lu,\"tid\":%lu,\"tick_ms\":%llu,"
        L"\"module_base\":\"0x%llX\",\"module_path\":\"%s\",\"probe_calls\":%ld%s%s}",
        event, GetCurrentProcessId(), GetCurrentThreadId(), tick,
        (unsigned long long)(ULONG_PTR)g_self, esc_path, g_probe_calls,
        extra[0] ? L"," : L"", extra);
    append_line(line);
}

static void emit_capture_line(const wchar_t* line) {
    if (!g_capture_path[0]) return;
    HANDLE f = CreateFileW(g_capture_path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                           nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (f == INVALID_HANDLE_VALUE) return;
    int n = WideCharToMultiByte(CP_UTF8, 0, line, -1, nullptr, 0, nullptr, nullptr);
    if (n > 1) {
        char* u = (char*)HeapAlloc(GetProcessHeap(), 0, (SIZE_T)n);
        if (u) {
            WideCharToMultiByte(CP_UTF8, 0, line, -1, u, n, nullptr, nullptr);
            DWORD written = 0;
            WriteFile(f, u, (DWORD)(n - 1), &written, nullptr);
            WriteFile(f, "\n", 1, &written, nullptr);
            HeapFree(GetProcessHeap(), 0, u);
        }
    }
    CloseHandle(f);
}

static bool safe_read(const void* src, void* dst, size_t len) {
    if (!src || len == 0 || len > 0x1000) return false;
    ULONG_PTR cur = (ULONG_PTR)src, end = cur + len;
    if (end < cur) return false;
    while (cur < end) {
        MEMORY_BASIC_INFORMATION mbi{};
        if (!VirtualQuery((LPCVOID)cur, &mbi, sizeof(mbi))) return false;
        if (mbi.State != MEM_COMMIT) return false;
        DWORD prot = mbi.Protect & 0xFF;
        if ((mbi.Protect & PAGE_GUARD) || (mbi.Protect & PAGE_NOACCESS) ||
            !(prot == PAGE_READONLY || prot == PAGE_READWRITE || prot == PAGE_WRITECOPY ||
              prot == PAGE_EXECUTE_READ || prot == PAGE_EXECUTE_READWRITE || prot == PAGE_EXECUTE_WRITECOPY)) return false;
        ULONG_PTR region_end = (ULONG_PTR)mbi.BaseAddress + mbi.RegionSize;
        if (region_end <= cur) return false;
        cur = region_end < end ? region_end : end;
    }
    memcpy(dst, src, len);
    return true;
}

// 只读捕获：Godot 4.6 CowData<char32_t> 的 String 首字段为数据指针；实测头布局为
//   [data-32]=引用计数 [data-24]=capacity [data-16]=size [data-8]=hash [data]=char32_t[]。
// 每次读取均先用 VirtualQuery 校验可读性并限制长度；不可读时记录 readable=false，不抛异常。
static void capture_text_probe(HookSlot& h, void* self, const void* str_obj) {
    if (InterlockedIncrement(&g_hook_guard) != 1) { InterlockedDecrement(&g_hook_guard); return; } // 防重入
    InterlockedIncrement(&g_in_hook);
    LONG call_index = InterlockedIncrement(&h.calls);
    if (call_index <= 4096 && g_capture_path[0]) {
        wchar_t hook_w[64]{};
        MultiByteToWideChar(CP_UTF8, 0, h.ticket, -1, hook_w, 64);
        ULONG_PTR data = 0;
        bool obj_ok = safe_read(str_obj, &data, sizeof(data));
        const ULONG64 kMaxChars = 512;
        ULONG64 length = 0;
        wchar_t decoded[513]{};
        bool decoded_ok = false;
        if (obj_ok && data >= 0x10000 && data < 0x0000800000000000ULL) {
            ULONG64 sz = 0;
            if (safe_read((const void*)(data - 16), &sz, sizeof(sz)) && sz <= kMaxChars) {
                length = sz;
                if (sz == 0) {
                    decoded_ok = true;
                } else {
                    unsigned int cps[kMaxChars]{};
                    if (safe_read((const void*)data, cps, (size_t)sz * sizeof(unsigned int))) {
                        size_t out = 0;
                        for (ULONG64 i = 0; i < sz && out + 2 < 513; ++i) {
                            unsigned int c = cps[i];
                            if (c == 0) break;
                            if (c > 0x10FFFF) c = 0xFFFD;
                            if (c <= 0xFFFF) decoded[out++] = (wchar_t)c;
                            else { c -= 0x10000; decoded[out++] = (wchar_t)(0xD800 + (c >> 10)); decoded[out++] = (wchar_t)(0xDC00 + (c & 0x3FF)); }
                        }
                        decoded[out] = 0;
                        decoded_ok = true;
                    }
                }
            }
        } else if (obj_ok && data == 0) {
            decoded_ok = true; // 空 String：CowData::_ptr == nullptr
        }
        wchar_t escaped[1300]{};
        json_escape(decoded, escaped, 1300);
        wchar_t line[4096]{};
        swprintf(line, 4096,
            L"{\"schema\":1,\"event\":\"text_captured\",\"hook\":\"%s\",\"call_index\":%ld,\"pid\":%lu,\"tid\":%lu,"
            L"\"tick_ms\":%llu,\"this\":\"0x%llX\",\"object\":\"0x%llX\",\"readable\":%s,"
            L"\"length\":%llu,\"text\":\"%s\"}",
            hook_w, call_index, GetCurrentProcessId(), GetCurrentThreadId(), GetTickCount64(),
            (unsigned long long)(ULONG_PTR)self, (unsigned long long)(ULONG_PTR)str_obj,
            decoded_ok ? L"true" : L"false", (unsigned long long)length, escaped);
        emit_capture_line(line);
        InterlockedIncrement(&g_capture_events);
    }
    InterlockedDecrement(&g_in_hook);
    InterlockedDecrement(&g_hook_guard);
}

static void HookAddText(void* self, const void* str);
static void HookAppendText(void* self, const void* str);
static void HookSetText(void* self, const void* str);
static void HookLabelSetText(void* self, const void* str);

static bool install_one(HookSlot& h, BYTE* module_base, void* detour) {
    BYTE* target = module_base + h.rva;
    // 先只读核验：PE 主模块大小 + 入口原始字节 + 可读性。
    if (!safe_read(target, h.saved, h.expected_len)) return false;
    if (memcmp(h.saved, h.expected, h.expected_len) != 0) { memset(h.saved, 0, sizeof(h.saved)); return false; }
    // 跳板：搬迁原始序言 + FF25 00000000 [target+len]。
    BYTE* tr = g_hook_page + (DWORD)(h.rva & 0x3FFF) * 0 + 0x100 * (&h - g_hooks) + 0x80;
    // 简单分配到页内槽位，避免复杂指针算术。
    for (int i = 0; i < 4; ++i) if (&g_hooks[i] == &h) tr = g_hook_page + 0x100 * i;
    memcpy(tr, h.saved, h.expected_len);
    BYTE* p = tr + h.expected_len;
    p[0]=0xFF; p[1]=0x25; p[2]=0; p[3]=0; p[4]=0; p[5]=0;
    ULONG_PTR back = (ULONG_PTR)(target + h.expected_len);
    memcpy(p + 6, &back, 8);
    h.trampoline = tr;
    // 写目标：FF25 + 绝对地址 detour，其余补 NOP 到统一长度。只在 VirtualProtect 成功后写。
    DWORD old = 0;
    if (!VirtualProtect(target, h.expected_len, PAGE_EXECUTE_READWRITE, &old)) return false;
    BYTE patch[32]{};
    patch[0]=0xFF; patch[1]=0x25; patch[6]=(BYTE)((ULONG_PTR)detour);
    ULONG_PTR dst = (ULONG_PTR)detour;
    memcpy(patch + 6, &dst, 8);
    memset(patch + 14, 0x90, h.expected_len - 14);
    memcpy(target, patch, h.expected_len);
    FlushInstructionCache(GetCurrentProcess(), target, h.expected_len);
    DWORD dummy = 0;
    VirtualProtect(target, h.expected_len, old, &dummy);
    FlushInstructionCache(GetCurrentProcess(), tr, 0x60);
    InterlockedExchange(&h.installed, 1);
    return true;
}

static void uninstall_all_hooks() {
    if (!InterlockedCompareExchange(&g_hook_active, 0, 0)) return;
    // 等正在执行的 detour 退出（典型几十 ns~数 ms；最多等 500ms）。
    for (int i = 0; i < 500 && InterlockedCompareExchange(&g_in_hook, 0, 0) != 0; ++i) Sleep(1);
    HMODULE base = GetModuleHandleW(nullptr);
    for (int i = 0; i < 4; ++i) {
        HookSlot& h = g_hooks[i];
        if (!InterlockedCompareExchange(&h.installed, 0, 1)) continue;
        BYTE* target = (BYTE*)base + h.rva;
        DWORD old = 0;
        if (VirtualProtect(target, h.expected_len, PAGE_EXECUTE_READWRITE, &old)) {
            memcpy(target, h.saved, h.expected_len);
            FlushInstructionCache(GetCurrentProcess(), target, h.expected_len);
            DWORD dummy = 0;
            VirtualProtect(target, h.expected_len, old, &dummy);
        }
    }
    InterlockedExchange(&g_hook_active, 0);
}

static void emit_hook_stats() {
    wchar_t extra[512]{};
    swprintf(extra, 512,
        L"\"x64_pe\":true,\"capture_events\":%ld,\"hooks_installed\":%ld,\"add_text_calls\":%ld,"
        L"\"append_text_calls\":%ld,\"set_text_calls\":%ld,\"label_set_text_calls\":%ld,\"hook_guard\":%ld",
        g_capture_events, InterlockedCompareExchange(&g_hook_active, 0, 0),
        InterlockedCompareExchange(&g_hooks[0].calls, 0, 0), InterlockedCompareExchange(&g_hooks[1].calls, 0, 0),
        InterlockedCompareExchange(&g_hooks[2].calls, 0, 0), InterlockedCompareExchange(&g_hooks[3].calls, 0, 0),
        InterlockedCompareExchange(&g_hook_guard, 0, 0));
    emit_event(L"hook_stats", extra);
}

static void install_known_text_hooks() {
    // 只在显式给出 capture 路径时开启；否则保持纯模块加载探测（最小权限/最小副作用）。
    DWORD env_len = GetEnvironmentVariableW(L"GTBOX_GODOT_CAPTURE", g_capture_path, MAX_PATH);
    if (!env_len || env_len >= MAX_PATH) { g_capture_path[0] = 0; return; }
    HMODULE main_mod = GetModuleHandleW(nullptr);
    wchar_t exe_path[MAX_PATH]{};
    GetModuleFileNameW(main_mod, exe_path, MAX_PATH);
    wchar_t exe_name[MAX_PATH]{};
    const wchar_t* slash = wcsrchr(exe_path, L'\\');
    lstrcpynW(exe_name, slash ? slash + 1 : exe_path, MAX_PATH);
    if (_wcsicmp(exe_name, L"pone.exe") != 0) {
        emit_event(L"hooks_skipped", L"\"reason\":\"bundle_not_registered_for_this_executable\"");
        return;
    }
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, GetCurrentProcessId());
    MODULEENTRY32W me{}; me.dwSize = sizeof(me);
    DWORD image_size = 0;
    if (snap != INVALID_HANDLE_VALUE) {
        if (Module32FirstW(snap, &me)) image_size = (DWORD)me.modBaseSize;
        CloseHandle(snap);
    }
    if (image_size != kGodot460ImageSize) {
        emit_event(L"hooks_skipped", L"\"reason\":\"image_size_not_godot_4_6_0_bucket\"");
        return;
    }
    g_hook_page = (BYTE*)VirtualAlloc(nullptr, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (!g_hook_page) { emit_event(L"hooks_skipped", L"\"reason\":\"trampoline_alloc_failed\""); return; }
    // 一次性安装：任何失败均回滚已安装项并保持游戏原样。
    BYTE* base = (BYTE*)main_mod;
    BOOL ok0 = install_one(g_hooks[0], base, (void*)&HookAddText);
    BOOL ok1 = install_one(g_hooks[1], base, (void*)&HookAppendText);
    BOOL ok2 = install_one(g_hooks[2], base, (void*)&HookSetText);
    BOOL ok3 = install_one(g_hooks[3], base, (void*)&HookLabelSetText);
    if (!(ok0 && ok1 && ok2 && ok3)) {
        // 只回滚已经改写的项（uninstall 会恢复其原始字节）。
        InterlockedExchange(&g_hook_active, 1);
        uninstall_all_hooks();
        wchar_t extra[128]{};
        swprintf(extra, 160, L"\"reason\":\"entry_bytes_mismatch\",\"add\":%d,\"append\":%d,\"set\":%d,\"label_set\":%d", ok0, ok1, ok2, ok3);
        emit_event(L"hooks_skipped", extra);
        return;
    }
    InterlockedExchange(&g_hook_active, 1);
    emit_event(L"hooks_installed", L"\"bucket\":\"godot_4_6_0_x64\",\"add_rva\":\"0x17c1070\",\"append_rva\":\"0x17d88d0\",\"set_rva\":\"0x17e1ed0\",\"label_set_rva\":\"0x170be30\"");
}

// 观测模式替换入口：只读记录参数后原样转发（原函数返回值/绘制行为不变）。
__attribute__((noinline)) static void HookAddText(void* self, const void* str) {
    capture_text_probe(g_hooks[0], self, str);
    ((void(*)(void*, const void*))g_hooks[0].trampoline)(self, str);
}
__attribute__((noinline)) static void HookAppendText(void* self, const void* str) {
    capture_text_probe(g_hooks[1], self, str);
    ((void(*)(void*, const void*))g_hooks[1].trampoline)(self, str);
}
__attribute__((noinline)) static void HookSetText(void* self, const void* str) {
    capture_text_probe(g_hooks[2], self, str);
    ((void(*)(void*, const void*))g_hooks[2].trampoline)(self, str);
}
__attribute__((noinline)) static void HookLabelSetText(void* self, const void* str) {
    capture_text_probe(g_hooks[3], self, str);
    ((void(*)(void*, const void*))g_hooks[3].trampoline)(self, str);
}

static void emit_environment() {
    wchar_t buf[4096]{};
    PEB* peb = (PEB*)__readgsqword(0x60);
    SYSTEM_INFO si{};
    GetNativeSystemInfo(&si);
    OSVERSIONINFOW os{};
    os.dwOSVersionInfoSize = sizeof(os);
    // 不使用已弃用的 GetVersionEx 作兼容性判断；仅从 ntdll 的 RtlGetVersion 获取真实版本。
    typedef LONG (WINAPI *RtlGetVersionFn)(PRTL_OSVERSIONINFOW);
    HMODULE nt = GetModuleHandleW(L"ntdll.dll");
    auto rtl_get_version = nt ? (RtlGetVersionFn)GetProcAddress(nt, "RtlGetVersion") : nullptr;
    if (rtl_get_version) rtl_get_version((PRTL_OSVERSIONINFOW)&os);
    swprintf(buf, 4096,
        L"\"peb\":\"0x%llX\",\"image_base\":\"0x%llX\",\"pointer_bytes\":%u,"
        L"\"native_arch\":%u,\"windows_version\":\"%lu.%lu.%lu\",\"windows_build\":%lu",
        (unsigned long long)(ULONG_PTR)peb, (unsigned long long)(ULONG_PTR)GetModuleHandleW(nullptr),
        (unsigned)sizeof(void*), (unsigned)si.wProcessorArchitecture,
        (unsigned long)os.dwMajorVersion, (unsigned long)os.dwMinorVersion,
        (unsigned long)os.dwBuildNumber, (unsigned long)os.dwBuildNumber);
    emit_event(L"environment", buf);

    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, GetCurrentProcessId());
    if (snap == INVALID_HANDLE_VALUE) return;
    MODULEENTRY32W me{};
    me.dwSize = sizeof(me);
    int count = 0;
    if (Module32FirstW(snap, &me)) {
        do {
            if (count++ >= 48) break;
            wchar_t exe[MAX_PATH * 2]{}, extra[2048]{};
            json_escape(me.szExePath, exe, MAX_PATH * 2 - 2);
            swprintf(extra, 2048, L"\"mod_name\":\"%s\",\"mod_base\":\"0x%llX\",\"mod_size\":%lu,\"mod_path\":\"%s\"",
                me.szModule, (unsigned long long)(ULONG_PTR)me.modBaseAddr, (unsigned long)me.modBaseSize, exe);
            emit_event(L"module", extra);
        } while (Module32NextW(snap, &me));
    }
    CloseHandle(snap);
}

static DWORD WINAPI worker_main(LPVOID) {
    // 故意在独立线程里做重活：DllMain 的 loader lock 内不等待/不解析导入。
    emit_event(L"worker_started");
    emit_environment();
    install_known_text_hooks();
    emit_event(L"callback_heartbeat");
    WaitForSingleObject(g_stop_event, INFINITE);
    emit_hook_stats();
    emit_event(L"worker_stopping");
    InterlockedExchange(&g_worker_done, 1);
    return 0;
}

extern "C" __declspec(dllexport) DWORD WINAPI GodotBridgeProbe() {
    LONG v = InterlockedIncrement(&g_probe_calls);
    emit_event(L"export_callback");
    return (DWORD)v;
}

extern "C" __declspec(dllexport) DWORD WINAPI GodotBridgeGetProbeCalls() {
    return (DWORD)g_probe_calls;
}

extern "C" __declspec(dllexport) BOOL WINAPI GodotBridgeRequestUnload() {
    uninstall_all_hooks();
    if (g_stop_event) SetEvent(g_stop_event);
    if (g_worker) WaitForSingleObject(g_worker, 4000);
    return (BOOL)g_worker_done;
}

BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH) {
        g_self = inst;
        DisableThreadLibraryCalls(inst);
        GetModuleFileNameW(inst, g_dll_path, MAX_PATH);
        if (!GetEnvironmentVariableW(L"GTBOX_GODOT_RECEIPT", g_receipt_path, MAX_PATH)) {
            wchar_t tmp[MAX_PATH]{};
            GetTempPathW(MAX_PATH, tmp);
            lstrcpynW(g_receipt_path, tmp, MAX_PATH);
            lstrcatW(g_receipt_path, L"gtbox_godot_bridge_default.jsonl");
        }
        g_stop_event = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        if (!g_stop_event) return FALSE;
        g_worker = CreateThread(nullptr, 0, worker_main, nullptr, 0, nullptr);
        if (!g_worker) { CloseHandle(g_stop_event); g_stop_event = nullptr; return FALSE; }
    } else if (reason == DLL_PROCESS_DETACH) {
        // 正常路径由 GodotBridgeRequestUnload 先让工作线程有序退出。
        uninstall_all_hooks();
        if (g_stop_event) SetEvent(g_stop_event);
        if (g_worker) {
            if (WaitForSingleObject(g_worker, 2000) == WAIT_OBJECT_0) CloseHandle(g_worker);
            g_worker = nullptr;
        }
        emit_event(L"dll_detached");
        if (g_stop_event) { CloseHandle(g_stop_event); g_stop_event = nullptr; }
        g_self = nullptr;
    }
    return TRUE;
}
