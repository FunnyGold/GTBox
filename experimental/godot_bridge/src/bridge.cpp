// GTBox Godot 原生桥 clean-room POC：最小 x64 模块加载/回调/卸载回执。
// 仅使用 Win32 API，不依赖第三方库。不执行任何游戏逻辑修改。
#include <windows.h>
#include <winternl.h>
#include <tlhelp32.h>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <intrin.h>
#include "shm_ring.h"

static HMODULE g_self = nullptr;
static HANDLE g_stop_event = nullptr;
static HANDLE g_worker = nullptr;
static volatile LONG g_worker_done = 0;
static volatile LONG g_probe_calls = 0;
static wchar_t g_dll_path[MAX_PATH]{};
static wchar_t g_receipt_path[MAX_PATH]{};
static HANDLE g_shm_handle = nullptr;
static GtRingHeader* g_shm = nullptr;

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
static BYTE* g_hook_page = nullptr;
static HANDLE g_frozen_handles[512]{};
static DWORD g_frozen_count = 0;
// M4：每个映射槽最多缓存一个自建 Godot String 缓冲区，反复回填复用，不在热路径持续泄漏。
// 卸载停止世界阶段归还本桥持有的那份初始引用；若 Label 仍持有（refcount 余量>0），由引擎之后自行释放。
static volatile LONG64 g_pinned_data[GTBOX_MAP_MAX]{};
static volatile LONG g_pinned_allocations = 0;
static volatile LONG g_pinned_reuses = 0;
static volatile LONG g_pinned_release_decremented = 0;
static volatile LONG g_pinned_release_zero_freed = 0;
static volatile LONG g_pinned_release_left_to_engine = 0;
static volatile LONG64 g_pinned_hash[GTBOX_MAP_MAX]{};
static const int kRetiredMax = GTBOX_MAP_MAX * 16; // bounded hot-reload churn: 16 full-table replacements (1024 pointers)
static volatile LONG64 g_retired_data[kRetiredMax]{};
static volatile LONG g_retired_count = 0;
static volatile LONG g_retired_total = 0;
static volatile LONG g_map_snapshot_retries = 0;
static volatile LONG g_map_reload_retired_overflow = 0;
static void release_pinned_one(ULONG_PTR data);
// String CowData ABI：0 = 4.6+/4.7 布局（ref@ptr-32,size@ptr-16,data@ptr）；
//                   1 = 4.4 及更早布局（ref@ptr-16,size@ptr-8,data@ptr，无独立capacity字段）。
static int g_string_abi = 0;

static const unsigned char kAddPrologue[] = { 0x41,0x57,0x41,0x56,0x41,0x55,0x41,0x54,0x55,0x57,0x56,0x53,0x48,0x81,0xEC,0xC8,0x00,0x00,0x00 };
static const unsigned char kAppendPrologue[] = { 0x41,0x57,0x41,0x56,0x41,0x55,0x41,0x54,0x55,0x57,0x56,0x53,0x48,0x81,0xEC,0xF8,0x02,0x00,0x00 };
static const unsigned char kSetPrologue[] = { 0x53,0x48,0x83,0xEC,0x30,0x49,0x89,0xD0,0x48,0x8B,0x12,0x48,0x89,0xCB };
static const unsigned char kLabelSetPrologue[] = { 0x41,0x56,0x57,0x56,0x53,0x48,0x83,0xEC,0x48,0x48,0x89,0xCB,0x48,0x8D,0x89,0xD8,0x07,0x00,0x00 };
// Godot 4.7.2 stable (Mobhent.exe image 0x69B8000): Label::set_text RVA 0x18911d0。
// 入口前14字节恰为完整指令边界：push r15/r14/rdi/rsi/rbx; sub rsp,40; mov rbx,rcx。
static const unsigned char kLabel472Prologue[] = { 0x41,0x57,0x41,0x56,0x57,0x56,0x53,0x48,0x83,0xEC,0x40,0x48,0x89,0xCB };
// Godot 4.4.1.stable.official (GoingFlat.exe image 0x5E5A000)：Label 入口序言16B，RichTextLabel 三入口经直接绑定helper核验。
static const unsigned char kFlatLabelPrologue[] = { 0x41,0x54,0x55,0x57,0x56,0x53,0x48,0x83,0xEC,0x40,0x48,0x8D,0xB9,0x68,0x09,0x00,0x00 };
static const unsigned char kFlatRTAddPrologue[] = { 0x41,0x57,0x41,0x56,0x41,0x55,0x41,0x54,0x55,0x57,0x56,0x53,0x48,0x81,0xEC,0x88,0x00,0x00,0x00 };
static const unsigned char kFlatRTAppendPrologue[] = { 0x41,0x57,0x41,0x56,0x41,0x55,0x41,0x54,0x55,0x57,0x56,0x53,0x48,0x81,0xEC,0xF8,0x02,0x00,0x00 };
static const unsigned char kFlatRTSetPrologue[] = { 0x57,0x56,0x53,0x48,0x83,0xEC,0x20,0x48,0x89,0xD6,0x48,0x8B,0x12,0x48,0x89,0xCB,0x48,0x85,0xD2 };
// Godot 4.7.x（Justan 4.7.0 / Mobhent 4.7.2）RichTextLabel 三入口：经类绑定 LEA + .pdata 函数起点校验（Round310）。
// add_text 4.7 栈帧 0xd8（4.6 为 0xc8）；append_text 前缀与 4.6 相同；set_text 4.7 ABI 变化（0x38 栈帧，16B 边界）。
static const unsigned char kRT47AddPrologue[] = { 0x41,0x57,0x41,0x56,0x41,0x55,0x41,0x54,0x55,0x57,0x56,0x53,0x48,0x81,0xEC,0xD8,0x00,0x00,0x00 };
static const unsigned char kRT47AppendPrologue[] = { 0x41,0x57,0x41,0x56,0x41,0x55,0x41,0x54,0x55,0x57,0x56,0x53,0x48,0x81,0xEC,0xF8,0x02,0x00,0x00 };
static const unsigned char kRT47SetPrologue[] = { 0x48,0x83,0xEC,0x38,0x49,0x89,0xD1,0x48,0x8B,0x12,0x49,0x89,0xC8,0x48,0x85,0xD2 };
static const int kHookCount = 16;
static HookSlot g_hooks[kHookCount] = {
    { "RichTextLabel::add_text", "add_text", 0x17c1070, kAddPrologue, sizeof(kAddPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::append_text", "append_text", 0x17d88d0, kAppendPrologue, sizeof(kAppendPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::set_text", "set_text", 0x17e1ed0, kSetPrologue, sizeof(kSetPrologue), {}, nullptr, 0, 0 },
    { "Label::set_text", "label_set_text", 0x170be30, kLabelSetPrologue, sizeof(kLabelSetPrologue), {}, nullptr, 0, 0 },
    { "Label::set_text (Godot 4.7.2)", "label_set_text", 0x18911d0, kLabel472Prologue, sizeof(kLabel472Prologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::add_text (4.4.1)", "add_text", 0x16b6a60, kFlatRTAddPrologue, sizeof(kFlatRTAddPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::append_text (4.4.1)", "append_text", 0x16c53d0, kFlatRTAppendPrologue, sizeof(kFlatRTAppendPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::set_text (4.4.1)", "set_text", 0x16cd600, kFlatRTSetPrologue, sizeof(kFlatRTSetPrologue), {}, nullptr, 0, 0 },
    { "Label::set_text (4.4.1)", "label_set_text", 0x1621f90, kFlatLabelPrologue, sizeof(kFlatLabelPrologue), {}, nullptr, 0, 0 },
    // JustanNPC Godot 4.7.stable.official：成员指针经0x1888457 lea写入[rsi+0x48]，独立入口字节核验，不沿用Mobhent RVA。
    { "Label::set_text (Godot 4.7.0 JustanNPC)", "label_set_text", 0x188d1c0, kLabel472Prologue, sizeof(kLabel472Prologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::add_text (4.7.0 JustanNPC)", "add_text", 0x1965880, kRT47AddPrologue, sizeof(kRT47AddPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::set_text (4.7.0 JustanNPC)", "set_text", 0x1970470, kRT47SetPrologue, sizeof(kRT47SetPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::append_text (4.7.0 JustanNPC)", "append_text", 0x19664d0, kRT47AppendPrologue, sizeof(kRT47AppendPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::add_text (4.7.2 Mobhent)", "add_text", 0x1969900, kRT47AddPrologue, sizeof(kRT47AddPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::set_text (4.7.2 Mobhent)", "set_text", 0x1974550, kRT47SetPrologue, sizeof(kRT47SetPrologue), {}, nullptr, 0, 0 },
    { "RichTextLabel::append_text (4.7.2 Mobhent)", "append_text", 0x196a550, kRT47AppendPrologue, sizeof(kRT47AppendPrologue), {}, nullptr, 0, 0 },
};

// 已知目标：Godot 4.6.0 x64 release 模板（pone.exe 104,437,248 B，PE ImageBase 0x140000000）。
// 运行时只按 RVA 定位；不依赖 ASLR 后的固定基址。
static const DWORD kGodot460ImageSize = 105877504u;
static const DWORD kMobhent472ImageSize = 0x69B8000u; // 110,854,144 B，Godot 4.7.2.stable.official
static const DWORD kGoingFlat441ImageSize = 0x5E5A000u; // 98,934,784 B，Godot 4.4.1.stable.official
static const DWORD kJustan470ImageSize = 0x69D3000u; // 110,964,736 B，Godot 4.7.stable.official (JustanNPC 0.2)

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

// ---- 自有共享内存无锁有界环形槽（仅本地内存，无网络/无游戏线程文件 I/O）----
static void close_shm() {
    if (g_shm) { UnmapViewOfFile(g_shm); g_shm = nullptr; }
    if (g_shm_handle) { CloseHandle(g_shm_handle); g_shm_handle = nullptr; }
}

static bool open_shm() {
    wchar_t name[256]{};
    DWORD n = GetEnvironmentVariableW(L"GTBOX_GODOT_SHM", name, 256);
    if (!n || n >= 256) return false;
    g_shm_handle = OpenFileMappingW(FILE_MAP_READ | FILE_MAP_WRITE, FALSE, name);
    if (!g_shm_handle) return false;
    g_shm = (GtRingHeader*)MapViewOfFile(g_shm_handle, FILE_MAP_READ | FILE_MAP_WRITE, 0, 0, GTBOX_SHM_SIZE);
    if (!g_shm) { CloseHandle(g_shm_handle); g_shm_handle = nullptr; return false; }
    if (g_shm->magic != GTBOX_SHM_MAGIC || g_shm->version != GTBOX_SHM_VERSION ||
        g_shm->slot_count != GTBOX_RING_SLOTS || g_shm->header_size != GTBOX_SHM_HEADER_SIZE) {
        close_shm();
        return false;
    }
    return true;
}

static size_t utf32_to_utf8(const unsigned int* cps, size_t count, char* out, size_t cap) {
    size_t j = 0;
    for (size_t i = 0; i < count; ++i) {
        unsigned int c = cps[i];
        if (c == 0) break;
        if (c > 0x10FFFF || (c >= 0xD800 && c <= 0xDFFF)) c = 0xFFFD;
        unsigned char tmp[4]; size_t n = 0;
        if (c < 0x80) { tmp[0] = (unsigned char)c; n = 1; }
        else if (c < 0x800) { tmp[0] = (unsigned char)(0xC0 | (c >> 6)); tmp[1] = (unsigned char)(0x80 | (c & 0x3F)); n = 2; }
        else if (c < 0x10000) { tmp[0] = (unsigned char)(0xE0 | (c >> 12)); tmp[1] = (unsigned char)(0x80 | ((c >> 6) & 0x3F)); tmp[2] = (unsigned char)(0x80 | (c & 0x3F)); n = 3; }
        else { tmp[0] = (unsigned char)(0xF0 | (c >> 18)); tmp[1] = (unsigned char)(0x80 | ((c >> 12) & 0x3F)); tmp[2] = (unsigned char)(0x80 | ((c >> 6) & 0x3F)); tmp[3] = (unsigned char)(0x80 | (c & 0x3F)); n = 4; }
        if (j + n >= cap) break;
        memcpy(out + j, tmp, n); j += n;
    }
    out[j] = 0;
    return j;
}

static size_t utf8_to_utf32(const char* s, size_t len, unsigned int* out, size_t cap) {
    size_t i = 0, j = 0;
    while (i < len && j + 1 < cap) {
        unsigned char c = (unsigned char)s[i];
        unsigned int cp = 0xFFFD; size_t n = 1;
        if (c < 0x80) { cp = c; n = 1; }
        else if ((c & 0xE0) == 0xC0 && i + 1 < len) { cp = ((c & 0x1F) << 6) | (s[i + 1] & 0x3F); n = 2; }
        else if ((c & 0xF0) == 0xE0 && i + 2 < len) { cp = ((c & 0x0F) << 12) | ((s[i + 1] & 0x3F) << 6) | (s[i + 2] & 0x3F); n = 3; }
        else if ((c & 0xF8) == 0xF0 && i + 3 < len) { cp = ((c & 0x07) << 18) | ((s[i + 1] & 0x3F) << 12) | ((s[i + 2] & 0x3F) << 6) | (s[i + 3] & 0x3F); n = 4; }
        if (cp > 0x10FFFF || (cp >= 0xD800 && cp <= 0xDFFF)) cp = 0xFFFD;
        out[j++] = cp; i += n;
    }
    out[j] = 0;
    return j;
}

static bool publish_slot(uint32_t type, uint32_t hook_index, uint32_t map_index,
                         uint64_t self, uint64_t arg, const char* text, uint32_t len, uint64_t tick) {
    GtRingHeader* h = g_shm;
    if (!h || len >= GTBOX_SLOT_TEXT_MAX) return false;
    LONG64 pos = 0; bool claimed = false;
    for (int attempt = 0; attempt < 16; ++attempt) {
        LONG64 tail = gtbox_atomic_load64(&h->tail);
        LONG64 head = gtbox_atomic_load64(&h->head);
        if (tail - head >= (LONG64)GTBOX_RING_SLOTS) {
            InterlockedIncrement64(&h->dropped_full);
            return false;
        }
        if (InterlockedCompareExchange64(&h->tail, tail + 1, tail) == tail) { pos = tail; claimed = true; break; }
    }
    if (!claimed) { InterlockedIncrement64(&h->dropped_full); return false; }
    GtSlot* s = &gtbox_slots(h)[pos % GTBOX_RING_SLOTS];
    // 有界队列不变式：tail-head<SLOTS 时该槽必已被消费者释放（seq==pos）。只自旋等待内存可见性。
    for (int spin = 0; gtbox_atomic_load64(&s->seq) != pos && spin < 100000; ++spin) _mm_pause();
    if (gtbox_atomic_load64(&s->seq) != pos) { InterlockedIncrement64(&h->dropped_full); return false; }
    s->type = type;
    s->length = len;
    s->tick_ms = tick;
    s->pid = GetCurrentProcessId();
    s->tid = GetCurrentThreadId();
    s->map_index = map_index;
    s->flags = hook_index;
    s->object = self;
    s->arg_object = arg;
    if (len) memcpy(s->text, text, len);
    s->text[len] = 0;
    InterlockedExchange64(&s->seq, pos + 1); // 发布屏障：先写完槽内容，再让消费者看到
    if (type == GTBOX_EV_CAPTURED) InterlockedIncrement64(&h->produced_captured);
    if (type == GTBOX_EV_APPLIED) InterlockedIncrement64(&h->produced_applied);
    return true;
}

// GTBox 自有假翻译目标 String：仅在匹配内置映射时调用。
// Godot 4.6 CowData<char32_t> 实测布局：[base+0]=refcount,[+8]=capacity,[+16]=size（含 NUL）,[+32]=UTF-32。
// Memory::alloc_static(false) 在 release 下就是 malloc，因此 UCRT malloc 的块可被引擎引用计数/释放。
// POC 故意保留初始引用（不 decrement），避免自建对象析构路径风险；每个命中的映射只泄漏约数百字节。
static uint64_t make_pinned_godot_string_utf8(const char* utf8, uint32_t len) {
    unsigned int cps[257]{};
    size_t count = utf8_to_utf32(utf8, len, cps, 256);
    size_t size = count + 1;       // 含终止 NUL，与实测 size=length('hide')+1=5 一致
    size_t header = (g_string_abi == 1) ? 16u : 32u;
    size_t capacity = count + 2;
    uint8_t* base = (uint8_t*)calloc(1, header + capacity * sizeof(unsigned int));
    if (!base) return 0;
    *(uint64_t*)(base + 0) = 1; // refcount
    if (g_string_abi == 1) {
        // Godot 4.4 CowData: refcount@+0, size@+8, data@+16。
        *(uint64_t*)(base + 8) = size;
    } else {
        // Godot 4.6/4.7 CowData: refcount@+0, capacity@+8, size@+16, data@+32。
        *(uint64_t*)(base + 8) = capacity;
        *(uint64_t*)(base + 16) = size;
        *(uint64_t*)(base + 24) = 0;
    }
    unsigned int* data = (unsigned int*)(base + header);
    if (count) memcpy(data, cps, count * sizeof(unsigned int));
    data[count] = 0;
    return (uint64_t)(ULONG_PTR)data;
}

static uint64_t fnv1a64(const char* data, uint32_t len) {
    uint64_t h = 1469598103934665603ULL;
    for (uint32_t i = 0; i < len; ++i) { h ^= (unsigned char)data[i]; h *= 1099511628211ULL; }
    return h;
}

// 映射表快照：宿主（注入器）是唯一写者，使用 generation 奇偶 seqlock 发布；游戏线程从不等锁，
// 若正好遇到宿主写入（奇/变更）只短暂重试；超出次数则本次不映射、原样透传，不阻塞游戏。
static bool snapshot_maps(GtMapping* out, uint32_t& count, bool& enabled) {
    for (int attempt = 0; attempt < 64; ++attempt) {
        LONG64 g1 = gtbox_atomic_load64(&g_shm->map_generation);
        if (g1 & 1) { _mm_pause(); continue; }
        _ReadWriteBarrier();
        enabled = gtbox_atomic_load32(&g_shm->translate_enabled) != 0;
        count = g_shm->map_count;
        if (count > GTBOX_MAP_MAX) count = GTBOX_MAP_MAX;
        for (uint32_t i = 0; i < count; ++i) memcpy(&out[i], (const void*)&g_shm->maps[i], sizeof(GtMapping));
        _ReadWriteBarrier();
        LONG64 g2 = gtbox_atomic_load64(&g_shm->map_generation);
        if (g1 == g2) return true;
        InterlockedIncrement(&g_map_snapshot_retries);
    }
    InterlockedIncrement(&g_map_snapshot_retries);
    return false;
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

// 只读解码原始 String（Godot 4.6 CowData<char32_t>）：[data-16]=size（含末尾 NUL），[data]=char32_t[]。
static bool read_string_codepoints(const void* str_obj, unsigned int* cps, size_t cap, size_t& count, uint64_t& raw_size) {
    count = 0; raw_size = 0;
    uint64_t data = 0;
    if (!safe_read(str_obj, &data, sizeof(data))) return false;
    if (data == 0) { cps[0] = 0; return true; } // 空 String 的 _ptr 为 nullptr
    if (data < 0x10000 || data >= 0x0000800000000000ULL) return false;
    uint64_t sz = 0;
    const uint64_t size_offset = (g_string_abi == 1) ? 8u : 16u;
    if (!safe_read((const void*)(data - size_offset), &sz, sizeof(sz)) || sz == 0 || sz > cap) return false;
    raw_size = sz;
    unsigned int tmp[513]{};
    if (!safe_read((const void*)data, tmp, (size_t)sz * sizeof(unsigned int))) return false;
    while (count < sz && tmp[count] != 0) ++count;
    if (count) memcpy(cps, tmp, count * sizeof(unsigned int));
    cps[count] = 0;
    return true;
}

// 观测/可选回填核心：只执行一次环形槽发布（无文件/无等待）；仅当命中共享内存中的内置映射时，
// 在栈上返回一个自建 Godot String 数据指针，由替换入口传给原函数。绝不修改调用者原 String。
static const void* capture_prepare(HookSlot& h, void* self, const void* str_obj, ULONG_PTR* out_custom_data) {
    *out_custom_data = 0;
    const void* original_arg = str_obj;
    if (!g_shm) return original_arg;
    if (InterlockedIncrement(&g_hook_guard) != 1) { InterlockedDecrement(&g_hook_guard); return original_arg; }
    LARGE_INTEGER q0{}, q1{};
    QueryPerformanceCounter(&q0);
    InterlockedIncrement(&h.calls);
    uint64_t tick = GetTickCount64();
    unsigned int cps[513]{};
    size_t count = 0; uint64_t raw_size = 0;
    if (read_string_codepoints(str_obj, cps, 513, count, raw_size)) {
        char orig_utf8[GTBOX_SLOT_TEXT_MAX]{};
        uint32_t orig_len = (uint32_t)utf32_to_utf8(cps, count, orig_utf8, sizeof(orig_utf8));
        uint32_t hidx = (uint32_t)(&h - g_hooks);
        uint64_t self_addr = (uint64_t)(ULONG_PTR)self;
        uint64_t arg_addr = (uint64_t)(ULONG_PTR)str_obj;
        publish_slot(GTBOX_EV_CAPTURED, hidx, GTBOX_NO_MAP, self_addr, arg_addr, orig_utf8, orig_len, tick);
        GtMapping maps_copy[GTBOX_MAP_MAX]; // only first maps(count) entries are read; avoid zeroing ~25KiB per hook call
        uint32_t maps = 0; bool maps_enabled = false;
        if (snapshot_maps(maps_copy, maps, maps_enabled) && maps_enabled) {
            for (uint32_t i = 0; i < maps; ++i) {
                GtMapping& m = maps_copy[i];
                if (!m.enabled || m.from_len != orig_len || m.from_len >= GTBOX_MAP_FROM_MAX ||
                    m.to_len == 0 || m.to_len >= GTBOX_MAP_TO_MAX) continue;
                if (memcmp(m.from, orig_utf8, orig_len) != 0) continue;
                uint64_t want_hash = fnv1a64(m.to, m.to_len);
                uint64_t data = (uint64_t)gtbox_atomic_load64(&g_pinned_data[i]);
                uint64_t cached_hash = (uint64_t)gtbox_atomic_load64(&g_pinned_hash[i]);
                if (data && cached_hash == want_hash) {
                    InterlockedIncrement(&g_pinned_reuses); // 同一映射复用同一合法 String 缓冲区
                } else {
                    uint64_t old_data = data;
                    uint64_t new_data = make_pinned_godot_string_utf8(m.to, m.to_len);
                    if (new_data) {
                        if (old_data) {
                            // 热更新改了译文：旧缓冲区不立即释放（可能仍被 Label 持有）；移入 retired，卸载时统一归还桥引用。
                            LONG slot = InterlockedIncrement(&g_retired_count) - 1;
                            InterlockedIncrement(&g_retired_total);
                            if (slot < kRetiredMax) InterlockedExchange64(&g_retired_data[slot], (LONG64)old_data);
                            else {
                                // Retired ring saturated: drop only the bridge's own cache reference now.
                                // Engine-held refs remain >0; if ours was the last ref (before==1) freeing is safe.
                                InterlockedIncrement(&g_map_reload_retired_overflow);
                                release_pinned_one(old_data);
                            }
                        }
                        InterlockedExchange64(&g_pinned_data[i], (LONG64)new_data);
                        InterlockedExchange64(&g_pinned_hash[i], (LONG64)want_hash);
                        data = new_data;
                        InterlockedIncrement(&g_pinned_allocations);
                    } else {
                        data = 0; // 分配失败：本次不替换，避免用旧译文
                    }
                }
                if (data) {
                    *out_custom_data = (ULONG_PTR)data;
                    publish_slot(GTBOX_EV_APPLIED, hidx, i, self_addr, arg_addr, m.to, m.to_len, tick);
                }
                break;
            }
        }
    }
    QueryPerformanceCounter(&q1);
    LONG64 dt = q1.QuadPart - q0.QuadPart;
    if (dt > 0) {
        InterlockedExchangeAdd64(&g_shm->qpc_total, dt);
        InterlockedIncrement64(&g_shm->qpc_samples);
        LONG64 old = gtbox_atomic_load64(&g_shm->qpc_max);
        while (dt > old && InterlockedCompareExchange64(&g_shm->qpc_max, dt, old) != old) old = gtbox_atomic_load64(&g_shm->qpc_max);
    }
    InterlockedDecrement(&g_hook_guard);
    return original_arg;
}

static void HookAddText(void* self, const void* str);
static void HookAppendText(void* self, const void* str);
static void HookSetText(void* self, const void* str);
static void HookLabelSetText(void* self, const void* str);
static void HookMobhentLabelSetText(void* self, const void* str);
static void HookFlatRTAddText(void* self, const void* str);
static void HookFlatRTAppendText(void* self, const void* str);
static void HookFlatRTSetText(void* self, const void* str);
static void HookFlatLabelSetText(void* self, const void* str);
static void HookJustanLabelSetText(void* self, const void* str);
static void HookJustanRTAddText(void* self, const void* str);
static void HookJustanRTSetText(void* self, const void* str);
static void HookJustanRTAppendText(void* self, const void* str);
static void HookMobhentRTAddText(void* self, const void* str);
static void HookMobhentRTSetText(void* self, const void* str);
static void HookMobhentRTAppendText(void* self, const void* str);

static bool install_one(HookSlot& h, BYTE* module_base, void* detour) {
    BYTE* target = module_base + h.rva;
    // 先只读核验：PE 主模块大小 + 入口原始字节 + 可读性。
    if (!safe_read(target, h.saved, h.expected_len)) return false;
    if (memcmp(h.saved, h.expected, h.expected_len) != 0) { memset(h.saved, 0, sizeof(h.saved)); return false; }
    // 跳板：搬迁原始序言 + FF25 00000000 [target+len]。
    BYTE* tr = g_hook_page + (DWORD)(h.rva & 0x3FFF) * 0 + 0x100 * (&h - g_hooks) + 0x80;
    // 简单分配到页内槽位，避免复杂指针算术。
    for (int i = 0; i < kHookCount; ++i) if (&g_hooks[i] == &h) tr = g_hook_page + 0x100 * i;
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

static volatile LONG g_restore_threads = 0;
static volatile LONG g_restore_attempts = 0;

static void release_pinned_one(ULONG_PTR data) {
    if (!data) return;
    unsigned char* base = (unsigned char*)(data - ((g_string_abi == 1) ? 16 : 32));
    // CowData<char32_t> 实测 refcount 为 base 起始的 64 位原子计数；我们只减掉自己持有的那1份。
    LONG64 before = InterlockedExchangeAdd64((volatile LONG64*)base, -1);
    InterlockedIncrement(&g_pinned_release_decremented);
    if (before == 1) {
        free(base); // 减前仅剩本桥1份，之后无引擎引用；此块由本桥 calloc 分配
        InterlockedIncrement(&g_pinned_release_zero_freed);
    } else if (before > 1) {
        // 减后仍>=1：Label（或引擎副本）持有剩余引用，块保持有效，最终由引擎最后一个引用的 _unref 释放。
        InterlockedIncrement(&g_pinned_release_left_to_engine);
    } // before<=0 为不可能的正常状态：不 free，避免误释放。
}

// 只在同进程其它线程已挂起、原入口字节已恢复、g_in_hook==0 时调用：归还桥持有的 pinned 引用。
static void release_pinned_buffers_locked() {
    for (uint32_t i = 0; i < GTBOX_MAP_MAX; ++i) {
        InterlockedExchange64(&g_pinned_hash[i], 0);
        release_pinned_one((ULONG_PTR)InterlockedExchange64(&g_pinned_data[i], 0));
    }
    LONG count = InterlockedExchange(&g_retired_count, 0);
    if (count > kRetiredMax) count = kRetiredMax;
    for (LONG i = 0; i < count; ++i) release_pinned_one((ULONG_PTR)InterlockedExchange64(&g_retired_data[i], 0));
}

static void suspend_other_threads() {
    g_frozen_count = 0;
    DWORD pid = GetCurrentProcessId(), self_tid = GetCurrentThreadId();
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
    if (snap == INVALID_HANDLE_VALUE) return;
    THREADENTRY32 te{}; te.dwSize = sizeof(te);
    if (Thread32First(snap, &te)) {
        do {
            if (te.th32OwnerProcessID == pid && te.th32ThreadID != self_tid && g_frozen_count < 512) {
                HANDLE th = OpenThread(THREAD_SUSPEND_RESUME | THREAD_QUERY_LIMITED_INFORMATION, FALSE, te.th32ThreadID);
                if (th) {
                    if (SuspendThread(th) != (DWORD)-1) g_frozen_handles[g_frozen_count++] = th;
                    else CloseHandle(th);
                }
            }
        } while (Thread32Next(snap, &te));
    }
    CloseHandle(snap);
}

static void resume_other_threads() {
    for (DWORD i = g_frozen_count; i > 0; --i) {
        ResumeThread(g_frozen_handles[i - 1]);
        CloseHandle(g_frozen_handles[i - 1]);
        g_frozen_handles[i - 1] = nullptr;
    }
    g_frozen_count = 0;
}

// 停止世界式恢复：先等活动 detour 归零，再挂起同进程其它线程并复核；原子恢复原始入口后才恢复线程。
// 这样不会在游戏线程可能正执行目标入口/仍在 detour 栈帧中时恢复字节或卸载 DLL。
static bool uninstall_all_hooks() {
    if (!InterlockedCompareExchange(&g_hook_active, 0, 0)) return true;
    bool quiesced = false; int attempt = 0;
    for (attempt = 0; attempt < 50 && !quiesced; ++attempt) {
        for (int w = 0; w < 500 && gtbox_atomic_load32(&g_in_hook) != 0; ++w) Sleep(1);
        suspend_other_threads();
        if (gtbox_atomic_load32(&g_in_hook) == 0) quiesced = true;
        else { resume_other_threads(); Sleep(1); }
    }
    if (!quiesced) {
        emit_event(L"hooks_restore_failed", L"\"reason\":\"could_not_quiesce_active_detour\"");
        return false;
    }
    InterlockedExchange(&g_restore_threads, (LONG)g_frozen_count);
    InterlockedExchange(&g_restore_attempts, attempt);
    HMODULE base = GetModuleHandleW(nullptr);
    for (int i = 0; i < kHookCount; ++i) {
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
    release_pinned_buffers_locked(); // 线程仍全部挂起且入口已恢复，安全归还自建 String 的初始引用
    resume_other_threads();
    InterlockedExchange(&g_hook_active, 0);
    return true;
}

static void emit_hook_stats() {
    wchar_t extra[2048]{};
    LONG64 produced_captured = g_shm ? gtbox_atomic_load64(&g_shm->produced_captured) : 0;
    LONG64 produced_applied = g_shm ? gtbox_atomic_load64(&g_shm->produced_applied) : 0;
    LONG64 dropped = g_shm ? gtbox_atomic_load64(&g_shm->dropped_full) : 0;
    LONG64 qtotal = g_shm ? gtbox_atomic_load64(&g_shm->qpc_total) : 0;
    LONG64 qmax = g_shm ? gtbox_atomic_load64(&g_shm->qpc_max) : 0;
    LONG64 qsamples = g_shm ? gtbox_atomic_load64(&g_shm->qpc_samples) : 0;
    swprintf(extra, 2048,
        L"\"x64_pe\":true,\"string_abi\":%d,\"capture_events\":%lld,\"shm_attached\":%d,\"produced_applied\":%lld,\"dropped_full\":%lld,"
        L"\"qpc_total\":%lld,\"qpc_max\":%lld,\"qpc_samples\":%lld,\"restore_threads_suspended\":%ld,\"restore_quiesce_attempts\":%ld,"
        L"\"hooks_installed\":%ld,\"add_text_calls\":%ld,"
        L"\"append_text_calls\":%ld,\"set_text_calls\":%ld,\"label_set_text_calls\":%ld,\"mobhent_label_set_text_calls\":%ld,"
        L"\"flat_rt_add_calls\":%ld,\"flat_rt_append_calls\":%ld,\"flat_rt_set_calls\":%ld,\"flat_label_set_text_calls\":%ld,\"justan_label_set_text_calls\":%ld,"
        L"\"justan_rt_add_calls\":%ld,\"justan_rt_set_calls\":%ld,\"justan_rt_append_calls\":%ld,"
        L"\"mobhent_rt_add_calls\":%ld,\"mobhent_rt_set_calls\":%ld,\"mobhent_rt_append_calls\":%ld,"
        L"\"pinned_allocations\":%ld,\"pinned_reuses\":%ld,\"pinned_release_decremented\":%ld,\"pinned_release_zero_freed\":%ld,\"pinned_release_left_to_engine\":%ld,\"retired_total\":%ld,\"retired_overflow\":%ld,\"map_snapshot_retries\":%ld,\"hook_guard\":%ld",
        g_string_abi, produced_captured, g_shm ? 1 : 0, produced_applied, dropped, qtotal, qmax, qsamples,
        InterlockedCompareExchange(&g_restore_threads, 0, 0), InterlockedCompareExchange(&g_restore_attempts, 0, 0),
        InterlockedCompareExchange(&g_hook_active, 0, 0),
        InterlockedCompareExchange(&g_hooks[0].calls, 0, 0), InterlockedCompareExchange(&g_hooks[1].calls, 0, 0),
        InterlockedCompareExchange(&g_hooks[2].calls, 0, 0), InterlockedCompareExchange(&g_hooks[3].calls, 0, 0),
        InterlockedCompareExchange(&g_hooks[4].calls, 0, 0),
        InterlockedCompareExchange(&g_hooks[5].calls, 0, 0), InterlockedCompareExchange(&g_hooks[6].calls, 0, 0),
        InterlockedCompareExchange(&g_hooks[7].calls, 0, 0), InterlockedCompareExchange(&g_hooks[8].calls, 0, 0),
        InterlockedCompareExchange(&g_hooks[9].calls, 0, 0),
        InterlockedCompareExchange(&g_hooks[10].calls, 0, 0), InterlockedCompareExchange(&g_hooks[11].calls, 0, 0), InterlockedCompareExchange(&g_hooks[12].calls, 0, 0),
        InterlockedCompareExchange(&g_hooks[13].calls, 0, 0), InterlockedCompareExchange(&g_hooks[14].calls, 0, 0), InterlockedCompareExchange(&g_hooks[15].calls, 0, 0),
        InterlockedCompareExchange(&g_pinned_allocations, 0, 0), InterlockedCompareExchange(&g_pinned_reuses, 0, 0),
        InterlockedCompareExchange(&g_pinned_release_decremented, 0, 0), InterlockedCompareExchange(&g_pinned_release_zero_freed, 0, 0),
        InterlockedCompareExchange(&g_pinned_release_left_to_engine, 0, 0),
        InterlockedCompareExchange(&g_retired_total, 0, 0),
        InterlockedCompareExchange(&g_map_reload_retired_overflow, 0, 0),
        InterlockedCompareExchange(&g_map_snapshot_retries, 0, 0),
        InterlockedCompareExchange(&g_hook_guard, 0, 0));
    emit_event(L"hook_stats", extra);
}

static void install_known_text_hooks() {
    // 只在注入器显式提供自有共享内存通道时开启观测/回填；否则保持纯模块加载探测（最小权限/最小副作用）。
    if (!open_shm()) {
        DWORD env_len = GetEnvironmentVariableW(L"GTBOX_GODOT_SHM", nullptr, 0);
        emit_event(L"hooks_skipped", env_len ? L"\"reason\":\"shm_open_or_layout_failed\"" : L"\"reason\":\"no_shm_channel_requested\"");
        return;
    }
    HMODULE main_mod = GetModuleHandleW(nullptr);
    wchar_t exe_path[MAX_PATH]{};
    GetModuleFileNameW(main_mod, exe_path, MAX_PATH);
    wchar_t exe_name[MAX_PATH]{};
    const wchar_t* slash = wcsrchr(exe_path, L'\\');
    lstrcpynW(exe_name, slash ? slash + 1 : exe_path, MAX_PATH);
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, GetCurrentProcessId());
    MODULEENTRY32W me{}; me.dwSize = sizeof(me);
    DWORD image_size = 0;
    if (snap != INVALID_HANDLE_VALUE) {
        if (Module32FirstW(snap, &me)) image_size = (DWORD)me.modBaseSize;
        CloseHandle(snap);
    }
    // 版本分桶严格按 exe 名 + 运行时映像大小选择；未知组合 fail-closed。
    int bucket = -1;
    if (_wcsicmp(exe_name, L"pone.exe") == 0 && image_size == kGodot460ImageSize) bucket = 0;
    else if (_wcsicmp(exe_name, L"Mobhent.exe") == 0 && image_size == kMobhent472ImageSize) bucket = 1;
    else if (_wcsicmp(exe_name, L"GoingFlat.exe") == 0 && image_size == kGoingFlat441ImageSize) bucket = 2;
    else if (_wcsicmp(exe_name, L"JustanNPC_0.2.exe") == 0 && image_size == kJustan470ImageSize) bucket = 3;
    else {
        wchar_t extra[256]{};
        swprintf(extra, 256, L"\"reason\":\"unregistered_executable_or_image_size\",\"image_size\":%lu", (unsigned long)image_size);
        emit_event(L"hooks_skipped", extra);
        return;
    }
    g_string_abi = (bucket == 2) ? 1 : 0;
    g_hook_page = (BYTE*)VirtualAlloc(nullptr, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (!g_hook_page) { emit_event(L"hooks_skipped", L"\"reason\":\"trampoline_alloc_failed\""); return; }
    // 一次性安装：任何失败均回滚已安装项并保持游戏原样。
    BYTE* base = (BYTE*)main_mod;
    if (bucket == 0) {
        BOOL ok0 = install_one(g_hooks[0], base, (void*)&HookAddText);
        BOOL ok1 = install_one(g_hooks[1], base, (void*)&HookAppendText);
        BOOL ok2 = install_one(g_hooks[2], base, (void*)&HookSetText);
        BOOL ok3 = install_one(g_hooks[3], base, (void*)&HookLabelSetText);
        if (!(ok0 && ok1 && ok2 && ok3)) {
            // 只回滚已经改写的项（uninstall 会恢复其原始字节）。
            InterlockedExchange(&g_hook_active, 1);
            uninstall_all_hooks();
            wchar_t extra[160]{};
            swprintf(extra, 160, L"\"reason\":\"entry_bytes_mismatch\",\"add\":%d,\"append\":%d,\"set\":%d,\"label_set\":%d", ok0, ok1, ok2, ok3);
            emit_event(L"hooks_skipped", extra);
            return;
        }
        InterlockedExchange(&g_hook_active, 1);
        emit_event(L"hooks_installed", L"\"bucket\":\"godot_4_6_0_x64\",\"add_rva\":\"0x17c1070\",\"append_rva\":\"0x17d88d0\",\"set_rva\":\"0x17e1ed0\",\"label_set_rva\":\"0x170be30\"");
        return;
    }
    if (bucket == 1) {
        // bucket 1: Godot 4.7.2.stable.official / Mobhent.exe：Label::set_text + RichTextLabel 三入口（Round310 静态候选）。
        BOOL ok4 = install_one(g_hooks[4], base, (void*)&HookMobhentLabelSetText);
        BOOL ok13 = install_one(g_hooks[13], base, (void*)&HookMobhentRTAddText);
        BOOL ok14 = install_one(g_hooks[14], base, (void*)&HookMobhentRTSetText);
        BOOL ok15 = install_one(g_hooks[15], base, (void*)&HookMobhentRTAppendText);
        if (!(ok4 && ok13 && ok14 && ok15)) {
            InterlockedExchange(&g_hook_active, 1);
            uninstall_all_hooks();
            wchar_t extra[240]{};
            swprintf(extra, 240, L"\"reason\":\"entry_bytes_mismatch\",\"mobhent_label_set\":%d,\"mobhent_rt_add\":%d,\"mobhent_rt_set\":%d,\"mobhent_rt_append\":%d", ok4, ok13, ok14, ok15);
            emit_event(L"hooks_skipped", extra);
            return;
        }
        InterlockedExchange(&g_hook_active, 1);
        emit_event(L"hooks_installed", L"\"bucket\":\"godot_4_7_2_mobhent_x64\",\"label_set_rva\":\"0x18911d0\",\"rich_add_rva\":\"0x1969900\",\"rich_set_rva\":\"0x1974550\",\"rich_append_rva\":\"0x196a550\",\"image_size\":110854144");
        return;
    }
    if (bucket == 3) {
        // bucket 3: Godot 4.7.stable.official / JustanNPC_0.2.exe：Label::set_text + RichTextLabel 三入口（Round310 静态候选）。
        BOOL ok9 = install_one(g_hooks[9], base, (void*)&HookJustanLabelSetText);
        BOOL ok10 = install_one(g_hooks[10], base, (void*)&HookJustanRTAddText);
        BOOL ok11 = install_one(g_hooks[11], base, (void*)&HookJustanRTSetText);
        BOOL ok12 = install_one(g_hooks[12], base, (void*)&HookJustanRTAppendText);
        if (!(ok9 && ok10 && ok11 && ok12)) {
            InterlockedExchange(&g_hook_active, 1);
            uninstall_all_hooks();
            wchar_t extra[240]{};
            swprintf(extra, 240, L"\"reason\":\"entry_bytes_mismatch\",\"justan_label_set\":%d,\"justan_rt_add\":%d,\"justan_rt_set\":%d,\"justan_rt_append\":%d", ok9, ok10, ok11, ok12);
            emit_event(L"hooks_skipped", extra);
            return;
        }
        InterlockedExchange(&g_hook_active, 1);
        emit_event(L"hooks_installed", L"\"bucket\":\"godot_4_7_0_justan_x64\",\"label_set_rva\":\"0x188d1c0\",\"rich_add_rva\":\"0x1965880\",\"rich_set_rva\":\"0x1970470\",\"rich_append_rva\":\"0x19664d0\",\"image_size\":110964736");
        return;
    }
    // bucket 2: Godot 4.4.1.stable.official / GoingFlat.exe：Label::set_text + RichTextLabel 三入口（均为直接绑定helper核验）。
    BOOL ok5 = install_one(g_hooks[5], base, (void*)&HookFlatRTAddText);
    BOOL ok6 = install_one(g_hooks[6], base, (void*)&HookFlatRTAppendText);
    BOOL ok7 = install_one(g_hooks[7], base, (void*)&HookFlatRTSetText);
    BOOL ok8 = install_one(g_hooks[8], base, (void*)&HookFlatLabelSetText);
    if (!(ok5 && ok6 && ok7 && ok8)) {
        // 只回滚已经改写的项（uninstall 会恢复其原始字节）。
        InterlockedExchange(&g_hook_active, 1);
        uninstall_all_hooks();
        wchar_t extra[240]{};
        swprintf(extra, 240, L"\"reason\":\"entry_bytes_mismatch\",\"flat_rt_add\":%d,\"flat_rt_append\":%d,\"flat_rt_set\":%d,\"flat_label_set\":%d", ok5, ok6, ok7, ok8);
        emit_event(L"hooks_skipped", extra);
        return;
    }
    InterlockedExchange(&g_hook_active, 1);
    emit_event(L"hooks_installed", L"\"bucket\":\"godot_4_4_1_goingflat_x64\",\"image_size\":98934784,\"label_set_rva\":\"0x1621f90\",\"rich_add_rva\":\"0x16b6a60\",\"rich_append_rva\":\"0x16c53d0\",\"rich_set_rva\":\"0x16cd600\"");
}

// 观测/可选回填替换入口：无映射时原样转发；有映射时仅把 rdx 指向自有临时 String，原参数不动。
// g_in_hook 覆盖整个 detour（含原函数执行期间），卸载恢复字节前必须等它归零。
__attribute__((noinline)) static void HookAddText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[0], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[0].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookAppendText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[1], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[1].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookSetText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[2], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[2].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookLabelSetText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[3], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[3].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookMobhentLabelSetText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[4], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[4].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookFlatRTAddText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[5], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[5].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookFlatRTAppendText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[6], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[6].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookFlatRTSetText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[7], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[7].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookFlatLabelSetText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[8], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[8].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookJustanLabelSetText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[9], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[9].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookJustanRTAddText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[10], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[10].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookJustanRTSetText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[11], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[11].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookJustanRTAppendText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[12], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[12].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookMobhentRTAddText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[13], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[13].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookMobhentRTSetText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[14], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[14].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
}
__attribute__((noinline)) static void HookMobhentRTAppendText(void* self, const void* str) {
    InterlockedIncrement(&g_in_hook);
    ULONG_PTR custom = 0;
    const void* orig = capture_prepare(g_hooks[15], self, str, &custom);
    ((void(*)(void*, const void*))g_hooks[15].trampoline)(self, custom ? (const void*)&custom : orig);
    InterlockedDecrement(&g_in_hook);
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
    BOOL restored = uninstall_all_hooks() ? TRUE : FALSE;
    if (!restored) return FALSE;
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
        close_shm();
        g_self = nullptr;
    }
    return TRUE;
}
