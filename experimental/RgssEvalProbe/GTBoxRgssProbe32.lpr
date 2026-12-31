library GTBoxRgssProbe32;

{ RGSS VX Ace 注入桥（隔离原型，随后由 GTBox 原生宿主嵌入加载）。
  导出：
    GTBoxRgssAuthInit(Key: PAnsiChar): LongInt; stdcall;  // 一次性建立 HMAC 会话（单参数远程线程友好；Key 指向 32 字节随机会话密钥）
    GTBoxRgssRunAuth(ReqPtr: Pointer): LongInt; stdcall;                  // 认证执行：校验 HMAC-SHA256(script) 后 RGSSEval
    GTBoxRgssRun(Script: PAnsiChar): LongInt; stdcall;  // 旧入口；AuthInit 成功后禁用（-2013）
    GTBoxRgssDisable(): LongInt; stdcall;               // 软禁用：清零会话密钥、拒绝后续 Init/RunAuth/Run（-2019/-2013）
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
  AUTH_MAGIC = $47545541; // 'AUTG' 小端（Host 写入 LongWord $47545541）
  AUTH_KEY_LEN = 32;
  PROV_RSA_AES = 24;
  CRYPT_VERIFYCONTEXT = $F0000000;
  CALG_SHA_256 = $0000800C;
  HP_HASHVAL = 2;
  HEXCHARS = '0123456789abcdef';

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
  THmacHex = array[0..63] of AnsiChar;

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
function GTBoxRgssAuthInit(Key: PAnsiChar): LongInt; stdcall;
begin
  if AuthDisabled then begin Result := -2019; Exit; end;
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
function GTBoxRgssRunAuth(ReqPtr: Pointer): LongInt; stdcall;
var
  Req: PAuthRequest;
  Script, Mac: PAnsiChar;
  Hex: THmacHex;
  N, I, Diff: Integer;
  HMod: HMODULE;
begin
  if AuthDisabled then begin Result := -2019; Exit; end;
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

function GTBoxRgssRun(Script: PAnsiChar): LongInt; stdcall;
var
  HMod: HMODULE;
begin
  { 认证会话建立后，旧的无认证入口一律拒绝（防止绕过 HMAC）。 }
  if AuthDisabled or AuthReady then begin Result := -2013; Exit; end;
  HMod := FindRgssModule;
  if HMod = 0 then begin Result := -1004; Exit; end;
  @Fn := GetProcAddress(HMod, 'RGSSEval');
  if @Fn = nil then begin Result := -1005; Exit; end;
  Result := EvalOnMainThread(Script);
end;

{ 软禁用：不卸载 DLL；清零会话密钥/中间缓冲并使后续入口一律拒绝。幂等。 }
function GTBoxRgssDisable(): LongInt; stdcall;
begin
  AuthDisabled := True;
  AuthReady := False;
  FillChar(AuthKey, SizeOf(AuthKey), 0);
  FillChar(HmacInner, SizeOf(HmacInner), 0);
  FillChar(HmacOuter, SizeOf(HmacOuter), 0);
  AuthEvalCount := 0;
  Result := 0;
end;

function GTBoxAgentProcess(ReqPtr: Pointer): Integer; stdcall;
var
  HMod: HMODULE;
  Buf: array[0..32767] of AnsiChar;
  N: DWORD;
  R: LongInt;
begin
  Result := 0;
  try
    if AuthDisabled or AuthReady then
    begin
      if ReqPtr <> nil then PAgentRequest(ReqPtr)^.Result2 := 100009; // 认证会话已建立：旧文件脚本入口禁用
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

exports
  GTBoxRgssAuthInit,
  GTBoxRgssRunAuth,
  GTBoxRgssDisable,
  GTBoxRgssRun,
  GTBoxAgentProcess;

begin
end.
