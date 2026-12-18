library GTBoxRgssProbe32;

{ RGSS VX Ace 注入桥（隔离原型，随后由 GTBox 原生宿主嵌入加载）。
  导出：
    GTBoxRgssRun(Script: PAnsiChar): LongInt; stdcall;  // GTBox 产品注入器使用，单参数远程线程友好
    GTBoxAgentProcess(ReqPtr): Integer; stdcall;        // 旧 NativeAgentInjector 文件脚本兼容入口
  通过子类化 Game.exe 窗口 + SendMessageTimeout(WM_APP+77) 保证 RGSSEval 在游戏主线程执行。
  不写 Game.ini、不写 Scripts*.rvdata2、不修改游戏文件。 }

uses
  Windows;

const
  AgentPingOk = $47544258;
  WM_GTBOX_EVAL = $8000 + 77;
  SMTO_BLOCK = 1;
  SMTO_ABORTIFHUNG = 2;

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

var
  Fn: TRgssEval;
  ScriptBuf: array[0..32767] of AnsiChar;
  EvalResult: LongInt;
  EvalDone: Boolean;
  TargetPid: LongWord;
  FoundHwnd: HWND;
  OldProc: Pointer;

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
    EnumChildWindows(H, @FindProcChild, 0);
    if FoundHwnd <> 0 then Break;
    H := GetWindow(H, 2); // GW_HWNDNEXT
  end;
  Result := FoundHwnd;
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

function EvalOnMainThread(Script: PAnsiChar): LongInt; stdcall;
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

function GTBoxRgssRun(Script: PAnsiChar): LongInt; stdcall;
var
  HMod: HMODULE;
begin
  HMod := GetModuleHandleA('RGSS301.dll');
  if HMod = 0 then begin Result := -1004; Exit; end;
  @Fn := GetProcAddress(HMod, 'RGSSEval');
  if @Fn = nil then begin Result := -1005; Exit; end;
  Result := EvalOnMainThread(Script);
end;

function GTBoxAgentProcess(ReqPtr: Pointer): Integer; stdcall;
var
  HMod: HMODULE;
  Buf: array[0..32767] of AnsiChar;
  N, ReadN: DWORD;
  HFile: THandle;
  R: LongInt;
begin
  Result := 0;
  try
    if ReqPtr <> nil then
    begin
      PAgentRequest(ReqPtr)^.Result := AgentPingOk;
      PAgentRequest(ReqPtr)^.Result2 := 0;
    end;
    HMod := GetModuleHandleA('RGSS301.dll');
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
    N := 0;
    HFile := CreateFileA('E:\Downloads\DeepSeek\rgss_eval.txt', GENERIC_READ,
      FILE_SHARE_READ or FILE_SHARE_WRITE, nil, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, 0);
    if HFile <> INVALID_HANDLE_VALUE then
    begin
      ReadN := 0;
      if ReadFile(HFile, Buf, SizeOf(Buf) - 1, ReadN, nil) then N := ReadN;
      CloseHandle(HFile);
    end;
    if N = 0 then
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

exports
  GTBoxRgssRun,
  GTBoxAgentProcess;

begin
end.
