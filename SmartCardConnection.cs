using System;
using System.Runtime.InteropServices;

namespace SimCardReader
{
    public sealed class SmartCardConnection : IDisposable
    {
        [DllImport("winscard.dll")]
        private static extern int SCardEstablishContext(uint dwScope, IntPtr pvReserved1, IntPtr pvReserved2, out IntPtr phContext);

        [DllImport("winscard.dll", CharSet = CharSet.Unicode)]
        private static extern int SCardListReaders(IntPtr hContext, string mszGroups, char[] mszReaders, ref int pcchReaders);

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

        public bool ConnectFirstAvailableReader(out string readerName, out string error)
        {
            readerName = null;
            error = null;

            if (SCardEstablishContext(SCARD_SCOPE_SYSTEM, IntPtr.Zero, IntPtr.Zero, out _context) != 0)
            {
                error = "Neuspesno uspostavljanje PC/SC konteksta.";
                return false;
            }

            readerName = FindFirstReader();
            if (string.IsNullOrEmpty(readerName))
            {
                error = "Nije pronadjen nijedan povezan SmartCard citac.";
                return false;
            }

            int res = SCardConnect(_context, readerName, SCARD_SHARE_SHARED, SCARD_PROTOCOL_T0 | SCARD_PROTOCOL_T1, out _card, out uint activeProto);
            if (res != 0)
            {
                error = $"Greska pri povezivanju sa karticom (Kod: 0x{res:X8}). Proverite da li je kartica ubacena.";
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

        private string FindFirstReader()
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
            if (_pci != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_pci);
                _pci = IntPtr.Zero;
            }
            if (_card != IntPtr.Zero)
            {
                SCardDisconnect(_card, SCARD_LEAVE_CARD);
                _card = IntPtr.Zero;
            }
            if (_context != IntPtr.Zero)
            {
                SCardReleaseContext(_context);
                _context = IntPtr.Zero;
            }
        }
    }
}
