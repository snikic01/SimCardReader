using System;
using System.Text;

namespace SimCardReader
{
    public class SimDumpResult
    {
        public string Iccid { get; set; } = "Nepoznato";
        public string OperatorName { get; set; } = "Nepoznato";
        public string Imsi { get; set; } = "Zaštićeno PIN-om";
        public string LocationInfo { get; set; } = "Nedostupno";
        public string KcKey { get; set; } = "Nedostupno";
        public string KcGprsKey { get; set; } = "Nedostupno";
        public System.Collections.Generic.List<string> ForbiddenNetworks { get; set; } = new();
        public System.Collections.Generic.List<string> PreferredNetworks { get; set; } = new();
        public System.Collections.Generic.List<(string Name, string Number)> Contacts { get; set; } = new();
        public System.Collections.Generic.List<string> LastDialed { get; set; } = new();
        public System.Collections.Generic.List<SmsMessage> Messages { get; set; } = new();
    }

    public class SmsMessage
    {
        public int Slot { get; set; }
        public DateTime Timestamp { get; set; }
        public string TimestampText { get; set; } = "";
        public string SenderNumber { get; set; } = "";
        public string? ContactName { get; set; }
        public string Text { get; set; } = "";
        public bool IsUnread { get; set; }
        public bool IsOutgoing { get; set; } // Novo: da li je poslata poruka
    }

    public static class GsmDecoders
    {
        public static string NormalizePhoneNumber(string phone)
        {
            if (string.IsNullOrWhiteSpace(phone)) return "";
            var digits = new StringBuilder();
            foreach (char c in phone)
            {
                if (char.IsDigit(c)) digits.Append(c);
            }
            string s = digits.ToString();
            if (s.StartsWith("381")) s = s.Substring(3);
            else if (s.StartsWith("0")) s = s.Substring(1);
            return s;
        }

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

                // Pretvara string cifara (npr. "064123456") u GSM BCD format sa obrnutim polubajtovima
        public static byte[] EncodeBcdNumber(string phone, out byte tonNpi, out byte bcdByteLength)
        {
            // 0x91 = međunarodni format (+381...), 0x81 = lokalni format (064...)
            tonNpi = phone.StartsWith("+") ? (byte)0x91 : (byte)0x81;
            string clean = phone.TrimStart('+');

            // Izračunavamo koliko bajtova zauzimaju cifre (2 cifre po bajtu)
            int numDigits = clean.Length;
            int digitBytes = (numDigits + 1) / 2;

            // bcdByteLength uključuje 1 bajt za TON/NPI + bajtove samih cifara
            bcdByteLength = (byte)(digitBytes + 1);

            byte[] result = new byte[10]; // Maksimalno 10 bajtova za broj u EF_ADN
            for (int i = 0; i < result.Length; i++) result[i] = 0xFF;

            for (int i = 0; i < numDigits && i < 20; i += 2)
            {
                int lo = CharToBcdNibble(clean[i]);
                int hi = (i + 1 < numDigits) ? CharToBcdNibble(clean[i + 1]) : 0x0F;
                result[i / 2] = (byte)((hi << 4) | lo);
            }
            return result;
        }

        private static int CharToBcdNibble(char c) => c switch
        {
            >= '0' and <= '9' => c - '0',
            '*' => 0x0A,
            '#' => 0x0B,
            _ => 0x0F
        };

        // Pakuje običan ASCII tekst u 7-bitni GSM septet niz (8 karaktera staje u 7 bajtova)
        public static byte[] EncodeGsm7Bit(string text, out byte septetCount)
        {
            septetCount = (byte)Math.Min(text.Length, 160);
            int byteLen = (septetCount * 7 + 7) / 8;
            byte[] packed = new byte[byteLen];

            for (int i = 0; i < septetCount; i++)
            {
                byte c = (byte)(text[i] & 0x7F);
                if (text[i] == '@') c = 0x00;
                else if (text[i] == '$') c = 0x02;
                else if (text[i] == '_') c = 0x11;

                int bitOffset = i * 7;
                int byteIdx = bitOffset / 8;
                int shift = bitOffset % 8;

                packed[byteIdx] |= (byte)(c << shift);
                if (shift > 1 && byteIdx + 1 < byteLen)
                {
                    packed[byteIdx + 1] |= (byte)(c >> (8 - shift));
                }
            }
            return packed;
        }

        // Pakuje trenutni DateTime u 7-bajtni GSM PDU Timestamp (YY MM DD HH MM SS TZ)
        public static byte[] EncodeGsmTimestamp(DateTime dt)
        {
            byte ToSwappedBcd(int val) => (byte)(((val % 10) << 4) | (val / 10));

            return new byte[]
            {
                ToSwappedBcd(dt.Year % 100), // Godina (npr. 26 za 2026)
                ToSwappedBcd(dt.Month),      // Mesec
                ToSwappedBcd(dt.Day),        // Dan
                ToSwappedBcd(dt.Hour),       // Sat
                ToSwappedBcd(dt.Minute),     // Minut
                ToSwappedBcd(dt.Second),     // Sekund
                0x04                         // Vremenska zona (+1h CET = 4 četvrtine sata)
            };
        }

        public static SmsMessage? ParseSmsPdu(int slot, byte[] rec, int recLen)
        {
            try
            {
                int statusByte = rec[0];
                int pos = 1;
                int smscLen = rec[pos++];
                pos += smscLen;

                byte pduType = rec[pos++];
                int mti = pduType & 0x03;
                bool hasUdh = (pduType & 0x40) != 0;

                if (mti == 0) // SMS-DELIVER (Primljena poruka)
                {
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
                    DateTime.TryParse(dateStr, out DateTime parsedDate);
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

                    return new SmsMessage
                    {
                        Slot = slot,
                        Timestamp = parsedDate,
                        TimestampText = dateStr,
                        SenderNumber = sender,
                        Text = text,
                        IsUnread = (statusByte == 0x03),
                        IsOutgoing = false
                    };
                }
                else if (mti == 1) // SMS-SUBMIT (Poslata poruka)
                {
                    byte mr = rec[pos++]; // Message Reference
                    int destLen = rec[pos++];
                    byte destType = rec[pos++];
                    int destBytes = (destLen + 1) / 2;

                    string recipient = ((destType & 0x70) == 0x50)
                        ? DecodeGsm7Bit(rec, pos, (destLen * 4) / 7, 0)
                        : ((destType == 0x91 ? "+" : "") + SwapDigits(rec, pos, destBytes));
                    pos += destBytes;

                    byte pid = rec[pos++];
                    byte dcs = rec[pos++];

                    // Validity Period Format (bitovi 4 i 3 u pduType)
                    int vpf = (pduType >> 3) & 0x03;
                    if (vpf == 2) pos += 1;      // Relativni VP (1 bajt)
                    else if (vpf == 3) pos += 7; // Apsolutni VP (7 bajtova)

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

                    return new SmsMessage
                    {
                        Slot = slot,
                        Timestamp = DateTime.MaxValue, // Poslate nemaju mrežni timestamp u PDU
                        TimestampText = "Poslata poruka (bez mrežnog vremena)",
                        SenderNumber = recipient,
                        Text = text,
                        IsUnread = false,
                        IsOutgoing = true
                    };
                }
                return null;
            }
            catch
            {
                return null;
            }
        }
    }
}
