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

function GTBoxAgentProcess(ReqPtr: Pointer): Integer; stdcall;
var
  Req: PAgentRequest;
  OldValue, NewValue: LongWord;
  Mbi: TMemoryBasicInformation;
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
  else
    Result := 3;
  end;
end;

exports
  GTBoxAgentProcess name 'GTBoxAgentProcess';

begin
end.
