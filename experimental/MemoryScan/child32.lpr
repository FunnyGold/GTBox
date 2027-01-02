program MemScanChild32;

{ G3.6-A MemScan M2 实验：32 位（x86/WOW64）合成子进程，供 x64 MemoryScan 父进程跨架构扫描/读写/冻结验证。
  与 x64 child 同协议：READY pid= ints= floats= doubles= region= regionBytes=256；GETI/SETI/GETF/GETD/GETR/SETR/MUTATE/QUIT。
  仅合成数据、自有进程；不读取/写入任何游戏或系统数据。 }

{$mode delphi}{$H+}

uses
  SysUtils, Windows;

var
  ints: array[0..3] of LongInt = (123456789, 987654321, 111111111, 222222222);
  floats: array[0..1] of Single = (1234.5, 6789.25);
  doubles: array[0..1] of Double = (9876.25, 19752.5);
  region: array[0..63] of LongInt;
  I: Integer;
  Line, Cmd: string;

function NextToken(var S: string): string;
var
  j: Integer;
begin
  S := Trim(S);
  j := Pos(' ', S);
  if j = 0 then
  begin
    Result := S;
    S := '';
  end
  else
  begin
    Result := Copy(S, 1, j - 1);
    Delete(S, 1, j);
    S := TrimLeft(S);
  end;
end;

begin
  DefaultFormatSettings.DecimalSeparator := '.';
  for I := 0 to 63 do
    region[I] := 1000 + I * 2;
  WriteLn('READY pid=', IntToStr(GetCurrentProcessId),
    ' ints=0x', IntToHex(PtrUInt(@ints[0]), 8),
    ' floats=0x', IntToHex(PtrUInt(@floats[0]), 8),
    ' doubles=0x', IntToHex(PtrUInt(@doubles[0]), 8),
    ' region=0x', IntToHex(PtrUInt(@region[0]), 8),
    ' regionBytes=', IntToStr(Length(region) * SizeOf(LongInt)));
  Flush(Output);
  while True do
  begin
    ReadLn(Line);
    Line := Trim(Line);
    if Line = '' then Continue;
    Cmd := NextToken(Line);
    if Cmd = 'QUIT' then Break;
    if Cmd = 'GETI' then
      WriteLn(IntToStr(ints[StrToInt(NextToken(Line))]))
    else if Cmd = 'SETI' then
    begin
      I := StrToInt(NextToken(Line));
      ints[I] := StrToInt(NextToken(Line));
      WriteLn('OK');
    end
    else if Cmd = 'GETF' then
      WriteLn(FloatToStrF(floats[StrToInt(NextToken(Line))], ffGeneral, 7, 0))
    else if Cmd = 'GETD' then
      WriteLn(FloatToStrF(doubles[StrToInt(NextToken(Line))], ffGeneral, 15, 0))
    else if Cmd = 'GETR' then
      WriteLn(IntToStr(region[StrToInt(NextToken(Line))]))
    else if Cmd = 'SETR' then
    begin
      I := StrToInt(NextToken(Line));
      region[I] := StrToInt(NextToken(Line));
      WriteLn('OK');
    end
    else if Cmd = 'MUTATE' then
    begin
      region[0] := region[0] + 5;
      region[1] := region[1] - 3;
      region[3] := region[3] + 7;
      WriteLn('OK');
    end
    else
      WriteLn('ERR');
    Flush(Output);
  end;
end.
