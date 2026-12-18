using System;
using System.Text;

namespace SimCardReader
{
    internal class Program
    {
        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("==================================================");
            Console.WriteLine("   ISO 7816-4 SIM Card Forensics & APDU Reader    ");
            Console.WriteLine("==================================================\n");

            using var card = new SmartCardConnection();
            if (!card.ConnectFirstAvailableReader(out string readerName, out string error))
            {
                Console.WriteLine($"[!] {error}");
                return;
            }

            Console.WriteLine($"[+] Povezan citac: {readerName}");

            var fs = new Iso7816FileSystem(card);
            fs.ReadMasterFile();
            fs.ReadGsmDirectory();
            fs.ReadTelecomDirectory();

            Console.WriteLine("\n[+] Ocitavanje zavrseno.");
        }
    }
}
