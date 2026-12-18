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

        private void DetectCardProtocol()
        {
            // 1. Proveri da li kartica podržava moderni ISO 7816-4 (Cla = 0x00) za Master File (3F00)
            byte[] mfSelect = _card.SendApdu(0x00, 0xA4, 0x00, 0x04, 0x02, 0x3F, 0x00);
            if (mfSelect.Length >= 2 && (mfSelect[0] == 0x90 || mfSelect[0] == 0x61))
            {
                _card.Cla = 0x00;
                // Pokušaj i izbor USIM apleta (AID: A0 00 00 00 87 10 02)
                _card.SendApdu(0x00, 0xA4, 0x04, 0x00, 0x07, 0xA0, 0x00, 0x00, 0x00, 0x87, 0x10, 0x02);
            }
            else
            {
                _card.Cla = 0xA0; // Starija 2G GSM kartica
            }
        }
        public bool IsPinRequired(out int remainingAttempts)
        {
            remainingAttempts = 3;
            DetectCardProtocol();

            // Provera direktno preko VERIFY statusa bez trošenja pokušaja
            int attempts = _card.GetRemainingPinAttempts();
            if (attempts >= 0)
            {
                remainingAttempts = attempts;
                return true;
            }

            // Dodatna provera pokušajem čitanja IMSI fajla
            SelectFile(0x3F, 0x00);
            if (_card.Cla == 0xA0) SelectFile(0x7F, 0x20);
            else DetectCardProtocol();

            byte[] selImsi = SelectFile(0x6F, 0x07);
            if (selImsi.Length >= 2 && (selImsi[0] == 0x9F || selImsi[0] == 0x61 || selImsi[0] == 0x90))
            {
                byte[] testRead = _card.SendApdu(_card.Cla, 0xB0, 0x00, 0x00, 0x01);
                if (testRead.Length >= 2 && ((testRead[0] == 0x98 && testRead[1] == 0x04) || (testRead[0] == 0x69 && testRead[1] == 0x82)))
                {
                    return true;
                }
            }
            return false;
        }

        public SimDumpResult ReadFullCardData()
        {
            var result = new SimDumpResult();
            DetectCardProtocol();

            // 1. [3F00] Master File (ICCID)
            SelectFile(0x3F, 0x00);
            byte[]? iccidRaw = ReadTransparentEf(0x2F, 0xE2);
            if (iccidRaw != null)
            {
                result.Iccid = GsmDecoders.DecodeBcd(iccidRaw, 0, iccidRaw.Length).TrimEnd('F');
            }

            // 2. [7F20] DF_GSM ili USIM ADF
            bool hasNetworkDir = false;
            if (_card.Cla == 0xA0)
            {
                SelectFile(0x3F, 0x00);
                byte[] selGsm = SelectFile(0x7F, 0x20);
                hasNetworkDir = selGsm.Length >= 2 && selGsm[0] == 0x9F;
            }
            else
            {
                DetectCardProtocol(); // Ponovo selektuje USIM ADF
                hasNetworkDir = true;
            }

            if (hasNetworkDir)
            {
                byte[]? spn = ReadTransparentEf(0x6F, 0x46);
                if (spn != null && spn.Length > 1)
                    result.OperatorName = Encoding.ASCII.GetString(spn, 1, spn.Length - 1).Replace("\xFF", "").Replace("?", "").Trim();

                byte[]? imsiRaw = ReadTransparentEf(0x6F, 0x07);
                if (imsiRaw != null && imsiRaw.Length >= 9)
                    result.Imsi = GsmDecoders.DecodeBcd(imsiRaw, 1, 8).Substring(1);

                byte[]? loci = ReadTransparentEf(0x6F, 0x7E);
                if (loci != null && loci.Length >= 11)
                {
                    string mcc = $"{loci[4] & 0x0F}{loci[4] >> 4}{loci[5] & 0x0F}";
                    string mnc = $"{loci[6] & 0x0F}{loci[6] >> 4}";
                    int lac = (loci[7] << 8) | loci[8];
                    result.LocationInfo = $"MCC={mcc}, MNC={mnc}, LAC={lac} (0x{lac:X4})";
                }

                byte[]? kc = ReadTransparentEf(0x6F, 0x20);
                if (kc != null) result.KcKey = BitConverter.ToString(kc);

                byte[]? kcGprs = ReadTransparentEf(0x6F, 0x52);
                if (kcGprs != null) result.KcGprsKey = BitConverter.ToString(kcGprs);

                result.ForbiddenNetworks = ParsePlmnList(ReadTransparentEf(0x6F, 0x7B), 3);
                result.PreferredNetworks = ParsePlmnList(ReadTransparentEf(0x6F, 0x30), 3);
            }

            // 3. [7F10] DF_TELECOM
            SelectFile(0x3F, 0x00);
            byte[] selTel = SelectFile(0x7F, 0x10);
            if (selTel.Length >= 2 && (selTel[0] == 0x9F || selTel[0] == 0x61 || selTel[0] == 0x90))
            {
                ReadPhonebook(result);
                ReadLastDialed(result);
                ReadSmsMessages(result);
            }

            // Uparivanje brojeva iz SMS poruka sa imenikom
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
                if (!string.IsNullOrEmpty(normSender) && contactLookup.TryGetValue(normSender, out string? foundName))
                {
                    msg.ContactName = foundName;
                }
            }

            result.Messages = result.Messages.OrderBy(m => m.Timestamp).ToList();
            return result;
        }

        private void ReadPhonebook(SimDumpResult result)
        {
            byte[] selAdn = SelectFile(0x6F, 0x3A);
            if (!TryGetRecordInfo(selAdn, out byte recLen, out int totalRecs)) return;
            int nameLen = recLen - 14;

            for (int r = 1; r <= totalRecs; r++)
            {
                byte[] rec = _card.SendApdu(_card.Cla, 0xB2, (byte)r, 0x04, recLen);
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
            if (!TryGetRecordInfo(selLnd, out byte recLen, out int total)) return;
            int nameLen = recLen - 14;

            for (int r = 1; r <= total; r++)
            {
                byte[] rec = _card.SendApdu(_card.Cla, 0xB2, (byte)r, 0x04, recLen);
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
            if (!TryGetRecordInfo(selSms, out byte recLen, out int totalSms)) return;

            for (int r = 1; r <= totalSms; r++)
            {
                byte[] rec = _card.SendApdu(_card.Cla, 0xB2, (byte)r, 0x04, recLen);
                if (rec.Length >= recLen + 2 && rec[recLen] == 0x90 && rec[0] != 0x00)
                {
                    var sms = GsmDecoders.ParseSmsPdu(r, rec, recLen);
                    if (sms != null) result.Messages.Add(sms);
                }
            }
        }

        private byte[] SelectFile(byte hi, byte lo)
        {
            if (_card.Cla == 0x00)
                return _card.SendApdu(0x00, 0xA4, 0x00, 0x04, 0x02, hi, lo);
            return _card.SendApdu(0xA0, 0xA4, 0x00, 0x00, 0x02, hi, lo);
        }

        private byte[]? ReadTransparentEf(byte fileHi, byte fileLo)
        {
            byte[] sel = SelectFile(fileHi, fileLo);
            if (sel.Length < 2 || (sel[0] != 0x9F && sel[0] != 0x61)) return null;

            byte[] meta = _card.SendApdu(_card.Cla, 0xC0, 0x00, 0x00, sel[1]);
            int size = ParseFileSize(meta);
            if (size <= 0 || size > 255) size = 255;

            byte[] data = _card.SendApdu(_card.Cla, 0xB0, 0x00, 0x00, (byte)size);
            if (data.Length >= size + 2 && data[size] == 0x90)
            {
                byte[] res = new byte[size];
                Array.Copy(data, res, size);
                return res;
            }
            return null;
        }

        private bool TryGetRecordInfo(byte[] selResponse, out byte recLen, out int totalRecords)
        {
            recLen = 0;
            totalRecords = 0;
            if (selResponse.Length < 2 || (selResponse[0] != 0x9F && selResponse[0] != 0x61)) return false;

            byte[] meta = _card.SendApdu(_card.Cla, 0xC0, 0x00, 0x00, selResponse[1]);
            if (_card.Cla == 0xA0 && meta.Length >= 15)
            {
                recLen = meta[14];
                int totalSize = (meta[2] << 8) | meta[3];
                totalRecords = recLen > 0 ? totalSize / recLen : 0;
                return totalRecords > 0;
            }
            // USIM FCP TLV parsiranje (tag 0x82 za descriptor)
            for (int i = 0; i + 5 < meta.Length; i++)
            {
            if (meta[i] == 0x82 && meta[i + 1] == 0x05)
            {
            recLen = meta[i + 5];
            totalRecords = meta[i + 6];
            return totalRecords > 0;
            }
    }
            return false;
}
                    private int ParseFileSize(byte[] meta)
        {
            if (_card.Cla == 0xA0 && meta.Length >= 4)
                return (meta[2] << 8) | meta[3];

            // USIM FCP TLV parsiranje (tag 0x80 za veličinu fajla)
            for (int i = 0; i + 3 < meta.Length; i++)
            {
                if (meta[i] == 0x80 && meta[i + 1] == 0x02)
                    return (meta[i + 2] << 8) | meta[i + 3];
            }
            return 0;
        }

        private static List<string> ParsePlmnList(byte[]? data, int step)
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
