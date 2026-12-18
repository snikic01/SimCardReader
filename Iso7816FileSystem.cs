using System;
using System.Collections.Generic;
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

        public void ReadMasterFile()
        {
            Console.WriteLine("\n--- [3F00] MASTER FILE (MF) ---");
            SelectFile(0x3F, 0x00);

            byte[] iccidRaw = ReadTransparentEf(0x2F, 0xE2);
            if (iccidRaw != null)
            {
                string iccid = GsmDecoders.DecodeBcd(iccidRaw, 0, iccidRaw.Length).TrimEnd('F');
                Console.WriteLine($"[+] ICCID Serijski broj : {iccid}");
            }
        }

        public void ReadGsmDirectory()
        {
            Console.WriteLine("\n--- [7F20] DF_GSM SISTEMSKI REGISTRI ---");
            SelectFile(0x3F, 0x00);
            byte[] selGsm = SelectFile(0x7F, 0x20);
            if (selGsm.Length < 2 || selGsm[0] != 0x9F)
            {
                Console.WriteLine("[-] DF_GSM (7F20) nije dostupan na ovoj kartici.");
                return;
            }

            byte[] spn = ReadTransparentEf(0x6F, 0x46);
            if (spn != null && spn.Length > 1)
            {
                string operatorName = Encoding.ASCII.GetString(spn, 1, spn.Length - 1).Replace("\xFF", "").Replace("?", "").Trim();
                Console.WriteLine($"[+] Operater (SPN)      : {operatorName}");
            }

            byte[] imsiRaw = ReadTransparentEf(0x6F, 0x07);
            if (imsiRaw != null && imsiRaw.Length >= 9)
            {
                string imsi = GsmDecoders.DecodeBcd(imsiRaw, 1, 8).Substring(1);
                Console.WriteLine($"[+] IMSI Pretplatnika   : {imsi}");
            }
            else
            {
                Console.WriteLine("[-] IMSI (6F07)         : Zasticen PIN1 kodom ili nedostupan");
            }

            byte[] loci = ReadTransparentEf(0x6F, 0x7E);
            if (loci != null && loci.Length >= 11)
            {
                string mcc = $"{loci[4] & 0x0F}{loci[4] >> 4}{loci[5] & 0x0F}";
                string mnc = $"{loci[6] & 0x0F}{loci[6] >> 4}";
                int lac = (loci[7] << 8) | loci[8];
                Console.WriteLine($"[+] Lokacija (LOCI)     : MCC={mcc}, MNC={mnc}, LAC={lac} (0x{lac:X4}), Status=0x{loci[10]:X2}");
            }

            byte[] kc = ReadTransparentEf(0x6F, 0x20);
            if (kc != null) Console.WriteLine($"[+] GSM Kljuci (Kc)     : {BitConverter.ToString(kc)}");

            byte[] kcGprs = ReadTransparentEf(0x6F, 0x52);
            if (kcGprs != null) Console.WriteLine($"[+] GPRS Kljuci (KcGPRS): {BitConverter.ToString(kcGprs)}");

            PrintPlmnList("Zabranjene mreze (FPLMN)", ReadTransparentEf(0x6F, 0x7B), 3);
            PrintPlmnList("Preferirane mreze (PLMN)", ReadTransparentEf(0x6F, 0x30), 3);
        }

        public void ReadTelecomDirectory()
        {
            Console.WriteLine("\n--- [7F10] DF_TELECOM (IMENIK, POZIVI, SMS) ---");
            SelectFile(0x3F, 0x00);
            byte[] selTel = SelectFile(0x7F, 0x10);
            if (selTel.Length < 2 || selTel[0] != 0x9F) return;

            ReadPhonebook();
            ReadLastDialedNumbers();
            ReadSmsMessages();
        }

        private void ReadPhonebook()
        {
            byte[] selAdn = SelectFile(0x6F, 0x3A);
            if (selAdn.Length < 2 || selAdn[0] != 0x9F) return;

            byte[] meta = _card.SendApdu(0xA0, 0xC0, 0x00, 0x00, selAdn[1]);
            byte recLen = meta[14];
            int totalRecs = ((meta[2] << 8) | meta[3]) / recLen;
            int nameLen = recLen - 14;

            Console.WriteLine($"\n[+] Kontakti (EF_ADN - ukupno slotova: {totalRecs}):");
            for (int r = 1; r <= totalRecs; r++)
            {
                byte[] rec = _card.SendApdu(0xA0, 0xB2, (byte)r, 0x04, recLen);
                if (rec.Length >= recLen + 2 && rec[recLen] == 0x90 && rec[0] != 0xFF)
                {
                    string name = Encoding.ASCII.GetString(rec, 0, nameLen).Replace("\xFF", "").Replace("?", "").Trim();
                    byte numBytes = rec[nameLen];
                    string num = (numBytes > 1 && numBytes <= 11) ? GsmDecoders.DecodeBcd(rec, nameLen + 2, numBytes - 1) : "";
                    if (rec[nameLen + 1] == 0x91 && !string.IsNullOrEmpty(num)) num = "+" + num;
                    Console.WriteLine($"    #{r:D3}: {name} -> {num}");
                }
            }
        }

        private void ReadLastDialedNumbers()
        {
            byte[] selLnd = SelectFile(0x6F, 0x44);
            if (selLnd.Length < 2 || selLnd[0] != 0x9F) return;

            byte[] meta = _card.SendApdu(0xA0, 0xC0, 0x00, 0x00, selLnd[1]);
            byte recLen = meta[14];
            int total = ((meta[2] << 8) | meta[3]) / recLen;
            int nameLen = recLen - 14;

            Console.WriteLine($"\n[+] Poslednji odlazni pozivi (EF_LND - slotova: {total}):");
            for (int r = 1; r <= total; r++)
            {
                byte[] rec = _card.SendApdu(0xA0, 0xB2, (byte)r, 0x04, recLen);
                if (rec.Length >= recLen + 2 && rec[recLen] == 0x90 && rec[nameLen] != 0xFF && rec[nameLen] > 0)
                {
                    byte numBytes = rec[nameLen];
                    string num = GsmDecoders.DecodeBcd(rec, nameLen + 2, numBytes - 1);
                    if (rec[nameLen + 1] == 0x91) num = "+" + num;
                    Console.WriteLine($"    Poziv #{r}: {num}");
                }
            }
        }

        private void ReadSmsMessages()
        {
            byte[] selSms = SelectFile(0x6F, 0x3C);
            if (selSms.Length < 2 || selSms[0] != 0x9F) return;

            byte[] meta = _card.SendApdu(0xA0, 0xC0, 0x00, 0x00, selSms[1]);
            byte recLen = meta[14];
            int totalSms = ((meta[2] << 8) | meta[3]) / recLen;

            Console.WriteLine($"\n[+] SMS Poruke (EF_SMS - ukupno slotova: {totalSms}):");
            for (int r = 1; r <= totalSms; r++)
            {
                byte[] rec = _card.SendApdu(0xA0, 0xB2, (byte)r, 0x04, recLen);
                if (rec.Length >= recLen + 2 && rec[recLen] == 0x90 && rec[0] != 0x00)
                {
                    GsmDecoders.PrintDecodedSmsPdu(r, rec, recLen);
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
                byte[] result = new byte[size];
                Array.Copy(data, result, size);
                return result;
            }
            return null;
        }

        private static void PrintPlmnList(string label, byte[] data, int step)
        {
            if (data == null) return;
            var list = new List<string>();
            for (int i = 0; i + 2 < data.Length; i += step)
            {
                if (data[i] == 0xFF && data[i + 1] == 0xFF && data[i + 2] == 0xFF) continue;
                string mcc = $"{data[i] & 0x0F}{data[i] >> 4}{data[i + 1] & 0x0F}";
                int mnc3 = data[i + 1] >> 4;
                string mnc = $"{data[i + 2] & 0x0F}{data[i + 2] >> 4}{(mnc3 == 0x0F ? "" : mnc3.ToString())}";
                list.Add($"{mcc}-{mnc}");
            }
            Console.WriteLine($"[+] {label,-25}: {(list.Count > 0 ? string.Join(", ", list) : "Prazno")}");
        }
    }
}
