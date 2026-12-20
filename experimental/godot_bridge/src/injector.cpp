// GTBox clean-room x64 外部注入/回执验证器（仅 Win32 API）。
#include <windows.h>
#include <tlhelp32.h>
#include <cstdio>
#include <cstdlib>
#include <cwchar>
#include <string>
#include <vector>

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

static void usage() {
    std::fwprintf(stderr,
        L"用法: gtbox_inject64.exe --exe <godot.exe> --dll <bridge.dll> --receipt <jsonl>\n"
        L"       [--observe-ms 8000] [--graceful-unload] [--keep-running] [--early-inject] [--args \"...\"] [--capture <jsonl>] [--env K=V ...]\n"
        L"       [--report <json>]\n");
}

int wmain(int argc, wchar_t** argv) {
    std::wstring exe, dll, receipt, report, capture, extra_args;
    DWORD observe_ms = 8000;
    bool graceful = false, keep_running = false, early = false;
    std::vector<std::pair<std::wstring, std::wstring>> extra_env;
    for (int i = 1; i < argc; ++i) {
        std::wstring a = argv[i];
        auto next = [&]() -> std::wstring { return (i + 1 < argc) ? argv[++i] : L""; };
        if (a == L"--exe") exe = next();
        else if (a == L"--dll") dll = next();
        else if (a == L"--receipt") receipt = next();
        else if (a == L"--report") report = next();
        else if (a == L"--capture") capture = next();
        else if (a == L"--args") extra_args = next();
        else if (a == L"--observe-ms") observe_ms = (DWORD)_wtoi(next().c_str());
        else if (a == L"--graceful-unload") graceful = true;
        else if (a == L"--keep-running") keep_running = true;
        else if (a == L"--early-inject") early = true;
        else if (a == L"--env") {
            std::wstring kv = next(); size_t eq = kv.find(L'=');
            if (eq != std::wstring::npos) extra_env.emplace_back(kv.substr(0, eq), kv.substr(eq + 1));
        } else { std::fwprintf(stderr, L"未知参数: %s\n", a.c_str()); usage(); return 64; }
    }
    exe = full_path(exe); dll = full_path(dll); receipt = full_path(receipt);
    if (!file_exists(exe) || !file_exists(dll) || !exe.size() || !dll.size() || !receipt.size()) { usage(); return 64; }
    std::wstring dll_name = dll.substr(dll.find_last_of(L"\\/") + 1);
    SetEnvironmentVariableW(L"GTBOX_GODOT_RECEIPT", receipt.c_str());
    if (!capture.empty()) {
        capture = full_path(capture);
        DeleteFileW(capture.c_str());
        SetEnvironmentVariableW(L"GTBOX_GODOT_CAPTURE", capture.c_str());
    }
    for (auto& kv : extra_env) SetEnvironmentVariableW(kv.first.c_str(), kv.second.c_str());
    DeleteFileW(receipt.c_str());

    DWORD mypid = GetCurrentProcessId();
    BOOL self64 = FALSE;
    IsWow64Process(GetCurrentProcess(), &self64);
    std::wstring cmd = quoted(exe) + (extra_args.empty() ? L"" : L" " + extra_args);
    STARTUPINFOW si{}; si.cb = sizeof(si);
    PROCESS_INFORMATION pi{};
    DWORD flags = CREATE_UNICODE_ENVIRONMENT;
    if (!CreateProcessW(exe.c_str(), cmd.data(), nullptr, nullptr, FALSE, flags, nullptr, dirname(exe).c_str(), &si, &pi)) {
        std::fwprintf(stderr, L"CreateProcessW 失败: %lu\n", GetLastError()); return 2;
    }
    std::wprintf(L"[injector] pid=%lu self_x64=%d exe=%s\n", pi.dwProcessId, self64 ? 0 : 1, exe.c_str());
    // 等样本完成基本初始化（窗口/模块）；失败时不注入，保持进程状态可解释。
    bool has_window = false;
    DWORD waited = 0;
    while (!early && waited < 6000) {
        if (WaitForSingleObject(pi.hProcess, 50) == WAIT_OBJECT_0) break;
        if (GetWindowThreadProcessId(GetConsoleWindow(), nullptr) == 0 && false) {}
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
    DWORD err_inject = 0;
    RemoteCall lr{};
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
        // 查询目标 PE 是否允许外部线程执行 LoadLibrary（普通权限；无保护/反作弊语境）。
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

    // 等模块工作线程写出 worker_started/environment（最多 3 秒），再调用导出探针。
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
        Sleep(200);
    }
    json += ",\n  \"remote_probe_ok\": " + std::string(probe_ok ? "true" : "false") +
        ",\n  \"remote_probe_return\": " + std::to_string(probe_exit) +
        ",\n  \"remote_probe_calls\": " + std::to_string(probe_calls);

    Sleep(observe_ms);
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
    if (loaded) {
        RemoteCall fr = remote_call(hp, free_lib, (LPVOID)mi.base);
        unload_exit = fr.exit;
        Sleep(200);
        ModuleInfo after{};
        unloaded = !find_module(pi.dwProcessId, dll_name.c_str(), after);
        alive_after_unload = WaitForSingleObject(pi.hProcess, 0) == WAIT_TIMEOUT;
    }
    json += ",\n  \"alive_after_observe\": " + std::string(alive_after_observe ? "true" : "false") +
        ",\n  \"unload_requested\": " + std::string(graceful ? "true" : "false") +
        ",\n  \"unload_worker_clean\": " + std::string(unload_ok ? "true" : "false") +
        ",\n  \"freelibrary_exit\": " + std::to_string(unload_exit) +
        ",\n  \"module_unloaded\": " + std::string(unloaded ? "true" : "false") +
        ",\n  \"alive_after_unload\": " + std::string(alive_after_unload ? "true" : "false");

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
    std::wprintf(L"[injector] 结果: loaded=%d probe_ok=%d probe_calls=%lu alive_after_observe=%d worker_clean=%d unloaded=%d alive_after_unload=%d\n",
                 loaded, probe_ok, probe_calls, alive_after_observe, unload_ok, unloaded, alive_after_unload);
    return (loaded && probe_ok && alive_after_observe && unloaded && alive_after_unload) ? 0 : 10;
}
