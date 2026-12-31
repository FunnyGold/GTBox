program g1_pipe_client;

{$mode delphi}
{$H+}

{ T2 Stage2 M2 第一阶段（FPC 3.2.2 i386 / Win32）：
  真实命名管道客户端，连接 C# GTBox.Core.BridgePipeServer（生产传输层），独立实现
  GTB1 帧、请求/响应 HMAC-SHA256 规范串、nonce/seq 绑定与响应 JSON 严格解析。
  仅协议级握手：ping、capabilities、坏 MAC 拒绝、重放拒绝、shutdown、shutdown 后拒绝。
  不加载探针 DLL、不注入、不启动游戏，也不支持 command/text 业务负载。 }

uses SysUtils, Windows;

const
  PROV_RSA_AES = 24;
  CRYPT_VERIFYCONTEXT = $F0000000;
  CALG_SHA_256 = $0000800C;
  HP_HASHVAL = 2;
  LOWER_HEX = '0123456789abcdef';
  MAX_PAYLOAD = 16368;
  CAPS_JSON = '{"protocol":"gtbox.bridge.v1","operations":["ping","capabilities","shutdown","capture_text","apply_text","command"],"text_protocol":"gtbox.bridge.v1.text","command_policy":"allowlist"}';

type
  TSha256 = array[0..31] of Byte;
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

function WinCreateFileW(lpFileName: PWideChar; dwDesiredAccess, dwShareMode: DWORD; lpSecurityAttributes: Pointer; dwCreationDisposition, dwFlagsAndAttributes: DWORD; hTemplateFile: THandle): THandle; stdcall; external 'kernel32.dll' name 'CreateFileW';
function WinReadFile(hFile: THandle; lpBuffer: Pointer; nNumberOfBytesToRead: DWORD; var lpNumberOfBytesRead: DWORD; lpOverlapped: Pointer): BOOL; stdcall; external 'kernel32.dll' name 'ReadFile';
function WinWriteFile(hFile: THandle; lpBuffer: Pointer; nNumberOfBytesToWrite: DWORD; var lpNumberOfBytesWritten: DWORD; lpOverlapped: Pointer): BOOL; stdcall; external 'kernel32.dll' name 'WriteFile';
function WinCloseHandle(hObject: THandle): BOOL; stdcall; external 'kernel32.dll' name 'CloseHandle';
procedure WinSleep(dwMilliseconds: DWORD); stdcall; external 'kernel32.dll' name 'Sleep';
function WinGetLastError: DWORD; stdcall; external 'kernel32.dll' name 'GetLastError';
procedure WinGetSystemTimeAsFileTime(var FT: TFileTime); stdcall; external 'kernel32.dll' name 'GetSystemTimeAsFileTime';

function CryptAcquireContextA(var phProv: DWORD; szContainer: PAnsiChar; szProvider: PAnsiChar; dwProvType: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptAcquireContextA';
function CryptCreateHash(hProv: DWORD; Algid: DWORD; hKey: DWORD; dwFlags: DWORD; var phHash: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptCreateHash';
function CryptHashData(hHash: DWORD; pbData: Pointer; dwDataLen: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptHashData';
function CryptGetHashParam(hHash: DWORD; dwParam: DWORD; pbData: Pointer; var pdwDataLen: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptGetHashParam';
function CryptDestroyHash(hHash: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptDestroyHash';
function CryptReleaseContext(hProv: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptReleaseContext';
function CryptGenRandom(hProv: DWORD; dwLen: DWORD; pbBuffer: Pointer): BOOL; stdcall; external 'advapi32.dll' name 'CryptGenRandom';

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

function HmacSha256Hex(const Key; KeyLen: Integer; const Data; DataLen: Integer; out Hex: AnsiString): Boolean;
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
    Hex[I * 2 + 1] := LOWER_HEX[(D[I] shr 4) + 1];
    Hex[I * 2 + 2] := LOWER_HEX[(D[I] and $0F) + 1];
  end;
  Result := True;
end;

function HexVal(C: AnsiChar): Integer;
begin
  case C of
    '0'..'9': Result := Ord(C) - Ord('0');
    'a'..'f': Result := Ord(C) - Ord('a') + 10;
    'A'..'F': Result := Ord(C) - Ord('A') + 10;
  else
    Result := -1;
  end;
end;

function HexToBytes(const S: AnsiString; out B: TBytes): Boolean;
var
  I, Hi, Lo: Integer;
begin
  Result := (Length(S) mod 2) = 0;
  if not Result then Exit;
  SetLength(B, Length(S) div 2);
  for I := 0 to Length(B) - 1 do
  begin
    Hi := HexVal(S[I * 2 + 1]);
    Lo := HexVal(S[I * 2 + 2]);
    if (Hi < 0) or (Lo < 0) then begin Result := False; Exit; end;
    B[I] := Byte((Hi shl 4) or Lo);
  end;
end;

function BytesToHex(const B: TBytes): AnsiString;
var
  I: Integer;
begin
  SetLength(Result, Length(B) * 2);
  for I := 0 to Length(B) - 1 do
  begin
    Result[I * 2 + 1] := LOWER_HEX[(B[I] shr 4) + 1];
    Result[I * 2 + 2] := LOWER_HEX[(B[I] and $0F) + 1];
  end;
end;

procedure AppendBytes(var B: TBytes; const Data; Len: Integer);
var
  Old: Integer;
begin
  Old := Length(B);
  SetLength(B, Old + Len);
  if Len > 0 then Move(Data, B[Old], Len);
end;

procedure AppendStr(var B: TBytes; const S: AnsiString);
begin
  AppendBytes(B, PAnsiChar(S)^, Length(S));
end;

procedure AppendU32BE(var B: TBytes; V: LongWord);
var
  X: array[0..3] of Byte;
begin
  X[0] := Byte(V shr 24);
  X[1] := Byte(V shr 16);
  X[2] := Byte(V shr 8);
  X[3] := Byte(V);
  AppendBytes(B, X, 4);
end;

procedure AppendU32LE(var B: TBytes; V: LongWord);
var
  X: array[0..3] of Byte;
begin
  X[0] := Byte(V);
  X[1] := Byte(V shr 8);
  X[2] := Byte(V shr 16);
  X[3] := Byte(V shr 24);
  AppendBytes(B, X, 4);
end;

procedure AppendU16LE(var B: TBytes; V: Word);
var
  X: array[0..1] of Byte;
begin
  X[0] := Byte(V);
  X[1] := Byte(V shr 8);
  AppendBytes(B, X, 2);
end;

procedure AppendI64BE(var B: TBytes; V: Int64);
var
  Q: QWord;
  X: array[0..7] of Byte;
  I: Integer;
begin
  Q := QWord(V);
  for I := 0 to 7 do X[I] := Byte(Q shr (56 - 8 * I));
  AppendBytes(B, X, 8);
end;

procedure AppendField(var B: TBytes; const S: AnsiString);
begin
  AppendU32BE(B, LongWord(Length(S)));
  AppendBytes(B, PAnsiChar(S)^, Length(S));
end;

function CanonicalRequest(const Sid, Nonce, Op, Payload: AnsiString; Ts, Seq: Int64): TBytes;
var
  Domain: AnsiString;
begin
  Domain := 'gtbox.bridge.v1.request-auth'#0;
  SetLength(Result, 0);
  AppendStr(Result, Domain);
  AppendField(Result, Sid);
  AppendField(Result, Nonce);
  AppendField(Result, Op);
  AppendField(Result, Payload);
  AppendI64BE(Result, Ts);
  AppendI64BE(Result, Seq);
end;

function CanonicalResponse(const Sid, Nonce, Code, Payload: AnsiString; Version: Integer; Seq: Int64; Ok: Boolean): TBytes;
var
  Domain: AnsiString;
  OkByte: Byte;
begin
  Domain := 'gtbox.bridge.v1.response-auth'#0;
  SetLength(Result, 0);
  AppendStr(Result, Domain);
  AppendField(Result, Sid);
  AppendField(Result, Nonce);
  AppendField(Result, Code);
  AppendField(Result, Payload);
  AppendU32BE(Result, LongWord(Version));
  AppendI64BE(Result, Seq);
  if Ok then OkByte := 1 else OkByte := 0;
  AppendBytes(Result, OkByte, 1);
end;

function BuildFrame(FrameType: Byte; const Payload: AnsiString): TBytes;
var
  Ver: Byte;
begin
  SetLength(Result, 0);
  AppendStr(Result, 'GTB1');
  Ver := 1;
  AppendBytes(Result, Ver, 1);
  AppendBytes(Result, FrameType, 1);
  AppendU16LE(Result, 0);
  AppendU32LE(Result, LongWord(Length(Payload)));
  AppendU32LE(Result, 0);
  if Length(Payload) > 0 then AppendBytes(Result, PAnsiChar(Payload)^, Length(Payload));
end;

function NowUnixMs: Int64;
var
  FT: TFileTime;
  Q: QWord;
begin
  WinGetSystemTimeAsFileTime(FT);
  Q := (QWord(FT.dwHighDateTime) shl 32) or QWord(FT.dwLowDateTime);
  Result := Int64(Q div 10000) - 11644473600000;
end;

function RandomNonceHex: AnsiString;
var
  HProv: DWORD;
  T: TBytes;
begin
  Result := '';
  SetLength(T, 16);
  HProv := 0;
  if not CryptAcquireContextA(HProv, nil, nil, PROV_RSA_AES, CRYPT_VERIFYCONTEXT) then Exit;
  try
    if CryptGenRandom(HProv, 16, @T[0]) then Result := BytesToHex(T);
  finally
    CryptReleaseContext(HProv, 0);
  end;
end;

function ReadExact(Pipe: THandle; Buf: Pointer; Len: LongWord): Boolean;
var
  Got, N: DWORD;
begin
  Result := True;
  Got := 0;
  while Got < Len do
  begin
    N := 0;
    if not WinReadFile(Pipe, Pointer(PByte(Buf) + Got), Len - Got, N, nil) then begin Result := False; Exit; end;
    if N = 0 then begin Result := False; Exit; end;
    Inc(Got, N);
  end;
end;

function WriteExact(Pipe: THandle; const B: TBytes): Boolean;
var
  Sent: Integer;
  N: DWORD;
begin
  Result := True;
  Sent := 0;
  while Sent < Length(B) do
  begin
    N := 0;
    if not WinWriteFile(Pipe, @B[Sent], DWORD(Length(B) - Sent), N, nil) then begin Result := False; Exit; end;
    if N = 0 then begin Result := False; Exit; end;
    Inc(Sent, Integer(N));
  end;
end;

function ReadFrame(Pipe: THandle; out Payload: AnsiString): Boolean;
var
  Header: array[0..15] of Byte;
  Len: LongWord;
begin
  Result := False;
  Payload := '';
  if not ReadExact(Pipe, @Header[0], 16) then Exit;
  if (Header[0] <> $47) or (Header[1] <> $54) or (Header[2] <> $42) or (Header[3] <> $31) then Exit;
  if (Header[4] <> 1) or (Header[5] <> 2) then Exit;
  if (Header[6] <> 0) or (Header[7] <> 0) then Exit;
  Len := LongWord(Header[8]) or (LongWord(Header[9]) shl 8) or (LongWord(Header[10]) shl 16) or (LongWord(Header[11]) shl 24);
  if (Header[12] <> 0) or (Header[13] <> 0) or (Header[14] <> 0) or (Header[15] <> 0) then Exit;
  if Len > MAX_PAYLOAD then Exit;
  SetLength(Payload, Len);
  if Len > 0 then
  begin
    if not ReadExact(Pipe, @Payload[1], Len) then Exit;
  end;
  Result := True;
end;

procedure SkipWS(const S: AnsiString; var P: Integer);
begin
  while (P <= Length(S)) and (S[P] in [' ', #9, #10, #13]) do Inc(P);
end;

function ParseHex4(const S: AnsiString; P: Integer; out V: LongWord): Boolean;
var
  I, H: Integer;
begin
  Result := False;
  V := 0;
  if P < 1 then Exit;
  if P + 3 > Length(S) then Exit;
  for I := 0 to 3 do
  begin
    H := HexVal(S[P + I]);
    if H < 0 then Exit;
    V := (V shl 4) or LongWord(H);
  end;
  Result := True;
end;

procedure AppendUtf8(var S: AnsiString; CP: LongWord);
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

function DecodeString(const Json: AnsiString; var P: Integer; out Value: AnsiString): Boolean;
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
            if not ParseHex4(Json, P, CP) then Exit;
            Inc(P, 4);
            if (CP >= $D800) and (CP <= $DBFF) then
            begin
              if (P + 5 <= Length(Json)) and (Json[P] = '\') and (Json[P + 1] = 'u') then
              begin
                if not ParseHex4(Json, P + 2, LowCP) then Exit;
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
            AppendUtf8(Value, CP);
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

function ParseInt64At(const S: AnsiString; var P: Integer; out V: Int64): Boolean;
var
  Neg: Boolean;
  Start: Integer;
begin
  Result := False;
  V := 0;
  SkipWS(S, P);
  Start := P;
  Neg := False;
  if (P <= Length(S)) and (S[P] = '-') then begin Neg := True; Inc(P); end;
  if (P > Length(S)) or not (S[P] in ['0'..'9']) then Exit;
  while (P <= Length(S)) and (S[P] in ['0'..'9']) do
  begin
    V := V * 10 + Int64(Ord(S[P]) - Ord('0'));
    Inc(P);
  end;
  if Neg then V := -V;
  Result := P > Start;
end;

procedure InitResp(out R: TResp);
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

function ParseResponseJson(const Json: AnsiString; out R: TResp): Boolean;
var
  P: Integer;
  Key: AnsiString;
  Tmp: Int64;
  SeenV, SeenSid, SeenNonce, SeenSeq, SeenOk, SeenCode, SeenPayload, SeenMac: Boolean;
begin
  Result := False;
  InitResp(R);
  P := 1;
  SeenV := False; SeenSid := False; SeenNonce := False; SeenSeq := False;
  SeenOk := False; SeenCode := False; SeenPayload := False; SeenMac := False;
  SkipWS(Json, P);
  if (P > Length(Json)) or (Json[P] <> '{') then Exit;
  Inc(P);
  SkipWS(Json, P);
  if (P > Length(Json)) or (Json[P] = '}') then Exit;
  while True do
  begin
    SkipWS(Json, P);
    if not DecodeString(Json, P, Key) then Exit;
    SkipWS(Json, P);
    if (P > Length(Json)) or (Json[P] <> ':') then Exit;
    Inc(P);
    SkipWS(Json, P);
    if Key = 'v' then
    begin
      if SeenV then Exit;
      if not ParseInt64At(Json, P, Tmp) then Exit;
      R.Version := Integer(Tmp);
      SeenV := True;
    end
    else if Key = 'sid' then
    begin
      if SeenSid then Exit;
      if not DecodeString(Json, P, R.Sid) then Exit;
      SeenSid := True;
    end
    else if Key = 'nonce' then
    begin
      if SeenNonce then Exit;
      if not DecodeString(Json, P, R.Nonce) then Exit;
      SeenNonce := True;
    end
    else if Key = 'seq' then
    begin
      if SeenSeq then Exit;
      if not ParseInt64At(Json, P, R.Seq) then Exit;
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
      if not DecodeString(Json, P, R.Code) then Exit;
      SeenCode := True;
    end
    else if Key = 'payload' then
    begin
      if SeenPayload then Exit;
      if not DecodeString(Json, P, R.Payload) then Exit;
      SeenPayload := True;
    end
    else if Key = 'mac' then
    begin
      if SeenMac then Exit;
      if not DecodeString(Json, P, R.Mac) then Exit;
      SeenMac := True;
    end
    else
      Exit;
    SkipWS(Json, P);
    if P > Length(Json) then Exit;
    if Json[P] = ',' then begin Inc(P); Continue; end;
    if Json[P] = '}' then begin Inc(P); Break; end;
    Exit;
  end;
  SkipWS(Json, P);
  if P <= Length(Json) then Exit;
  Result := SeenV and SeenSid and SeenNonce and SeenSeq and SeenOk and SeenCode and SeenPayload and SeenMac;
end;

function VerifyResponse(const KeyBytes: TBytes; const Sid, Nonce: AnsiString; Seq: Int64; const R: TResp; out Why: AnsiString): Boolean;
var
  Canon: TBytes;
  GotHex: AnsiString;
begin
  Result := False;
  Why := '';
  if R.Version <> 1 then begin Why := 'version_mismatch'; Exit; end;
  if R.Sid <> Sid then begin Why := 'sid_mismatch'; Exit; end;
  if R.Nonce <> Nonce then begin Why := 'nonce_mismatch'; Exit; end;
  if R.Seq <> Seq then begin Why := 'seq_mismatch'; Exit; end;
  Canon := CanonicalResponse(R.Sid, R.Nonce, R.Code, R.Payload, R.Version, R.Seq, R.Ok);
  if not HmacSha256Hex(KeyBytes[0], Length(KeyBytes), Canon[0], Length(Canon), GotHex) then
  begin
    Why := 'response_hmac_internal';
    Exit;
  end;
  if GotHex <> LowerCase(R.Mac) then begin Why := 'response_mac_mismatch'; Exit; end;
  Result := True;
end;

function BuildHandshakeRequestJson(const Sid, Nonce, Op, Mac: AnsiString; Ts, Seq: Int64): AnsiString;
begin
  { 与会话协商一致：ping/capabilities/shutdown 的 payload 为空，无字符串转义差异。 }
  Result := '{"v":1,"sid":"' + Sid + '","nonce":"' + Nonce + '","ts":' + IntToStr(Ts) +
            ',"seq":' + IntToStr(Seq) + ',"op":"' + Op + '","payload":"","mac":"' + Mac + '"}';
end;

function Exchange(Pipe: THandle; const KeyBytes: TBytes; const Sid, Op, Nonce: AnsiString; Seq: Int64; Tamper: Boolean; out R: TResp; out Why: AnsiString): Boolean;
var
  Ts: Int64;
  GotHex, ReqJson, RespJson, VerifyWhy: AnsiString;
  Canon, Frame: TBytes;
begin
  Result := False;
  Why := '';
  InitResp(R);
  if Length(Nonce) = 0 then begin Why := 'empty_nonce'; Exit; end;
  Ts := NowUnixMs();
  Canon := CanonicalRequest(Sid, Nonce, Op, '', Ts, Seq);
  if not HmacSha256Hex(KeyBytes[0], Length(KeyBytes), Canon[0], Length(Canon), GotHex) then
  begin
    Why := 'request_hmac_internal';
    Exit;
  end;
  if Tamper then
  begin
    if GotHex[64] <> '0' then GotHex[64] := '0' else GotHex[64] := '1';
  end;
  ReqJson := BuildHandshakeRequestJson(Sid, Nonce, Op, GotHex, Ts, Seq);
  Frame := BuildFrame(1, ReqJson);
  if not WriteExact(Pipe, Frame) then begin Why := 'write_failed'; Exit; end;
  if not ReadFrame(Pipe, RespJson) then begin Why := 'read_failed'; Exit; end;
  if not ParseResponseJson(RespJson, R) then begin Why := 'response_json_invalid'; Exit; end;
  if not VerifyResponse(KeyBytes, Sid, Nonce, Seq, R, VerifyWhy) then begin Why := VerifyWhy; Exit; end;
  WriteLn('response seq=', IntToStr(Seq), ' op=', Op, ' ok=', LowerCase(BoolToStr(R.Ok, True)),
          ' code=', R.Code, ' payload_len=', IntToStr(Length(R.Payload)), ' mac_verified=True');
  Result := True;
end;

function CheckExpect(const R: TResp; ExpectOk: Boolean; const ExpectCode, ExpectPayload, Name: AnsiString): Boolean;
begin
  Result := (R.Ok = ExpectOk) and (R.Code = ExpectCode) and ((ExpectPayload = '*') or (R.Payload = ExpectPayload));
  if Result then
    WriteLn('CHECK_OK ', Name, ' ok=', LowerCase(BoolToStr(ExpectOk, True)), ' code=', ExpectCode)
  else
    WriteLn('CHECK_FAIL ', Name, ' got_ok=', LowerCase(BoolToStr(R.Ok, True)), ' got_code=', R.Code, ' got_payload=', R.Payload);
end;

function RunSession(Pipe: THandle; const KeyBytes: TBytes; const Sid: AnsiString): Boolean;
var
  R: TResp;
  Why, N1, N2, N3, N5, N6: AnsiString;
  Ok: Boolean;
begin
  Result := False;
  N1 := RandomNonceHex;
  N2 := RandomNonceHex;
  N3 := RandomNonceHex;
  N5 := RandomNonceHex;
  N6 := RandomNonceHex;
  if (N1 = '') or (N2 = '') or (N3 = '') or (N5 = '') or (N6 = '') then
  begin
    WriteLn('NONCE_FAILED');
    Exit;
  end;
  WriteLn('session_start sid_len=', IntToStr(Length(Sid)), ' nonces_ready=True');
  Ok := True;

  if not Exchange(Pipe, KeyBytes, Sid, 'ping', N1, 1, False, R, Why) then
  begin
    WriteLn('EXCHANGE_FAILED step=ping reason=', Why);
    Exit;
  end;
  if not CheckExpect(R, True, 'ok', 'pong', 'ping') then Ok := False;

  if not Exchange(Pipe, KeyBytes, Sid, 'capabilities', N2, 2, False, R, Why) then
  begin
    WriteLn('EXCHANGE_FAILED step=capabilities reason=', Why);
    Exit;
  end;
  if not CheckExpect(R, True, 'ok', CAPS_JSON, 'capabilities') then Ok := False;
  if R.Payload = CAPS_JSON then WriteLn('CHECK_OK capabilities_payload_exact=True');

  if not Exchange(Pipe, KeyBytes, Sid, 'ping', N3, 3, True, R, Why) then
  begin
    WriteLn('EXCHANGE_FAILED step=tampered_mac reason=', Why);
    Exit;
  end;
  if not CheckExpect(R, False, 'unauthorized', '', 'tampered_mac') then Ok := False;

  if not Exchange(Pipe, KeyBytes, Sid, 'ping', N1, 4, False, R, Why) then
  begin
    WriteLn('EXCHANGE_FAILED step=replay reason=', Why);
    Exit;
  end;
  if not CheckExpect(R, False, 'replay', '', 'replay_nonce') then Ok := False;

  if not Exchange(Pipe, KeyBytes, Sid, 'shutdown', N5, 5, False, R, Why) then
  begin
    WriteLn('EXCHANGE_FAILED step=shutdown reason=', Why);
    Exit;
  end;
  if not CheckExpect(R, True, 'ok', 'shutdown', 'shutdown') then Ok := False;

  if not Exchange(Pipe, KeyBytes, Sid, 'ping', N6, 6, False, R, Why) then
  begin
    WriteLn('EXCHANGE_FAILED step=post_shutdown_ping reason=', Why);
    Exit;
  end;
  if not CheckExpect(R, False, 'shutdown', '', 'post_shutdown_ping') then Ok := False;

  Result := Ok;
end;

var
  Pipe: THandle;
  KeyBytes: TBytes;
  PipeName, KeyHex, Sid: AnsiString;
  WPipe: WideString;
  ErrCode: DWORD;
  I: Integer;
  Ok: Boolean;

begin
  if ParamCount < 3 then
  begin
    WriteLn('usage: g1_pipe_client <pipeName> <sid> <keyHex>');
    Halt(2);
  end;
  PipeName := ParamStr(1);
  Sid := ParamStr(2);
  KeyHex := ParamStr(3);
  if not HexToBytes(KeyHex, KeyBytes) or (Length(KeyBytes) <> 32) then
  begin
    WriteLn('BAD_KEY');
    Halt(2);
  end;
  WPipe := WideString('\\.\pipe\' + PipeName);
  Pipe := THandle(-1);
  for I := 1 to 100 do
  begin
    Pipe := WinCreateFileW(PWideChar(WPipe), $C0000000, 0, nil, 3, 0, 0);
    if Pipe <> THandle(-1) then Break;
    WinSleep(50);
  end;
  if Pipe = THandle(-1) then
  begin
    ErrCode := WinGetLastError;
    WriteLn('CONNECT_FAILED err=', IntToStr(ErrCode));
    Halt(1);
  end;
  WriteLn('connected=True pipe_prefix=', Copy(PipeName, 1, 14));
  try
    Ok := RunSession(Pipe, KeyBytes, Sid);
  finally
    WinCloseHandle(Pipe);
  end;
  if Ok then
  begin
    WriteLn('ALL_OK=True');
    Halt(0);
  end
  else
  begin
    WriteLn('ALL_OK=False');
    Halt(1);
  end;
end.
