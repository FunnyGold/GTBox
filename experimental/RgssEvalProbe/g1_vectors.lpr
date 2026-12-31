program g1_vectors;

{$mode delphi}
{$H+}

{ T2 Stage2 M1 协议向量对照（FPC i386 / Win32）：
  独立实现 G1 请求/响应 HMAC-SHA256 规范串与 GTB1 帧编码，读取 C# 生产实现生成的
  vectors.txt（固定测试 key/sid/nonce/ts/seq/payload/响应字段），逐项比对 MAC/帧十六进制。
  仅离线自测；不加载探针、不注入、不启动游戏。 }

uses SysUtils, Classes, Windows;

const
  PROV_RSA_AES = 24;
  CRYPT_VERIFYCONTEXT = $F0000000;
  CALG_SHA_256 = $0000800C;
  HP_HASHVAL = 2;
  LOWER_HEX = '0123456789abcdef';

type
  TSha256 = array[0..31] of Byte;
  TBytes = array of Byte;

function CryptAcquireContextA(var phProv: DWORD; szContainer: PAnsiChar; szProvider: PAnsiChar; dwProvType: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptAcquireContextA';
function CryptCreateHash(hProv: DWORD; Algid: DWORD; hKey: DWORD; dwFlags: DWORD; var phHash: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptCreateHash';
function CryptHashData(hHash: DWORD; pbData: Pointer; dwDataLen: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptHashData';
function CryptGetHashParam(hHash: DWORD; dwParam: DWORD; pbData: Pointer; var pdwDataLen: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptGetHashParam';
function CryptDestroyHash(hHash: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptDestroyHash';
function CryptReleaseContext(hProv: DWORD; dwFlags: DWORD): BOOL; stdcall; external 'advapi32.dll' name 'CryptReleaseContext';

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
  P: PAnsiChar;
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
  P := PAnsiChar(Payload);
  if Length(Payload) > 0 then AppendBytes(Result, P^, Length(Payload));
end;

function GetField(SL: TStringList; const Name: AnsiString): AnsiString;
var
  I: Integer;
  Prefix: AnsiString;
begin
  Prefix := Name + '=';
  Result := '';
  for I := 0 to SL.Count - 1 do
    if Copy(SL[I], 1, Length(Prefix)) = Prefix then
    begin
      Result := Copy(SL[I], Length(Prefix) + 1, MaxInt);
      Exit;
    end;
end;

var
  SL: TStringList;
  Key, Sid, Nonce, Op, InnerPayload, RespInnerPayload: AnsiString;
  Ts, Seq: Int64;
  KeyBytes: TBytes;
  Canon: TBytes;
  GotHex, ExpReqMac, ExpRespMac, ReqFrameHex, RespFrameHex, FullReq, FullResp, RespCode: AnsiString;
  RespVersion, RespOkInt: Integer;
  OkAll: Boolean;

procedure CheckItem(const Name: AnsiString; const Got, Expected: AnsiString);
var
  Good: Boolean;
begin
  Good := LowerCase(Trim(Got)) = LowerCase(Trim(Expected));
  WriteLn(Name, '=', Got, ' MATCH=', Good);
  if not Good then OkAll := False;
end;

begin
  OkAll := True;
  SL := TStringList.Create;
  try
    if ParamCount < 1 then
    begin
      WriteLn('usage: g1_vectors <vectors.txt>');
      Halt(2);
    end;
    SL.LoadFromFile(ParamStr(1));
    Key := GetField(SL, 'key');
    Sid := GetField(SL, 'sid');
    Nonce := GetField(SL, 'nonce');
    Op := GetField(SL, 'op');
    InnerPayload := GetField(SL, 'inner_payload');
    Ts := StrToInt64(GetField(SL, 'ts'));
    Seq := StrToInt64(GetField(SL, 'seq'));
    ExpReqMac := GetField(SL, 'req_mac');
    ReqFrameHex := GetField(SL, 'req_frame');
    FullReq := GetField(SL, 'req_payload');
    RespVersion := StrToInt(GetField(SL, 'resp_version'));
    RespOkInt := StrToInt(GetField(SL, 'resp_ok'));
    RespCode := GetField(SL, 'resp_code');
    RespInnerPayload := GetField(SL, 'resp_inner_payload');
    ExpRespMac := GetField(SL, 'resp_mac');
    RespFrameHex := GetField(SL, 'resp_frame');
    FullResp := GetField(SL, 'resp_payload');
    if not HexToBytes(Key, KeyBytes) or (Length(KeyBytes) <> 32) then
    begin
      WriteLn('BAD_KEY');
      Halt(2);
    end;

    Canon := CanonicalRequest(Sid, Nonce, Op, InnerPayload, Ts, Seq);
    if not HmacSha256Hex(KeyBytes[0], Length(KeyBytes), Canon[0], Length(Canon), GotHex) then
    begin
      WriteLn('REQ_HMAC_INTERNAL_ERROR');
      Halt(2);
    end;
    CheckItem('req_mac', GotHex, ExpReqMac);
    CheckItem('req_frame', BytesToHex(BuildFrame(1, FullReq)), ReqFrameHex);

    Canon := CanonicalResponse(Sid, Nonce, RespCode, RespInnerPayload, RespVersion, Seq, RespOkInt <> 0);
    if not HmacSha256Hex(KeyBytes[0], Length(KeyBytes), Canon[0], Length(Canon), GotHex) then
    begin
      WriteLn('RESP_HMAC_INTERNAL_ERROR');
      Halt(2);
    end;
    CheckItem('resp_mac', GotHex, ExpRespMac);
    CheckItem('resp_frame', BytesToHex(BuildFrame(2, FullResp)), RespFrameHex);
  finally
    SL.Free;
  end;
  if OkAll then
  begin
    WriteLn('ALL_MATCH=True');
    Halt(0);
  end
  else
  begin
    WriteLn('ALL_MATCH=False');
    Halt(1);
  end;
end.
