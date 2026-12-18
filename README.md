# ISO 7816-4 SmartCard & SIM Forensics Reader

A modular, zero-dependency C# console tool for low-level communication with SmartCards and GSM/USIM SIM cards via the Windows PC/SC (`winscard.dll`) API.

## Architecture

* **`Program.cs`**: Entry point that initializes the reader connection and orchestrates file system extraction.
* **`SmartCardConnection.cs`**: Safe `IDisposable` Win32 P/Invoke wrapper around `winscard.dll` (`SCardEstablishContext`, `SCardListReaders`, `SCardConnect`, `SCardTransmit`) with automatic reader discovery.
* **`Iso7816FileSystem.cs`**: Navigates the hierarchical SIM file structure (`3F00` Master File, `7F20` DF_GSM, and `7F10` DF_TELECOM) using raw APDU commands (`SELECT`, `GET RESPONSE`, `READ BINARY`, `READ RECORD`).
* **`GsmDecoders.cs`**: Implements swapped-nibble BCD decoding, GSM 03.40 SMS-DELIVER PDU parsing, 7-bit septet bit-unpacking (with `UDHI` header skipping), and UCS-2 Unicode text decoding.

## Extracted Data

* **Master File (`3F00`)**: ICCID serial number (`2FE2`).
* **GSM Registries (`7F20`)**: Service Provider Name (`6F46`), IMSI (`6F07`), last registered network location & Base Station LAC (`6F7E`), session ciphering keys `Kc`/`KcGPRS` (`6F20`/`6F52`), Forbidden PLMNs (`6F7B`), and Preferred Roaming Networks (`6F30`).
* **Telecom Storage (`7F10`)**: Stored contacts (`6F3A`), Last Number Dialed history (`6F44`), and SMS PDU messages (`6F3C`).

## Build & Run

```bash
dotnet new console --force
# Add the .cs files to the project directory
dotnet run
```

## Disclaimer

For educational purposes, hardware research, and personal data recovery on SIM cards you own. Never commit personal card dumps (ICCID, IMSI, contacts, or SMS logs) to public repositories.
