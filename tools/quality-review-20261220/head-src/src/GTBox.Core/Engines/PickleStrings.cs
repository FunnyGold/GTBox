using System.Text;

namespace GTBox.Core.Engines;

/// <summary>
/// 从 pickle 流里**按操作码走一遍**取出所有字符串对象。
///
/// 不反序列化（没有 renpy 的类，也不需要执行任何东西）：只识别 opcode、跳过载荷、
/// 把 UNICODE / BINUNICODE / SHORT_BINUNICODE 的真实字符串收下来。
/// 这样拿到的文本边界是准的（旧做法是在解压后的字节流里找 CJK 连续段，会把相邻字节粘进句子里）。
/// </summary>
public static class PickleStrings
{
    /// <summary>
    /// 提取字符串。返回 hasText；unknown opcode 时提前停止（调用方可以回退到别的办法）。
    /// </summary>
    public static List<string> Extract(byte[] data, out bool completed)
    {
        var found = new List<string>();
        completed = false;
        int i = 0, n = data.Length;
        while (i < n)
        {
            byte op = data[i++];
            switch (op)
            {
                // 无载荷
                case 0x2e: case 0x28: case 0x30: case 0x31: case 0x32: case 0x4e:
                case 0x51: case 0x52: case 0x61: case 0x62: case 0x64: case 0x65: case 0x6c:
                case 0x73: case 0x74: case 0x75: case 0x29: case 0x5d: case 0x7d:
                case 0x81: case 0x85: case 0x86: case 0x87: case 0x88: case 0x89:
                case 0x8f: case 0x90: case 0x91: case 0x92: case 0x93: case 0x94:
                case 0x6f:
                    break;

                // 固定长度载荷
                case 0x80: i += 1; break;      // PROTO
                case 0x95: i += 8; break;      // FRAME
                case 0x4a: i += 4; break;      // BININT
                case 0x4b: i += 1; break;      // BININT1
                case 0x4d: i += 2; break;      // BININT2
                case 0x47: i += 8; break;      // BINFLOAT
                case 0x71: i += 1; break;      // BINPUT
                case 0x68: i += 1; break;      // BINGET
                case 0x72: i += 4; break;      // LONG_BINPUT
                case 0x6a: i += 4; break;      // LONG_BINGET
                case 0x82: i += 1; break;      // EXT1
                case 0x83: i += 2; break;      // EXT2
                case 0x84: i += 4; break;      // EXT4

                // 行式（读到 \n）
                case 0x49:                     // INT
                case 0x4c:                     // LONG
                case 0x46:                     // FLOAT
                case 0x70:                     // PUT
                case 0x67:                     // GET
                case 0x50:                     // PERSID
                case 0x56:                     // UNICODE
                case 0x53:                     // STRING
                {
                    int j = Array.IndexOf(data, (byte)'\n', i);
                    if (j < 0) return Drop(found, ref completed);
                    if (op == 0x56) Add(found, Encoding.UTF8.GetString(data, i, j - i));
                    i = j + 1;
                    break;
                }
                case 0x63:                     // GLOBAL：两行
                {
                    for (int k = 0; k < 2; k++)
                    {
                        int j = Array.IndexOf(data, (byte)'\n', i);
                        if (j < 0) return Drop(found, ref completed);
                        i = j + 1;
                    }
                    break;
                }
                case 0x69:                     // INST：两行
                {
                    for (int k = 0; k < 2; k++)
                    {
                        int j = Array.IndexOf(data, (byte)'\n', i);
                        if (j < 0) return Drop(found, ref completed);
                        i = j + 1;
                    }
                    break;
                }

                // 长度前缀 + 载荷
                case 0x8c:                     // SHORT_BINUNICODE
                {
                    int len = data[i]; i += 1;
                    if (i + len > n) return Drop(found, ref completed);
                    Add(found, Encoding.UTF8.GetString(data, i, len));
                    i += len; break;
                }
                case 0x58:                     // BINUNICODE
                {
                    int len = (int)ReadU32(data, i); i += 4;
                    if (len < 0 || i + len > n) return Drop(found, ref completed);
                    Add(found, Encoding.UTF8.GetString(data, i, len));
                    i += len; break;
                }
                case 0x8d:                     // BINUNICODE8
                {
                    long len = ReadU64(data, i); i += 8;
                    if (len < 0 || len > n - i) return Drop(found, ref completed);
                    Add(found, Encoding.UTF8.GetString(data, i, (int)len));
                    i += (int)len; break;
                }
                case 0x55:                     // SHORT_BINSTRING（bytes，通常是 ASCII 标识符）
                {
                    int len = data[i]; i += 1;
                    if (i + len > n) return Drop(found, ref completed);
                    i += len; break;
                }
                case 0x54:                     // BINSTRING
                {
                    int len = (int)ReadU32(data, i); i += 4;
                    if (len < 0 || i + len > n) return Drop(found, ref completed);
                    i += len; break;
                }
                case 0x43:                     // SHORT_BINBYTES
                {
                    int len = data[i]; i += 1;
                    if (i + len > n) return Drop(found, ref completed);
                    i += len; break;
                }
                case 0x42:                     // BINBYTES
                {
                    int len = (int)ReadU32(data, i); i += 4;
                    if (len < 0 || i + len > n) return Drop(found, ref completed);
                    i += len; break;
                }
                case 0x8e:                     // BINBYTES8
                case 0x96:                     // BYTEARRAY8
                {
                    long len = ReadU64(data, i); i += 8;
                    if (len < 0 || len > n - i) return Drop(found, ref completed);
                    i += (int)len; break;
                }
                case 0x8a:                     // LONG1
                {
                    int len = data[i]; i += 1;
                    if (i + len > n) return Drop(found, ref completed);
                    i += len; break;
                }
                case 0x8b:                     // LONG4
                {
                    int len = (int)ReadU32(data, i); i += 4;
                    if (len < 0 || i + len > n) return Drop(found, ref completed);
                    i += len; break;
                }

                default:
                    // 未知 opcode：不猜，直接收工（调用方回退）
                    return Drop(found, ref completed);
            }
            if (i < 0 || i > n) return Drop(found, ref completed);
        }
        completed = true;
        return found;
    }

    private static List<string> Drop(List<string> found, ref bool completed)
    {
        completed = false;
        return found;
    }

    private static void Add(List<string> found, string s)
    {
        if (string.IsNullOrEmpty(s)) return;
        found.Add(s);
    }

    private static uint ReadU32(byte[] d, int i) =>
        (uint)(d[i] | (d[i + 1] << 8) | (d[i + 2] << 16) | (d[i + 3] << 24));

    private static long ReadU64(byte[] d, int i) =>
        (long)ReadU32(d, i) | ((long)ReadU32(d, i + 4) << 32);
}
