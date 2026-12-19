using System;
using System.Text;

namespace SimCardReader
{
    public class Iso7816FileWriter
    {
        // Referenca na aktivnu vezu sa SmartCard čitačem
        private readonly SmartCardConnection _card;

        // Konstruktor prima već otvorenu konekciju ka kartici
        public Iso7816FileWriter(SmartCardConnection card)
        {
            _card = card;
        }

        // Upisuje novi kontakt u prvi slobodan slot imenika (EF_ADN - 6F3A)
        public bool WriteContact(string name, string phoneNumber, out string message)
        {
            // Ulazimo u glavni direktorijum kartice (3F00 -> Master File)
            SelectFile(0x3F, 0x00);

            // Ulazimo u Telecom direktorijum (7F10 -> DF_TELECOM) gde se čuvaju kontakti
            byte[] selTel = SelectFile(0x7F, 0x10);
            if (!IsSelectSuccess(selTel))
            {
                message = "Greška: DF_TELECOM (7F10) direktorijum nije dostupan.";
                return false;
            }

            // Selektujemo fajl imenika EF_ADN (6F3A)
            byte[] selAdn = SelectFile(0x6F, 0x3A);
            if (!IsSelectSuccess(selAdn))
            {
                message = "Greška: Fajl imenika EF_ADN (6F3A) nije pronađen.";
                return false;
            }

            // Šaljemo GET RESPONSE (0xC0) da saznamo veličinu jednog zapisa i ukupan broj mesta
            byte[] meta = _card.SendApdu(_card.Cla, 0xC0, 0x00, 0x00, selAdn[1]);
            if (!TryParseRecordMetadata(meta, out byte recLen, out int totalRecords))
            {
                message = "Greška: Neuspešno čitanje strukture imenika.";
                return false;
            }

            // Tražimo prvi slobodan slot u imeniku (slot čiji prvi bajt počinje sa 0xFF)
            int freeSlot = -1;
            for (int r = 1; r <= totalRecords; r++)
            {
                // Čitamo r-ti zapis komandom READ RECORD (0xB2)
                byte[] rec = _card.SendApdu(_card.Cla, 0xB2, (byte)r, 0x04, recLen);
                if (rec.Length >= recLen + 2 && rec[recLen] == 0x90 && rec[0] == 0xFF)
                {
                    freeSlot = r; // Pronašli smo slobodno mesto!
                    break;
                }
            }

            if (freeSlot == -1)
            {
                message = "Imenik na SIM kartici je potpuno pun!";
                return false;
            }

            // Pripremamo niz bajtova tačne dužine jednog zapisa (obično 34 bajta)
            byte[] recordData = new byte[recLen];
            // Popunjavamo ceo niz sa 0xFF (standardna vrednost za prazan prostor na SIM-u)
            for (int i = 0; i < recLen; i++) recordData[i] = 0xFF;

            // Prvih (recLen - 14) bajtova je rezervisano za ime kontakta (npr. 20 bajtova)
            int nameMaxLen = recLen - 14;
            byte[] nameBytes = Encoding.ASCII.GetBytes(name);
            int copyLen = Math.Min(nameBytes.Length, nameMaxLen);
            // Kopiramo ASCII bajtove imena na početak zapisa
            Array.Copy(nameBytes, 0, recordData, 0, copyLen);

            // Kodiramo broj telefona u BCD format sa obrnutim ciframa
            byte[] bcdPhone = GsmDecoders.EncodeBcdNumber(phoneNumber, out byte tonNpi, out byte bcdLen);
            // Upisujemo dužinu BCD broja (uključujući TON/NPI bajt)
            recordData[nameMaxLen] = bcdLen;
            // Upisujemo tip broja (0x91 za međunarodni '+', 0x81 za lokalni)
            recordData[nameMaxLen + 1] = tonNpi;
            // Upisujemo same BCD bajtove broja telefona
            Array.Copy(bcdPhone, 0, recordData, nameMaxLen + 2, 10);

            // Sklapamo APDU komandu UPDATE RECORD (INS = 0xDC, P1 = broj slota, P2 = 0x04 apsolutni mod)
            byte[] updateCmd = new byte[5 + recLen];
            updateCmd[0] = _card.Cla;       // Klasa komande (0xA0 za GSM ili 0x00 za USIM)
            updateCmd[1] = 0xDC;            // Instrukcija UPDATE RECORD
            updateCmd[2] = (byte)freeSlot;  // Redni broj slota u koji upisujemo (1..250)
            updateCmd[3] = 0x04;            // Režim: 0x04 = direktno adresiranje po broju zapisa
            updateCmd[4] = recLen;          // Dužina podataka koji slede (Lc)
            Array.Copy(recordData, 0, updateCmd, 5, recLen);

            // Šaljemo komandu kartici i proveravamo da li vraća status uspeha 90 00
            byte[] writeRes = _card.SendApdu(updateCmd);
            if (writeRes.Length >= 2 && writeRes[0] == 0x90 && writeRes[1] == 0x00)
            {
                message = $"Kontakt '{name}' uspešno upisan u slot #{freeSlot}!";
                return true;
            }

            message = $"Kartica je odbila upis kontakta (Status: {BitConverter.ToString(writeRes)}).";
            return false;
        }

        // Upisuje novu SMS poruku sa trenutnim timestamp-om u prvi slobodan slot (EF_SMS - 6F3C)
        public bool WriteSmsMessage(string senderNumber, string text, DateTime timestamp, out string message)
        {
            // Ulazimo u 3F00 -> 7F10 (DF_TELECOM)
            SelectFile(0x3F, 0x00);
            byte[] selTel = SelectFile(0x7F, 0x10);
            if (!IsSelectSuccess(selTel))
            {
                message = "Greška: DF_TELECOM (7F10) nije dostupan.";
                return false;
            }

            // Selektujemo fajl za SMS poruke EF_SMS (6F3C)
            byte[] selSms = SelectFile(0x6F, 0x3C);
            if (!IsSelectSuccess(selSms))
            {
                message = "Greška: Fajl poruka EF_SMS (6F3C) nije pronađen.";
                return false;
            }

            // Čitamo metapodatke SMS fajla (obično 35 slotova po 176 bajtova)
            byte[] meta = _card.SendApdu(_card.Cla, 0xC0, 0x00, 0x00, selSms[1]);
            if (!TryParseRecordMetadata(meta, out byte recLen, out int totalSlots))
            {
                message = "Greška: Neuspešno čitanje strukture SMS memorije.";
                return false;
            }

            // Tražimo prvi slobodan SMS slot (prvi bajt == 0x00 ili 0xFF)
            int freeSlot = -1;
            for (int r = 1; r <= totalSlots; r++)
            {
                byte[] rec = _card.SendApdu(_card.Cla, 0xB2, (byte)r, 0x04, recLen);
                if (rec.Length >= recLen + 2 && rec[recLen] == 0x90 && (rec[0] == 0x00 || rec[0] == 0xFF))
                {
                    freeSlot = r;
                    break;
                }
            }

            if (freeSlot == -1)
            {
                message = "SMS memorija na kartici je puna (svih 35 slotova je zauzeto)!";
                return false;
            }

            // Kreiramo ceo zapis od 176 bajtova i inicijalizujemo ga na 0xFF
            byte[] smsRecord = new byte[recLen];
            for (int i = 0; i < recLen; i++) smsRecord[i] = 0xFF;

            int pos = 0;
            // Bajt 0: Status poruke (0x01 = pročitana primljena poruka, tako da je odmah vidljiva sa timestamp-om)
            smsRecord[pos++] = 0x01;

            // Bajt 1: Dužina SMSC centra (0x00 = koristi podrazumevani centar mreže)
            smsRecord[pos++] = 0x00;

            // Bajt 2: PDU-Type = 0x04 (SMS-DELIVER, bez zaglavlja, podržava timestamp)
            smsRecord[pos++] = 0x04;

            // Kodiramo broj pošiljaoca u BCD format
            byte[] bcdSender = GsmDecoders.EncodeBcdNumber(senderNumber, out byte tonNpi, out byte bcdLen);
            string cleanDigits = senderNumber.TrimStart('+');
            // Dužina adrese se izražava u broju cifara (polubajtova), ne bajtova!
            smsRecord[pos++] = (byte)cleanDigits.Length;
            // Tip adrese (0x91 = međunarodni '+', 0x81 = lokalni)
            smsRecord[pos++] = tonNpi;
            // Kopiramo samo onoliko bajtova koliko cifre zauzimaju
            int senderByteCount = (cleanDigits.Length + 1) / 2;
            Array.Copy(bcdSender, 0, smsRecord, pos, senderByteCount);
            pos += senderByteCount;

            // PID (Protocol Identifier) = 0x00 (standardni tekstualni SMS)
            smsRecord[pos++] = 0x00;
            // DCS (Data Coding Scheme) = 0x00 (7-bitni GSM alfabet)
            smsRecord[pos++] = 0x00;

            // Upisujemo 7 bajtova trenutnog datuma i vremena (Timestamp)
            byte[] tsBytes = GsmDecoders.EncodeGsmTimestamp(timestamp);
            Array.Copy(tsBytes, 0, smsRecord, pos, 7);
            pos += 7;

            // Pakujemo tekst poruke u 7-bitni GSM alfabet
            byte[] encodedText = GsmDecoders.EncodeGsm7Bit(text, out byte septetCount);
            // UDL (User Data Length) = broj karaktera (septeta) pre pakovanja
            smsRecord[pos++] = septetCount;

            // Kopiramo upakovane 7-bitne bajtove teksta u PDU zapis
            int maxSpace = recLen - pos;
            Array.Copy(encodedText, 0, smsRecord, pos, Math.Min(encodedText.Length, maxSpace));

            // Sklapamo APDU komandu UPDATE RECORD (0xDC) za upis SMS-a u slobodni slot
            byte[] updateCmd = new byte[5 + recLen];
            updateCmd[0] = _card.Cla;
            updateCmd[1] = 0xDC;
            updateCmd[2] = (byte)freeSlot;
            updateCmd[3] = 0x04;
            updateCmd[4] = recLen;
            Array.Copy(smsRecord, 0, updateCmd, 5, recLen);

            // Šaljemo komandu čipu na kartici
            byte[] writeRes = _card.SendApdu(updateCmd);
            if (writeRes.Length >= 2 && writeRes[0] == 0x90 && writeRes[1] == 0x00)
            {
                message = $"SMS poruka uspešno upisana u slot #{freeSlot} sa vremenom {timestamp:yyyy-MM-dd HH:mm:ss}!";
                return true;
            }

            message = $"Kartica je odbila upis poruke (Status: {BitConverter.ToString(writeRes)}).";
            return false;
        }

                // Izmena postojeće SMS poruke u tačno određenom slotu (1..totalSlots) sa novim tekstom i vremenom
        public bool EditSmsMessage(int slotNumber, string senderNumber, string newText, DateTime timestamp, out string message)
        {
            SelectFile(0x3F, 0x00);
            byte[] selTel = SelectFile(0x7F, 0x10);
            if (!IsSelectSuccess(selTel)) { message = "DF_TELECOM nije dostupan."; return false; }

            byte[] selSms = SelectFile(0x6F, 0x3C);
            if (!IsSelectSuccess(selSms)) { message = "EF_SMS fajl nije pronađen."; return false; }

            byte[] meta = _card.SendApdu(_card.Cla, 0xC0, 0x00, 0x00, selSms[1]);
            if (!TryParseRecordMetadata(meta, out byte recLen, out int totalSlots))
            {
                message = "Neuspešno čitanje strukture SMS memorije.";
                return false;
            }

            if (slotNumber < 1 || slotNumber > totalSlots)
            {
                message = $"Nevažeći broj slota! Dozvoljeno: 1 – {totalSlots}.";
                return false;
            }

            // Pakujemo novi PDU zapis sa novim tekstom i trenutnim vremenom
            byte[] smsRecord = BuildSmsPduRecord(recLen, senderNumber, newText, timestamp);

            // Šaljemo UPDATE RECORD (0xDC) direktno na izabrani slotNumber
            byte[] updateCmd = new byte[5 + recLen];
            updateCmd[0] = _card.Cla;
            updateCmd[1] = 0xDC;
            updateCmd[2] = (byte)slotNumber;
            updateCmd[3] = 0x04;
            updateCmd[4] = recLen;
            Array.Copy(smsRecord, 0, updateCmd, 5, recLen);

            byte[] res = _card.SendApdu(updateCmd);
            if (res.Length >= 2 && res[0] == 0x90 && res[1] == 0x00)
            {
                message = $"Poruka u slotu #{slotNumber} je uspešno izmenjena!";
                return true;
            }

            message = $"Kartica je odbila izmenu slota #{slotNumber} (Status: {BitConverter.ToString(res)}).";
            return false;
        }

        // Trajno briše pojedinačnu SMS poruku u zadatom slotu (prepisuje ceo zapis nulama/0xFF)
        public bool DeleteSmsMessage(int slotNumber, out string message)
        {
            SelectFile(0x3F, 0x00);
            if (!IsSelectSuccess(SelectFile(0x7F, 0x10))) { message = "DF_TELECOM nije dostupan."; return false; }

            byte[] selSms = SelectFile(0x6F, 0x3C);
            if (!IsSelectSuccess(selSms)) { message = "EF_SMS nije pronađen."; return false; }

            byte[] meta = _card.SendApdu(_card.Cla, 0xC0, 0x00, 0x00, selSms[1]);
            if (!TryParseRecordMetadata(meta, out byte recLen, out int totalSlots) || slotNumber < 1 || slotNumber > totalSlots)
            {
                message = "Nevažeći broj SMS slota.";
                return false;
            }

            // Prazan SMS zapis: prvi bajt = 0x00 (slobodan slot), ostali bajtovi = 0xFF (trajno brisanje teksta)
            byte[] emptyRecord = new byte[recLen];
            emptyRecord[0] = 0x00;
            for (int i = 1; i < recLen; i++) emptyRecord[i] = 0xFF;

            byte[] updateCmd = new byte[5 + recLen];
            updateCmd[0] = _card.Cla;
            updateCmd[1] = 0xDC;
            updateCmd[2] = (byte)slotNumber;
            updateCmd[3] = 0x04;
            updateCmd[4] = recLen;
            Array.Copy(emptyRecord, 0, updateCmd, 5, recLen);

            byte[] res = _card.SendApdu(updateCmd);
            if (res.Length >= 2 && res[0] == 0x90 && res[1] == 0x00)
            {
                message = $"SMS poruka u slotu #{slotNumber} je trajno obrisana!";
                return true;
            }

            message = $"Greška pri brisanju slota #{slotNumber} (Status: {BitConverter.ToString(res)}).";
            return false;
        }

        // HARD WIPE: Prepisuje sve slotove u SMS memoriji (6F3C), Imeniku (6F3A) i Pozivima (6F44)
        public bool HardWipeCard(out string report)
        {
            int wipedSms = 0, wipedContacts = 0, wipedCalls = 0;

            SelectFile(0x3F, 0x00);
            if (!IsSelectSuccess(SelectFile(0x7F, 0x10)))
            {
                report = "DF_TELECOM nije dostupan na ovoj kartici.";
                return false;
            }

            // 1. Brisanje svih SMS poruka (EF_SMS - 6F3C)
            byte[] selSms = SelectFile(0x6F, 0x3C);
            if (IsSelectSuccess(selSms))
            {
                byte[] meta = _card.SendApdu(_card.Cla, 0xC0, 0x00, 0x00, selSms[1]);
                if (TryParseRecordMetadata(meta, out byte recLen, out int totalSlots))
                {
                    byte[] blankSms = new byte[recLen];
                    blankSms[0] = 0x00;
                    for (int i = 1; i < recLen; i++) blankSms[i] = 0xFF;

                    for (int r = 1; r <= totalSlots; r++)
                    {
                        byte[] cmd = new byte[5 + recLen];
                        cmd[0] = _card.Cla; cmd[1] = 0xDC; cmd[2] = (byte)r; cmd[3] = 0x04; cmd[4] = recLen;
                        Array.Copy(blankSms, 0, cmd, 5, recLen);
                        byte[] res = _card.SendApdu(cmd);
                        if (res.Length >= 2 && res[0] == 0x90) wipedSms++;
                    }
                }
            }

            // 2. Brisanje svih kontakata iz imenika (EF_ADN - 6F3A)
            byte[] selAdn = SelectFile(0x6F, 0x3A);
            if (IsSelectSuccess(selAdn))
            {
                byte[] meta = _card.SendApdu(_card.Cla, 0xC0, 0x00, 0x00, selAdn[1]);
                if (TryParseRecordMetadata(meta, out byte recLen, out int totalContacts))
                {
                    byte[] blankContact = new byte[recLen];
                    for (int i = 0; i < recLen; i++) blankContact[i] = 0xFF;

                    for (int r = 1; r <= totalContacts; r++)
                    {
                        // Prvo proverimo da li je slot uopšte zauzet da ne bismo nepotrebno trošili EEPROM cikluse
                        byte[] check = _card.SendApdu(_card.Cla, 0xB2, (byte)r, 0x04, recLen);
                        if (check.Length >= recLen + 2 && check[0] == 0xFF) continue;

                        byte[] cmd = new byte[5 + recLen];
                        cmd[0] = _card.Cla; cmd[1] = 0xDC; cmd[2] = (byte)r; cmd[3] = 0x04; cmd[4] = recLen;
                        Array.Copy(blankContact, 0, cmd, 5, recLen);
                        byte[] res = _card.SendApdu(cmd);
                        if (res.Length >= 2 && res[0] == 0x90) wipedContacts++;
                    }
                }
            }

            // 3. Brisanje istorije poslednjih poziva (EF_LND - 6F44)
            byte[] selLnd = SelectFile(0x6F, 0x44);
            if (IsSelectSuccess(selLnd))
            {
                byte[] meta = _card.SendApdu(_card.Cla, 0xC0, 0x00, 0x00, selLnd[1]);
                if (TryParseRecordMetadata(meta, out byte recLen, out int totalCalls))
                {
                    byte[] blankCall = new byte[recLen];
                    for (int i = 0; i < recLen; i++) blankCall[i] = 0xFF;

                    for (int r = 1; r <= totalCalls; r++)
                    {
                        byte[] cmd = new byte[5 + recLen];
                        cmd[0] = _card.Cla; cmd[1] = 0xDC; cmd[2] = (byte)r; cmd[3] = 0x04; cmd[4] = recLen;
                        Array.Copy(blankCall, 0, cmd, 5, recLen);
                        byte[] res = _card.SendApdu(cmd);
                        if (res.Length >= 2 && res[0] == 0x90) wipedCalls++;
                    }
                }
            }

            report = $"HARD WIPE ZAVRŠEN!\n\n• Prebrisano SMS slotova: {wipedSms}\n• Obrisano kontakata: {wipedContacts}\n• Obrisano poziva: {wipedCalls}";
            return true;
        }

        // Pomoćna metoda koja pakuje tekst i vreme u binarni PDU zapis (koriste je WriteSmsMessage i EditSmsMessage)
        private byte[] BuildSmsPduRecord(byte recLen, string senderNumber, string text, DateTime timestamp)
        {
            byte[] smsRecord = new byte[recLen];
            for (int i = 0; i < recLen; i++) smsRecord[i] = 0xFF;

            int pos = 0;
            smsRecord[pos++] = 0x01; // Status: pročitana primljena poruka
            smsRecord[pos++] = 0x00; // SMSC dužina = 0
            smsRecord[pos++] = 0x04; // PDU-Type = SMS-DELIVER

            byte[] bcdSender = GsmDecoders.EncodeBcdNumber(senderNumber, out byte tonNpi, out _);
            string cleanDigits = senderNumber.TrimStart('+');
            smsRecord[pos++] = (byte)cleanDigits.Length;
            smsRecord[pos++] = tonNpi;

            int senderByteCount = (cleanDigits.Length + 1) / 2;
            Array.Copy(bcdSender, 0, smsRecord, pos, senderByteCount);
            pos += senderByteCount;

            smsRecord[pos++] = 0x00; // PID
            smsRecord[pos++] = 0x00; // DCS (7-bit GSM)

            byte[] tsBytes = GsmDecoders.EncodeGsmTimestamp(timestamp);
            Array.Copy(tsBytes, 0, smsRecord, pos, 7);
            pos += 7;

            byte[] encodedText = GsmDecoders.EncodeGsm7Bit(text, out byte septetCount);
            smsRecord[pos++] = septetCount;

            int maxSpace = recLen - pos;
            Array.Copy(encodedText, 0, smsRecord, pos, Math.Min(encodedText.Length, maxSpace));
            return smsRecord;
        }

        // Pomoćna metoda za izbor fajla/direktorijuma (SELECT 0xA4)
        private byte[] SelectFile(byte hi, byte lo)
        {
            if (_card.Cla == 0x00)
                return _card.SendApdu(0x00, 0xA4, 0x00, 0x04, 0x02, hi, lo);
                return _card.SendApdu(0xA0, 0xA4, 0x00, 0x00, 0x02, hi, lo);
        }
        // Proverava da li je odgovor na SELECT komandu uspešan (9F za GSM, 61/90 za USIM)
        private bool IsSelectSuccess(byte[] resp) =>
            resp.Length >= 2 && (resp[0] == 0x9F || resp[0] == 0x61 || resp[0] == 0x90);
            // Čita veličinu zapisa (recLen) i ukupan broj slotova iz GET RESPONSE odgovora
        private bool TryParseRecordMetadata(byte[] meta, out byte recLen, out int totalRecords)
        {
        recLen = 0;
        totalRecords = 0;
        if (_card.Cla == 0xA0 && meta.Length >= 15)
        {
            recLen = meta[14];
            int totalSize = (meta[2] << 8) | meta[3];
            totalRecords = recLen > 0 ? totalSize / recLen : 0;
        return totalRecords > 0;
        }
        for (int i = 0; i + 6 < meta.Length; i++)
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
    }
}