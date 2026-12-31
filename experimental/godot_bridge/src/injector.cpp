// GTBox clean-room x64 外部注入/本地共享内存通道验证器（仅 Win32 API + C++ 标准库）。
// M3: --suspended-inject 在游戏主线程仍挂起时装钩子；共享内存环形槽由本进程独立线程非阻塞消费为 JSONL；
// --map "原文=>译文" 预装假翻译映射由 DLL 在原 set_text 调用线程替换参数（默认不启用映射）。
#include <windows.h>
#include <tlhelp32.h>
#include <cstdio>
#include <cstdlib>
#include <cwchar>
#include <string>
#include <vector>
#include <thread>
#include <atomic>
#include <chrono>
#include "shm_ring.h"

struct ModuleInfo { ULONG_PTR base; DWORD size; std::wstring name; std::wstring path; };

static bool find_module(DWORD pid, const wchar_t* wanted, ModuleInfo& out) {
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, pid);
    if (snap == INVALID_HANDLE_VALUE) return false;
    MODULEENTRY32W me{}; me.dwSize = sizeof(me);
    bool ok = false;
    if (Module32FirstW(snap, &me)) {
        do {
            if (_wcsicmp(me.szModule, wanted) == 0) {
                out = {(ULONG_PTR)me.modBaseAddr, me.modBaseSize, me.szModule, me.szExePath};
                ok = true; break;
            }
        } while (Module32NextW(snap, &me));
    }
    CloseHandle(snap);
    return ok;
}

static std::string narrow_utf8(const wchar_t* w) {
    int n = WideCharToMultiByte(CP_UTF8, 0, w, -1, nullptr, 0, nullptr, nullptr);
    if (n <= 1) return {};
    std::string s((size_t)n - 1, '\0');
    WideCharToMultiByte(CP_UTF8, 0, w, -1, s.data(), n, nullptr, nullptr);
    return s;
}
static std::string json_escape_ascii(const std::string& in) {
    std::string out;
    for (unsigned char c : in) {
        if (c == '\\') out += "\\\\";
        else if (c == '"') out += "\\\"";
        else if (c == '\n') out += "\\n";
        else if (c == '\r') out += "\\r";
        else if (c == '\t') out += "\\t";
        else if (c == '\b') out += "\\b";
        else if (c == '\f') out += "\\f";
        else if (c < 0x20) { wchar_t b[8]; swprintf(b, 8, L"\\u%04x", (unsigned)c); out += narrow_utf8(b); }
        else out.push_back((char)c);
    }
    return out;
}
static std::wstring dirname(const std::wstring& p) {
    size_t at = p.find_last_of(L"\\/");
    return at == std::wstring::npos ? L"." : p.substr(0, at);
}
static bool file_exists(const std::wstring& p) {
    DWORD a = GetFileAttributesW(p.c_str());
    return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY);
}
static std::wstring full_path(const std::wstring& p) {
    wchar_t buf[32768]{};
    DWORD n = GetFullPathNameW(p.c_str(), 32768, buf, nullptr);
    return (n && n < 32768) ? std::wstring(buf, n) : p;
}
static std::wstring quoted(const std::wstring& p) { return L"\"" + p + L"\""; }

static bool utf8_to_wide(const std::string& s, std::wstring& out) {
    if (s.empty()) { out.clear(); return true; }
    int n = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, s.data(), (int)s.size(), nullptr, 0);
    if (n <= 0) return false;
    out.assign((size_t)n, L'\0');
    return MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, s.data(), (int)s.size(), out.data(), n) == n;
}

static std::string trim_ascii(const std::string& s) {
    size_t a = 0, b = s.size();
    while (a < b && (s[a] == ' ' || s[a] == '\t' || s[a] == '\r')) ++a;
    while (b > a && (s[b - 1] == ' ' || s[b - 1] == '\t' || s[b - 1] == '\r')) --b;
    return s.substr(a, b - a);
}

// 本地 UTF-8 映射文件：每行 "原文=>译文"，# 开始为注释，空行忽略；最多 GTBOX_MAP_MAX 条。
// 可选首行 "# gtbox-map-exact=1"：精确空白模式，后续条目不再 trim key/to 两侧 ASCII 空白
// （供 --preserve-raw-keys 的尾/首空格 raw 键使用）；"# gtbox-map-exact=2" 在该模式下再解码
// 字段中的 \\n/\\r/\\\\ 转义（供多行/CRLF 文本；无标记文件保持原有宽松解析）。
static bool unescape_map_field(const std::string& in, std::string& out) {
    out.clear(); out.reserve(in.size());
    for (size_t i = 0; i < in.size(); ++i) {
        char c = in[i];
        if (c != '\\') { out.push_back(c); continue; }
        if (++i >= in.size()) return false;
        char e = in[i];
        if (e == '\\') out.push_back('\\');
        else if (e == 'n') out.push_back('\n');
        else if (e == 'r') out.push_back('\r');
        else return false;
    }
    return true;
}

static bool load_map_file(const std::wstring& path, std::vector<std::pair<std::wstring, std::wstring>>& maps) {
    HANDLE f = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (f == INVALID_HANDLE_VALUE) { std::fwprintf(stderr, L"无法读取映射文件 %s: %lu\n", path.c_str(), GetLastError()); return false; }
    LARGE_INTEGER sz{}; if (!GetFileSizeEx(f, &sz) || sz.QuadPart < 0 || sz.QuadPart > 256 * 1024) { CloseHandle(f); std::fwprintf(stderr, L"映射文件为空/过大\n"); return false; }
    std::string data((size_t)sz.QuadPart, '\0'); DWORD rd = 0;
    BOOL ok = ReadFile(f, data.data(), (DWORD)data.size(), &rd, nullptr); CloseHandle(f);
    if (!ok || rd != data.size()) { std::fwprintf(stderr, L"读取映射文件失败\n"); return false; }
    if (data.size() >= 3 && (unsigned char)data[0] == 0xEF && (unsigned char)data[1] == 0xBB && (unsigned char)data[2] == 0xBF) data.erase(0, 3);
    size_t first_nl = data.find('\n');
    std::string first_line = data.substr(0, first_nl == std::string::npos ? data.size() : first_nl);
    if (!first_line.empty() && first_line.back() == '\r') first_line.pop_back();
    const bool exact_mode = (first_line == "# gtbox-map-exact=1" || first_line == "# gtbox-map-exact=2");
    const bool escape_mode = (first_line == "# gtbox-map-exact=2");
    size_t pos = 0; int line_no = 0;
    while (pos <= data.size()) {
        size_t nl = data.find('\n', pos); std::string line = data.substr(pos, nl == std::string::npos ? std::string::npos : nl - pos); ++line_no;
        if (nl != std::string::npos && !line.empty() && line.back() == '\r') line.pop_back();
        for (unsigned char ch : line) {
            if (ch < 0x20 || ch == 0x7f) { std::fwprintf(stderr, L"映射文件第 %d 行包含控制字符\n", line_no); return false; }
        }
        if (!exact_mode) line = trim_ascii(line);
        if (!line.empty() && line[0] != '#') {
            size_t at = line.find("=>");
            if (at == std::string::npos) { std::fwprintf(stderr, L"映射文件第 %d 行缺少 =>\n", line_no); return false; }
            std::string a = exact_mode ? line.substr(0, at) : trim_ascii(line.substr(0, at));
            std::string b = exact_mode ? line.substr(at + 2) : trim_ascii(line.substr(at + 2));
            if (escape_mode) {
                std::string ua, ub;
                if (!unescape_map_field(a, ua) || !unescape_map_field(b, ub)) {
                    std::fwprintf(stderr, L"映射文件第 %d 行包含非法转义\n", line_no); return false;
                }
                a = ua; b = ub;
            }
            std::wstring wa, wb;
            if (a.empty() || b.empty() || !utf8_to_wide(a, wa) || !utf8_to_wide(b, wb)) { std::fwprintf(stderr, L"映射文件第 %d 行 UTF-8/内容无效\n", line_no); return false; }
            if (maps.size() >= GTBOX_MAP_MAX) { std::fwprintf(stderr, L"映射总数超过 %u\n", GTBOX_MAP_MAX); return false; }
            maps.emplace_back(wa, wb);
        }
        if (nl == std::string::npos) break;
        pos = nl + 1;
    }
    return true;
}

static bool write_utf8_file(const std::wstring& path, const std::string& s) {
    HANDLE h = CreateFileW(path.c_str(), GENERIC_WRITE, FILE_SHARE_READ, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD wr = 0; BOOL ok = WriteFile(h, s.data(), (DWORD)s.size(), &wr, nullptr);
    CloseHandle(h); return ok && wr == s.size();
}

struct RemoteCall { DWORD exit = 0; bool ok = false; };
static RemoteCall remote_call(HANDLE hp, LPVOID fn, LPVOID arg) {
    RemoteCall rc;
    HANDLE th = CreateRemoteThread(hp, nullptr, 0, (LPTHREAD_START_ROUTINE)fn, arg, 0, nullptr);
    if (!th) { std::fwprintf(stderr, L"CreateRemoteThread 失败: %lu\n", GetLastError()); return rc; }
    WaitForSingleObject(th, 15000);
    DWORD code = 0;
    rc.ok = GetExitCodeThread(th, &code) && code != STILL_ACTIVE;
    rc.exit = code;
    CloseHandle(th);
    return rc;
}

// ---- 注入器侧共享内存/消费者（游戏线程只写这段内存，独立线程负责读与落盘）----
static HANDLE g_shm_mapping = nullptr;
static GtRingHeader* g_ring = nullptr;
static std::wstring g_shm_name;
struct ConsumerState {
    HANDLE file = INVALID_HANDLE_VALUE;
    std::atomic<bool> stop{false};
    std::thread thread;
    uint64_t captured = 0, applied = 0, bad = 0, write_errors = 0;
    uint64_t max_lag_ms = 0, first_tick = 0, last_tick = 0;
    uint64_t reload_attempts = 0, reload_success = 0, reload_errors = 0, reload_last_tick = 0;
    uint64_t reload_events_before = 0;
} g_consumer;
static std::vector<std::pair<std::string, std::string>> g_maps_utf8;
struct WatchSig { uint64_t size = 0; uint64_t mtime = 0; };
static std::vector<std::wstring> g_watch_paths;
static std::vector<WatchSig> g_watch_sig;
static std::vector<std::pair<std::wstring, std::wstring>> g_cli_maps_raw;
static bool g_hot_reload = false;

static bool read_watch_sig(const std::wstring& path, WatchSig& sig) {
    WIN32_FILE_ATTRIBUTE_DATA fad{};
    if (!GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &fad)) return false;
    sig.size = ((uint64_t)fad.nFileSizeHigh << 32) | fad.nFileSizeLow;
    sig.mtime = ((uint64_t)fad.ftLastWriteTime.dwHighDateTime << 32) | fad.ftLastWriteTime.dwLowDateTime;
    return true;
}
static bool encode_maps_utf8(const std::vector<std::pair<std::wstring, std::wstring>>& maps,
                             std::vector<std::pair<std::string, std::string>>& out);
static void write_maps_table(const std::vector<std::pair<std::string, std::string>>& maps, bool first);

static void consumer_drain_once() {
    GtRingHeader* h = g_ring;
    if (!h) return;
    static const char* hook_names[16] = {"RichTextLabel::add_text", "RichTextLabel::append_text", "RichTextLabel::set_text", "Label::set_text", "Label::set_text",
                                        "RichTextLabel::add_text", "RichTextLabel::append_text", "RichTextLabel::set_text", "Label::set_text", "Label::set_text",
                                        "RichTextLabel::add_text", "RichTextLabel::set_text", "RichTextLabel::append_text",
                                        "RichTextLabel::add_text", "RichTextLabel::set_text", "RichTextLabel::append_text"};
    for (;;) {
        LONG64 pos = gtbox_atomic_load64(&h->head);
        GtSlot* s = &gtbox_slots(h)[pos % GTBOX_RING_SLOTS];
        if (gtbox_atomic_load64(&s->seq) != pos + 1) break;
        GtSlot c{};
        c.type = s->type; c.length = s->length; c.tick_ms = s->tick_ms; c.pid = s->pid; c.tid = s->tid;
        c.map_index = s->map_index; c.flags = s->flags; c.object = s->object; c.arg_object = s->arg_object;
        uint32_t len = c.length < GTBOX_SLOT_TEXT_MAX ? c.length : GTBOX_SLOT_TEXT_MAX - 1;
        if (len) memcpy(c.text, s->text, len);
        c.text[len] = 0;
        uint64_t now = GetTickCount64();
        uint64_t lag = now >= c.tick_ms ? now - c.tick_ms : 0;
        if (lag > g_consumer.max_lag_ms) g_consumer.max_lag_ms = lag;
        if (!g_consumer.first_tick) g_consumer.first_tick = now;
        g_consumer.last_tick = now;
        if (c.length >= GTBOX_SLOT_TEXT_MAX || (c.type != GTBOX_EV_CAPTURED && c.type != GTBOX_EV_APPLIED) || c.flags >= 16) {
            ++g_consumer.bad;
        } else {
            if (c.type == GTBOX_EV_CAPTURED) ++g_consumer.captured; else ++g_consumer.applied;
            if (g_consumer.file != INVALID_HANDLE_VALUE) {
                std::string line = "{\"schema\":1,\"event\":\"";
                line += (c.type == GTBOX_EV_APPLIED ? "text_applied" : "text_captured");
                line += "\",\"channel\":\"shm_ring\",\"seq\":" + std::to_string(pos) +
                    ",\"hook\":\"" + hook_names[c.flags] + "\",\"pid\":" + std::to_string(c.pid) +
                    ",\"tid\":" + std::to_string(c.tid) + ",\"tick_ms\":" + std::to_string(c.tick_ms);
                wchar_t hex[64]{};
                swprintf(hex, 64, L"0x%llX", (unsigned long long)c.object);
                line += ",\"this\":\"" + narrow_utf8(hex) + "\"";
                swprintf(hex, 64, L"0x%llX", (unsigned long long)c.arg_object);
                line += ",\"arg_object\":\"" + narrow_utf8(hex) + "\"";
                if (c.type == GTBOX_EV_APPLIED) line += ",\"map_index\":" + std::to_string(c.map_index) + ",\"applied\":true";
                line += ",\"length\":" + std::to_string(c.length) + ",\"text\":\"" + json_escape_ascii(std::string(c.text, c.length)) + "\"}\n";
                DWORD wr = 0;
                if (!WriteFile(g_consumer.file, line.data(), (DWORD)line.size(), &wr, nullptr) || wr != line.size()) ++g_consumer.write_errors;
            }
        }
        InterlockedExchange64(&s->seq, pos + GTBOX_RING_SLOTS); // 释放槽
        InterlockedIncrement64(&h->head);
    }
}

static void maybe_reload_maps() {
    if (!g_hot_reload || g_watch_paths.empty()) return;
    static uint64_t last_poll = 0;
    uint64_t now = GetTickCount64();
    if (last_poll && now - last_poll < 100) return;
    last_poll = now;
    bool changed = false;
    std::vector<WatchSig> news(g_watch_paths.size());
    for (size_t i = 0; i < g_watch_paths.size(); ++i) {
        if (!read_watch_sig(g_watch_paths[i], news[i])) news[i] = WatchSig{};
        if (news[i].size != g_watch_sig[i].size || news[i].mtime != g_watch_sig[i].mtime) changed = true;
    }
    if (!changed) return;
    ++g_consumer.reload_attempts;
    g_consumer.reload_last_tick = now;
    g_consumer.reload_events_before = g_consumer.captured + g_consumer.applied;
    std::vector<std::pair<std::wstring, std::wstring>> rebuilt = g_cli_maps_raw;
    bool ok = true;
    for (const auto& p : g_watch_paths) {
        size_t before = rebuilt.size();
        // An empty/comment-only map is not a valid translation of the old table to "no mappings".
        if (!load_map_file(p, rebuilt) || rebuilt.size() == before) { ok = false; break; }
    }
    std::vector<std::pair<std::string, std::string>> utf8;
    if (ok && encode_maps_utf8(rebuilt, utf8)) {
        write_maps_table(utf8, false);
        ++g_consumer.reload_success;
        std::fwprintf(stderr, L"[injector] map hot reload applied: version=%u maps=%u (attempts=%llu)\n",
                      GTBOX_SHM_VERSION, (unsigned)utf8.size(), (unsigned long long)g_consumer.reload_attempts);
    } else {
        ++g_consumer.reload_errors;
        std::fwprintf(stderr, L"[injector] map hot reload rejected; keeping previous table\n");
    }
    g_watch_sig = news; // 失败也记录签名，等待下一次文件改动再试
}

static void consumer_loop() {
    while (!g_consumer.stop.load(std::memory_order_relaxed)) {
        consumer_drain_once();
        maybe_reload_maps();
        std::this_thread::sleep_for(std::chrono::milliseconds(1));
    }
    consumer_drain_once();
}

static bool encode_maps_utf8(const std::vector<std::pair<std::wstring, std::wstring>>& maps,
                             std::vector<std::pair<std::string, std::string>>& out) {
    out.clear();
    if (maps.size() > GTBOX_MAP_MAX) return false;
    for (const auto& kv : maps) {
        if (kv.first.find(L'\0') != std::wstring::npos || kv.second.find(L'\0') != std::wstring::npos) return false;
        std::string from = narrow_utf8(kv.first.c_str());
        std::string to = narrow_utf8(kv.second.c_str());
        if (from.empty() || to.empty() || from.size() >= GTBOX_MAP_FROM_MAX || to.size() >= GTBOX_MAP_TO_MAX) return false;
        // The wire format has no escaping: reject ambiguity/control bytes and duplicate raw keys (first-wins would be implicit).
        // CR/LF are allowed only after exact=2 map decoding (no other control bytes pass); they are stored raw in GtMapping.
        if (from.find("=>") != std::string::npos || to.find("=>") != std::string::npos) return false;
        for (unsigned char c : from) if ((c < 0x20 && c != '\n' && c != '\r') || c == 0x7f) return false;
        for (unsigned char c : to) if ((c < 0x20 && c != '\n' && c != '\r') || c == 0x7f) return false;
        for (const auto& prev : out) if (prev.first == from) return false;
        out.emplace_back(from, to);
    }
    return true;
}

static void write_maps_table(const std::vector<std::pair<std::string, std::string>>& maps, bool first) {
    if (!first) {
        LONG64 gen = gtbox_atomic_load64(&g_ring->map_generation);
        if (gen & 1) gen += 1; // 不应发生（单写者清理）
        InterlockedExchange64(&g_ring->map_generation, gen + 1); // 奇数：写入中
        _ReadWriteBarrier();
    }
    memset((void*)g_ring->maps, 0, sizeof(g_ring->maps));
    for (size_t i = 0; i < maps.size(); ++i) {
        GtMapping& m = g_ring->maps[i];
        m.enabled = 1; m.from_len = (uint32_t)maps[i].first.size(); m.to_len = (uint32_t)maps[i].second.size();
        memcpy(m.from, maps[i].first.data(), m.from_len); memcpy(m.to, maps[i].second.data(), m.to_len);
    }
    InterlockedExchange(&g_ring->translate_enabled, maps.empty() ? 0 : 1);
    g_ring->map_count = (uint32_t)maps.size();
    if (!first) {
        _ReadWriteBarrier();
        LONG64 gen = gtbox_atomic_load64(&g_ring->map_generation);
        InterlockedExchange64(&g_ring->map_generation, (gen & ~1LL) + 2); // 偶数：新表稳定发布
    }
    g_maps_utf8 = maps;
}

static bool setup_shm(const std::vector<std::pair<std::wstring, std::wstring>>& maps) {
    wchar_t name[160]{};
    swprintf(name, 160, L"Local\\GTBoxGodotBridge_%lu_%llu", GetCurrentProcessId(), GetTickCount64());
    g_shm_name = name;
    g_shm_mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0, GTBOX_SHM_SIZE, g_shm_name.c_str());
    if (!g_shm_mapping) { std::fwprintf(stderr, L"CreateFileMappingW 失败: %lu\n", GetLastError()); return false; }
    g_ring = (GtRingHeader*)MapViewOfFile(g_shm_mapping, FILE_MAP_ALL_ACCESS, 0, 0, GTBOX_SHM_SIZE);
    if (!g_ring) { std::fwprintf(stderr, L"MapViewOfFile 失败: %lu\n", GetLastError()); return false; }
    memset(g_ring, 0, GTBOX_SHM_SIZE);
    g_ring->version = GTBOX_SHM_VERSION;
    g_ring->slot_count = GTBOX_RING_SLOTS;
    g_ring->header_size = GTBOX_SHM_HEADER_SIZE;
    GtSlot* slots = gtbox_slots(g_ring);
    for (uint32_t i = 0; i < GTBOX_RING_SLOTS; ++i) slots[i].seq = (LONG64)i;
    std::vector<std::pair<std::string, std::string>> utf8maps;
    if (!encode_maps_utf8(maps, utf8maps)) {
        std::fwprintf(stderr, L"映射过长或非法（最多 %u 条，from<=%u bytes，to<=%u bytes）\n", GTBOX_MAP_MAX, GTBOX_MAP_FROM_MAX - 1, GTBOX_MAP_TO_MAX - 1);
        return false;
    }
    write_maps_table(utf8maps, true);
    g_ring->magic = GTBOX_SHM_MAGIC; // 内容就绪后发布 magic
    SetEnvironmentVariableW(L"GTBOX_GODOT_SHM", g_shm_name.c_str());
    return true;
}

static void append_shm_report(std::string& json, bool consumer_joined) {
    if (!g_ring) return;
    LONG64 tail = gtbox_atomic_load64(&g_ring->tail);
    LONG64 head = gtbox_atomic_load64(&g_ring->head);
    LONG64 produced_cap = gtbox_atomic_load64(&g_ring->produced_captured);
    LONG64 produced_app = gtbox_atomic_load64(&g_ring->produced_applied);
    LONG64 dropped = gtbox_atomic_load64(&g_ring->dropped_full);
    LONG64 qtotal = gtbox_atomic_load64(&g_ring->qpc_total);
    LONG64 qmax = gtbox_atomic_load64(&g_ring->qpc_max);
    LONG64 qsamples = gtbox_atomic_load64(&g_ring->qpc_samples);
    LARGE_INTEGER freq{}; QueryPerformanceFrequency(&freq);
    double avg_us = (qsamples > 0 && freq.QuadPart > 0) ? (double)qtotal / (double)qsamples * 1e6 / (double)freq.QuadPart : 0.0;
    double max_us = freq.QuadPart > 0 ? (double)qmax * 1e6 / (double)freq.QuadPart : 0.0;
    uint64_t read_cap = consumer_joined ? g_consumer.captured : 0;
    uint64_t read_app = consumer_joined ? g_consumer.applied : 0;
    json += ",\n  \"shm_channel\": true"
        ",\n  \"shm_layout_version\": " + std::to_string(GTBOX_SHM_VERSION) +
        ",\n  \"shm_slots\": " + std::to_string(GTBOX_RING_SLOTS) +
        ",\n  \"shm_is_loopback_network\": false"
        ",\n  \"translation_maps_enabled\": " + std::string(g_ring->translate_enabled ? "true" : "false") +
        ",\n  \"translation_maps_configured\": [";
    for (size_t i = 0; i < g_maps_utf8.size(); ++i) {
        if (i) json += ", ";
        json += "{\"from\":\"" + json_escape_ascii(g_maps_utf8[i].first) + "\",\"to\":\"" + json_escape_ascii(g_maps_utf8[i].second) + "\"}";
    }
    json += "]"
        ",\n  \"ring_produced_captured\": " + std::to_string(produced_cap) +
        ",\n  \"ring_produced_applied\": " + std::to_string(produced_app) +
        ",\n  \"ring_consumed_captured\": " + std::to_string(read_cap) +
        ",\n  \"ring_consumed_applied\": " + std::to_string(read_app) +
        ",\n  \"ring_consumer_bad_events\": " + std::to_string(g_consumer.bad) +
        ",\n  \"ring_consumer_write_errors\": " + std::to_string(g_consumer.write_errors) +
        ",\n  \"ring_dropped_full\": " + std::to_string(dropped) +
        ",\n  \"ring_tail\": " + std::to_string(tail) +
        ",\n  \"ring_head\": " + std::to_string(head) +
        ",\n  \"ring_unconsumed\": " + std::to_string(tail - head) +
        ",\n  \"ring_consumer_max_read_lag_ms\": " + std::to_string(g_consumer.max_lag_ms) +
        ",\n  \"map_hot_reload_enabled\": " + std::string(g_hot_reload ? "true" : "false") +
        ",\n  \"map_reload_attempts\": " + std::to_string(g_consumer.reload_attempts) +
        ",\n  \"map_reload_success\": " + std::to_string(g_consumer.reload_success) +
        ",\n  \"map_reload_errors\": " + std::to_string(g_consumer.reload_errors) +
        ",\n  \"map_generation\": " + std::to_string(gtbox_atomic_load64(&g_ring->map_generation)) +
        ",\n  \"hook_path_qpc_frequency\": " + std::to_string((unsigned long long)freq.QuadPart) +
        ",\n  \"hook_path_qpc_samples\": " + std::to_string(qsamples) +
        ",\n  \"hook_path_avg_us\": " + std::to_string(avg_us) +
        ",\n  \"hook_path_max_us\": " + std::to_string(max_us);
}

static void usage() {
    std::fwprintf(stderr,
        L"用法: gtbox_inject64.exe --exe <godot.exe> --dll <bridge.dll> --receipt <jsonl>\n"
        L"       [--observe-ms 8000] [--graceful-unload] [--keep-running] [--early-inject] [--suspended-inject]\n"
        L"       [--args \"...\"] [--capture <jsonl>] [--map \"原文=>译文\"]... [--map-file <utf8-map-file>]... [--env K=V ...] [--report <json>]\n"
        L"       [--control-file <path>]（观察期间该文件出现即提前结束观察并安全卸载；供宿主控制器按需停止）\n"
        L"说明: --capture/--map 自动创建仅本机命名共享内存；--suspended-inject 先挂起主线程，装钩子后恢复。\n");
}

int wmain(int argc, wchar_t** argv) {
    std::wstring exe, dll, receipt, report, capture, extra_args, control_file;
    DWORD observe_ms = 8000;
    bool graceful = false, keep_running = false, early = false, suspended = false;
    std::vector<std::pair<std::wstring, std::wstring>> raw_maps;
    std::vector<std::wstring> map_files;
    std::vector<std::pair<std::wstring, std::wstring>> extra_env;
    for (int i = 1; i < argc; ++i) {
        std::wstring a = argv[i];
        auto next = [&]() -> std::wstring { return (i + 1 < argc) ? argv[++i] : L""; };
        if (a == L"--exe") exe = next();
        else if (a == L"--dll") dll = next();
        else if (a == L"--receipt") receipt = next();
        else if (a == L"--report") report = next();
        else if (a == L"--capture") capture = next();
        else if (a == L"--control-file") control_file = next();
        else if (a == L"--args") extra_args = next();
        else if (a == L"--map-file") map_files.push_back(next());
        else if (a == L"--map") {
            std::wstring kv = next(); size_t at = kv.find(L"=>");
            if (at == std::wstring::npos || at == 0 || at + 2 >= kv.size() || raw_maps.size() >= GTBOX_MAP_MAX) {
                std::fwprintf(stderr, L"--map 格式须为 \"原文=>译文\"，最多 %u 条\n", GTBOX_MAP_MAX); return 64;
            }
            raw_maps.emplace_back(kv.substr(0, at), kv.substr(at + 2));
        }
        else if (a == L"--observe-ms") observe_ms = (DWORD)_wtoi(next().c_str());
        else if (a == L"--graceful-unload") graceful = true;
        else if (a == L"--keep-running") keep_running = true;
        else if (a == L"--early-inject") early = true;
        else if (a == L"--suspended-inject") suspended = true;
        else if (a == L"--env") {
            std::wstring kv = next(); size_t eq = kv.find(L'=');
            if (eq != std::wstring::npos) extra_env.emplace_back(kv.substr(0, eq), kv.substr(eq + 1));
        } else { std::fwprintf(stderr, L"未知参数: %s\n", a.c_str()); usage(); return 64; }
    }
    exe = full_path(exe); dll = full_path(dll); receipt = full_path(receipt);
    if (!exe.size() || !dll.size() || !receipt.size() || !file_exists(exe) || !file_exists(dll)) { usage(); return 64; }
    g_cli_maps_raw = raw_maps;
    for (auto& mf : map_files) {
        std::wstring fp = full_path(mf);
        if (!load_map_file(fp, raw_maps)) return 64;
        g_watch_paths.push_back(fp);
    }
    g_hot_reload = !g_watch_paths.empty();
    g_watch_sig.resize(g_watch_paths.size());
    for (size_t i = 0; i < g_watch_paths.size(); ++i) read_watch_sig(g_watch_paths[i], g_watch_sig[i]);
    if (!capture.empty()) { capture = full_path(capture); DeleteFileW(capture.c_str()); }
    std::wstring dll_name = dll.substr(dll.find_last_of(L"\\/") + 1);
    SetEnvironmentVariableW(L"GTBOX_GODOT_RECEIPT", receipt.c_str());
    for (auto& kv : extra_env) SetEnvironmentVariableW(kv.first.c_str(), kv.second.c_str());
    DeleteFileW(receipt.c_str());

    bool want_shm = !capture.empty() || !raw_maps.empty();
    bool consumer_started = false;
    if (want_shm) {
        if (!setup_shm(raw_maps)) {
            if (g_ring) { UnmapViewOfFile(g_ring); g_ring = nullptr; }
            if (g_shm_mapping) { CloseHandle(g_shm_mapping); g_shm_mapping = nullptr; }
            return 65;
        }
        if (!capture.empty()) {
            g_consumer.file = CreateFileW(capture.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                          nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
            if (g_consumer.file == INVALID_HANDLE_VALUE) { std::fwprintf(stderr, L"无法创建捕获文件: %lu\n", GetLastError()); return 66; }
        }
        g_consumer.stop.store(false);
        g_consumer.thread = std::thread(consumer_loop);
        consumer_started = true;
        std::wprintf(L"[injector] shm=%s maps=%u capture=%s\n", g_shm_name.c_str(), (unsigned)raw_maps.size(), capture.empty() ? L"(none)" : capture.c_str());
    }

    DWORD mypid = GetCurrentProcessId();
    BOOL self64 = FALSE; IsWow64Process(GetCurrentProcess(), &self64);
    std::wstring cmd = quoted(exe) + (extra_args.empty() ? L"" : L" " + extra_args);
    STARTUPINFOW si{}; si.cb = sizeof(si);
    PROCESS_INFORMATION pi{};
    DWORD flags = CREATE_UNICODE_ENVIRONMENT | (suspended ? CREATE_SUSPENDED : 0);
    if (!CreateProcessW(exe.c_str(), cmd.data(), nullptr, nullptr, FALSE, flags, nullptr, dirname(exe).c_str(), &si, &pi)) {
        std::fwprintf(stderr, L"CreateProcessW 失败: %lu\n", GetLastError());
        if (consumer_started) { g_consumer.stop.store(true); g_consumer.thread.join(); consumer_started = false; }
        return 2;
    }
    if (g_ring) g_ring->target_pid = (LONG)pi.dwProcessId;
    std::wprintf(L"[injector] pid=%lu self_x64=%d suspended=%d exe=%s\n", pi.dwProcessId, self64 ? 0 : 1, suspended ? 1 : 0, exe.c_str());
    bool has_window = false; DWORD waited = 0;
    while (!early && !suspended && waited < 6000) {
        if (WaitForSingleObject(pi.hProcess, 50) == WAIT_OBJECT_0) break;
        struct Ctx { DWORD pid; bool found; } ctx{pi.dwProcessId, false};
        EnumWindows([](HWND hw, LPARAM lp) -> BOOL {
            auto* c = (Ctx*)lp; DWORD p = 0; GetWindowThreadProcessId(hw, &p);
            if (p == c->pid && IsWindowVisible(hw) && GetWindow(hw, GW_OWNER) == nullptr) { c->found = true; return FALSE; }
            return TRUE;
        }, (LPARAM)&ctx);
        has_window = ctx.found;
        if (has_window) break;
        waited += 100; Sleep(100);
    }
    DWORD alive_before = WaitForSingleObject(pi.hProcess, 0) == WAIT_TIMEOUT;
    std::wprintf(L"[injector] 启动后 alive=%lu window_seen=%d waited_ms=%lu; 开始注入\n", alive_before, has_window ? 1 : 0, waited);
    if (!alive_before) {
        DWORD code = 0; GetExitCodeProcess(pi.hProcess, &code);
        std::fwprintf(stderr, L"样本在注入前退出，exit=0x%lX\n", code);
        if (consumer_started) { g_consumer.stop.store(true); g_consumer.thread.join(); }
        CloseHandle(pi.hThread); CloseHandle(pi.hProcess); return 3;
    }
    HANDLE hp = OpenProcess(PROCESS_CREATE_THREAD | PROCESS_QUERY_INFORMATION | PROCESS_VM_OPERATION |
                            PROCESS_VM_WRITE | PROCESS_VM_READ | SYNCHRONIZE, FALSE, pi.dwProcessId);
    if (!hp) { std::fwprintf(stderr, L"OpenProcess 失败: %lu\n", GetLastError()); return 4; }
    BOOL target_wow = FALSE; IsWow64Process(hp, &target_wow);
    DWORD target_session = 0; ProcessIdToSessionId(pi.dwProcessId, &target_session);
    DWORD my_session = 0; ProcessIdToSessionId(mypid, &my_session);

    std::string json = "{\n  \"schema\": 1,\n  \"injector_pid\": " + std::to_string(mypid) +
        ",\n  \"target_pid\": " + std::to_string(pi.dwProcessId) +
        ",\n  \"injector_is_wow64\": " + (self64 ? "true" : "false") +
        ",\n  \"target_is_wow64\": " + (target_wow ? "true" : "false") +
        ",\n  \"target_session\": " + std::to_string(target_session) +
        ",\n  \"injector_session\": " + std::to_string(my_session) +
        ",\n  \"requested_suspended_injection\": " + (suspended ? "true" : "false") +
        ",\n  \"window_seen_before_injection\": " + (has_window ? "true" : "false") +
        ",\n  \"exe_path\": \"" + json_escape_ascii(narrow_utf8(exe.c_str())) + "\""
        ",\n  \"dll_path\": \"" + json_escape_ascii(narrow_utf8(dll.c_str())) + "\"";
    ModuleInfo before{}, mi{};
    bool loaded_before = find_module(pi.dwProcessId, dll_name.c_str(), before);
    SIZE_T dll_len = (dll.size() + 1) * sizeof(wchar_t);
    LPVOID remote_mem = VirtualAllocEx(hp, nullptr, dll_len, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    SIZE_T wr = 0;
    BOOL wrote = remote_mem && WriteProcessMemory(hp, remote_mem, dll.c_str(), dll_len, &wr) && wr == dll_len;
    HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
    LPVOID load_lib = (LPVOID)GetProcAddress(k32, "LoadLibraryW");
    LPVOID free_lib = (LPVOID)GetProcAddress(k32, "FreeLibrary");
    LPVOID get_last_error = (LPVOID)GetProcAddress(k32, "GetLastError");
    DWORD err_inject = 0; RemoteCall lr{};
    if (wrote) {
        SetLastError(0);
        lr = remote_call(hp, load_lib, remote_mem);
        Sleep(50);
        if (!find_module(pi.dwProcessId, dll_name.c_str(), mi)) {
            RemoteCall le = remote_call(hp, get_last_error, nullptr);
            err_inject = le.exit;
        }
    }
    bool loaded = find_module(pi.dwProcessId, dll_name.c_str(), mi);
    if (loaded) {
        std::wprintf(L"[injector] CreateRemoteThread(LoadLibraryW): dispatched=%d exit=0x%lX module_loaded=%d base=0x%llX size=%lu\n",
                     lr.ok, lr.exit, loaded, (unsigned long long)mi.base, loaded ? mi.size : 0);
    }
    json += ",\n  \"was_loaded_before\": " + std::string(loaded_before ? "true" : "false") +
        ",\n  \"virtual_alloc_ex\": " + std::string(remote_mem ? "true" : "false") +
        ",\n  \"write_process_memory_bytes\": " + std::to_string((unsigned long long)wr) +
        ",\n  \"remote_loadlibrary_thread_ok\": " + std::string(lr.ok ? "true" : "false") +
        ",\n  \"remote_loadlibrary_exit\": " + std::to_string(lr.exit) +
        ",\n  \"loadlibrary_last_error\": " + std::to_string(err_inject) +
        ",\n  \"module_loaded\": " + std::string(loaded ? "true" : "false") +
        ",\n  \"module_base\": \"0x" + [&]() { wchar_t b[32]; swprintf(b, 32, L"%llX", (unsigned long long)mi.base); return narrow_utf8(b); }() + "\"" +
        ",\n  \"module_size\": " + std::to_string(loaded ? mi.size : 0);

    auto count_event = [&](const wchar_t* ev) -> int {
        HANDLE f = CreateFileW(receipt.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (f == INVALID_HANDLE_VALUE) return 0;
        LARGE_INTEGER sz{}; GetFileSizeEx(f, &sz);
        std::string data((size_t)sz.QuadPart, '\0');
        DWORD rd = 0; ReadFile(f, data.data(), (DWORD)data.size(), &rd, nullptr); CloseHandle(f);
        std::string u = narrow_utf8(ev); int n = 0; size_t pos = 0;
        while ((pos = data.find(u, pos)) != std::string::npos) { ++n; pos += u.size(); }
        return n;
    };

    // 主线程仍 CREATE_SUSPENDED 时，等 DLL 工作线程完成入口字节校验/安装（或明确跳过）后再恢复主线程。
    bool bootstrap_seen = false; bool resumed_ok = false; DWORD resume_prev = 0;
    if (suspended) {
        if (loaded) {
            for (int i = 0; i < 120; ++i) {
                if (count_event(L"\"hooks_installed\"") || count_event(L"\"hooks_skipped\"")) { bootstrap_seen = true; break; }
                Sleep(50);
            }
        }
        resume_prev = ResumeThread(pi.hThread);
        resumed_ok = resume_prev != (DWORD)-1;
        std::wprintf(L"[injector] CREATE_SUSPENDED bootstrap_seen=%d ResumeThread(prev_count=%lu)\n", bootstrap_seen ? 1 : 0, resume_prev);
    }
    json += ",\n  \"hooks_bootstrap_seen_before_resume\": " + std::string(bootstrap_seen ? "true" : "false") +
        ",\n  \"primary_thread_resumed\": " + std::string(resumed_ok ? "true" : "false") +
        ",\n  \"resume_previous_suspend_count\": " + std::to_string(resume_prev);

    DWORD probe_exit = 0; bool probe_ok = false; DWORD probe_calls = 0;
    if (loaded) {
        for (int i = 0; i < 40 && count_event(L"\"callback_heartbeat\"") == 0; ++i) Sleep(50);
        HMODULE local_copy = LoadLibraryExW(dll.c_str(), nullptr, DONT_RESOLVE_DLL_REFERENCES);
        if (local_copy) {
            FARPROC probe = GetProcAddress(local_copy, "GodotBridgeProbe");
            if (probe) {
                ULONG_PTR remote_probe = mi.base + ((ULONG_PTR)probe - (ULONG_PTR)local_copy);
                RemoteCall pr = remote_call(hp, (LPVOID)remote_probe, nullptr);
                probe_exit = pr.exit; probe_ok = pr.ok;
                FARPROC getter = GetProcAddress(local_copy, "GodotBridgeGetProbeCalls");
                if (getter) {
                    RemoteCall gr = remote_call(hp, (LPVOID)(mi.base + ((ULONG_PTR)getter - (ULONG_PTR)local_copy)), nullptr);
                    probe_calls = gr.exit;
                }
            }
            FreeLibrary(local_copy);
        }
        Sleep(100);
    }
    json += ",\n  \"remote_probe_ok\": " + std::string(probe_ok ? "true" : "false") +
        ",\n  \"remote_probe_return\": " + std::to_string(probe_exit) +
        ",\n  \"remote_probe_calls\": " + std::to_string(probe_calls);

    if (control_file.empty()) {
        Sleep(observe_ms);
    } else {
        control_file = full_path(control_file);
        ULONGLONG observe_start = GetTickCount64();
        while (GetTickCount64() - observe_start < observe_ms) {
            if (WaitForSingleObject(pi.hProcess, 0) == WAIT_OBJECT_0) break;
            if (GetFileAttributesW(control_file.c_str()) != INVALID_FILE_ATTRIBUTES) break;
            Sleep(50);
        }
    }
    DWORD alive_after_observe = WaitForSingleObject(pi.hProcess, 0) == WAIT_TIMEOUT;
    bool unloaded = false; bool unload_ok = false; DWORD unload_exit = 0; bool alive_after_unload = false;
    if (loaded && graceful) {
        HMODULE local_copy = LoadLibraryExW(dll.c_str(), nullptr, DONT_RESOLVE_DLL_REFERENCES);
        if (local_copy) {
            FARPROC req = GetProcAddress(local_copy, "GodotBridgeRequestUnload");
            if (req) {
                RemoteCall rr = remote_call(hp, (LPVOID)(mi.base + ((ULONG_PTR)req - (ULONG_PTR)local_copy)), nullptr);
                unload_ok = rr.ok && rr.exit != 0;
            }
            FreeLibrary(local_copy);
        }
    }
    if (loaded && (unload_ok || !graceful)) {
        RemoteCall fr = remote_call(hp, free_lib, (LPVOID)mi.base);
        unload_exit = fr.exit;
        Sleep(200);
        ModuleInfo after{};
        unloaded = !find_module(pi.dwProcessId, dll_name.c_str(), after);
        alive_after_unload = WaitForSingleObject(pi.hProcess, 0) == WAIT_TIMEOUT;
    } else if (loaded && graceful && !unload_ok) {
        unload_exit = 0; alive_after_unload = WaitForSingleObject(pi.hProcess, 0) == WAIT_TIMEOUT;
    }
    if (loaded && !graceful) { unloaded = !find_module(pi.dwProcessId, dll_name.c_str(), before); alive_after_unload = WaitForSingleObject(pi.hProcess, 0) == WAIT_TIMEOUT; }
    // 等消费者最后一次清空环形槽，再停止线程。
    if (consumer_started) {
        Sleep(150);
        g_consumer.stop.store(true);
        g_consumer.thread.join();
        consumer_started = false;
        if (g_consumer.file != INVALID_HANDLE_VALUE) { FlushFileBuffers(g_consumer.file); CloseHandle(g_consumer.file); g_consumer.file = INVALID_HANDLE_VALUE; }
    }
    json += ",\n  \"alive_after_observe\": " + std::string(alive_after_observe ? "true" : "false") +
        ",\n  \"unload_requested\": " + std::string(graceful ? "true" : "false") +
        ",\n  \"unload_worker_clean\": " + std::string(unload_ok ? "true" : "false") +
        ",\n  \"freelibrary_exit\": " + std::to_string(unload_exit) +
        ",\n  \"module_unloaded\": " + std::string(unloaded ? "true" : "false") +
        ",\n  \"alive_after_unload\": " + std::string(alive_after_unload ? "true" : "false");
    append_shm_report(json, true);

    if (loaded && keep_running) {
        json += ",\n  \"left_running_for_manual_inspection\": true\n}\n";
        if (!report.empty()) write_utf8_file(report, json);
        std::wprintf(L"[injector] 已按 --keep-running 保留 pid=%lu\n", pi.dwProcessId);
        CloseHandle(hp); CloseHandle(pi.hThread); CloseHandle(pi.hProcess); return 0;
    }
    DWORD alive_after_wait = alive_after_unload;
    if (WaitForSingleObject(pi.hProcess, 1000) == WAIT_TIMEOUT) {
        alive_after_wait = true;
        json += ",\n  \"terminated_by_test_harness\": true";
        TerminateProcess(pi.hProcess, 0);
        WaitForSingleObject(pi.hProcess, 3000);
    } else {
        DWORD code = 0; GetExitCodeProcess(pi.hProcess, &code);
        json += ",\n  \"sample_exit_code\": " + std::to_string(code);
    }
    json += ",\n  \"alive_after_unload_before_cleanup\": " + std::string(alive_after_wait ? "true" : "false") + "\n}\n";
    if (remote_mem) VirtualFreeEx(hp, remote_mem, 0, MEM_RELEASE);
    CloseHandle(hp); CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
    if (!report.empty()) write_utf8_file(report, json);
    std::wprintf(L"[injector] 结果: loaded=%d probe_ok=%d probe_calls=%lu alive_after_observe=%d worker_clean=%d unloaded=%d alive_after_unload=%d shm_cap=%llu shm_app=%llu\n",
                 loaded, probe_ok, probe_calls, alive_after_observe, unload_ok, unloaded, alive_after_unload,
                 (unsigned long long)g_consumer.captured, (unsigned long long)g_consumer.applied);
    return (loaded && probe_ok && alive_after_observe && unloaded && alive_after_unload && g_consumer.write_errors == 0) ? 0 : 10;
}
