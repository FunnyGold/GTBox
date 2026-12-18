using System.Text;

namespace GTBox.Core.Saves;

/// <summary>
/// LZString 的 C# 实现（与 lz-string 1.4.4 兼容）。
/// RPG Maker MV 的 .rpgsave 就是 LZString.compressToBase64(JsonEx.stringify(...))。
/// 字符串按 UTF-16 码元处理，与 JS 行为一致。
/// </summary>
public static class LzString
{
    private const string Base64Chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

    public static string CompressToBase64(string input)
    {
        if (input is null) return "";
        var res = Compress(input, 6, i => Base64Chars[i]);
        return (res.Length % 4) switch
        {
            0 => res,
            1 => res + "===",
            2 => res + "==",
            _ => res + "="
        };
    }

    public static string? DecompressFromBase64(string? input)
    {
        if (input is null) return "";
        if (input.Length == 0) return null;
        return Decompress(input.Length, 32, index => index < input.Length ? Base64Chars.IndexOf(input[index]) : 0);
    }

    private static string Compress(string input, int bitsPerChar, Func<int, char> getCharFromInt)
    {
        var dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
        var toCreate = new HashSet<string>(StringComparer.Ordinal);
        var data = new StringBuilder();
        int enlargeIn = 2, dictSize = 3, numBits = 2;
        int dataVal = 0, dataPos = 0;
        string w = "";

        void WriteBit(int bit)
        {
            dataVal = (dataVal << 1) | bit;
            if (dataPos == bitsPerChar - 1)
            {
                data.Append(getCharFromInt(dataVal));
                dataVal = 0;
                dataPos = 0;
            }
            else dataPos++;
        }

        void WriteBits(int value, int count)
        {
            for (int i = 0; i < count; i++)
            {
                WriteBit(value & 1);
                value >>= 1;
            }
        }

        for (int ii = 0; ii < input.Length; ii++)
        {
            var c = input[ii].ToString();
            if (!dictionary.ContainsKey(c))
            {
                dictionary[c] = dictSize++;
                toCreate.Add(c);
            }

            var wc = w + c;
            if (dictionary.ContainsKey(wc))
            {
                w = wc;
                continue;
            }

            if (toCreate.Contains(w))
            {
                int code = w[0];
                if (code < 256)
                {
                    WriteBits(0, numBits);
                    WriteBits(code, 8);
                }
                else
                {
                    WriteBits(1, numBits);
                    WriteBits(code, 16);
                }
                enlargeIn--;
                if (enlargeIn == 0) { enlargeIn = 1 << numBits; numBits++; }
                toCreate.Remove(w);
            }
            else
            {
                WriteBits(dictionary[w], numBits);
            }

            enlargeIn--;
            if (enlargeIn == 0) { enlargeIn = 1 << numBits; numBits++; }

            dictionary[wc] = dictSize++;
            w = c;
        }

        if (w.Length > 0)
        {
            if (toCreate.Contains(w))
            {
                int code = w[0];
                if (code < 256)
                {
                    WriteBits(0, numBits);
                    WriteBits(code, 8);
                }
                else
                {
                    WriteBits(1, numBits);
                    WriteBits(code, 16);
                }
                enlargeIn--;
                if (enlargeIn == 0) { enlargeIn = 1 << numBits; numBits++; }
                toCreate.Remove(w);
            }
            else
            {
                WriteBits(dictionary[w], numBits);
            }
            enlargeIn--;
            if (enlargeIn == 0) { enlargeIn = 1 << numBits; numBits++; }
        }

        // 结束标记
        WriteBits(2, numBits);

        // 补齐最后一个字符
        while (true)
        {
            dataVal <<= 1;
            if (dataPos == bitsPerChar - 1)
            {
                data.Append(getCharFromInt(dataVal));
                break;
            }
            dataPos++;
        }
        return data.ToString();
    }

    private static string? Decompress(int length, int resetValue, Func<int, int> getNextValue)
    {
        var dictionary = new List<string> { "", "", "" };
        int enlargeIn = 4, dictSize = 4, numBits = 3;
        int dataVal = getNextValue(0);
        int dataPos = resetValue;
        int dataIndex = 1;

        int ReadBits(int count)
        {
            int bits = 0, power = 1, maxPower = 1 << count;
            while (power != maxPower)
            {
                int resb = dataVal & dataPos;
                dataPos >>= 1;
                if (dataPos == 0)
                {
                    dataPos = resetValue;
                    dataVal = getNextValue(dataIndex++);
                }
                if (resb > 0) bits |= power;
                power <<= 1;
            }
            return bits;
        }

        var result = new StringBuilder();
        string? entry;
        string w;

        int next = ReadBits(2);
        switch (next)
        {
            case 0:
                entry = ((char)ReadBits(8)).ToString();
                break;
            case 1:
                entry = ((char)ReadBits(16)).ToString();
                break;
            case 2:
                return "";
            default:
                return null;
        }
        dictionary.Add(entry);
        w = entry;
        result.Append(entry);

        while (true)
        {
            if (dataIndex > length + 1) return null;
            int c = ReadBits(numBits);
            switch (c)
            {
                case 0:
                    dictionary.Add(((char)ReadBits(8)).ToString());
                    c = dictSize++;
                    enlargeIn--;
                    break;
                case 1:
                    dictionary.Add(((char)ReadBits(16)).ToString());
                    c = dictSize++;
                    enlargeIn--;
                    break;
                case 2:
                    return result.ToString();
            }
            if (enlargeIn == 0) { enlargeIn = 1 << numBits; numBits++; }

            string entryStr;
            if (c < dictionary.Count && dictionary[c].Length > 0) entryStr = dictionary[c];
            else if (c == dictSize) entryStr = w + w[0];
            else return null;

            result.Append(entryStr);
            dictionary.Add(w + entryStr[0]);
            dictSize++;
            enlargeIn--;
            w = entryStr;
            if (enlargeIn == 0) { enlargeIn = 1 << numBits; numBits++; }
        }
    }
}
