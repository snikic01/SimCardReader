using System;
using System.Text;

namespace SimCardReader
{
    public static class GsmDecoders
    {
        public static string DecodeBcd(byte[] data, int offset, int count)
        {
            var sb = new StringBuilder();
            for (int i = offset; i < offset + count && i < data.Length; i++)
            {
                int lo = data[i] & 0x0F;
                int hi = (data[i] >> 4) & 0x0F;
                sb.Append(BcdChar(lo));
                sb.Append(BcdChar(hi));
            }
            return sb.ToString();
        }

        private static string BcdChar(int nibble) => nibble switch
        {
            < 10 => nibble.ToString(),
            0x0A => "*",
            0x0B => "#",
            0x0F => "F",
            _ => ""
        };

        public static string SwapDigits(byte[] data, int offset, int byteLen)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < byteLen && offset + i < data.Length; i++)
            {
                int lo = data[offset + i] & 0x0F;
                int hi = (data[offset + i] >> 4) & 0x0F;
                sb.Append(lo.ToString("X"));
                if (hi != 0x0F) sb.Append(hi.ToString("X"));
            }
            return sb.ToString();
        }

        public static string DecodeGsm7Bit(byte[] data, int offset, int septetCount, int skipSeptets)
        {
            var sb = new StringBuilder();
            for (int i = skipSeptets; i < septetCount; i++)
            {
                int bitOffset = i * 7;
                int byteIdx = offset + (bitOffset / 8);
                int shift = bitOffset % 8;
                if (byteIdx >= data.Length) break;

                int val = (data[byteIdx] >> shift) & 0x7F;
                if (shift > 0 && byteIdx + 1 < data.Length)
                {
                    val |= (data[byteIdx + 1] << (8 - shift)) & 0x7F;
                }
                sb.Append(MapGsm7Char(val));
            }
            return sb.ToString();
        }

        private static char MapGsm7Char(int code)
        {
            if (code == 0) return '@';
            if (code == 2 || code == 36) return '$';
            if (code == 10) return '\n';
            if (code == 13) return '\r';
            if (code == 17) return '_';
            if (code >= 32 && code <= 126 && code != 36 && code != 64) return (char)code;
            if (code == 64) return 'i';
            return '.';
        }

        public static void PrintDecodedSmsPdu(int slot, byte[] rec, int recLen)
        {
            try
            {
                int pos = 1;
                int smscLen = rec[pos++];
                pos += smscLen;

                byte pduType = rec[pos++];
                int mti = pduType & 0x03;
                bool hasUdh = (pduType & 0x40) != 0;

                if (mti != 0) return;

                int senderLen = rec[pos++];
                byte senderType = rec[pos++];
                int senderBytes = (senderLen + 1) / 2;

                string sender = ((senderType & 0x70) == 0x50)
                    ? DecodeGsm7Bit(rec, pos, (senderLen * 4) / 7, 0)
                    : ((senderType == 0x91 ? "+" : "") + SwapDigits(rec, pos, senderBytes));
                pos += senderBytes;

                byte pid = rec[pos++];
                byte dcs = rec[pos++];

                string ts = SwapDigits(rec, pos, 6);
                string dateStr = $"20{ts.Substring(0, 2)}-{ts.Substring(2, 2)}-{ts.Substring(4, 2)} {ts.Substring(6, 2)}:{ts.Substring(8, 2)}:{ts.Substring(10, 2)}";
                pos += 7;

                int udl = rec[pos++];
                int skipSeptets = 0;
                if (hasUdh && pos < recLen)
                {
                    int udhl = rec[pos];
                    skipSeptets = ((udhl + 1) * 8 + 6) / 7;
                }

                string text = (dcs == 0x08)
                    ? Encoding.BigEndianUnicode.GetString(rec, pos + (hasUdh ? rec[pos] + 1 : 0), Math.Min(udl - (hasUdh ? rec[pos] + 1 : 0), recLen - pos))
                    : DecodeGsm7Bit(rec, pos, udl, skipSeptets);

                Console.WriteLine("    ----------------------------------------------");
                Console.WriteLine($"    Slot #{slot:D2} [{dateStr}] Od: {sender}");
                Console.WriteLine($"    Tekst: {text}");
            }
            catch
            {
                Console.WriteLine($"    Slot #{slot:D2}: [Neuspelo parsiranje PDU zapisa]");
            }
        }
    }
}
