library GTBoxRgssProbe32M4;

{ RGSS VX Ace 注入桥 M3.4 实验变体（Host-Outbound 客户端 + 请求验签 + 固定 Ruby 命令/状态文件 + 主线程 RGSSEval；不替换产品 1.89.14 的 5 导出版本）。
  导出：
    GTBoxRgssAuthInit(Key: PAnsiChar): LongInt; stdcall;  // 一次性建立 HMAC 会话（单参数远程线程友好；Key 指向 32 字节随机会话密钥）
    GTBoxRgssRunAuth(ReqPtr: Pointer): LongInt; stdcall;                  // 认证执行：校验 HMAC-SHA256(script) 后 RGSSEval
    GTBoxRgssRun(Script: PAnsiChar): LongInt; stdcall;  // 旧入口；AuthInit 成功后禁用（-2013）
    GTBoxRgssDisable(): LongInt; stdcall;               // 软禁用：清零会话密钥、拒绝后续 Init/RunAuth/Run（-2019/-2013）
    GTBoxAgentProcess(ReqPtr): Integer; stdcall;        // 旧 NativeAgentInjector 文件脚本兼容入口
  通过子类化 Game.exe 窗口 + SendMessageTimeout(WM_APP+77) 保证 RGSSEval 在游戏主线程执行。
  不写 Game.ini、不写 Scripts*.rvdata2、不修改游戏文件。 }

uses
  Windows, SysUtils, Classes;

const
  AgentPingOk = $47544258;
  WM_GTBOX_EVAL = $8000 + 77;
  SMTO_BLOCK = 1;
  SMTO_ABORTIFHUNG = 2;
  AUTH_MAGIC = $47545541; // 'AUTG' 小端（Host 写入 LongWord $47545541）
  AUTH_KEY_LEN = 32;
  PROV_RSA_AES = 24;
  CRYPT_VERIFYCONTEXT = $F0000000;
  CALG_SHA_256 = $0000800C;
  HP_HASHVAL = 2;
  HEXCHARS = '0123456789abcdef';
  G1_MAX_PAYLOAD = 16368;
  G1_NONCE_CACHE_SIZE = 1024;
  G1_CFG_MAGIC = $31475447; // 'GTG1' 小端（Host 写入 LongWord $31475447）
  G1_CFG_VERSION = 1;
  G1_ERR_CFG = -2100;
  G1_ERR_ACTIVE = -2101;
  G1_ERR_MODE = -2102;
  G1_ERR_THREAD = -2103;
  G1_ERR_CONNECT = -2104;
  G1_ERR_PROTOCOL = -2105;
  G1_ERR_STOP_TIMEOUT = -2106;
  G1_ERR_AUTH_ACTIVE = -2020;
  G1_ERR_LIFECYCLE_BUSY = -2107;
  G1_ERR_CHEAT = -2110;          // 固定 init_cheats 确定未执行（窗口/旧过程未就绪）
  G1_ERR_CHEAT_TIMEOUT = -2111;  // 固定 init_cheats 未观察到完成（可能稍后执行 → 未知，禁止自动回退）
  G1_ERR_CHEAT_RUBY = -2112;     // 固定 init_cheats 已执行但 Ruby 返回非 0（禁止自动回退）
  G1_LIFECYCLE_WAIT_MS = 1000;
  G1_WAIT_OBJECT_0 = 0;
  G1_WAIT_TIMEOUT = 258;
  G1_WAIT_INFINITE = $FFFFFFFF;
  G1_GENERIC_READ_WRITE = $C0000000;
  G1_OPEN_EXISTING = 3;
  G1_FILE_FLAG_OVERLAPPED = $40000000;
  G1_IO_TIMEOUT_MS = 3000;
  G1_INIT_WAIT_MS = 7000;
  G1_STOP_WAIT_MS = 1500;
  WM_GTBOX_EVAL_QUEUE = $8000 + 78;
  G1_Q_NOT_STARTED_MS = 1000;
  G1_Q_EVAL_MS = 5000;
  G1_CP_UTF8 = 65001;
  G1_GENERIC_READ = $80000000;
  G1_FILE_SHARE_ALL = $7;
  G1_STUB_CAPS_JSON =
    '{"protocol":"gtbox.bridge.v1","profile":"rgss.vxace","profile_version":1,' +
    '"operations":["ping","capabilities","command"],' +
    '"commands":["gold_add_10000","toggle_god","toggle_wall","toggle_no_encounter","speed_set","restore_all","state_read"],' +
    '"speed_set_args":["2","4"],"state_schema":"gtbox.rgss.state.v1",' +
    '"max_frame_bytes":16384,"max_payload_chars":2048,"max_in_flight":1,"eval_timeout_ms":5000,' +
    '"audit":"host","not_supported":["capture_text","apply_text","shutdown","arbitrary_eval","memory_read_write"]}';

type
  PAgentRequest = ^TAgentRequest;
  TAgentRequest = packed record
    Magic: LongWord;
    Command: LongWord;
    Address: LongWord;
    Expected: LongWord;
    NewValue: LongWord;
    Result: LongWord;
    Result2: LongWord;
    Cookie: LongWord;
  end;
  TRgssEval = function(Script: PAnsiChar): LongInt; cdecl;
  PAuthRequest = ^TAuthRequest;
  TAuthRequest = packed record
    Magic: LongWord;
    Script: Pointer;
    Mac: Pointer;
    MacLen: LongInt;
  end;
  TSha256 = array[0..31] of Byte;
  PG1Overlapped = ^TOverlapped;
  THmacHex = array[0..63] of AnsiChar;
  TBytes = array of Byte;
  TResp = record
    Version: Integer;
    Sid: AnsiString;
    Nonce: AnsiString;
    Seq: Int64;
    Ok: Boolean;
    Code: AnsiString;
    Payload: AnsiString;
    Mac: AnsiString;
  end;
  TReq = record
    Version: Integer;
    Sid: AnsiString;
    Nonce: AnsiString;
    Ts: Int64;
    Seq: Int64;
    Op: AnsiString;
    Payload: AnsiString;
    Mac: AnsiString;
  end;
  PG1Config = ^TG1Config;
  TG1Config = packed record
    Magic: LongWord;
    Version: LongWord;
    PipeName: array[0..255] of WideChar;
    PipeNameLen: LongWord;
    Sid: array[0..15] of Byte;
    Key: array[0..31] of Byte;
    Flags: LongWord;
  end;
  PG1ConfigV2 = ^TG1ConfigV2;
  TG1ConfigV2 = packed record
    Magic: LongWord;
    Version: LongWord;
    PipeName: array[0..255] of WideChar;
    PipeNameLen: LongWord;
    Sid: array[0..15] of Byte;
    Key: array[0..31] of Byte;
    StatePath: array[0..255] of WideChar;
    StatePathLen: LongWord;
    Flags: LongWord;
  end;

  TG1QueueState = (qIdle, qPending, qRunning, qDone);
  TG1QueueOutcome = (qoDone, qoBusy, qoTimeoutNotStarted, qoUnknown, qoError);

var
  Fn: TRgssEval;
  ScriptBuf: array[0..32767] of AnsiChar;
  EvalResult: LongInt;
  EvalDone: Boolean;
  TargetPid: LongWord;
  FoundHwnd: HWND;
  OldProc: Pointer;
  AuthKey: array[0..31] of Byte;
  AuthReady: Boolean = False;
  AuthDisabled: Boolean = False;
  AuthEvalCount: LongWord = 0;
  HmacInner: array[0..64 + 32767] of Byte;
  HmacOuter: array[0..95] of Byte;
  G1Active: Boolean = False;
  G1ModeUsed: Boolean = False;
  G1Thread: THandle = 0;
  G1StopEvent: THandle = 0;
  G1HandshakeEvent: THandle = 0;
  G1ThreadResult: LongInt = 0;
  G1HandshakeOk: Boolean = False;
  G1Key: array[0..31] of Byte;
  G1SidHex: array[0..31] of AnsiChar;
  G1SidLen: Integer = 0;
  G1PipePathW: array[0..270] of WideChar;
  G1PipePathLen: Integer = 0;
  G1SeenNonces: array[0..G1_NONCE_CACHE_SIZE - 1] of array[0..64] of AnsiChar;
  G1SeenNonceLens: array[0..G1_NONCE_CACHE_SIZE - 1] of Integer;
  G1SeenExpiry: array[0..G1_NONCE_CACHE_SIZE - 1] of Int64;
  G1NonceCount: Integer = 0;
  G1NoncePos: Integer = 0;
  G1LastSeq: Int64 = 0;
  G1StubGold: Integer = 0;
  G1StubGod: Boolean = False;
  G1StubWall: Boolean = False;
  G1StubNoEncounter: Boolean = False;
  G1StubSpeed: Integer = 1;
  G1StatePathW: array[0..255] of WideChar;
  G1StatePathWLen: Integer = 0;
  G1StatePathUtf8: array[0..1023] of AnsiChar;
  G1StatePathUtf8Len: Integer = 0;
  G1EvalCs: CRITICAL_SECTION;
  G1LifecycleCs: CRITICAL_SECTION;
  G1QueueCs: CRITICAL_SECTION;
  G1QState: TG1QueueState = qIdle;
  G1QGen: LongWord = 0;
  G1QPostTick: QWord = 0;
  G1QStartTick: QWord = 0;
  G1QScript: array[0..32767] of AnsiChar;
  G1QRunBuf: array[0..32767] of AnsiChar;
  G1QLen: Integer = 0;
  G1QResult: LongInt = 0;
  G1QEvent: THandle = 0;
  G1QHwnd: HWND = 0;
  G1QOldProc: Pointer = nil;
  G1QSubclassInstalled: Boolean = False;

function GetWindowThreadProcessId(hWnd: HWND; var lpdwProcessId: LongWord): LongWord; stdcall; external 'user32.dll' name 'GetWindowThreadProcessId';
function IsWindowVisible(hWnd: HWND): BOOL; stdcall; external 'user32.dll' name 'IsWindowVisible';
function GetWindowRect(hWnd: HWND; var lpRect: TRect): BOOL; stdcall; external 'user32.dll' name 'GetWindowRect';
function GetWindowLongA(hWnd: HWND; nIndex: Integer): LongInt; stdcall; external 'user32.dll' name 'GetWindowLongA';
function SetWindowLongA(hWnd: HWND; nIndex: Integer; dwNewLong: LongInt): LongInt; stdcall; external 'user32.dll' name 'SetWindowLongA';
function CallWindowProcA(lpPrevWndFunc: Pointer; hWnd: HWND; Msg: UINT; wParam: WPARAM; lParam: LPARAM): LRESULT; stdcall; external 'user32.dll' name 'CallWindowProcA';
function SendMessageTimeoutA(hWnd: HWND; Msg: UINT; wParam: WPARAM; lParam: LPARAM; fuFlags: UINT; uTimeout: UINT; var lpdwResult: DWORD): LRESULT; stdcall; external 'user32.dll' name 'SendMessageTimeoutA';
function GetTopWindow(hWnd: HWND): HWND; stdcall; external 'user32.dll' name 'GetTopWindow';
function GetWindow(hWnd: HWND; uCmd: UINT): HWND; stdcall; external 'user32.dll' name 'GetWindow';
function EnumChildWindows(hWndParent: HWND; cb: Pointer; lParam: LPARAM): BOOL; stdcall; external 'user32.dll' name 'EnumChildWindows';
function lstrlenA(lpString: PAnsiChar): Integer; stdcall; external 'kernel32.dll' name 'lstrlenA';
function CryptAcquireContextA(var phProv: DWORD; szContainer: PAnsiChar; szProvider: PAnsiChar; dwProvType: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptAcquireContextA';
function CryptCreateHash(hProv: DWORD; Algid: DWORD; hKey: DWORD; dwFlags: DWORD; var phHash: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptCreateHash';
function CryptHashData(hHash: DWORD; pbData: Pointer; dwDataLen: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptHashData';
function CryptGetHashParam(hHash: DWORD; dwParam: DWORD; pbData: Pointer; var pdwDataLen: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptGetHashParam';
function CryptDestroyHash(hHash: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptDestroyHash';
function CryptReleaseContext(hProv: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptReleaseContext';
function CryptGenRandom(hProv: DWORD; dwLen: DWORD; pbBuffer: Pointer): BOOL; stdcall; external 'advapi32.dll' name 'CryptGenRandom';
function WinCreateFileW(lpFileName: PWideChar; dwDesiredAccess, dwShareMode: DWORD; lpSecurityAttributes: Pointer; dwCreationDisposition, dwFlagsAndAttributes: DWORD; hTemplateFile: THandle): THandle; stdcall; external 'kernel32.dll' name 'CreateFileW';
function WinReadFile(hFile: THandle; lpBuffer: Pointer; nNumberOfBytesToRead: DWORD; var lpNumberOfBytesRead: DWORD; lpOverlapped: Pointer): BOOL; stdcall; external 'kernel32.dll' name 'ReadFile';
function WinWriteFile(hFile: THandle; lpBuffer: Pointer; nNumberOfBytesToWrite: DWORD; var lpNumberOfBytesWritten: DWORD; lpOverlapped: Pointer): BOOL; stdcall; external 'kernel32.dll' name 'WriteFile';
function WinCloseHandle(hObject: THandle): BOOL; stdcall; external 'kernel32.dll' name 'CloseHandle';
procedure WinSleep(dwMilliseconds: DWORD); stdcall; external 'kernel32.dll' name 'Sleep';
function WinGetLastError: DWORD; stdcall; external 'kernel32.dll' name 'GetLastError';
procedure WinGetSystemTimeAsFileTime(var FT: TFileTime); stdcall; external 'kernel32.dll' name 'GetSystemTimeAsFileTime';
function WinCreateThread(lpThreadAttributes: Pointer; dwStackSize: DWORD; lpStartAddress: Pointer; lpParameter: Pointer; dwCreationFlags: DWORD; var lpThreadId: DWORD): THandle; stdcall; external 'kernel32.dll' name 'CreateThread';
function WinWaitForSingleObject(hHandle: THandle; dwMilliseconds: DWORD): DWORD; stdcall; external 'kernel32.dll' name 'WaitForSingleObject';
function WinCreateEventA(lpEventAttributes: Pointer; bManualReset, bInitialState: BOOL; lpName: PAnsiChar): THandle; stdcall; external 'kernel32.dll' name 'CreateEventA';
function WinSetEvent(hEvent: THandle): BOOL; stdcall; external 'kernel32.dll' name 'SetEvent';
function WinResetEvent(hEvent: THandle): BOOL; stdcall; external 'kernel32.dll' name 'ResetEvent';
function WinWaitForMultipleObjects(nCount: DWORD; lpHandles: Pointer; bWaitAll: BOOL; dwMilliseconds: DWORD): DWORD; stdcall; external 'kernel32.dll' name 'WaitForMultipleObjects';
function WinCancelIoEx(hFile: THandle; lpOverlapped: Pointer): BOOL; stdcall; external 'kernel32.dll' name 'CancelIoEx';
function WinGetOverlappedResult(hFile: THandle; lpOverlapped: Pointer; var lpNumberOfBytesTransferred: DWORD; bWait: BOOL): BOOL; stdcall; external 'kernel32.dll' name 'GetOverlappedResult';
function WinPostMessageA(hWnd: HWND; Msg: UINT; wParam: WPARAM; lParam: LPARAM): BOOL; stdcall; external 'user32.dll' name 'PostMessageA';
function WinGetTickCount64: QWord; stdcall; external 'kernel32.dll' name 'GetTickCount64';
function WinTryEnterCriticalSection(var cs: CRITICAL_SECTION): BOOL; stdcall; external 'kernel32.dll' name 'TryEnterCriticalSection';
function WideCharToMultiByte(CodePage: UINT; dwFlags: DWORD; lpWideCharStr: PWideChar; cchWideChar: Integer; lpMultiByteStr: PAnsiChar; cbMultiByte: Integer; lpDefaultChar: PAnsiChar; lpUsedDefaultChar: Pointer): Integer; stdcall; external 'kernel32.dll' name 'WideCharToMultiByte';
function GetFileAttributesW(lpFileName: PWideChar): DWORD; stdcall; external 'kernel32.dll' name 'GetFileAttributesW';
function DeleteFileW(lpFileName: PWideChar): BOOL; stdcall; external 'kernel32.dll' name 'DeleteFileW';

function FindProcChild(h: HWND; l: LPARAM): BOOL; stdcall;
var
  Pid: LongWord;
  R: TRect;
begin
  Result := True;
  if FoundHwnd <> 0 then Exit(False);
  Pid := 0;
  GetWindowThreadProcessId(h, Pid);
  if Pid <> TargetPid then Exit;
  if not IsWindowVisible(h) then Exit;
  GetWindowRect(h, R);
  if (R.Right - R.Left) < 100 then Exit;
  if (R.Bottom - R.Top) < 100 then Exit;
  FoundHwnd := h;
  Result := False;
end;

function FindGameWindow: HWND;
var
  H: HWND;
begin
  FoundHwnd := 0;
  H := GetTopWindow(0);
  while H <> 0 do
  begin
    // 直启时 RGSS Player 是顶层窗口；嵌入到 GTBox 宿主时是宿主窗口的子窗口，两种都要支持。
    FindProcChild(H, 0);
    if FoundHwnd <> 0 then Break;
    EnumChildWindows(H, @FindProcChild, 0);
    if FoundHwnd <> 0 then Break;
    H := GetWindow(H, 2); // GW_HWNDNEXT
  end;
  Result := FoundHwnd;
end;

function G1QueueSubclassProc(hWnd: HWND; Msg: UINT; wParam: WPARAM; lParam: LPARAM): LRESULT; stdcall; forward;

procedure G1QNextGen;
begin
  Inc(G1QGen);
  if G1QGen = 0 then Inc(G1QGen);
end;

procedure G1QueueReset;
var
  Hw: HWND;
begin
  EnterCriticalSection(G1QueueCs);
  try
    if G1QSubclassInstalled and (G1QHwnd <> 0) then
    begin
      Hw := G1QHwnd;
      if GetWindowLongA(Hw, -4) = LongInt(@G1QueueSubclassProc) then
        SetWindowLongA(Hw, -4, LongInt(G1QOldProc));
    end;
    G1QSubclassInstalled := False;
    G1QHwnd := 0;
    G1QOldProc := nil;
    G1QState := qIdle;
    G1QLen := 0;
    G1QResult := 0;
    G1QPostTick := 0;
    G1QStartTick := 0;
    G1QNextGen;
  finally
    LeaveCriticalSection(G1QueueCs);
  end;
end;

procedure G1QueueDrainBeforeExit;
var
  Done: Boolean;
begin
  repeat
    Done := True;
    EnterCriticalSection(G1QueueCs);
    try
      if G1QState = qRunning then
        Done := False
      else if (G1QState = qPending) or (G1QState = qDone) then
      begin
        G1QState := qIdle;
        G1QLen := 0;
        G1QResult := 0;
        G1QNextGen;
      end;
    finally
      LeaveCriticalSection(G1QueueCs);
    end;
    if not Done then WinWaitForSingleObject(G1QEvent, 1000);
  until Done;
end;

{ G1 主线程单槽队列：只负责把固定 Ruby 投递给 UI 线程并等待结果。
  返回 qoDone 时 Rc 为 RGSSEval 返回码（可能非 0，表示已执行但失败）；
  qoBusy/qoTimeoutNotStarted 表示确定未执行；qoUnknown 表示可能已执行/仍在执行，槽位保留。 }
function G1QueueEval(const Script: AnsiString; out Rc: LongInt): TG1QueueOutcome;
var
  L: Integer;
  Hw: HWND;
  CurProc: Pointer;
  Gen: LongWord;
  Handles: array[0..1] of THandle;
  WaitRes: DWORD;
  NowTick: QWord;
  Remaining: DWORD;
  Flag, Running: Boolean;
begin
  Result := qoError;
  Rc := -1;
  L := Length(Script);
  if (L <= 0) or (L > 32767) or (@Fn = nil) or (G1QEvent = 0) then Exit;
  TargetPid := GetCurrentProcessId();

  Gen := 0;
  EnterCriticalSection(G1QueueCs);
  try
    if G1QState = qDone then
    begin
      G1QState := qIdle;
      G1QLen := 0;
      G1QResult := 0;
    end;
    if G1QState <> qIdle then begin Result := qoBusy; Exit; end;

    Hw := G1QHwnd;
    if (Hw = 0) or (GetWindowLongA(Hw, -4) <> LongInt(@G1QueueSubclassProc)) then
    begin
      Hw := FindGameWindow();
      if Hw = 0 then begin Result := qoError; Exit; end;
      CurProc := Pointer(GetWindowLongA(Hw, -4));
      if CurProc = nil then begin Result := qoError; Exit; end;
      G1QHwnd := Hw;
      G1QOldProc := CurProc;
      SetWindowLongA(Hw, -4, LongInt(@G1QueueSubclassProc));
      G1QSubclassInstalled := True;
    end;

    Move(Script[1], G1QScript[0], L);
    G1QScript[L] := #0;
    G1QLen := L;
    G1QResult := -1;
    WinResetEvent(G1QEvent);
    G1QNextGen;
    Gen := G1QGen;
    G1QState := qPending;
    G1QPostTick := WinGetTickCount64();
    if not WinPostMessageA(Hw, WM_GTBOX_EVAL_QUEUE, WPARAM(Gen), 0) then
    begin
      G1QState := qIdle;
      G1QLen := 0;
      G1QResult := 0;
      G1QNextGen;
      Result := qoBusy;
      Exit;
    end;
  finally
    LeaveCriticalSection(G1QueueCs);
  end;

  Handles[0] := G1QEvent;
  Handles[1] := G1StopEvent;

  // 阶段 A：等待 UI 取走（≤1000ms，未取走则不执行）。
  repeat
    Flag := False;
    Running := False;
    Remaining := 0;
    EnterCriticalSection(G1QueueCs);
    try
      if G1QState = qDone then
      begin
        Rc := G1QResult;
        G1QState := qIdle;
        G1QLen := 0;
        Result := qoDone;
        Flag := True;
      end
      else if G1QState = qRunning then
      begin
        Running := True;
        Flag := True;
      end
      else if G1QState = qPending then
      begin
        NowTick := WinGetTickCount64();
        if (NowTick - G1QPostTick) >= G1_Q_NOT_STARTED_MS then
        begin
          G1QState := qIdle;
          G1QLen := 0;
          G1QNextGen;
          Result := qoTimeoutNotStarted;
          Flag := True;
        end
        else
          Remaining := DWORD(G1_Q_NOT_STARTED_MS - (NowTick - G1QPostTick));
      end
      else
      begin
        Result := qoBusy;
        Flag := True;
      end;
    finally
      LeaveCriticalSection(G1QueueCs);
    end;
    if Flag then Break;

    WaitRes := WinWaitForMultipleObjects(2, @Handles[0], False, Remaining);
    if WaitRes = G1_WAIT_OBJECT_0 + 1 then
    begin
      EnterCriticalSection(G1QueueCs);
      try
        if G1QState = qPending then
        begin
          G1QState := qIdle;
          G1QLen := 0;
          G1QNextGen;
          Result := qoBusy;
          Flag := True;
        end
        else if G1QState = qRunning then
        begin
          Running := True;
          Flag := True;
        end
        else if G1QState = qDone then
        begin
          Rc := G1QResult;
          G1QState := qIdle;
          G1QLen := 0;
          Result := qoDone;
          Flag := True;
        end;
      finally
        LeaveCriticalSection(G1QueueCs);
      end;
      if Flag then Break;
    end;
  until False;

  if not Running then Exit;

  // 阶段 B：UI 已取走并开始执行；等待完成或 ≤5000ms 后未知。
  while True do
  begin
    Flag := False;
    Remaining := 0;
    EnterCriticalSection(G1QueueCs);
    try
      if G1QState = qDone then
      begin
        Rc := G1QResult;
        G1QState := qIdle;
        G1QLen := 0;
        Result := qoDone;
        Flag := True;
      end
      else if G1QState <> qRunning then
      begin
        Result := qoBusy;
        Flag := True;
      end
      else
      begin
        NowTick := WinGetTickCount64();
        if (G1QStartTick = 0) or ((NowTick - G1QStartTick) >= G1_Q_EVAL_MS) then
        begin
          Result := qoUnknown;
          Flag := True;
        end
        else
          Remaining := DWORD(G1_Q_EVAL_MS - (NowTick - G1QStartTick));
      end;
    finally
      LeaveCriticalSection(G1QueueCs);
    end;
    if Flag then Exit;
    WinWaitForSingleObject(G1QEvent, Remaining);
  end;
end;

function G1QueueSubclassProc(hWnd: HWND; Msg: UINT; wParam: WPARAM; lParam: LPARAM): LRESULT; stdcall;
var
  OldProcLocal: Pointer;
  Len: Integer;
  Gen: LongWord;
  FnSnap: TRgssEval;
  NowTick: QWord;
  Rc: LongInt;
begin
  Result := 0;
  if Msg <> WM_GTBOX_EVAL_QUEUE then
  begin
    OldProcLocal := nil;
    EnterCriticalSection(G1QueueCs);
    try
      OldProcLocal := G1QOldProc;
    finally
      LeaveCriticalSection(G1QueueCs);
    end;
    if OldProcLocal <> nil then
      Result := CallWindowProcA(OldProcLocal, hWnd, Msg, wParam, lParam);
    Exit;
  end;

  if lParam <> 0 then Exit;
  Gen := LongWord(wParam);
  Len := 0;
  FnSnap := nil;
  EnterCriticalSection(G1QueueCs);
  try
    if (G1QState <> qPending) or (Gen = 0) or (Gen <> G1QGen) then Exit;
    NowTick := WinGetTickCount64();
    if (NowTick - G1QPostTick) >= G1_Q_NOT_STARTED_MS then
    begin
      // 过期请求：不执行，清除槽位并递增代号，晚到的旧消息会因代号不符被丢弃。
      G1QState := qIdle;
      G1QLen := 0;
      G1QNextGen;
      Exit;
    end;
    G1QState := qRunning;
    G1QStartTick := NowTick;
    Len := G1QLen;
    if Len > 0 then Move(G1QScript[0], G1QRunBuf[0], Len);
    G1QRunBuf[Len] := #0;
    FnSnap := Fn;
  finally
    LeaveCriticalSection(G1QueueCs);
  end;

  if not Assigned(FnSnap) then Rc := -97
  else
  begin
    try
      Rc := FnSnap(@G1QRunBuf[0]);
    except
      Rc := -97;
    end;
  end;

  EnterCriticalSection(G1QueueCs);
  try
    if G1QState = qRunning then
    begin
      G1QResult := Rc;
      G1QState := qDone;
      WinSetEvent(G1QEvent);
    end;
  finally
    LeaveCriticalSection(G1QueueCs);
  end;
end;

function SubclassProc(hWnd: HWND; Msg: UINT; wParam: WPARAM; lParam: LPARAM): LRESULT; stdcall;
begin
  if Msg = WM_GTBOX_EVAL then
  begin
    try
      EvalResult := Fn(@ScriptBuf);
    except
      EvalResult := -97;
    end;
    EvalDone := True;
    Result := 0;
    Exit;
  end;
  Result := CallWindowProcA(OldProc, hWnd, Msg, wParam, lParam);
end;

function EvalOnMainThreadRaw(Script: PAnsiChar): LongInt; stdcall;
var
  Hw: HWND;
  Dummy: DWORD;
begin
  Result := -1000;
  if Script = nil then Exit;
  lstrcpynA(@ScriptBuf[0], Script, SizeOf(ScriptBuf));
  TargetPid := GetCurrentProcessId();
  Hw := FindGameWindow();
  if Hw = 0 then begin Result := -1001; Exit; end;
  OldProc := Pointer(GetWindowLongA(Hw, -4));
  if OldProc = nil then begin Result := -1002; Exit; end;
  EvalDone := False;
  EvalResult := -1;
  SetWindowLongA(Hw, -4, LongInt(@SubclassProc));
  Dummy := 0;
  SendMessageTimeoutA(Hw, WM_GTBOX_EVAL, 0, 0, SMTO_BLOCK or SMTO_ABORTIFHUNG, 5000, Dummy);
  SetWindowLongA(Hw, -4, LongInt(OldProc));
  if EvalDone then Result := EvalResult
  else Result := -1003;
end;

function EvalOnMainThread(Script: PAnsiChar): LongInt; stdcall;
begin
  EnterCriticalSection(G1EvalCs);
  try
    Result := EvalOnMainThreadRaw(Script);
  finally
    LeaveCriticalSection(G1EvalCs);
  end;
end;

function FindRgssModule: HMODULE;
begin
  { VX Ace 常见为 RGSS301.dll；部分旧版/汉化版（如鲁克斯利亚遗迹）使用 RGSS300.dll。 }
  Result := GetModuleHandleA('RGSS301.dll');
  if Result = 0 then Result := GetModuleHandleA('RGSS300.dll');
  if Result = 0 then Result := GetModuleHandleA('RGSS302.dll');
end;

function Sha256Digest(const Data; Len: Integer; out Digest: TSha256): Boolean;
var
  HProv, HHash: DWORD;
  N: DWORD;
begin
  Result := False;
  HProv := 0;
  HHash := 0;
  if not CryptAcquireContextA(HProv, nil, nil, PROV_RSA_AES, CRYPT_VERIFYCONTEXT) then Exit;
  try
    if not CryptCreateHash(HProv, CALG_SHA_256, 0, 0, HHash) then Exit;
    try
      if (Len > 0) and not CryptHashData(HHash, @Data, DWORD(Len), 0) then Exit;
      N := 32;
      if not CryptGetHashParam(HHash, HP_HASHVAL, @Digest, N, 0) then Exit;
      Result := N = 32;
    finally
      CryptDestroyHash(HHash);
    end;
  finally
    CryptReleaseContext(HProv, 0);
  end;
end;

function ComputeHmacHex(Script: PAnsiChar; Len: Integer; out Hex: THmacHex): Boolean;
var
  I: Integer;
  K: Byte;
  D: TSha256;
begin
  Result := False;
  if (Len < 0) or (Len > 32767) then Exit;
  for I := 0 to 63 do
  begin
    if I < AUTH_KEY_LEN then K := AuthKey[I] else K := 0;
    HmacInner[I] := K xor $36;
    HmacOuter[I] := K xor $5C;
  end;
  if Len > 0 then Move(Script^, HmacInner[64], Len);
  if not Sha256Digest(HmacInner, 64 + Len, D) then Exit;
  Move(D, HmacOuter[64], 32);
  if not Sha256Digest(HmacOuter, 96, D) then Exit;
  for I := 0 to 31 do
  begin
    Hex[I * 2] := HEXCHARS[(D[I] shr 4) + 1];
    Hex[I * 2 + 1] := HEXCHARS[(D[I] and $0F) + 1];
  end;
  Result := True;
end;

{ 一次性建立认证会话：32 字节随机会话密钥；建立后不可被再次 Init 覆盖。 }
{ ===== T2 Stage2 M2 第二阶段：G1 命名管道客户端核心（探针后台线程使用） ===== }

function G1HmacSha256Hex(const Key; KeyLen: Integer; const Data; DataLen: Integer; out Hex: AnsiString): Boolean;
var
  Inner, Outer: TBytes;
  K: Byte;
  I: Integer;
  D: TSha256;
  P: PByte;
begin
  Result := False;
  Hex := '';
  SetLength(Inner, 64 + DataLen);
  SetLength(Outer, 96);
  P := PByte(@Key);
  for I := 0 to 63 do
  begin
    if I < KeyLen then K := P[I] else K := 0;
    Inner[I] := K xor $36;
    Outer[I] := K xor $5C;
  end;
  if DataLen > 0 then Move(PByte(@Data)^, Inner[64], DataLen);
  if not Sha256Digest(Inner[0], 64 + DataLen, D) then Exit;
  Move(D[0], Outer[64], SizeOf(D));
  if not Sha256Digest(Outer[0], 96, D) then Exit;
  SetLength(Hex, 64);
  for I := 0 to 31 do
  begin
    Hex[I * 2 + 1] := HEXCHARS[(D[I] shr 4) + 1];
    Hex[I * 2 + 2] := HEXCHARS[(D[I] and $0F) + 1];
  end;
  Result := True;
end;

function G1HexFromBuf(const B; Len: Integer): AnsiString;
var
  I, V: Integer;
  P: PByte;
begin
  SetLength(Result, Len * 2);
  P := PByte(@B);
  for I := 0 to Len - 1 do
  begin
    V := P[I];
    Result[I * 2 + 1] := HEXCHARS[(V shr 4) + 1];
    Result[I * 2 + 2] := HEXCHARS[(V and $0F) + 1];
  end;
end;

{ 固定缓冲的 SID/状态路径：避免全局 AnsiString 在远程线程之间分配/释放。 }
function G1SidStr: AnsiString;
begin
  SetLength(Result, G1SidLen);
  if G1SidLen > 0 then Move(G1SidHex[0], Result[1], G1SidLen);
end;

function G1SidEquals(const Sid: AnsiString): Boolean;
var
  I: Integer;
begin
  Result := Length(Sid) = G1SidLen;
  if Result then
    for I := 1 to G1SidLen do
      if Sid[I] <> G1SidHex[I - 1] then begin Result := False; Exit; end;
end;

procedure G1AppendBytes(var B: TBytes; const Data; Len: Integer);
var
  Old: Integer;
begin
  Old := Length(B);
  SetLength(B, Old + Len);
  if Len > 0 then Move(Data, B[Old], Len);
end;

procedure G1AppendStr(var B: TBytes; const S: AnsiString);
begin
  if Length(S) > 0 then G1AppendBytes(B, PAnsiChar(S)^, Length(S));
end;

procedure G1AppendU32BE(var B: TBytes; V: LongWord);
var
  X: array[0..3] of Byte;
begin
  X[0] := Byte(V shr 24);
  X[1] := Byte(V shr 16);
  X[2] := Byte(V shr 8);
  X[3] := Byte(V);
  G1AppendBytes(B, X, 4);
end;

procedure G1AppendU32LE(var B: TBytes; V: LongWord);
var
  X: array[0..3] of Byte;
begin
  X[0] := Byte(V);
  X[1] := Byte(V shr 8);
  X[2] := Byte(V shr 16);
  X[3] := Byte(V shr 24);
  G1AppendBytes(B, X, 4);
end;

procedure G1AppendU16LE(var B: TBytes; V: Word);
var
  X: array[0..1] of Byte;
begin
  X[0] := Byte(V);
  X[1] := Byte(V shr 8);
  G1AppendBytes(B, X, 2);
end;

procedure G1AppendI64BE(var B: TBytes; V: Int64);
var
  Q: QWord;
  X: array[0..7] of Byte;
  I: Integer;
begin
  Q := QWord(V);
  for I := 0 to 7 do X[I] := Byte(Q shr (56 - 8 * I));
  G1AppendBytes(B, X, 8);
end;

procedure G1AppendField(var B: TBytes; const S: AnsiString);
begin
  G1AppendU32BE(B, LongWord(Length(S)));
  G1AppendStr(B, S);
end;

function G1CanonicalRequest(const Sid, Nonce, Op, Payload: AnsiString; Ts, Seq: Int64): TBytes;
var
  Domain: AnsiString;
begin
  Domain := 'gtbox.bridge.v1.request-auth'#0;
  SetLength(Result, 0);
  G1AppendStr(Result, Domain);
  G1AppendField(Result, Sid);
  G1AppendField(Result, Nonce);
  G1AppendField(Result, Op);
  G1AppendField(Result, Payload);
  G1AppendI64BE(Result, Ts);
  G1AppendI64BE(Result, Seq);
end;

function G1CanonicalResponse(const Sid, Nonce, Code, Payload: AnsiString; Version: Integer; Seq: Int64; Ok: Boolean): TBytes;
var
  Domain: AnsiString;
  OkByte: Byte;
begin
  Domain := 'gtbox.bridge.v1.response-auth'#0;
  SetLength(Result, 0);
  G1AppendStr(Result, Domain);
  G1AppendField(Result, Sid);
  G1AppendField(Result, Nonce);
  G1AppendField(Result, Code);
  G1AppendField(Result, Payload);
  G1AppendU32BE(Result, LongWord(Version));
  G1AppendI64BE(Result, Seq);
  if Ok then OkByte := 1 else OkByte := 0;
  G1AppendBytes(Result, OkByte, 1);
end;

function G1BuildFrame(FrameType: Byte; const Payload: AnsiString): TBytes;
var
  Ver: Byte;
begin
  SetLength(Result, 0);
  G1AppendStr(Result, 'GTB1');
  Ver := 1;
  G1AppendBytes(Result, Ver, 1);
  G1AppendBytes(Result, FrameType, 1);
  G1AppendU16LE(Result, 0);
  G1AppendU32LE(Result, LongWord(Length(Payload)));
  G1AppendU32LE(Result, 0);
  if Length(Payload) > 0 then G1AppendBytes(Result, PAnsiChar(Payload)^, Length(Payload));
end;

function G1NowUnixMs: Int64;
var
  FT: TFileTime;
  Q: QWord;
begin
  WinGetSystemTimeAsFileTime(FT);
  Q := (QWord(FT.dwHighDateTime) shl 32) or QWord(FT.dwLowDateTime);
  Result := Int64(Q div 10000) - 11644473600000;
end;

function G1RandomNonceHex: AnsiString;
var
  HProv: DWORD;
  T: array[0..15] of Byte;
begin
  Result := '';
  HProv := 0;
  if not CryptAcquireContextA(HProv, nil, nil, PROV_RSA_AES, CRYPT_VERIFYCONTEXT) then Exit;
  try
    if CryptGenRandom(HProv, 16, @T[0]) then Result := G1HexFromBuf(T[0], 16);
  finally
    CryptReleaseContext(HProv, 0);
  end;
end;

{ Overlapped I/O：每次读/写堆分配独立 OVERLAPPED 与事件，等待时同时监听 G1StopEvent。
  正常完成/取消在 500ms 内完成则关闭事件并释放；若取消后 500ms 仍未完成，内核可能
  仍会写 OVERLAPPED，故不释放（有意泄漏一次小对象）并立即返回 False，避免 G1 线程
  无限等待或返回悬空栈。G1 线程随后按 G1Stop 有界退出并失败关闭。 }
function G1AllocOv(out Ov: PG1Overlapped; out Ev: THandle): Boolean;
begin
  Result := False;
  Ov := nil;
  Ev := 0;
  GetMem(Ov, SizeOf(TOverlapped));
  if Ov = nil then Exit;
  FillChar(Ov^, SizeOf(TOverlapped), 0);
  Ev := WinCreateEventA(nil, True, False, nil);
  if Ev = 0 then
  begin
    FreeMem(Ov);
    Ov := nil;
    Exit;
  end;
  Ov^.hEvent := Ev;
  Result := True;
end;

procedure G1FreeOv(var Ov: PG1Overlapped; var Ev: THandle);
begin
  if Ev <> 0 then begin WinCloseHandle(Ev); Ev := 0; end;
  if Ov <> nil then begin FreeMem(Ov); Ov := nil; end;
end;

function G1ReadExact(Pipe: THandle; Buf: Pointer; Len: LongWord; IoEvent: THandle; WaitMs: DWORD): Boolean;
var
  Got, N, Err, WaitRes: DWORD;
  Ov: PG1Overlapped;
  Ev: THandle;
  Handles: array[0..1] of THandle;
begin
  Result := True;
  Got := 0;
  while Got < Len do
  begin
    if WinWaitForSingleObject(G1StopEvent, 0) = G1_WAIT_OBJECT_0 then begin Result := False; Exit; end;
    if not G1AllocOv(Ov, Ev) then begin Result := False; Exit; end;
    N := 0;
    if WinReadFile(Pipe, Pointer(PByte(Buf) + Got), Len - Got, N, Ov) then
    begin
      G1FreeOv(Ov, Ev);
      if N = 0 then begin Result := False; Exit; end;
      Inc(Got, N);
    end
    else
    begin
      Err := WinGetLastError;
      if Err <> 997 then begin G1FreeOv(Ov, Ev); Result := False; Exit; end; // ERROR_IO_PENDING
      Handles[0] := Ev;
      Handles[1] := G1StopEvent;
      WaitRes := WinWaitForMultipleObjects(2, @Handles[0], False, WaitMs);
      if WaitRes <> G1_WAIT_OBJECT_0 then
      begin
        WinCancelIoEx(Pipe, Ov);
        if WinWaitForSingleObject(Ev, 500) = G1_WAIT_OBJECT_0 then
        begin
          WinGetOverlappedResult(Pipe, Ov, N, False);
          G1FreeOv(Ov, Ev);
        end;
        Result := False;
        Exit;
      end;
      N := 0;
      if not WinGetOverlappedResult(Pipe, Ov, N, False) then begin G1FreeOv(Ov, Ev); Result := False; Exit; end;
      if N = 0 then begin G1FreeOv(Ov, Ev); Result := False; Exit; end;
      G1FreeOv(Ov, Ev);
      Inc(Got, N);
    end;
  end;
end;

function G1WriteExact(Pipe: THandle; const B: TBytes; IoEvent: THandle): Boolean;
var
  Sent: Integer;
  N, Err, WaitRes: DWORD;
  Ov: PG1Overlapped;
  Ev: THandle;
  Handles: array[0..1] of THandle;
begin
  Result := True;
  Sent := 0;
  while Sent < Length(B) do
  begin
    if WinWaitForSingleObject(G1StopEvent, 0) = G1_WAIT_OBJECT_0 then begin Result := False; Exit; end;
    if not G1AllocOv(Ov, Ev) then begin Result := False; Exit; end;
    N := 0;
    if WinWriteFile(Pipe, @B[Sent], DWORD(Length(B) - Sent), N, Ov) then
    begin
      G1FreeOv(Ov, Ev);
      if N = 0 then begin Result := False; Exit; end;
      Inc(Sent, Integer(N));
    end
    else
    begin
      Err := WinGetLastError;
      if Err <> 997 then begin G1FreeOv(Ov, Ev); Result := False; Exit; end; // ERROR_IO_PENDING
      Handles[0] := Ev;
      Handles[1] := G1StopEvent;
      WaitRes := WinWaitForMultipleObjects(2, @Handles[0], False, G1_IO_TIMEOUT_MS);
      if WaitRes <> G1_WAIT_OBJECT_0 then
      begin
        WinCancelIoEx(Pipe, Ov);
        if WinWaitForSingleObject(Ev, 500) = G1_WAIT_OBJECT_0 then
        begin
          WinGetOverlappedResult(Pipe, Ov, N, False);
          G1FreeOv(Ov, Ev);
        end;
        Result := False;
        Exit;
      end;
      N := 0;
      if not WinGetOverlappedResult(Pipe, Ov, N, False) then begin G1FreeOv(Ov, Ev); Result := False; Exit; end;
      if N = 0 then begin G1FreeOv(Ov, Ev); Result := False; Exit; end;
      G1FreeOv(Ov, Ev);
      Inc(Sent, Integer(N));
    end;
  end;
end;

function G1ReadFrame(Pipe: THandle; ReadEv: THandle; out Payload: AnsiString): Boolean;
var
  Header: array[0..15] of Byte;
  Len: LongWord;
begin
  Result := False;
  Payload := '';
  if not G1ReadExact(Pipe, @Header[0], 16, ReadEv, G1_IO_TIMEOUT_MS) then Exit;
  if (Header[0] <> $47) or (Header[1] <> $54) or (Header[2] <> $42) or (Header[3] <> $31) then Exit;
  if (Header[4] <> 1) or (Header[5] <> 2) then Exit;
  if (Header[6] <> 0) or (Header[7] <> 0) then Exit;
  Len := LongWord(Header[8]) or (LongWord(Header[9]) shl 8) or (LongWord(Header[10]) shl 16) or (LongWord(Header[11]) shl 24);
  if (Header[12] <> 0) or (Header[13] <> 0) or (Header[14] <> 0) or (Header[15] <> 0) then Exit;
  if Len > G1_MAX_PAYLOAD then Exit;
  SetLength(Payload, Len);
  if Len > 0 then
  begin
    if not G1ReadExact(Pipe, @Payload[1], Len, ReadEv, G1_IO_TIMEOUT_MS) then Exit;
  end;
  Result := True;
end;

function G1HexVal(C: AnsiChar): Integer;
begin
  case C of
    '0'..'9': Result := Ord(C) - Ord('0');
    'a'..'f': Result := Ord(C) - Ord('a') + 10;
    'A'..'F': Result := Ord(C) - Ord('A') + 10;
  else
    Result := -1;
  end;
end;

procedure G1SkipWS(const S: AnsiString; var P: Integer);
begin
  while (P <= Length(S)) and (S[P] in [' ', #9, #10, #13]) do Inc(P);
end;

function G1ParseHex4(const S: AnsiString; P: Integer; out V: LongWord): Boolean;
var
  I, H: Integer;
begin
  Result := False;
  V := 0;
  if P < 1 then Exit;
  if P + 3 > Length(S) then Exit;
  for I := 0 to 3 do
  begin
    H := G1HexVal(S[P + I]);
    if H < 0 then Exit;
    V := (V shl 4) or LongWord(H);
  end;
  Result := True;
end;

procedure G1AppendUtf8(var S: AnsiString; CP: LongWord);
begin
  if CP <= $7F then
    S := S + AnsiChar(CP)
  else if CP <= $7FF then
    S := S + AnsiChar($C0 or (CP shr 6)) + AnsiChar($80 or (CP and $3F))
  else if CP <= $FFFF then
    S := S + AnsiChar($E0 or (CP shr 12)) + AnsiChar($80 or ((CP shr 6) and $3F)) + AnsiChar($80 or (CP and $3F))
  else
    S := S + AnsiChar($F0 or (CP shr 18)) + AnsiChar($80 or ((CP shr 12) and $3F)) + AnsiChar($80 or ((CP shr 6) and $3F)) + AnsiChar($80 or (CP and $3F));
end;

function G1DecodeString(const Json: AnsiString; var P: Integer; out Value: AnsiString): Boolean;
var
  C: AnsiChar;
  CP, LowCP: LongWord;
begin
  Result := False;
  Value := '';
  if (P > Length(Json)) or (Json[P] <> '"') then Exit;
  Inc(P);
  while P <= Length(Json) do
  begin
    C := Json[P];
    if C = '"' then begin Inc(P); Result := True; Exit; end;
    if C = '\' then
    begin
      Inc(P);
      if P > Length(Json) then Exit;
      case Json[P] of
        '"': begin Value := Value + '"'; Inc(P); end;
        '\': begin Value := Value + '\'; Inc(P); end;
        '/': begin Value := Value + '/'; Inc(P); end;
        'b': begin Value := Value + #8; Inc(P); end;
        'f': begin Value := Value + #12; Inc(P); end;
        'n': begin Value := Value + #10; Inc(P); end;
        'r': begin Value := Value + #13; Inc(P); end;
        't': begin Value := Value + #9; Inc(P); end;
        'u':
          begin
            Inc(P);
            if not G1ParseHex4(Json, P, CP) then Exit;
            Inc(P, 4);
            if (CP >= $D800) and (CP <= $DBFF) then
            begin
              if (P + 5 <= Length(Json)) and (Json[P] = '\') and (Json[P + 1] = 'u') then
              begin
                if not G1ParseHex4(Json, P + 2, LowCP) then Exit;
                Inc(P, 6);
                if (LowCP >= $DC00) and (LowCP <= $DFFF) then
                  CP := $10000 + ((CP - $D800) shl 10) + (LowCP - $DC00)
                else
                  CP := $FFFD;
              end
              else
                CP := $FFFD;
            end
            else if (CP >= $DC00) and (CP <= $DFFF) then
              CP := $FFFD;
            G1AppendUtf8(Value, CP);
          end;
      else
        Exit;
      end;
    end
    else
    begin
      if Ord(C) < $20 then Exit;
      Value := Value + C;
      Inc(P);
    end;
  end;
end;

function G1ParseInt64At(const S: AnsiString; var P: Integer; out V: Int64): Boolean;
var
  Neg: Boolean;
  Start, Digits: Integer;
begin
  Result := False;
  V := 0;
  G1SkipWS(S, P);
  Start := P;
  Neg := False;
  if (P <= Length(S)) and (S[P] = '-') then begin Neg := True; Inc(P); end;
  if (P > Length(S)) or not (S[P] in ['0'..'9']) then Exit;
  Digits := 0;
  while (P <= Length(S)) and (S[P] in ['0'..'9']) do
  begin
    Inc(Digits);
    if Digits > 18 then Exit; // 协议数值（ts/seq/v）远小于此；拒绝溢出整数
    V := V * 10 + Int64(Ord(S[P]) - Ord('0'));
    Inc(P);
  end;
  if Neg then V := -V;
  Result := P > Start;
end;

procedure G1InitResp(out R: TResp);
begin
  R.Version := -1;
  R.Sid := '';
  R.Nonce := '';
  R.Seq := -1;
  R.Ok := False;
  R.Code := '';
  R.Payload := '';
  R.Mac := '';
end;

function G1ParseResponseJson(const Json: AnsiString; out R: TResp): Boolean;
var
  P: Integer;
  Key: AnsiString;
  Tmp: Int64;
  SeenV, SeenSid, SeenNonce, SeenSeq, SeenOk, SeenCode, SeenPayload, SeenMac: Boolean;
begin
  Result := False;
  G1InitResp(R);
  P := 1;
  SeenV := False; SeenSid := False; SeenNonce := False; SeenSeq := False;
  SeenOk := False; SeenCode := False; SeenPayload := False; SeenMac := False;
  G1SkipWS(Json, P);
  if (P > Length(Json)) or (Json[P] <> '{') then Exit;
  Inc(P);
  G1SkipWS(Json, P);
  if (P > Length(Json)) or (Json[P] = '}') then Exit;
  while True do
  begin
    G1SkipWS(Json, P);
    if not G1DecodeString(Json, P, Key) then Exit;
    G1SkipWS(Json, P);
    if (P > Length(Json)) or (Json[P] <> ':') then Exit;
    Inc(P);
    G1SkipWS(Json, P);
    if Key = 'v' then
    begin
      if SeenV then Exit;
      if not G1ParseInt64At(Json, P, Tmp) then Exit;
      R.Version := Integer(Tmp);
      SeenV := True;
    end
    else if Key = 'sid' then
    begin
      if SeenSid then Exit;
      if not G1DecodeString(Json, P, R.Sid) then Exit;
      SeenSid := True;
    end
    else if Key = 'nonce' then
    begin
      if SeenNonce then Exit;
      if not G1DecodeString(Json, P, R.Nonce) then Exit;
      SeenNonce := True;
    end
    else if Key = 'seq' then
    begin
      if SeenSeq then Exit;
      if not G1ParseInt64At(Json, P, R.Seq) then Exit;
      SeenSeq := True;
    end
    else if Key = 'ok' then
    begin
      if SeenOk then Exit;
      if Copy(Json, P, 4) = 'true' then begin R.Ok := True; Inc(P, 4); end
      else if Copy(Json, P, 5) = 'false' then begin R.Ok := False; Inc(P, 5); end
      else Exit;
      SeenOk := True;
    end
    else if Key = 'code' then
    begin
      if SeenCode then Exit;
      if not G1DecodeString(Json, P, R.Code) then Exit;
      SeenCode := True;
    end
    else if Key = 'payload' then
    begin
      if SeenPayload then Exit;
      if not G1DecodeString(Json, P, R.Payload) then Exit;
      SeenPayload := True;
    end
    else if Key = 'mac' then
    begin
      if SeenMac then Exit;
      if not G1DecodeString(Json, P, R.Mac) then Exit;
      SeenMac := True;
    end
    else
      Exit;
    G1SkipWS(Json, P);
    if P > Length(Json) then Exit;
    if Json[P] = ',' then begin Inc(P); Continue; end;
    if Json[P] = '}' then begin Inc(P); Break; end;
    Exit;
  end;
  G1SkipWS(Json, P);
  if P <= Length(Json) then Exit;
  Result := SeenV and SeenSid and SeenNonce and SeenSeq and SeenOk and SeenCode and SeenPayload and SeenMac;
end;

function G1VerifyResponse(const Sid, Nonce: AnsiString; Seq: Int64; const R: TResp): Boolean;
var
  Canon: TBytes;
  GotHex: AnsiString;
begin
  Result := False;
  if R.Version <> 1 then Exit;
  if R.Sid <> Sid then Exit;
  if R.Nonce <> Nonce then Exit;
  if R.Seq <> Seq then Exit;
  Canon := G1CanonicalResponse(R.Sid, R.Nonce, R.Code, R.Payload, R.Version, R.Seq, R.Ok);
  if not G1HmacSha256Hex(G1Key[0], 32, Canon[0], Length(Canon), GotHex) then Exit;
  if GotHex <> LowerCase(R.Mac) then Exit;
  Result := True;
end;

function G1BuildRequestJson(const Sid, Nonce, Op, Mac: AnsiString; Ts, Seq: Int64): AnsiString;
begin
  { M2 第二阶段只发送 ping/capabilities/shutdown，payload 为空。 }
  Result := '{"v":1,"sid":"' + Sid + '","nonce":"' + Nonce + '","ts":' + IntToStr(Ts) +
            ',"seq":' + IntToStr(Seq) + ',"op":"' + Op + '","payload":"","mac":"' + Mac + '"}';
end;

function G1Exchange(Pipe: THandle; ReadEv, WriteEv: THandle; const Op, Nonce: AnsiString; Seq: Int64; out R: TResp): Boolean;
var
  Ts: Int64;
  GotHex, ReqJson, RespJson, Sid: AnsiString;
  Canon, Frame: TBytes;
begin
  Result := False;
  G1InitResp(R);
  if Length(Nonce) = 0 then Exit;
  if G1SidLen = 0 then Exit;
  Sid := G1SidStr;
  Ts := G1NowUnixMs();
  Canon := G1CanonicalRequest(Sid, Nonce, Op, '', Ts, Seq);
  if not G1HmacSha256Hex(G1Key[0], 32, Canon[0], Length(Canon), GotHex) then Exit;
  ReqJson := G1BuildRequestJson(Sid, Nonce, Op, GotHex, Ts, Seq);
  Frame := G1BuildFrame(1, ReqJson);
  if not G1WriteExact(Pipe, Frame, WriteEv) then Exit;
  if not G1ReadFrame(Pipe, ReadEv, RespJson) then Exit;
  if not G1ParseResponseJson(RespJson, R) then Exit;
  if not G1VerifyResponse(Sid, Nonce, Seq, R) then Exit;
  Result := True;
end;

function G1ReadRequestFrame(Pipe: THandle; ReadEv: THandle; out Payload: AnsiString): Boolean;
var
  Header: array[0..15] of Byte;
  Len: LongWord;
begin
  Result := False;
  Payload := '';
  if not G1ReadExact(Pipe, @Header[0], 16, ReadEv, G1_WAIT_INFINITE) then Exit;
  if (Header[0] <> $47) or (Header[1] <> $54) or (Header[2] <> $42) or (Header[3] <> $31) then Exit;
  if (Header[4] <> 1) or (Header[5] <> 1) then Exit; // request type=1
  if (Header[6] <> 0) or (Header[7] <> 0) then Exit;
  Len := LongWord(Header[8]) or (LongWord(Header[9]) shl 8) or (LongWord(Header[10]) shl 16) or (LongWord(Header[11]) shl 24);
  if (Header[12] <> 0) or (Header[13] <> 0) or (Header[14] <> 0) or (Header[15] <> 0) then Exit;
  if Len > G1_MAX_PAYLOAD then Exit;
  SetLength(Payload, Len);
  if Len > 0 then
  begin
    if not G1ReadExact(Pipe, @Payload[1], Len, ReadEv, G1_IO_TIMEOUT_MS) then Exit;
  end;
  Result := True;
end;

procedure G1InitReq(out R: TReq);
begin
  R.Version := -1;
  R.Sid := '';
  R.Nonce := '';
  R.Ts := 0;
  R.Seq := -1;
  R.Op := '';
  R.Payload := '';
  R.Mac := '';
end;

function G1IsHex32(const S: AnsiString): Boolean;
var
  I: Integer;
begin
  Result := Length(S) = 32;
  if not Result then Exit;
  for I := 1 to Length(S) do
    if not (S[I] in ['0'..'9', 'a'..'f', 'A'..'F']) then begin Result := False; Exit; end;
end;

function G1ParseRequestJson(const Json: AnsiString; out R: TReq): Boolean;
var
  P: Integer;
  Key: AnsiString;
  Tmp: Int64;
  SeenV, SeenSid, SeenNonce, SeenTs, SeenSeq, SeenOp, SeenPayload, SeenMac: Boolean;
begin
  Result := False;
  G1InitReq(R);
  P := 1;
  SeenV := False; SeenSid := False; SeenNonce := False; SeenTs := False;
  SeenSeq := False; SeenOp := False; SeenPayload := False; SeenMac := False;
  G1SkipWS(Json, P);
  if (P > Length(Json)) or (Json[P] <> '{') then Exit;
  Inc(P);
  G1SkipWS(Json, P);
  if (P > Length(Json)) or (Json[P] = '}') then Exit;
  while True do
  begin
    G1SkipWS(Json, P);
    if not G1DecodeString(Json, P, Key) then Exit;
    G1SkipWS(Json, P);
    if (P > Length(Json)) or (Json[P] <> ':') then Exit;
    Inc(P);
    G1SkipWS(Json, P);
    if Key = 'v' then
    begin
      if SeenV then Exit;
      if not G1ParseInt64At(Json, P, Tmp) then Exit;
      if (Tmp < -2147483648) or (Tmp > 2147483647) then Exit;
      R.Version := Integer(Tmp);
      SeenV := True;
    end
    else if Key = 'sid' then
    begin
      if SeenSid then Exit;
      if not G1DecodeString(Json, P, R.Sid) then Exit;
      SeenSid := True;
    end
    else if Key = 'nonce' then
    begin
      if SeenNonce then Exit;
      if not G1DecodeString(Json, P, R.Nonce) then Exit;
      SeenNonce := True;
    end
    else if Key = 'ts' then
    begin
      if SeenTs then Exit;
      if not G1ParseInt64At(Json, P, R.Ts) then Exit;
      SeenTs := True;
    end
    else if Key = 'seq' then
    begin
      if SeenSeq then Exit;
      if not G1ParseInt64At(Json, P, R.Seq) then Exit;
      SeenSeq := True;
    end
    else if Key = 'op' then
    begin
      if SeenOp then Exit;
      if not G1DecodeString(Json, P, R.Op) then Exit;
      SeenOp := True;
    end
    else if Key = 'payload' then
    begin
      if SeenPayload then Exit;
      if not G1DecodeString(Json, P, R.Payload) then Exit;
      SeenPayload := True;
    end
    else if Key = 'mac' then
    begin
      if SeenMac then Exit;
      if not G1DecodeString(Json, P, R.Mac) then Exit;
      SeenMac := True;
    end
    else
      Exit;
    G1SkipWS(Json, P);
    if P > Length(Json) then Exit;
    if Json[P] = ',' then begin Inc(P); Continue; end;
    if Json[P] = '}' then begin Inc(P); Break; end;
    Exit;
  end;
  G1SkipWS(Json, P);
  if P <= Length(Json) then Exit;
  if not G1IsHex32(R.Nonce) then Exit;
  if Length(R.Payload) > 2048 then Exit;
  Result := SeenV and SeenSid and SeenNonce and SeenTs and SeenSeq and SeenOp and SeenPayload and SeenMac;
end;

function G1JsonEscape(const S: AnsiString): AnsiString;
var
  I: Integer;
  C: AnsiChar;
begin
  Result := '';
  for I := 1 to Length(S) do
  begin
    C := S[I];
    case C of
      '"': Result := Result + '\"';
      '\': Result := Result + '\\';
      #8: Result := Result + '\b';
      #9: Result := Result + '\t';
      #10: Result := Result + '\n';
      #12: Result := Result + '\f';
      #13: Result := Result + '\r';
    else
      if Ord(C) < 32 then
        Result := Result + '\u00' + HEXCHARS[(Ord(C) shr 4) + 1] + HEXCHARS[(Ord(C) and $0F) + 1]
      else
        Result := Result + C;
    end;
  end;
end;

function G1BuildResponseJson(const Sid, Nonce, Code, Payload, Mac: AnsiString; Version: Integer; Seq: Int64; Ok: Boolean): AnsiString;
var
  OkStr: AnsiString;
begin
  if Ok then OkStr := 'true' else OkStr := 'false';
  Result := '{"v":' + IntToStr(Version) + ',"sid":"' + G1JsonEscape(Sid) +
            '","nonce":"' + G1JsonEscape(Nonce) + '","seq":' + IntToStr(Seq) +
            ',"ok":' + OkStr + ',"code":"' + G1JsonEscape(Code) +
            '","payload":"' + G1JsonEscape(Payload) + '","mac":"' + Mac + '"}';
end;

function G1SendSignedResponse(Pipe: THandle; WriteEv: THandle; const Req: TReq; Ok: Boolean; const Code, Payload: AnsiString): Boolean;
var
  Canon: TBytes;
  MacHex, RespJson, Sid: AnsiString;
begin
  Result := False;
  Sid := G1SidStr;
  Canon := G1CanonicalResponse(Sid, Req.Nonce, Code, Payload, 1, Req.Seq, Ok);
  if not G1HmacSha256Hex(G1Key[0], 32, Canon[0], Length(Canon), MacHex) then Exit;
  RespJson := G1BuildResponseJson(Sid, Req.Nonce, Code, Payload, MacHex, 1, Req.Seq, Ok);
  if Length(RespJson) > G1_MAX_PAYLOAD then Exit;
  Result := G1WriteExact(Pipe, G1BuildFrame(2, RespJson), WriteEv);
end;

function G1BoolStr(B: Boolean): AnsiString;
begin
  if B then Result := 'true' else Result := 'false';
end;

function G1StubModified: Integer;
begin
  Result := 0;
  if G1StubGod then Inc(Result);
  if G1StubWall then Inc(Result);
  if G1StubNoEncounter then Inc(Result);
  if G1StubSpeed > 1 then Inc(Result);
end;

function G1StubStateJson: AnsiString;
var
  M: Integer;
  MapName: AnsiString;
begin
  MapName := '[STUB] D ' + #$E6#$A0#$87#$E9#$A2#$98; // 明确 stub 标记 + UTF-8 "D 标题"
  M := G1StubModified;
  Result := '{"schema":"gtbox.rgss.state.v1","ok":true,"inGame":true,"gold":' + IntToStr(G1StubGold) +
            ',"god":' + G1BoolStr(G1StubGod) + ',"wall":' + G1BoolStr(G1StubWall) +
            ',"noEncounter":' + G1BoolStr(G1StubNoEncounter) + ',"speed":' + IntToStr(G1StubSpeed) +
            ',"mapId":96,"mapName":"' + MapName + '","playerX":1,"playerY":0,"modified":' + IntToStr(M) +
            ',"modifiedCount":' + IntToStr(M) + ',"cheatModule":true}';
end;

function G1RequestMacValid(const Req: TReq): Boolean;
var
  Canon: TBytes;
  GotHex, Given, Sid: AnsiString;
  I, Diff: Integer;
begin
  Result := False;
  if Length(Req.Mac) <> 64 then Exit;
  Sid := G1SidStr;
  Canon := G1CanonicalRequest(Sid, Req.Nonce, Req.Op, Req.Payload, Req.Ts, Req.Seq);
  if not G1HmacSha256Hex(G1Key[0], 32, Canon[0], Length(Canon), GotHex) then Exit;
  Given := LowerCase(Req.Mac);
  Diff := 0;
  for I := 1 to 64 do Diff := Diff or (Ord(GotHex[I]) xor Ord(Given[I]));
  Result := Diff = 0;
end;

function G1NonceSeen(const Nonce: AnsiString): Boolean;
var
  I, J: Integer;
  Same: Boolean;
begin
  Result := False;
  for I := 0 to G1NonceCount - 1 do
  begin
    if G1SeenNonceLens[I] <> Length(Nonce) then Continue;
    Same := True;
    for J := 1 to Length(Nonce) do
      if G1SeenNonces[I][J - 1] <> Nonce[J] then begin Same := False; Break; end;
    if Same then begin Result := True; Exit; end;
  end;
end;

procedure G1PruneNonces(Now: Int64);
var
  I, W: Integer;
begin
  W := 0;
  for I := 0 to G1NonceCount - 1 do
  begin
    if G1SeenExpiry[I] >= Now then
    begin
      if W <> I then
      begin
        Move(G1SeenNonces[I][0], G1SeenNonces[W][0], SizeOf(G1SeenNonces[I]));
        G1SeenNonceLens[W] := G1SeenNonceLens[I];
        G1SeenExpiry[W] := G1SeenExpiry[I];
      end;
      Inc(W);
    end;
  end;
  G1NonceCount := W;
end;

procedure G1RememberNonce(const Nonce: AnsiString; Expiry: Int64);
begin
  if (Length(Nonce) <= 64) and (G1NonceCount < G1_NONCE_CACHE_SIZE) then
  begin
    G1SeenNonceLens[G1NonceCount] := Length(Nonce);
    FillChar(G1SeenNonces[G1NonceCount][0], SizeOf(G1SeenNonces[G1NonceCount]), 0);
    if Length(Nonce) > 0 then Move(Nonce[1], G1SeenNonces[G1NonceCount][0], Length(Nonce));
    G1SeenExpiry[G1NonceCount] := Expiry;
    Inc(G1NonceCount);
  end;
end;

function G1ParseCommandPayload(const Payload: AnsiString; out Name, Args: AnsiString): Boolean;
var
  P: Integer;
  Key: AnsiString;
  SeenName, SeenArgs: Boolean;
begin
  Result := False;
  Name := '';
  Args := '';
  P := 1;
  SeenName := False;
  SeenArgs := False;
  G1SkipWS(Payload, P);
  if (P > Length(Payload)) or (Payload[P] <> '{') then Exit;
  Inc(P);
  G1SkipWS(Payload, P);
  if (P > Length(Payload)) or (Payload[P] = '}') then Exit;
  while True do
  begin
    G1SkipWS(Payload, P);
    if not G1DecodeString(Payload, P, Key) then Exit;
    G1SkipWS(Payload, P);
    if (P > Length(Payload)) or (Payload[P] <> ':') then Exit;
    Inc(P);
    G1SkipWS(Payload, P);
    if Key = 'name' then
    begin
      if SeenName then Exit;
      if not G1DecodeString(Payload, P, Name) then Exit;
      SeenName := True;
    end
    else if Key = 'args' then
    begin
      if SeenArgs then Exit;
      if not G1DecodeString(Payload, P, Args) then Exit;
      SeenArgs := True;
    end
    else
      Exit;
    G1SkipWS(Payload, P);
    if P > Length(Payload) then Exit;
    if Payload[P] = ',' then begin Inc(P); Continue; end;
    if Payload[P] = '}' then begin Inc(P); Break; end;
    Exit;
  end;
  G1SkipWS(Payload, P);
  if P <= Length(Payload) then Exit;
  Result := SeenName and SeenArgs;
end;

function G1ExecuteStubCommand(const Name, Args: AnsiString; out Code, Payload: AnsiString): Boolean;
begin
  Result := False;
  Code := 'forbidden';
  Payload := '';
  if Name = 'gold_add_10000' then
  begin
    if Args <> '' then Exit;
    Inc(G1StubGold, 10000);
    Code := 'ok'; Payload := 'ok'; Result := True;
  end
  else if Name = 'toggle_god' then
  begin
    if Args <> '' then Exit;
    G1StubGod := not G1StubGod;
    Code := 'ok'; Payload := 'ok'; Result := True;
  end
  else if Name = 'toggle_wall' then
  begin
    if Args <> '' then Exit;
    G1StubWall := not G1StubWall;
    Code := 'ok'; Payload := 'ok'; Result := True;
  end
  else if Name = 'toggle_no_encounter' then
  begin
    if Args <> '' then Exit;
    G1StubNoEncounter := not G1StubNoEncounter;
    Code := 'ok'; Payload := 'ok'; Result := True;
  end
  else if Name = 'restore_all' then
  begin
    if Args <> '' then Exit;
    G1StubGod := False; G1StubWall := False; G1StubNoEncounter := False; G1StubSpeed := 1;
    Code := 'ok'; Payload := 'ok'; Result := True;
  end
  else if Name = 'speed_set' then
  begin
    if (Args <> '2') and (Args <> '4') then Exit;
    G1StubSpeed := StrToInt(Args);
    Code := 'ok'; Payload := 'ok'; Result := True;
  end
  else if Name = 'state_read' then
  begin
    if Args <> '' then Exit;
    Code := 'ok'; Payload := G1StubStateJson; Result := True;
  end;
end;

function G1EscapeRubyPath(const P: AnsiString): AnsiString;
var
  I: Integer;
  C: AnsiChar;
begin
  Result := '';
  for I := 1 to Length(P) do
  begin
    C := P[I];
    if (C = '\') or (C = '''') then Result := Result + '\' + C
    else Result := Result + C;
  end;
end;

function G1BuildStateRuby(const Path: AnsiString): AnsiString;
var
  SL: TStringList;
  P: AnsiString;
begin
  P := G1EscapeRubyPath(Path);
  SL := TStringList.Create;
  try
    SL.Add('# encoding: UTF-8');
    SL.Add('#G1STATEPATH:' + Path);
    SL.Add('begin');
    SL.Add('  _g = (($game_party.gold rescue 0) || 0).to_i');
    SL.Add('  _gd = (defined?(::GTBoxCheats) && ::GTBoxCheats.respond_to?(:god?) ? (::GTBoxCheats.god? ? true : false) : false)');
    SL.Add('  _w = (defined?(::GTBoxCheats) && ::GTBoxCheats.respond_to?(:noclip?) ? (::GTBoxCheats.noclip? ? true : false) : false)');
    SL.Add('  _ne = (defined?(::GTBoxCheats) && ::GTBoxCheats.respond_to?(:no_encounter?) ? (::GTBoxCheats.no_encounter? ? true : false) : false)');
    SL.Add('  _sp = (defined?(::GTBoxCheats) && ::GTBoxCheats.respond_to?(:speed) ? (::GTBoxCheats.speed || 1).to_i : 1)');
    SL.Add('  _cm = (defined?(::GTBoxCheats) ? true : false)');
    SL.Add('  _map = (defined?($game_map) ? $game_map : nil)');
    SL.Add('  _mid = (_map ? _map.map_id.to_i : 0)');
    SL.Add('  _ingame = (_map && _mid > 0 ? true : false)');
    SL.Add('  _mname = ""');
    SL.Add('  begin');
    SL.Add('    if _map && defined?($data_mapinfos) && $data_mapinfos && $data_mapinfos[_map.map_id]');
    SL.Add('      _mname = $data_mapinfos[_map.map_id].name.to_s');
    SL.Add('    end');
    SL.Add('  rescue Exception');
    SL.Add('    _mname = ""');
    SL.Add('  end');
    SL.Add('  _px = (defined?($game_player) && $game_player ? $game_player.x.to_i : -1)');
    SL.Add('  _py = (defined?($game_player) && $game_player ? $game_player.y.to_i : -1)');
    SL.Add('  _mod = (_gd ? 1 : 0) + (_w ? 1 : 0) + (_ne ? 1 : 0) + (_sp > 1 ? 1 : 0)');
    SL.Add('  _json = %Q<{"schema":"gtbox.rgss.state.v1","ok":true,"inGame":#{_ingame},"gold":#{_g},"god":#{_gd},"wall":#{_w},"noEncounter":#{_ne},"speed":#{_sp},"mapId":#{_mid},"mapName":#{_mname.inspect},"playerX":#{_px},"playerY":#{_py},"modified":#{_mod},"modifiedCount":#{_mod},"cheatModule":#{_cm}}>');
    SL.Add('  File.open(''__PATH__'',''wb''){|f| f.write(_json)}');
    SL.Add('rescue Exception => e');
    SL.Add('  begin');
    SL.Add('    _err = %Q<{"schema":"gtbox.rgss.state.v1","ok":false,"error":#{(e.class.to_s + '': '' + e.message.to_s).inspect}}>');
    SL.Add('    File.open(''__PATH__'',''wb''){|f| f.write(_err)}');
    SL.Add('  rescue Exception');
    SL.Add('  end');
    SL.Add('end');
    Result := StringReplace(SL.Text, '__PATH__', P, [rfReplaceAll]);
  finally
    SL.Free;
  end;
end;

{ 固定作弊初始化脚本（VX Ace；内嵌自 RgssCheats.RubyTemplate 的 GTBoxCheats 模块+god/noclip/no_encounter/speed 钩子，
  默认全关；已存在 GTBoxCheats 时只复位标志）。由 G1InitV2 握手成功后探针内部执行，不接受调用方 Ruby。 }
{ 固定作弊初始化脚本（VX Ace；内嵌自 RgssCheats.RubyTemplate 的 GTBoxCheats 模块+god/noclip/no_encounter/speed 钩子，
  默认全关；已存在 GTBoxCheats 时只复位标志）。由 G1InitV2 握手成功后探针内部执行，不接受调用方 Ruby。
  Round413：内嵌脚本仅 ASCII（去掉中文注释），避免 FPC 源字符串转码导致 Ruby encoding 错误。 }
{ 固定作弊初始化脚本（VX Ace；内嵌自 RgssCheats.RubyTemplate 的 GTBoxCheats 模块+god/noclip/no_encounter/speed 钩子，
  默认全关；已存在 GTBoxCheats 时只复位标志）。由 G1InitV2 握手成功后探针内部执行，不接受调用方 Ruby。
  Round413：内嵌脚本仅 ASCII，且 class/module 显式根命名空间（::）以适配 RGSSEval 的当前 Scene 词法作用域。 }
function G1CheatScript: AnsiString;
begin
  Result := '';
  Result := Result + '# encoding: UTF-8' + #10;
  Result := Result + 'if defined?(GTBoxCheats) && ::GTBoxCheats.const_defined?(:VERSION)' + #10;
  Result := Result + '  ::GTBoxCheats.god = false' + #10;
  Result := Result + '  ::GTBoxCheats.noclip = false' + #10;
  Result := Result + '  ::GTBoxCheats.no_encounter = false' + #10;
  Result := Result + '  ::GTBoxCheats.speed = 1' + #10;
  Result := Result + 'else' + #10;
  Result := Result + '#==============================================================================' + #10;
  Result := Result + '#==============================================================================' + #10;
  Result := Result + 'module ::GTBoxCheats' + #10;
  Result := Result + '  VERSION = "1.3.0"' + #10;
  Result := Result + '  @god = false' + #10;
  Result := Result + '  @noclip = false' + #10;
  Result := Result + '  @no_encounter = false' + #10;
  Result := Result + '  @speed = 1' + #10;
  Result := Result + '' + #10;
  Result := Result + '  class << self' + #10;
  Result := Result + '    attr_accessor :god, :noclip, :no_encounter, :speed' + #10;
  Result := Result + '  end' + #10;
  Result := Result + '' + #10;
  Result := Result + '  def self.god?; @god; end' + #10;
  Result := Result + '  def self.noclip?; @noclip; end' + #10;
  Result := Result + '  def self.no_encounter?; @no_encounter; end' + #10;
  Result := Result + 'end' + #10;
  Result := Result + '' + #10;
  Result := Result + 'class ::Game_Battler' + #10;
  Result := Result + '  alias gtbox_execute_damage execute_damage' + #10;
  Result := Result + '  def execute_damage(user)' + #10;
  Result := Result + '    return if ::GTBoxCheats.god? && self.is_a?(::Game_Actor)' + #10;
  Result := Result + '    gtbox_execute_damage(user)' + #10;
  Result := Result + '  end' + #10;
  Result := Result + 'end' + #10;
  Result := Result + '' + #10;
  Result := Result + 'class ::Game_Player' + #10;
  Result := Result + '  alias gtbox_passable? passable?' + #10;
  Result := Result + '  def passable?(x, y, d)' + #10;
  Result := Result + '    if ::GTBoxCheats.noclip? && !$game_map.interpreter.running?' + #10;
  Result := Result + '      return true' + #10;
  Result := Result + '    end' + #10;
  Result := Result + '    gtbox_passable?(x, y, d)' + #10;
  Result := Result + '  end' + #10;
  Result := Result + '' + #10;
  Result := Result + '  alias gtbox_update_encounter update_encounter' + #10;
  Result := Result + '  def update_encounter' + #10;
  Result := Result + '    return if ::GTBoxCheats.no_encounter?' + #10;
  Result := Result + '    gtbox_update_encounter' + #10;
  Result := Result + '  end' + #10;
  Result := Result + 'end' + #10;
  Result := Result + '' + #10;
  Result := Result + 'class ::Game_CharacterBase' + #10;
  Result := Result + '  alias gtbox_real_move_speed real_move_speed' + #10;
  Result := Result + '  def real_move_speed' + #10;
  Result := Result + '    s = gtbox_real_move_speed' + #10;
  Result := Result + '    m = ::GTBoxCheats.speed.to_i' + #10;
  Result := Result + '    m > 1 ? s * m : s' + #10;
  Result := Result + '  end' + #10;
  Result := Result + 'end' + #10;
  Result := Result + 'end' + #10;
end;
function G1BuildFixedRuby(const Name, Args: AnsiString; out Ruby: AnsiString): Boolean;
begin
  Result := True;
  if Name = 'gold_add_10000' then
  begin
    if Args <> '' then begin Result := False; Exit; end;
    Ruby := '$game_party.gain_gold(10000)';
  end
  else if Name = 'toggle_god' then
  begin
    if Args <> '' then begin Result := False; Exit; end;
    Ruby := '::GTBoxCheats.god = !::GTBoxCheats.god?';
  end
  else if Name = 'toggle_wall' then
  begin
    if Args <> '' then begin Result := False; Exit; end;
    Ruby := '::GTBoxCheats.noclip = !::GTBoxCheats.noclip?';
  end
  else if Name = 'toggle_no_encounter' then
  begin
    if Args <> '' then begin Result := False; Exit; end;
    Ruby := '::GTBoxCheats.no_encounter = !::GTBoxCheats.no_encounter?';
  end
  else if Name = 'restore_all' then
  begin
    if Args <> '' then begin Result := False; Exit; end;
    Ruby := '::GTBoxCheats.god = false; ::GTBoxCheats.noclip = false; ::GTBoxCheats.no_encounter = false; ::GTBoxCheats.speed = 1';
  end
  else if Name = 'speed_set' then
  begin
    if (Args <> '2') and (Args <> '4') then begin Result := False; Exit; end;
    Ruby := '::GTBoxCheats.speed = ' + Args;
  end
  else
  begin
    Result := False;
    Exit;
  end;
end;

function G1StateFileExistsW(const Path: PWideChar): Boolean;
begin
  Result := (GetFileAttributesW(Path) <> $FFFFFFFF);
end;

function G1ReadStateFileW(const Path: PWideChar): AnsiString;
var
  H: THandle;
  N: DWORD;
  Buf: array[0..4095] of AnsiChar;
begin
  Result := '';
  H := WinCreateFileW(Path, G1_GENERIC_READ, G1_FILE_SHARE_ALL, nil, G1_OPEN_EXISTING, 0, 0);
  if H = THandle(-1) then Exit;
  try
    N := 0;
    if not WinReadFile(H, @Buf[0], SizeOf(Buf), N, nil) then Exit;
    if (N = 0) or (N > SizeOf(Buf)) then Exit;
    SetLength(Result, N);
    Move(Buf[0], Result[1], N);
  finally
    WinCloseHandle(H);
  end;
end;

function G1ExecuteRealCommand(const Name, Args: AnsiString; out Code, Payload: AnsiString): Boolean;
var
  Ruby, StateJson, StatePath: AnsiString;
  Rc: LongInt;
  I: Integer;
  HMod: HMODULE;
begin
  Result := False;
  Code := 'forbidden';
  Payload := '';
  if Name = 'state_read' then
  begin
    if Args <> '' then Exit;
    if G1StatePathWLen = 0 then begin Code := 'unavailable'; Exit; end;
    HMod := FindRgssModule;
    if HMod = 0 then begin Code := 'unavailable'; Exit; end;
    @Fn := GetProcAddress(HMod, 'RGSSEval');
    if @Fn = nil then begin Code := 'internal'; Exit; end;
    SetLength(StatePath, G1StatePathUtf8Len);
    Move(G1StatePathUtf8[0], StatePath[1], G1StatePathUtf8Len);
    if G1StateFileExistsW(@G1StatePathW[0]) and (DeleteFileW(@G1StatePathW[0]) = False) then begin Code := 'unavailable'; Exit; end;
    Ruby := G1BuildStateRuby(StatePath);
    case G1QueueEval(Ruby, Rc) of
      qoDone:
        begin
          if Rc <> 0 then begin Code := 'internal'; Exit; end;
        end;
      qoBusy: begin Code := 'busy'; Exit; end;
      qoTimeoutNotStarted: begin Code := 'timeout_not_started'; Exit; end;
      qoUnknown: begin Code := 'unknown'; Exit; end;
    else
      begin Code := 'internal'; Exit; end;
    end;
    for I := 1 to 20 do
    begin
      StateJson := G1ReadStateFileW(@G1StatePathW[0]);
      if StateJson <> '' then
      begin
        Code := 'ok'; Payload := StateJson; Result := True; Exit;
      end;
      WinSleep(50);
    end;
    Code := 'internal';
    Exit;
  end;
  if not G1BuildFixedRuby(Name, Args, Ruby) then Exit;
  HMod := FindRgssModule;
  if HMod = 0 then begin Code := 'unavailable'; Exit; end;
  @Fn := GetProcAddress(HMod, 'RGSSEval');
  if @Fn = nil then begin Code := 'internal'; Exit; end;
  case G1QueueEval(Ruby, Rc) of
    qoDone:
      begin
        if Rc = 0 then begin Code := 'ok'; Payload := 'ok'; Result := True; end
        else begin Code := 'internal'; Payload := ''; end;
      end;
    qoBusy: begin Code := 'busy'; Exit; end;
    qoTimeoutNotStarted: begin Code := 'timeout_not_started'; Exit; end;
    qoUnknown: begin Code := 'unknown'; Exit; end;
  else
    begin Code := 'internal'; Exit; end;
  end;
end;

procedure G1ResetState;
begin
  FillChar(G1Key, SizeOf(G1Key), 0);
  FillChar(G1SidHex, SizeOf(G1SidHex), 0);
  G1SidLen := 0;
  G1PipePathLen := 0;
  FillChar(G1PipePathW, SizeOf(G1PipePathW), 0);
  G1HandshakeOk := False;
  G1ThreadResult := 0;
  G1Active := False;
  FillChar(G1StatePathW, SizeOf(G1StatePathW), 0);
  G1StatePathWLen := 0;
  FillChar(G1StatePathUtf8, SizeOf(G1StatePathUtf8), 0);
  G1StatePathUtf8Len := 0;
  G1QueueReset;
end;

procedure G1JoinAndRelease;
begin
  if G1Thread <> 0 then
  begin
    if WinWaitForSingleObject(G1Thread, G1_STOP_WAIT_MS) <> G1_WAIT_OBJECT_0 then Exit;
    WinCloseHandle(G1Thread);
    G1Thread := 0;
  end;
  if G1StopEvent <> 0 then begin WinCloseHandle(G1StopEvent); G1StopEvent := 0; end;
  if G1HandshakeEvent <> 0 then begin WinCloseHandle(G1HandshakeEvent); G1HandshakeEvent := 0; end;
  G1ResetState;
end;

function G1ThreadProc(lpParameter: Pointer): DWORD; stdcall;
var
  Pipe, ReadEv, WriteEv: THandle;
  I: Integer;
  Req: TReq;
  Raw, CmdName, CmdArgs, CmdCode, CmdPayload: AnsiString;
  Now: Int64;
begin
  Result := 0;
  Pipe := THandle(-1);
  ReadEv := 0;
  WriteEv := 0;
  G1ThreadResult := 0;
  G1HandshakeOk := False;
  FillChar(G1SeenNonces, SizeOf(G1SeenNonces), 0);
  for I := 0 to G1_NONCE_CACHE_SIZE - 1 do
  begin
    G1SeenNonceLens[I] := 0;
    G1SeenExpiry[I] := 0;
  end;
  G1NonceCount := 0;
  G1NoncePos := 0;
  G1LastSeq := 0;
  G1StubGold := 0;
  G1StubGod := False;
  G1StubWall := False;
  G1StubNoEncounter := False;
  G1StubSpeed := 1;
  try
    for I := 1 to 200 do
    begin
      if WinWaitForSingleObject(G1StopEvent, 0) = G1_WAIT_OBJECT_0 then Break;
      Pipe := WinCreateFileW(@G1PipePathW[0], G1_GENERIC_READ_WRITE, 0, nil, G1_OPEN_EXISTING, G1_FILE_FLAG_OVERLAPPED, 0);
      if Pipe <> THandle(-1) then Break;
      WinSleep(25);
    end;
    if Pipe = THandle(-1) then
      G1ThreadResult := G1_ERR_CONNECT
    else
    begin
      ReadEv := WinCreateEventA(nil, True, False, nil);
      WriteEv := WinCreateEventA(nil, True, False, nil);
      if (ReadEv = 0) or (WriteEv = 0) then
        G1ThreadResult := G1_ERR_THREAD
      else
      begin
        G1ThreadResult := 0;
        G1HandshakeOk := True; // 已连接宿主请求服务端；后续请求由宿主先发
        if G1HandshakeEvent <> 0 then WinSetEvent(G1HandshakeEvent);
        while WinWaitForSingleObject(G1StopEvent, 0) <> G1_WAIT_OBJECT_0 do
        begin
          if not G1ReadRequestFrame(Pipe, ReadEv, Raw) then Break;
          if not G1ParseRequestJson(Raw, Req) then Break;
          if (Length(Req.Nonce) > 64) or (Length(Req.Sid) > 64) or (Length(Req.Op) > 32) or (Length(Req.Mac) > 64) then Break;
          if (Req.Version <> 1) or (not G1SidEquals(Req.Sid)) or (not G1RequestMacValid(Req)) then
          begin
            if not G1SendSignedResponse(Pipe, WriteEv, Req, False, 'unauthorized', '') then Break;
            Continue;
          end;
          Now := G1NowUnixMs;
          if (Req.Ts < Now - 30000) or (Req.Ts > Now + 30000) then
          begin
            if not G1SendSignedResponse(Pipe, WriteEv, Req, False, 'expired', '') then Break;
            Continue;
          end;
          G1PruneNonces(Now);
          if G1NonceSeen(Req.Nonce) or (Req.Seq <= G1LastSeq) then
          begin
            if not G1SendSignedResponse(Pipe, WriteEv, Req, False, 'replay', '') then Break;
            Continue;
          end;
          if G1NonceCount >= G1_NONCE_CACHE_SIZE then
          begin
            if not G1SendSignedResponse(Pipe, WriteEv, Req, False, 'quota', '') then Break;
            Continue;
          end;
          G1RememberNonce(Req.Nonce, Req.Ts + 30000);
          G1LastSeq := Req.Seq;
          if Req.Op = 'ping' then
          begin
            if not G1SendSignedResponse(Pipe, WriteEv, Req, True, 'ok', 'pong') then Break;
          end
          else if Req.Op = 'capabilities' then
          begin
            if not G1SendSignedResponse(Pipe, WriteEv, Req, True, 'ok', G1_STUB_CAPS_JSON) then Break;
          end
          else if Req.Op = 'command' then
          begin
            if not G1ParseCommandPayload(Req.Payload, CmdName, CmdArgs) then
            begin
              if not G1SendSignedResponse(Pipe, WriteEv, Req, False, 'malformed_payload', '') then Break;
            end
            else if not G1ExecuteRealCommand(CmdName, CmdArgs, CmdCode, CmdPayload) then
            begin
              if not G1SendSignedResponse(Pipe, WriteEv, Req, False, CmdCode, '') then Break;
            end
            else
            begin
              if not G1SendSignedResponse(Pipe, WriteEv, Req, True, 'ok', CmdPayload) then Break;
            end;
          end
          else
          begin
            if not G1SendSignedResponse(Pipe, WriteEv, Req, False, 'unsupported_operation', '') then Break;
          end;
        end;
      end;
    end;
  except
    if G1ThreadResult = 0 then G1ThreadResult := G1_ERR_PROTOCOL;
  end;
  if not G1HandshakeOk then
  begin
    if G1ThreadResult = 0 then G1ThreadResult := G1_ERR_PROTOCOL;
    if G1HandshakeEvent <> 0 then WinSetEvent(G1HandshakeEvent);
  end;
  G1QueueDrainBeforeExit;
  if Pipe <> THandle(-1) then WinCloseHandle(Pipe);
  if ReadEv <> 0 then WinCloseHandle(ReadEv);
  if WriteEv <> 0 then WinCloseHandle(WriteEv);
end;

function GTBoxRgssG1InitImpl(CfgPtr: Pointer): LongInt; stdcall;
var
  Cfg: PG1Config;
  I: Integer;
  Prefix: AnsiString;
  CheatScript: AnsiString;
  HMod: HMODULE;
  Tid: DWORD;
  WaitRes: DWORD;
  RC: LongInt;
begin
  Result := G1_ERR_CFG;
  if AuthDisabled then begin Result := -2019; Exit; end;
  if G1Active then begin Result := G1_ERR_ACTIVE; Exit; end;
  if AuthReady then begin Result := G1_ERR_MODE; Exit; end;
  if CfgPtr = nil then begin Result := G1_ERR_CFG; Exit; end;
  Cfg := PG1Config(CfgPtr);
  if (Cfg^.Magic <> G1_CFG_MAGIC) or (Cfg^.Version <> G1_CFG_VERSION) or (Cfg^.Flags <> 0) then begin Result := G1_ERR_CFG; Exit; end;
  if (Cfg^.PipeNameLen < 1) or (Cfg^.PipeNameLen > 255) then begin Result := G1_ERR_CFG; Exit; end;
  for I := 0 to Integer(Cfg^.PipeNameLen) - 1 do
  begin
    if (Ord(Cfg^.PipeName[I]) < $21) or (Ord(Cfg^.PipeName[I]) > $7E) then begin Result := G1_ERR_CFG; Exit; end;
  end;

  G1ModeUsed := True;
  G1Active := True;
  G1HandshakeOk := False;
  G1ThreadResult := 0;
  Move(Cfg^.Key[0], G1Key[0], 32);
  G1SidLen := 32;
  for I := 0 to 15 do
  begin
    G1SidHex[I * 2] := HEXCHARS[(Cfg^.Sid[I] shr 4) + 1];
    G1SidHex[I * 2 + 1] := HEXCHARS[(Cfg^.Sid[I] and $0F) + 1];
  end;
  Prefix := '\\.\pipe\';
  for I := 1 to Length(Prefix) do G1PipePathW[I - 1] := WideChar(Ord(Prefix[I]));
  for I := 0 to Integer(Cfg^.PipeNameLen) - 1 do G1PipePathW[Length(Prefix) + I] := Cfg^.PipeName[I];
  G1PipePathW[Length(Prefix) + Integer(Cfg^.PipeNameLen)] := #0;
  G1PipePathLen := Length(Prefix) + Integer(Cfg^.PipeNameLen);

  G1StopEvent := WinCreateEventA(nil, True, False, nil);
  G1HandshakeEvent := WinCreateEventA(nil, True, False, nil);
  if (G1StopEvent = 0) or (G1HandshakeEvent = 0) then
  begin
    G1JoinAndRelease;
    Result := G1_ERR_THREAD;
    Exit;
  end;
  IsMultiThread := True;
  Tid := 0;
  G1Thread := WinCreateThread(nil, 0, @G1ThreadProc, nil, 0, Tid);
  if G1Thread = 0 then
  begin
    G1JoinAndRelease;
    Result := G1_ERR_THREAD;
    Exit;
  end;

  WaitRes := WinWaitForSingleObject(G1HandshakeEvent, G1_INIT_WAIT_MS);
  if WaitRes <> G1_WAIT_OBJECT_0 then
  begin
    if G1StopEvent <> 0 then WinSetEvent(G1StopEvent);
    if WinWaitForSingleObject(G1Thread, G1_STOP_WAIT_MS) = G1_WAIT_OBJECT_0 then
    begin
      G1JoinAndRelease;
      Result := G1_ERR_CONNECT;
    end
    else
      Result := G1_ERR_STOP_TIMEOUT;
    Exit;
  end;
  if not G1HandshakeOk then
  begin
    RC := G1ThreadResult;
    if WinWaitForSingleObject(G1Thread, G1_STOP_WAIT_MS) = G1_WAIT_OBJECT_0 then
    begin
      G1JoinAndRelease;
      if RC >= 0 then RC := G1_ERR_PROTOCOL;
      Result := RC;
    end
    else
      Result := G1_ERR_STOP_TIMEOUT;
    Exit;
  end;
  // M4-1：G1 会话建立后由探针内部执行固定 GTBoxCheats 初始化（不接受调用方 Ruby）。
  // -2110=确定未执行（可回退）/-2111=未观察到完成（未知，禁回退）/-2112=已执行但 Ruby 失败（禁回退）。
  // Round413：必须先初始化全局 @Fn（RGSSEval 指针）——否则 SubclassProc 调 nil → 访问异常(-97)。
  HMod := FindRgssModule;
  if (HMod = 0) or (GetProcAddress(HMod, 'RGSSEval') = nil) then
  begin
    if G1StopEvent <> 0 then WinSetEvent(G1StopEvent);
    if WinWaitForSingleObject(G1Thread, G1_STOP_WAIT_MS) = G1_WAIT_OBJECT_0 then
    begin
      G1JoinAndRelease;
      Result := G1_ERR_CHEAT;
    end
    else
      Result := G1_ERR_STOP_TIMEOUT;
    Exit;
  end;
  @Fn := GetProcAddress(HMod, 'RGSSEval');
  CheatScript := G1CheatScript; // 本地变量保证脚本缓冲生命周期覆盖调用
  RC := EvalOnMainThread(PAnsiChar(CheatScript));
  if RC <> 0 then
  begin
    if G1StopEvent <> 0 then WinSetEvent(G1StopEvent);
    if WinWaitForSingleObject(G1Thread, G1_STOP_WAIT_MS) = G1_WAIT_OBJECT_0 then
    begin
      G1JoinAndRelease;
      if RC = -1001 then Result := G1_ERR_CHEAT
      else if RC = -1003 then Result := G1_ERR_CHEAT_TIMEOUT
      else Result := G1_ERR_CHEAT_RUBY;
    end
    else
      Result := G1_ERR_STOP_TIMEOUT;
    Exit;
  end;
  Result := 0;
end;

function GTBoxRgssG1StopImpl(): LongInt; stdcall;
var
  WaitRes: DWORD;
begin
  if not G1Active then
  begin
    if G1Thread <> 0 then
    begin
      if G1StopEvent <> 0 then WinSetEvent(G1StopEvent);
      WaitRes := WinWaitForSingleObject(G1Thread, G1_STOP_WAIT_MS);
      if WaitRes <> G1_WAIT_OBJECT_0 then begin Result := G1_ERR_STOP_TIMEOUT; Exit; end;
      WinCloseHandle(G1Thread);
      G1Thread := 0;
    end;
    if G1StopEvent <> 0 then begin WinCloseHandle(G1StopEvent); G1StopEvent := 0; end;
    if G1HandshakeEvent <> 0 then begin WinCloseHandle(G1HandshakeEvent); G1HandshakeEvent := 0; end;
    G1ResetState;
    Result := 0;
    Exit;
  end;
  if G1StopEvent <> 0 then WinSetEvent(G1StopEvent);
  if G1Thread <> 0 then
  begin
    WaitRes := WinWaitForSingleObject(G1Thread, G1_STOP_WAIT_MS);
    if WaitRes <> G1_WAIT_OBJECT_0 then
    begin
      Result := G1_ERR_STOP_TIMEOUT;
      Exit;
    end;
    WinCloseHandle(G1Thread);
    G1Thread := 0;
  end;
  if G1StopEvent <> 0 then begin WinCloseHandle(G1StopEvent); G1StopEvent := 0; end;
  if G1HandshakeEvent <> 0 then begin WinCloseHandle(G1HandshakeEvent); G1HandshakeEvent := 0; end;
  G1ResetState;
  Result := 0;
end;

function GTBoxRgssG1InitV2Impl(CfgPtr: Pointer): LongInt; stdcall;
var
  Cfg: PG1ConfigV2;
  Tmp: TG1Config;
  I: Integer;
  Utf8Len: Integer;
begin
  Result := G1_ERR_CFG;
  // 任何全局写入前先做模式/活动检查：InitV2 失败不得破坏仍在运行的首会话状态路径。
  if AuthDisabled then begin Result := -2019; Exit; end;
  if G1Active then begin Result := G1_ERR_ACTIVE; Exit; end;
  if AuthReady then begin Result := G1_ERR_MODE; Exit; end;
  if G1Thread <> 0 then begin Result := G1_ERR_STOP_TIMEOUT; Exit; end;
  if CfgPtr = nil then Exit;
  Cfg := PG1ConfigV2(CfgPtr);
  if (Cfg^.Magic <> G1_CFG_MAGIC) or (Cfg^.Version <> 2) or (Cfg^.Flags <> 0) then Exit;
  if (Cfg^.PipeNameLen < 1) or (Cfg^.PipeNameLen > 255) then Exit;
  for I := 0 to Integer(Cfg^.PipeNameLen) - 1 do
    if (Ord(Cfg^.PipeName[I]) < $21) or (Ord(Cfg^.PipeName[I]) > $7E) then Exit;
  if (Cfg^.StatePathLen < 1) or (Cfg^.StatePathLen > 255) then Exit;
  for I := 0 to Integer(Cfg^.StatePathLen) - 1 do
    if Ord(Cfg^.StatePath[I]) < $20 then Exit;
  FillChar(Tmp, SizeOf(Tmp), 0);
  Tmp.Magic := G1_CFG_MAGIC;
  Tmp.Version := G1_CFG_VERSION;
  Tmp.PipeNameLen := Cfg^.PipeNameLen;
  for I := 0 to Integer(Cfg^.PipeNameLen) - 1 do Tmp.PipeName[I] := Cfg^.PipeName[I];
  Move(Cfg^.Sid[0], Tmp.Sid[0], 16);
  Move(Cfg^.Key[0], Tmp.Key[0], 32);
  Tmp.Flags := 0;
  FillChar(G1StatePathW, SizeOf(G1StatePathW), 0);
  FillChar(G1StatePathUtf8, SizeOf(G1StatePathUtf8), 0);
  G1StatePathWLen := 0;
  G1StatePathUtf8Len := 0;
  for I := 0 to Integer(Cfg^.StatePathLen) - 1 do G1StatePathW[I] := Cfg^.StatePath[I];
  G1StatePathW[Integer(Cfg^.StatePathLen)] := #0;
  G1StatePathWLen := Integer(Cfg^.StatePathLen);
  Utf8Len := WideCharToMultiByte(G1_CP_UTF8, 0, @Cfg^.StatePath[0], Integer(Cfg^.StatePathLen), @G1StatePathUtf8[0], SizeOf(G1StatePathUtf8) - 1, nil, nil);
  if Utf8Len <= 0 then begin G1StatePathWLen := 0; Exit; end;
  G1StatePathUtf8Len := Utf8Len;
  G1StatePathUtf8[Utf8Len] := #0;
  Result := GTBoxRgssG1InitImpl(@Tmp);
  if Result <> 0 then begin
    FillChar(G1StatePathW, SizeOf(G1StatePathW), 0);
    G1StatePathWLen := 0;
    FillChar(G1StatePathUtf8, SizeOf(G1StatePathUtf8), 0);
    G1StatePathUtf8Len := 0;
  end;
end;

function GTBoxRgssAuthInitImpl(Key: PAnsiChar): LongInt; stdcall;
begin
  if AuthDisabled then begin Result := -2019; Exit; end;
  if G1Active then begin Result := G1_ERR_AUTH_ACTIVE; Exit; end;
  if G1ModeUsed then begin Result := -2019; Exit; end; // G1 使用后禁止切回 Auth 模式
  if AuthReady then begin Result := -2010; Exit; end;
  if Key = nil then begin Result := -2015; Exit; end;
  Move(Key^, AuthKey[0], AUTH_KEY_LEN);
  AuthReady := True;
  AuthEvalCount := 0;
  Result := 0;
end;

{ 认证执行：校验 HMAC-SHA256(key, scriptBytes) 后再在游戏主线程 RGSSEval。
  拒绝码：-2011 未认证；-2012 MAC 不匹配；-2013 旧入口已禁用；-2014 HMAC 内部错误；
          -2016/-2017 请求非法；-2018 脚本过长。 }
function GTBoxRgssRunAuthImpl(ReqPtr: Pointer): LongInt; stdcall;
var
  Req: PAuthRequest;
  Script, Mac: PAnsiChar;
  Hex: THmacHex;
  N, I, Diff: Integer;
  HMod: HMODULE;
begin
  if AuthDisabled then begin Result := -2019; Exit; end;
  if G1Active then begin Result := -2013; Exit; end;
  if G1ModeUsed then begin Result := -2013; Exit; end;
  if not AuthReady then begin Result := -2011; Exit; end;
  if ReqPtr = nil then begin Result := -2016; Exit; end;
  Req := PAuthRequest(ReqPtr);
  if Req^.Magic <> AUTH_MAGIC then begin Result := -2016; Exit; end;
  if (Req^.Script = nil) or (Req^.Mac = nil) or (Req^.MacLen <> 64) then begin Result := -2017; Exit; end;
  Script := PAnsiChar(Req^.Script);
  Mac := PAnsiChar(Req^.Mac);
  N := lstrlenA(Script);
  if N > 32767 then begin Result := -2018; Exit; end;
  if not ComputeHmacHex(Script, N, Hex) then begin Result := -2014; Exit; end;
  Diff := 0;
  for I := 0 to 63 do Diff := Diff or (Ord(Hex[I]) xor Ord(Mac[I]));
  if Diff <> 0 then begin Result := -2012; Exit; end;
  HMod := FindRgssModule;
  if HMod = 0 then begin Result := -1004; Exit; end;
  @Fn := GetProcAddress(HMod, 'RGSSEval');
  if @Fn = nil then begin Result := -1005; Exit; end;
  Inc(AuthEvalCount);
  Result := EvalOnMainThread(Script);
end;

function GTBoxRgssRunImpl(Script: PAnsiChar): LongInt; stdcall;
var
  HMod: HMODULE;
begin
  { 认证会话建立后（含 G1Active），旧的无认证入口一律拒绝（防止绕过统一认证）。 }
  if AuthDisabled or AuthReady or G1Active or G1ModeUsed then begin Result := -2013; Exit; end;
  HMod := FindRgssModule;
  if HMod = 0 then begin Result := -1004; Exit; end;
  @Fn := GetProcAddress(HMod, 'RGSSEval');
  if @Fn = nil then begin Result := -1005; Exit; end;
  Result := EvalOnMainThread(Script);
end;

{ 软禁用：不卸载 DLL；必须先确认 G1 线程已停止，失败时保持状态并返回错误（不清零正在使用的 key/缓冲）。 }
function GTBoxRgssDisableImpl(): LongInt; stdcall;
var
  StopRc: LongInt;
begin
  if G1Active then
  begin
    StopRc := GTBoxRgssG1StopImpl();
    if StopRc <> 0 then
    begin
      Result := StopRc;
      Exit;
    end;
  end;
  AuthDisabled := True;
  AuthReady := False;
  FillChar(AuthKey, SizeOf(AuthKey), 0);
  FillChar(HmacInner, SizeOf(HmacInner), 0);
  FillChar(HmacOuter, SizeOf(HmacOuter), 0);
  FillChar(G1Key, SizeOf(G1Key), 0);
  FillChar(G1SidHex, SizeOf(G1SidHex), 0);
  G1SidLen := 0;
  FillChar(G1StatePathW, SizeOf(G1StatePathW), 0);
  G1StatePathWLen := 0;
  FillChar(G1StatePathUtf8, SizeOf(G1StatePathUtf8), 0);
  G1StatePathUtf8Len := 0;
  G1Active := False;
  AuthEvalCount := 0;
  Result := 0;
end;

function GTBoxRgssG1IsStub(): LongInt; stdcall;
begin
  Result := 0; // M3.4 实模式变体：调用真实 RGSSEval/状态文件（仍为实验 DLL，不替换产品资产）
end;

function GTBoxAgentProcessImpl(ReqPtr: Pointer): Integer; stdcall;
var
  HMod: HMODULE;
  Buf: array[0..32767] of AnsiChar;
  N: DWORD;
  R: LongInt;
begin
  Result := 0;
  try
    if AuthDisabled or AuthReady or G1Active or G1ModeUsed then
    begin
      if ReqPtr <> nil then PAgentRequest(ReqPtr)^.Result2 := 100009; // 认证/G1 会话已建立：旧文件脚本入口禁用
      Exit;
    end;
    if ReqPtr <> nil then
    begin
      PAgentRequest(ReqPtr)^.Result := AgentPingOk;
      PAgentRequest(ReqPtr)^.Result2 := 0;
    end;
    HMod := FindRgssModule;
    if HMod = 0 then
    begin
      if ReqPtr <> nil then PAgentRequest(ReqPtr)^.Result2 := 100001;
      Exit;
    end;
    @Fn := GetProcAddress(HMod, 'RGSSEval');
    if @Fn = nil then
    begin
      if ReqPtr <> nil then PAgentRequest(ReqPtr)^.Result2 := 100003;
      Exit;
    end;
    { 仅从进程环境读取脚本；不再读取任何硬编码磁盘路径。 }
    N := GetEnvironmentVariableA('GTBOX_RGSS_EVAL', @Buf, SizeOf(Buf));
    if N = 0 then
    begin
      if ReqPtr <> nil then PAgentRequest(ReqPtr)^.Result2 := 100005;
      Exit;
    end;
    Buf[N] := #0;
    R := EvalOnMainThread(@Buf[0]);
    if ReqPtr <> nil then
    begin
      PAgentRequest(ReqPtr)^.Result2 := 400000 + LongWord(R);
      PAgentRequest(ReqPtr)^.Expected := LongWord(R);
    end;
  except
    if ReqPtr <> nil then PAgentRequest(ReqPtr)^.Result2 := 999999;
  end;
end;

{ 等待生命周期锁最多 TimeoutMs；G1Init/G1InitV2 用它避免在旧入口长 Eval 占用锁时无限阻塞。 }
function G1EnterLifecycleTimeout(TimeoutMs: DWORD): Boolean;
var
  StartTick: QWord;
begin
  if WinTryEnterCriticalSection(G1LifecycleCs) then begin Result := True; Exit; end;
  StartTick := WinGetTickCount64();
  while (WinGetTickCount64() - StartTick) < TimeoutMs do
  begin
    WinSleep(10);
    if WinTryEnterCriticalSection(G1LifecycleCs) then begin Result := True; Exit; end;
  end;
  Result := False;
end;

{ 生命周期/认证入口统一互斥：同一时刻只允许一个 Init/Stop/Disable/AuthRun/Run/Agent 调用；
  递归临界区便于 InitV2→Init、Disable→Stop 在同一远程线程内调用。G1 线程/Eval 回调不取此锁。 }
function GTBoxRgssAuthInit(Key: PAnsiChar): LongInt; stdcall;
begin
  EnterCriticalSection(G1LifecycleCs);
  try Result := GTBoxRgssAuthInitImpl(Key); finally LeaveCriticalSection(G1LifecycleCs); end;
end;

function GTBoxRgssRunAuth(ReqPtr: Pointer): LongInt; stdcall;
begin
  EnterCriticalSection(G1LifecycleCs);
  try Result := GTBoxRgssRunAuthImpl(ReqPtr); finally LeaveCriticalSection(G1LifecycleCs); end;
end;

function GTBoxRgssG1Init(CfgPtr: Pointer): LongInt; stdcall;
begin
  if not G1EnterLifecycleTimeout(G1_LIFECYCLE_WAIT_MS) then begin Result := G1_ERR_LIFECYCLE_BUSY; Exit; end;
  try Result := GTBoxRgssG1InitImpl(CfgPtr); finally LeaveCriticalSection(G1LifecycleCs); end;
end;

function GTBoxRgssG1Stop(): LongInt; stdcall;
begin
  EnterCriticalSection(G1LifecycleCs);
  try Result := GTBoxRgssG1StopImpl(); finally LeaveCriticalSection(G1LifecycleCs); end;
end;

function GTBoxRgssG1InitV2(CfgPtr: Pointer): LongInt; stdcall;
begin
  if not G1EnterLifecycleTimeout(G1_LIFECYCLE_WAIT_MS) then begin Result := G1_ERR_LIFECYCLE_BUSY; Exit; end;
  try Result := GTBoxRgssG1InitV2Impl(CfgPtr); finally LeaveCriticalSection(G1LifecycleCs); end;
end;

function GTBoxRgssRun(Script: PAnsiChar): LongInt; stdcall;
begin
  EnterCriticalSection(G1LifecycleCs);
  try Result := GTBoxRgssRunImpl(Script); finally LeaveCriticalSection(G1LifecycleCs); end;
end;

function GTBoxRgssDisable(): LongInt; stdcall;
begin
  EnterCriticalSection(G1LifecycleCs);
  try Result := GTBoxRgssDisableImpl(); finally LeaveCriticalSection(G1LifecycleCs); end;
end;

function GTBoxAgentProcess(ReqPtr: Pointer): Integer; stdcall;
begin
  EnterCriticalSection(G1LifecycleCs);
  try Result := GTBoxAgentProcessImpl(ReqPtr); finally LeaveCriticalSection(G1LifecycleCs); end;
end;

exports
  GTBoxRgssAuthInit,
  GTBoxRgssRunAuth,
  GTBoxRgssDisable,
  GTBoxRgssRun,
  GTBoxAgentProcess,
  GTBoxRgssG1Init,
  GTBoxRgssG1Stop,
  GTBoxRgssG1IsStub,
  GTBoxRgssG1InitV2;

begin
  IsMultiThread := True;
  InitializeCriticalSection(G1EvalCs);
  InitializeCriticalSection(G1LifecycleCs);
  InitializeCriticalSection(G1QueueCs);
  G1QEvent := WinCreateEventA(nil, True, False, nil);
end.
