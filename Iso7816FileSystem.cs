using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SimCardReader
{
    public class Iso7816FileSystem
    {
        private readonly SmartCardConnection _card;

        public Iso7816FileSystem(SmartCardConnection card)
        {
            _card = card;
        }

        public SimDumpResult ReadFullCardData()
        {
            var result = new SimDumpResult();

            // 1. [3F00] Master File
            SelectFile(0x3F, 0x00);
            byte[] iccidRaw = ReadTransparentEf(0x2F, 0xE2);
            if (iccidRaw != null)
            {
                result.Iccid = GsmDecoders.DecodeBcd(iccidRaw, 0, iccidRaw.Length).TrimEnd('F');
            }

            // 2. [7F20] DF_GSM
            SelectFile(0x3F, 0x00);
            byte[] selGsm = SelectFile(0x7F, 0x20);
            if (selGsm.Length >= 2 && selGsm[0] == 0x9F)
            {
                byte[] spn = ReadTransparentEf(0x6F, 0x46);
                if (spn != null && spn.Length > 1)
                    result.OperatorName = Encoding.ASCII.GetString(spn, 1, spn.Length - 1).Replace("\xFF", "").Replace("?", "").Trim();

                byte[] imsiRaw = ReadTransparentEf(0x6F, 0x07);
                if (imsiRaw != null && imsiRaw.Length >= 9)
                    result.Imsi = GsmDecoders.DecodeBcd(imsiRaw, 1, 8).Substring(1);

                byte[] loci = ReadTransparentEf(0x6F, 0x7E);
                if (loci != null && loci.Length >= 11)
                {
                    string mcc = $"{loci[4] & 0x0F}{loci[4] >> 4}{loci[5] & 0x0F}";
                    string mnc = $"{loci[6] & 0x0F}{loci[6] >> 4}";
                    int lac = (loci[7] << 8) | loci[8];
                    result.LocationInfo = $"MCC={mcc}, MNC={mnc}, LAC={lac} (0x{lac:X4})";
                }

                byte[] kc = ReadTransparentEf(0x6F, 0x20);
                if (kc != null) result.KcKey = BitConverter.ToString(kc);

                byte[] kcGprs = ReadTransparentEf(0x6F, 0x52);
                if (kcGprs != null) result.KcGprsKey = BitConverter.ToString(kcGprs);

                result.ForbiddenNetworks = ParsePlmnList(ReadTransparentEf(0x6F, 0x7B), 3);
                result.PreferredNetworks = ParsePlmnList(ReadTransparentEf(0x6F, 0x30), 3);
            }

            // 3. [7F10] DF_TELECOM
            SelectFile(0x3F, 0x00);
            byte[] selTel = SelectFile(0x7F, 0x10);
            if (selTel.Length >= 2 && selTel[0] == 0x9F)
            {
                ReadPhonebook(result);
                ReadLastDialed(result);
                ReadSmsMessages(result);
            }

            // 4. Uparivanje brojeva iz SMS poruka sa učitanim imenikom
            var contactLookup = new Dictionary<string, string>();
            foreach (var c in result.Contacts)
            {
                string norm = GsmDecoders.NormalizePhoneNumber(c.Number);
                if (!string.IsNullOrEmpty(norm) && !contactLookup.ContainsKey(norm))
                {
                    contactLookup[norm] = c.Name;
                }
            }

            foreach (var msg in result.Messages)
            {
                string normSender = GsmDecoders.NormalizePhoneNumber(msg.SenderNumber);
                if (!string.IsNullOrEmpty(normSender) && contactLookup.TryGetValue(normSender, out string foundName))
                {
                    msg.ContactName = foundName;
                }
            }

            // Sortiranje poruka hronološki
            result.Messages = result.Messages.OrderBy(m => m.Timestamp).ToList();
            return result;
        }

        private void ReadPhonebook(SimDumpResult result)
        {
            byte[] selAdn = SelectFile(0x6F, 0x3A);
            if (selAdn.Length < 2 || selAdn[0] != 0x9F) return;

            byte[] meta = _card.SendApdu(0xA0, 0xC0, 0x00, 0x00, selAdn[1]);
            byte recLen = meta[14];
            int totalRecs = ((meta[2] << 8) | meta[3]) / recLen;
            int nameLen = recLen - 14;

            for (int r = 1; r <= totalRecs; r++)
            {
                byte[] rec = _card.SendApdu(0xA0, 0xB2, (byte)r, 0x04, recLen);
                if (rec.Length >= recLen + 2 && rec[recLen] == 0x90 && rec[0] != 0xFF)
                {
                    string name = Encoding.ASCII.GetString(rec, 0, nameLen).Replace("\xFF", "").Replace("?", "").Trim();
                    byte numBytes = rec[nameLen];
                    string num = (numBytes > 1 && numBytes <= 11) ? GsmDecoders.DecodeBcd(rec, nameLen + 2, numBytes - 1) : "";
                    if (rec[nameLen + 1] == 0x91 && !string.IsNullOrEmpty(num)) num = "+" + num;
                    result.Contacts.Add((name, num));
                }
            }
        }

        private void ReadLastDialed(SimDumpResult result)
        {
            byte[] selLnd = SelectFile(0x6F, 0x44);
            if (selLnd.Length < 2 || selLnd[0] != 0x9F) return;

            byte[] meta = _card.SendApdu(0xA0, 0xC0, 0x00, 0x00, selLnd[1]);
            byte recLen = meta[14];
            int total = ((meta[2] << 8) | meta[3]) / recLen;
            int nameLen = recLen - 14;

            for (int r = 1; r <= total; r++)
            {
                byte[] rec = _card.SendApdu(0xA0, 0xB2, (byte)r, 0x04, recLen);
                if (rec.Length >= recLen + 2 && rec[recLen] == 0x90 && rec[nameLen] != 0xFF && rec[nameLen] > 0)
                {
                    byte numBytes = rec[nameLen];
                    string num = GsmDecoders.DecodeBcd(rec, nameLen + 2, numBytes - 1);
                    if (rec[nameLen + 1] == 0x91) num = "+" + num;
                    result.LastDialed.Add(num);
                }
            }
        }

        private void ReadSmsMessages(SimDumpResult result)
        {
            byte[] selSms = SelectFile(0x6F, 0x3C);
            if (selSms.Length < 2 || selSms[0] != 0x9F) return;

            byte[] meta = _card.SendApdu(0xA0, 0xC0, 0x00, 0x00, selSms[1]);
            byte recLen = meta[14];
            int totalSms = ((meta[2] << 8) | meta[3]) / recLen;

            for (int r = 1; r <= totalSms; r++)
            {
                byte[] rec = _card.SendApdu(0xA0, 0xB2, (byte)r, 0x04, recLen);
                if (rec.Length >= recLen + 2 && rec[recLen] == 0x90 && rec[0] != 0x00)
                {
                    var sms = GsmDecoders.ParseSmsPdu(r, rec, recLen);
                    if (sms != null) result.Messages.Add(sms);
                }
            }
        }

        private byte[] SelectFile(byte hi, byte lo) => _card.SendApdu(0xA0, 0xA4, 0x00, 0x00, 0x02, hi, lo);

        private byte[] ReadTransparentEf(byte fileHi, byte fileLo)
        {
            byte[] sel = SelectFile(fileHi, fileLo);
            if (sel.Length < 2 || sel[0] != 0x9F) return null;

            byte[] meta = _card.SendApdu(0xA0, 0xC0, 0x00, 0x00, sel[1]);
            if (meta.Length < 4) return null;

            int size = (meta[2] << 8) | meta[3];
            if (size <= 0 || size > 255) size = 255;

            byte[] data = _card.SendApdu(0xA0, 0xB0, 0x00, 0x00, (byte)size);
            if (data.Length >= size + 2 && data[size] == 0x90)
            {
                byte[] res = new byte[size];
                Array.Copy(data, res, size);
                return res;
            }
            return null;
        }

        private static List<string> ParsePlmnList(byte[] data, int step)
        {
            var list = new List<string>();
            if (data == null) return list;
            for (int i = 0; i + 2 < data.Length; i += step)
            {
                if (data[i] == 0xFF && data[i + 1] == 0xFF && data[i + 2] == 0xFF) continue;
                string mcc = $"{data[i] & 0x0F}{data[i] >> 4}{data[i + 1] & 0x0F}";
                int mnc3 = data[i + 1] >> 4;
                string mnc = $"{data[i + 2] & 0x0F}{data[i + 2] >> 4}{(mnc3 == 0x0F ? "" : mnc3.ToString())}";
                list.Add($"{mcc}-{mnc}");
            }
            return list;
        }
    }
}
