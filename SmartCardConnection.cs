using System;
using System.Runtime.InteropServices;

namespace SimCardReader
{
    public sealed class SmartCardConnection : IDisposable
    {
        [DllImport("winscard.dll")]
        private static extern int SCardEstablishContext(uint dwScope, IntPtr pvReserved1, IntPtr pvReserved2, out IntPtr phContext);

        [DllImport("winscard.dll", CharSet = CharSet.Unicode)]
        private static extern int SCardListReaders(IntPtr hContext, string? mszGroups, char[]? mszReaders, ref int pcchReaders);

        [DllImport("winscard.dll", CharSet = CharSet.Unicode)]
        private static extern int SCardConnect(IntPtr hContext, string szReader, uint dwShareMode, uint dwPreferredProtocols, out IntPtr phCard, out uint pdwActiveProtocol);

        [DllImport("winscard.dll")]
        private static extern int SCardTransmit(IntPtr hCard, IntPtr pioSendPci, byte[] pbSendBuffer, int cbSendLength, IntPtr pioRecvPci, byte[] pbRecvBuffer, ref int pcbRecvLength);

        [DllImport("winscard.dll")]
        private static extern int SCardDisconnect(IntPtr hCard, uint dwDisposition);

        [DllImport("winscard.dll")]
        private static extern int SCardReleaseContext(IntPtr hContext);

        private const uint SCARD_SCOPE_SYSTEM = 2;
        private const uint SCARD_SHARE_SHARED = 2;
        private const uint SCARD_PROTOCOL_T0 = 1;
        private const uint SCARD_PROTOCOL_T1 = 2;
        private const uint SCARD_LEAVE_CARD = 0;

        private IntPtr _context = IntPtr.Zero;
        private IntPtr _card = IntPtr.Zero;
        private IntPtr _pci = IntPtr.Zero;
        private byte _detectedPinRef = 0x01;

        public byte Cla { get; set; } = 0xA0; // 0xA0 za 2G GSM, 0x00 za 4G/5G USIM

        public bool ConnectFirstAvailableReader(out string? readerName, out string? error)
        {
            readerName = null;
            error = null;

            if (SCardEstablishContext(SCARD_SCOPE_SYSTEM, IntPtr.Zero, IntPtr.Zero, out _context) != 0)
            {
                error = "Neuspešno uspostavljanje PC/SC konteksta.";
                return false;
            }

            readerName = FindFirstReader();
            if (string.IsNullOrEmpty(readerName))
            {
                error = "Nije pronađen nijedan povezan SmartCard čitač.";
                return false;
            }

            int res = SCardConnect(_context, readerName, SCARD_SHARE_SHARED, SCARD_PROTOCOL_T0 | SCARD_PROTOCOL_T1, out _card, out uint activeProto);
            if (res != 0)
            {
                error = $"Greška pri povezivanju sa karticom (0x{res:X8}). Proverite da li je kartica ubačena.";
                return false;
            }

            _pci = Marshal.AllocHGlobal(8);
            Marshal.WriteInt32(_pci, (int)activeProto);
            Marshal.WriteInt32(_pci, 4, 8);
            return true;
        }

        public byte[] SendApdu(params byte[] command)
        {
            byte[] response = new byte[258];
            int recvLen = response.Length;

            int res = SCardTransmit(_card, _pci, command, command.Length, IntPtr.Zero, response, ref recvLen);
            if (res != 0) return Array.Empty<byte>();

            byte[] trimmed = new byte[recvLen];
            Array.Copy(response, trimmed, recvLen);
            return trimmed;
        }

                public int GetRemainingPinAttempts()
        {
            byte[] refs = Cla == 0x00 ? new byte[] { 0x01, 0x81, 0x0A } : new byte[] { 0x01 };
            foreach (byte pinRef in refs)
            {
                byte[] res = SendApdu(Cla, 0x20, 0x00, pinRef, 0x00);
                if (res.Length >= 2 && res[0] == 0x63 && (res[1] & 0xF0) == 0xC0)
                {
                    return res[1] & 0x0F;
                }
            }
            return -1;
        }

                public string ScanPinSlots()
        {
            var sb = new System.Text.StringBuilder();
            for (int r = 0; r <= 0xFF; r++)
            {
                byte[] res = SendApdu(0x00, 0x20, 0x00, (byte)r, 0x00);
                if (res.Length >= 2 && res[0] == 0x63 && (res[1] & 0xF0) == 0xC0)
                {
                    sb.AppendLine($"Slot 0x{r:X2} -> Preostalo pokušaja: {res[1] & 0x0F}");
                }
            }
            return sb.Length > 0 ? sb.ToString() : "Nije pronađen nijedan aktivan PIN slot.";
        }

        public bool VerifyPin(string pin, out int remainingAttempts, out string? error)
        {
            remainingAttempts = -1;
            error = null;

            if (string.IsNullOrWhiteSpace(pin) || pin.Length < 4 || pin.Length > 8)
            {
                error = "PIN mora imati između 4 i 8 cifara.";
                return false;
            }

            byte[] refs = Cla == 0x00 ? new byte[] { 0x01, 0x81, 0x0A } : new byte[] { 0x01 };
            byte[] lastRes = Array.Empty<byte>();

            foreach (byte pinRef in refs)
            {
                byte[] cmd = new byte[13];
                cmd[0] = Cla;
                cmd[1] = 0x20; // VERIFY
                cmd[2] = 0x00;
                cmd[3] = pinRef; // 0x01 (GSM), 0x81 (USIM Global PIN) ili 0x0A (USIM Local PIN)
                cmd[4] = 0x08;

                for (int i = 0; i < 8; i++)
                    cmd[5 + i] = i < pin.Length ? (byte)pin[i] : (byte)0xFF;

                byte[] res = SendApdu(cmd);
                lastRes = res;

                if (res.Length >= 2)
                {
                    if (res[0] == 0x90 && res[1] == 0x00) return true;

                    // Ako ova referenca ne postoji na kartici (6A 88), probaj sledeću bez trošenja pokušaja
                    if (res[0] == 0x6A && res[1] == 0x88) continue;

                    if (res[0] == 0x63 && (res[1] & 0xF0) == 0xC0)
                    {
                        remainingAttempts = res[1] & 0x0F;
                        error = remainingAttempts > 0
                            ? $"Pogrešan PIN! Preostalo pokušaja: {remainingAttempts}"
                            : "SIM kartica je ZAKLJUČANA (potreban PUK kod)!";
                        return false;
                    }
                    if (res[0] == 0x69 && res[1] == 0x83)
                    {
                        remainingAttempts = 0;
                        error = "PIN je blokiran (0 preostalih pokušaja). Potreban je PUK kod.";
                        return false;
                    }
                }
            }

            error = $"Neočekivan odgovor kartice: {BitConverter.ToString(lastRes)}";
            return false;
        }

                // Uključuje (enable = true, INS 0x28) ili isključuje (enable = false, INS 0x26) zahtev za PIN1
        public bool SetPinEnabled(bool enable, string currentPin, out int remainingAttempts, out string? error)
        {
            remainingAttempts = -1;
            error = null;

            if (string.IsNullOrWhiteSpace(currentPin) || currentPin.Length < 4 || currentPin.Length > 8)
            {
                error = "PIN mora imati između 4 i 8 cifara.";
                return false;
            }

            GetRemainingPinAttempts();

            byte[] cmd = new byte[13];
            cmd[0] = Cla;
            cmd[1] = enable ? (byte)0x28 : (byte)0x26; // 0x28 = ENABLE PIN, 0x26 = DISABLE PIN
            cmd[2] = 0x00;
            cmd[3] = _detectedPinRef;
            cmd[4] = 0x08;

            for (int i = 0; i < 8; i++)
                cmd[5 + i] = i < currentPin.Length ? (byte)currentPin[i] : (byte)0xFF;

            byte[] res = SendApdu(cmd);
            if (res.Length >= 2)
            {
                if (res[0] == 0x90 && res[1] == 0x00) return true;

                if (res[0] == 0x63 && (res[1] & 0xF0) == 0xC0)
                {
                    remainingAttempts = res[1] & 0x0F;
                    error = remainingAttempts > 0
                        ? $"Pogrešan PIN! Preostalo pokušaja: {remainingAttempts}"
                        : "SIM kartica je ZAKLJUČANA (potreban PUK kod)!";
                    return false;
                }
                if (res[0] == 0x69 && res[1] == 0x84 || (res[0] == 0x69 && res[1] == 0x85))
                {
                    error = enable
                        ? "PIN zaštita je već uključena na ovoj kartici."
                        : "PIN zaštita je već isključena na ovoj kartici.";
                    return false;
                }
            }

            error = $"Kartica je odbila komandu (Status: {BitConverter.ToString(res)}).";
            return false;
        }

        // Menja postojeći PIN1 kod u novi PIN1 (oba moraju imati 4–8 cifara)
        public bool ChangePin(string oldPin, string newPin, out int remainingAttempts, out string? error)
        {
            remainingAttempts = -1;
            error = null;

            if (string.IsNullOrWhiteSpace(oldPin) || oldPin.Length < 4 || oldPin.Length > 8 ||
                string.IsNullOrWhiteSpace(newPin) || newPin.Length < 4 || newPin.Length > 8)
            {
                error = "I stari i novi PIN moraju imati između 4 i 8 cifara.";
                return false;
            }

            GetRemainingPinAttempts();

            byte[] cmd = new byte[21];
            cmd[0] = Cla;
            cmd[1] = 0x24; // INS: CHANGE REFERENCE DATA
            cmd[2] = 0x00;
            cmd[3] = _detectedPinRef;
            cmd[4] = 0x10;

            for (int i = 0; i < 8; i++)
                cmd[5 + i] = i < oldPin.Length ? (byte)oldPin[i] : (byte)0xFF;

            for (int i = 0; i < 8; i++)
                cmd[13 + i] = i < newPin.Length ? (byte)newPin[i] : (byte)0xFF;

            byte[] res = SendApdu(cmd);
            if (res.Length >= 2)
            {
                if (res[0] == 0x90 && res[1] == 0x00) return true;

                if (res[0] == 0x63 && (res[1] & 0xF0) == 0xC0)
                {
                    remainingAttempts = res[1] & 0x0F;
                    error = remainingAttempts > 0
                        ? $"Pogrešan stari PIN! Preostalo pokušaja: {remainingAttempts}"
                        : "SIM kartica je ZAKLJUČANA (potreban PUK kod)!";
                    return false;
                }
                if (res[0] == 0x69 && res[1] == 0x85)
                {
                    error = "PIN zaštita je trenutno isključena na ovoj kartici (prvo je uključite).";
                    return false;
                }
            }

            error = $"Kartica je odbila promenu PIN-a (Status: {BitConverter.ToString(res)}).";
            return false;
        }

        private string? FindFirstReader()
        {
            int pcchReaders = 0;
            SCardListReaders(_context, null, null, ref pcchReaders);
            if (pcchReaders <= 2) return null;

            char[] mszReaders = new char[pcchReaders];
            if (SCardListReaders(_context, null, mszReaders, ref pcchReaders) != 0) return null;

            string[] readers = new string(mszReaders).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
            return readers.Length > 0 ? readers[0] : null;
        }

        public void Dispose()
        {
            if (_pci != IntPtr.Zero) { Marshal.FreeHGlobal(_pci); _pci = IntPtr.Zero; }
            if (_card != IntPtr.Zero) { SCardDisconnect(_card, SCARD_LEAVE_CARD); _card = IntPtr.Zero; }
            if (_context != IntPtr.Zero) { SCardReleaseContext(_context); _context = IntPtr.Zero; }
        }
    }
}
