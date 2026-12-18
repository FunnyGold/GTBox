library GTBoxAgent32;

{ P2-5 B minimal in-process agent (32-bit, for NW.js/MV WOW64 renderer).
  Only one exported function: process one request from caller-provided buffer.
  No background threads, no hooks, no network, no file writes. }

uses
  Windows;

const
  AgentMagic = $47544241; { 'GTBA' }
  CmdPing = 0;
  CmdRead32 = 1;
  CmdTransactionSmi32 = 2;
  CmdHookPeekInstall = 3;
  CmdHookCount = 4;
  CmdHookUninstall = 5;
  CmdHookGetMessageInstall = 6;
  CmdHookGetMessageCount = 7;
  CmdHookGetMessageUninstall = 8;
  CmdHookGetTickCountInstall = 9;
  CmdHookGetTickCountCount = 10;
  CmdHookGetTickCountUninstall = 11;
  CmdHookQpcInstall = 12;
  CmdHookQpcCount = 13;
  CmdHookQpcUninstall = 14;
  CmdHookKeyStateInstall = 15;
  CmdHookKeyStateCount = 16;
  CmdHookKeyStateForce = 17;
  CmdHookKeyStateUninstall = 18;
  CmdHookQpcSetOffset = 19;
  CmdHookQpcStats = 20;
  CmdHookQpcProbe = 21;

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

type
  TPeekMessageW = function(var lpMsg: TMsg; hWnd: HWND; wMsgFilterMin, wMsgFilterMax, wRemoveMsg: UINT): BOOL; stdcall;

var
  HookSlot: PLongWord = nil;
  OriginalPeek: TPeekMessageW = nil;
  OriginalPeekAddr: LongWord = 0;
  HookCallCount: LongWord = 0;

function DetourPeekMessageW(var lpMsg: TMsg; hWnd: HWND; wMsgFilterMin, wMsgFilterMax, wRemoveMsg: UINT): BOOL; stdcall;
begin
  Inc(HookCallCount);
  if Assigned(OriginalPeek) then
    Result := OriginalPeek(lpMsg, hWnd, wMsgFilterMin, wMsgFilterMax, wRemoveMsg)
  else
    Result := False;
end;

type
  TGetMessageW = function(var lpMsg: TMsg; hWnd: HWND; wMsgFilterMin, wMsgFilterMax: UINT): BOOL; stdcall;

var
  GetMsgSlot: PLongWord = nil;
  OriginalGetMessage: TGetMessageW = nil;
  GetMsgOriginalAddr: LongWord = 0;
  GetMsgCallCount: LongWord = 0;

function DetourGetMessageW(var lpMsg: TMsg; hWnd: HWND; wMsgFilterMin, wMsgFilterMax: UINT): BOOL; stdcall;
begin
  Inc(GetMsgCallCount);
  if Assigned(OriginalGetMessage) then
    Result := OriginalGetMessage(lpMsg, hWnd, wMsgFilterMin, wMsgFilterMax)
  else
    Result := False;
end;

type
  TGetTickCount = function: DWORD; stdcall;
  TQueryPerformanceCounter = function(var lpPerformanceCount: Int64): BOOL; stdcall;

var
  TickSlot: PLongWord = nil;
  OriginalGetTickCount: TGetTickCount = nil;
  TickOriginalAddr: LongWord = 0;
  TickCallCount: LongWord = 0;
  QpcSlot: PLongWord = nil;
  OriginalQpc: TQueryPerformanceCounter = nil;
  QpcOriginalAddr: LongWord = 0;
  QpcCallCount: LongWord = 0;
  QpcOffsetTicks: Int64 = 0;
  QpcModifiedCount: LongWord = 0;

function DetourGetTickCount: DWORD; stdcall;
begin
  Inc(TickCallCount);
  if Assigned(OriginalGetTickCount) then
    Result := OriginalGetTickCount()
  else
    Result := 0;
end;

function DetourQpc(var lpPerformanceCount: Int64): BOOL; stdcall;
begin
  Inc(QpcCallCount);
  if Assigned(OriginalQpc) then
  begin
    Result := OriginalQpc(lpPerformanceCount);
    if Result and (QpcOffsetTicks <> 0) then
    begin
      lpPerformanceCount := lpPerformanceCount + QpcOffsetTicks;
      Inc(QpcModifiedCount);
    end;
  end
  else
    Result := False;
end;

type
  TGetAsyncKeyState = function(vKey: Integer): SmallInt; stdcall;

var
  KeySlot: PLongWord = nil;
  OriginalGetAsyncKeyState: TGetAsyncKeyState = nil;
  KeyOriginalAddr: LongWord = 0;
  KeyCallCount: LongWord = 0;
  ForcedKeyVk: Integer = 0;
  KeyForcedHits: LongWord = 0;

function DetourGetAsyncKeyState(vKey: Integer): SmallInt; stdcall;
begin
  Inc(KeyCallCount);
  if (ForcedKeyVk <> 0) and (vKey = ForcedKeyVk) then
  begin
    Inc(KeyForcedHits);
    Result := SmallInt($8001); // high bit = key down, low bit = pressed since last query
  end
  else if Assigned(OriginalGetAsyncKeyState) then
    Result := OriginalGetAsyncKeyState(vKey)
  else
    Result := 0;
end;

function GTBoxAgentProcess(ReqPtr: Pointer): Integer; stdcall;
var
  Req: PAgentRequest;
  OldValue, NewValue: LongWord;
  OldHookValue: LongWord;
  Mbi: TMemoryBasicInformation;
  OldProtect, Dummy: LongWord;
  SavedHook: Boolean;
  OrigSample, HookSample: Int64;
  HookFn: TQueryPerformanceCounter;
begin
  Result := 10;
  if ReqPtr = nil then
    Exit;
  Req := PAgentRequest(ReqPtr);
  if Req^.Magic <> AgentMagic then
    Exit;
  case Req^.Command of
    CmdPing:
      begin
        Req^.Result := $47544258; { 'GTBX' }
        Req^.Result2 := GetCurrentProcessId;
        Result := 0;
      end;
    CmdRead32:
      begin
        if (Req^.Address = 0) or (VirtualQuery(Pointer(Req^.Address), Mbi, SizeOf(Mbi)) = 0)
          or (Mbi.State <> MEM_COMMIT) or ((Mbi.Protect and (PAGE_GUARD or PAGE_NOACCESS)) <> 0) then
        begin
          Req^.Result := 0;
          Req^.Result2 := 0;
          Result := 6;
          Exit;
        end;
        Req^.Result := PLongWord(Req^.Address)^;
        Req^.Result2 := 0;
        Result := 0;
      end;
    CmdTransactionSmi32:
      begin
        if (Req^.Address = 0) or (VirtualQuery(Pointer(Req^.Address), Mbi, SizeOf(Mbi)) = 0)
          or (Mbi.State <> MEM_COMMIT) or ((Mbi.Protect and (PAGE_GUARD or PAGE_NOACCESS)) <> 0)
          or ((Mbi.Protect and (PAGE_READWRITE or PAGE_WRITECOPY or PAGE_EXECUTE_READWRITE or PAGE_EXECUTE_WRITECOPY)) = 0) then
        begin
          Req^.Result := 0;
          Req^.Result2 := 0;
          Result := 6;
          Exit;
        end;
        OldValue := PLongWord(Req^.Address)^;
        Req^.Result := OldValue;
        if OldValue <> Req^.Expected then
        begin
          Req^.Result := OldValue;
          Result := 4;
          Exit;
        end;
        NewValue := Req^.NewValue;
        PLongWord(Req^.Address)^ := NewValue;
        Req^.Result := PLongWord(Req^.Address)^;
        if Req^.Result <> NewValue then
        begin
          // 读回失败时回滚
          PLongWord(Req^.Address)^ := OldValue;
          Req^.Result2 := OldValue;
          Result := 5;
          Exit;
        end;
        Result := 0;
      end;
    CmdHookPeekInstall:
      begin
        // Address 指向主模块 IAT 中 PeekMessageW 的指针槽位（32 位进程内地址）。
        if (Req^.Address = 0) or (VirtualQuery(Pointer(Req^.Address), Mbi, SizeOf(Mbi)) = 0)
          or (Mbi.State <> MEM_COMMIT) or ((Mbi.Protect and (PAGE_GUARD or PAGE_NOACCESS)) <> 0) then
        begin
          Req^.Result := 0;
          Req^.Result2 := 0;
          Result := 6;
          Exit;
        end;
        if HookSlot <> nil then
        begin
          Req^.Result := 0;
          Req^.Result2 := HookCallCount;
          Result := 8; // 已安装，不重复覆盖
          Exit;
        end;
        OldProtect := 0;
        if not VirtualProtect(Pointer(Req^.Address), 4, PAGE_READWRITE, OldProtect) then
        begin
          Req^.Result := 0;
          Result := 9;
          Exit;
        end;
        OldValue := PLongWord(Req^.Address)^;
        HookSlot := PLongWord(Req^.Address);
        OriginalPeek := TPeekMessageW(OldValue);
        OriginalPeekAddr := OldValue;
        HookCallCount := 0;
        PLongWord(Req^.Address)^ := LongWord(@DetourPeekMessageW);
        VirtualProtect(Pointer(Req^.Address), 4, OldProtect, Dummy);
        Req^.Result := OldValue;
        Req^.Result2 := HookCallCount;
        Result := 0;
      end;
    CmdHookCount:
      begin
        Req^.Result := HookCallCount;
        Req^.Result2 := LongWord(HookSlot <> nil);
        Result := 0;
      end;
    CmdHookUninstall:
      begin
        if HookSlot = nil then
        begin
          Req^.Result := HookCallCount;
          Req^.Result2 := 0;
          Result := 10;
          Exit;
        end;
        SavedHook := VirtualProtect(Pointer(HookSlot), 4, PAGE_READWRITE, OldProtect);
        OldHookValue := OriginalPeekAddr;
        PLongWord(HookSlot)^ := OldHookValue;
        if SavedHook then
          VirtualProtect(Pointer(HookSlot), 4, OldProtect, Dummy);
        Req^.Result := OldHookValue;
        Req^.Result2 := HookCallCount;
        HookSlot := nil;
        OriginalPeek := nil;
        Result := 0;
      end;
    CmdHookGetMessageInstall:
      begin
        if (Req^.Address = 0) or (VirtualQuery(Pointer(Req^.Address), Mbi, SizeOf(Mbi)) = 0)
          or (Mbi.State <> MEM_COMMIT) or ((Mbi.Protect and (PAGE_GUARD or PAGE_NOACCESS)) <> 0) then
        begin
          Req^.Result := 0;
          Req^.Result2 := 0;
          Result := 6;
          Exit;
        end;
        if GetMsgSlot <> nil then
        begin
          Req^.Result := 0;
          Req^.Result2 := GetMsgCallCount;
          Result := 8;
          Exit;
        end;
        OldProtect := 0;
        if not VirtualProtect(Pointer(Req^.Address), 4, PAGE_READWRITE, OldProtect) then
        begin
          Req^.Result := 0;
          Result := 9;
          Exit;
        end;
        OldValue := PLongWord(Req^.Address)^;
        GetMsgSlot := PLongWord(Req^.Address);
        OriginalGetMessage := TGetMessageW(OldValue);
        GetMsgOriginalAddr := OldValue;
        GetMsgCallCount := 0;
        PLongWord(Req^.Address)^ := LongWord(@DetourGetMessageW);
        VirtualProtect(Pointer(Req^.Address), 4, OldProtect, Dummy);
        Req^.Result := OldValue;
        Req^.Result2 := GetMsgCallCount;
        Result := 0;
      end;
    CmdHookGetMessageCount:
      begin
        Req^.Result := GetMsgCallCount;
        Req^.Result2 := LongWord(GetMsgSlot <> nil);
        Result := 0;
      end;
    CmdHookGetMessageUninstall:
      begin
        if GetMsgSlot = nil then
        begin
          Req^.Result := GetMsgCallCount;
          Req^.Result2 := 0;
          Result := 10;
          Exit;
        end;
        SavedHook := VirtualProtect(Pointer(GetMsgSlot), 4, PAGE_READWRITE, OldProtect);
        OldHookValue := GetMsgOriginalAddr;
        PLongWord(GetMsgSlot)^ := OldHookValue;
        if SavedHook then
          VirtualProtect(Pointer(GetMsgSlot), 4, OldProtect, Dummy);
        Req^.Result := OldHookValue;
        Req^.Result2 := GetMsgCallCount;
        GetMsgSlot := nil;
        OriginalGetMessage := nil;
        Result := 0;
      end;
    CmdHookGetTickCountInstall:
      begin
        if (Req^.Address = 0) or (VirtualQuery(Pointer(Req^.Address), Mbi, SizeOf(Mbi)) = 0)
          or (Mbi.State <> MEM_COMMIT) or ((Mbi.Protect and (PAGE_GUARD or PAGE_NOACCESS)) <> 0) then
        begin Req^.Result := 0; Req^.Result2 := 0; Result := 6; Exit; end;
        if TickSlot <> nil then begin Req^.Result := 0; Req^.Result2 := TickCallCount; Result := 8; Exit; end;
        OldProtect := 0;
        if not VirtualProtect(Pointer(Req^.Address), 4, PAGE_READWRITE, OldProtect) then
        begin Req^.Result := 0; Result := 9; Exit; end;
        OldValue := PLongWord(Req^.Address)^;
        TickSlot := PLongWord(Req^.Address);
        OriginalGetTickCount := TGetTickCount(OldValue);
        TickOriginalAddr := OldValue;
        TickCallCount := 0;
        PLongWord(Req^.Address)^ := LongWord(@DetourGetTickCount);
        VirtualProtect(Pointer(Req^.Address), 4, OldProtect, Dummy);
        Req^.Result := OldValue;
        Req^.Result2 := 0;
        Result := 0;
      end;
    CmdHookGetTickCountCount:
      begin
        Req^.Result := TickCallCount;
        Req^.Result2 := LongWord(TickSlot <> nil);
        Result := 0;
      end;
    CmdHookGetTickCountUninstall:
      begin
        if TickSlot = nil then begin Req^.Result := TickCallCount; Req^.Result2 := 0; Result := 10; Exit; end;
        SavedHook := VirtualProtect(Pointer(TickSlot), 4, PAGE_READWRITE, OldProtect);
        OldHookValue := TickOriginalAddr;
        PLongWord(TickSlot)^ := OldHookValue;
        if SavedHook then VirtualProtect(Pointer(TickSlot), 4, OldProtect, Dummy);
        Req^.Result := OldHookValue;
        Req^.Result2 := TickCallCount;
        TickSlot := nil;
        OriginalGetTickCount := nil;
        Result := 0;
      end;
    CmdHookQpcInstall:
      begin
        if (Req^.Address = 0) or (VirtualQuery(Pointer(Req^.Address), Mbi, SizeOf(Mbi)) = 0)
          or (Mbi.State <> MEM_COMMIT) or ((Mbi.Protect and (PAGE_GUARD or PAGE_NOACCESS)) <> 0) then
        begin Req^.Result := 0; Req^.Result2 := 0; Result := 6; Exit; end;
        if QpcSlot <> nil then begin Req^.Result := 0; Req^.Result2 := QpcCallCount; Result := 8; Exit; end;
        OldProtect := 0;
        if not VirtualProtect(Pointer(Req^.Address), 4, PAGE_READWRITE, OldProtect) then
        begin Req^.Result := 0; Result := 9; Exit; end;
        OldValue := PLongWord(Req^.Address)^;
        QpcSlot := PLongWord(Req^.Address);
        OriginalQpc := TQueryPerformanceCounter(OldValue);
        QpcOriginalAddr := OldValue;
        QpcCallCount := 0;
        QpcModifiedCount := 0;
        QpcOffsetTicks := 0;
        PLongWord(Req^.Address)^ := LongWord(@DetourQpc);
        VirtualProtect(Pointer(Req^.Address), 4, OldProtect, Dummy);
        Req^.Result := OldValue;
        Req^.Result2 := 0;
        Result := 0;
      end;
    CmdHookQpcCount:
      begin
        Req^.Result := QpcCallCount;
        Req^.Result2 := LongWord(QpcSlot <> nil);
        Result := 0;
      end;
    CmdHookQpcUninstall:
      begin
        if QpcSlot = nil then begin Req^.Result := QpcCallCount; Req^.Result2 := 0; Result := 10; Exit; end;
        SavedHook := VirtualProtect(Pointer(QpcSlot), 4, PAGE_READWRITE, OldProtect);
        OldHookValue := QpcOriginalAddr;
        PLongWord(QpcSlot)^ := OldHookValue;
        if SavedHook then VirtualProtect(Pointer(QpcSlot), 4, OldProtect, Dummy);
        Req^.Result := OldHookValue;
        Req^.Result2 := QpcCallCount;
        QpcSlot := nil;
        OriginalQpc := nil;
        QpcOffsetTicks := 0;
        Result := 0;
      end;
    CmdHookQpcSetOffset:
      begin
        QpcOffsetTicks := Int64(Req^.Expected);
        QpcModifiedCount := 0;
        Req^.Result := QpcCallCount;
        Req^.Result2 := LongWord(QpcOffsetTicks);
        Result := 0;
      end;
    CmdHookQpcStats:
      begin
        Req^.Result := QpcModifiedCount;
        Req^.Result2 := LongWord(QpcOffsetTicks);
        Result := 0;
      end;
    CmdHookQpcProbe:
      begin
        // Measure original QPC vs the currently-installed nw.dll IAT target (ours when hooked).
        if (QpcSlot = nil) or (not Assigned(OriginalQpc)) then
        begin Req^.Result := 0; Req^.Result2 := 0; Result := 11; Exit; end;
        HookFn := TQueryPerformanceCounter(PLongWord(QpcSlot)^);
        if not Assigned(HookFn) then
        begin Req^.Result := 0; Req^.Result2 := 0; Result := 11; Exit; end;
        OrigSample := 0;
        HookSample := 0;
        if not OriginalQpc(OrigSample) then
        begin Req^.Result := 0; Req^.Result2 := 0; Result := 12; Exit; end;
        if not HookFn(HookSample) then
        begin Req^.Result := 0; Req^.Result2 := 0; Result := 12; Exit; end;
        // Low 32 bits of the difference (ticks) are sufficient for this experiment.
        Req^.Result := LongWord(HookSample - OrigSample);
        Req^.Result2 := LongWord(QpcOffsetTicks);
        Result := 0;
      end;
    CmdHookKeyStateInstall:
      begin
        if (Req^.Address = 0) or (VirtualQuery(Pointer(Req^.Address), Mbi, SizeOf(Mbi)) = 0)
          or (Mbi.State <> MEM_COMMIT) or ((Mbi.Protect and (PAGE_GUARD or PAGE_NOACCESS)) <> 0) then
        begin Req^.Result := 0; Req^.Result2 := 0; Result := 6; Exit; end;
        if KeySlot <> nil then begin Req^.Result := 0; Req^.Result2 := KeyCallCount; Result := 8; Exit; end;
        OldProtect := 0;
        if not VirtualProtect(Pointer(Req^.Address), 4, PAGE_READWRITE, OldProtect) then
        begin Req^.Result := 0; Result := 9; Exit; end;
        OldValue := PLongWord(Req^.Address)^;
        KeySlot := PLongWord(Req^.Address);
        OriginalGetAsyncKeyState := TGetAsyncKeyState(OldValue);
        KeyOriginalAddr := OldValue;
        KeyCallCount := 0;
        KeyForcedHits := 0;
        ForcedKeyVk := 0;
        PLongWord(Req^.Address)^ := LongWord(@DetourGetAsyncKeyState);
        VirtualProtect(Pointer(Req^.Address), 4, OldProtect, Dummy);
        Req^.Result := OldValue;
        Req^.Result2 := 0;
        Result := 0;
      end;
    CmdHookKeyStateCount:
      begin
        Req^.Result := KeyCallCount;
        Req^.Result2 := KeyForcedHits;
        Result := 0;
      end;
    CmdHookKeyStateForce:
      begin
        ForcedKeyVk := LongInt(Req^.Expected);
        Req^.Result := KeyCallCount;
        Req^.Result2 := KeyForcedHits;
        Result := 0;
      end;
    CmdHookKeyStateUninstall:
      begin
        if KeySlot = nil then begin Req^.Result := KeyCallCount; Req^.Result2 := KeyForcedHits; Result := 10; Exit; end;
        ForcedKeyVk := 0;
        SavedHook := VirtualProtect(Pointer(KeySlot), 4, PAGE_READWRITE, OldProtect);
        OldHookValue := KeyOriginalAddr;
        PLongWord(KeySlot)^ := OldHookValue;
        if SavedHook then VirtualProtect(Pointer(KeySlot), 4, OldProtect, Dummy);
        Req^.Result := OldHookValue;
        Req^.Result2 := KeyCallCount;
        KeySlot := nil;
        OriginalGetAsyncKeyState := nil;
        Result := 0;
      end;
  else
    Result := 3;
  end;
end;

exports
  GTBoxAgentProcess name 'GTBoxAgentProcess';

begin
end.
