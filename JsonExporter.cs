using System;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SimCardReader
{
    public static class JsonExporter
    {
        // Eksportuje kontakte, SMS poruke i osnovne podatke kartice u čitljiv .json fajl
        public static bool ExportToJson(SimDumpResult data, string fileNameInput, out string savedFilePath, out string error)
        {
            savedFilePath = "";
            error = "";

            try
            {
                // Proveravamo da li je korisnik uneo validno ime fajla
                if (string.IsNullOrWhiteSpace(fileNameInput))
                {
                    error = "Morate uneti naziv fajla.";
                    return false;
                }

                // Uklanjamo nedozvoljene karaktere za nazive fajlova u Windowsu (npr. \, /, :, *, ?, ", <, >, |)
                string cleanName = string.Join("_", fileNameInput.Trim().Split(Path.GetInvalidFileNameChars()));

                // Ako korisnik nije sam dopisao ekstenziju ".json", dodajemo je automatski
                if (!cleanName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    cleanName += ".json";
                }

                // Kreiramo folder "Exports" unutar direktorijuma gde se pokreće aplikacija (radi urednosti)
                string exportDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Exports");
                Directory.CreateDirectory(exportDir);

                // Sklapamo punu putanju do fajla
                savedFilePath = Path.Combine(exportDir, cleanName);

                // Pripremamo čist anonimni objekat za serijalizaciju (pretvara torke (Name, Number) u lepa JSON polja)
                var exportPayload = new
                {
                    ExportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    CardInfo = new
                    {
                        data.Iccid,
                        data.OperatorName,
                        data.Imsi,
                        data.LocationInfo
                    },
                    ContactsCount = data.Contacts.Count,
                    Contacts = data.Contacts.Select(c => new
                    {
                        Name = c.Name,
                        PhoneNumber = c.Number
                    }).ToList(),
                    MessagesCount = data.Messages.Count,
                    Messages = data.Messages.Select(m => new
                    {
                        Slot = m.Slot,
                        Direction = m.IsOutgoing ? "Outgoing" : "Incoming",
                        Timestamp = m.TimestampText,
                        PhoneNumber = m.SenderNumber,
                        ContactName = m.ContactName ?? "Nepoznat kontakt",
                        IsUnread = m.IsUnread,
                        Text = m.Text
                    }).ToList()
                };

                // Podešavamo opcije za lepo formatiran JSON (WriteIndented) i podršku za naša slova (č, ć, š, đ, ž)
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };

                // Pretvaramo C# objekat u JSON string
                string jsonString = JsonSerializer.Serialize(exportPayload, options);

                // Upisujemo JSON string u fajl na disku (UTF-8 enkoding)
                File.WriteAllText(savedFilePath, jsonString, System.Text.Encoding.UTF8);

                return true;
            }
            catch (Exception ex)
            {
                error = $"Greška prilikom čuvanja JSON fajla: {ex.Message}";
                return false;
            }
        }
    }
}
