# SIM Card Forensics & APDU Explorer

A desktop forensic and diagnostic tool built in C# (Windows Forms) for low-level communication with GSM and USIM smart cards via the native Windows PC/SC (`winscard.dll`) API—with zero third-party dependencies.

## Background

This project began as a hardware exploration of an expired USB cryptographic banking token (Gemalto CCID SmartCard Reader). By repurposing its internal mini-SIM slot as a standard ISO/IEC 7816 reader, this application was built to communicate directly with smart card microcontrollers using raw hexadecimal **APDU (Application Protocol Data Unit)** commands.

## Key Features

* **Zero-Dependency Win32 PC/SC Interop (`winscard.dll`):** Native P/Invoke wrapper (`SCardEstablishContext`, `SCardListReaders`, `SCardConnect`, `SCardTransmit`) with automatic USB reader discovery.
* **Dual-Protocol Support (2G GSM & 4G/5G USIM):** Automatically detects whether the card uses legacy GSM class `0xA0` or modern ISO 7816-4 / USIM class `0x00` (`AID: A0 00 00 00 87 10 02`).
* **Smart PIN1 Verification & Slot Protection:** Scans CHV/PIN references without consuming retry counters (`VERIFY` with `Lc=0`), distinguishes user PIN1 slots from operator ADM keys, and warns before triggering PUK lockout.
* **Interactive ISO 7816-4 File System Tree:**
  * **`[3F00]` Master File (MF):** Decodes swapped-nibble BCD **ICCID** (`2FE2`) including country and issuer identification.
  * **`[7F20]` DF_GSM / USIM Registries:** Extracts Service Provider Name (`6F46`), **IMSI** (`6F07`), last registered network location & Base Station **LAC** (`6F7E`), session ciphering keys `Kc`/`KcGPRS` (`6F20`/`6F52`), Forbidden PLMNs (`6F7B`), and Preferred Roaming Networks (`6F30`).
  * **`[7F10]` DF_TELECOM Storage:** Parses stored phonebook entries (**EF_ADN** `6F3A`) and Last Number Dialed history (**EF_LND** `6F44`).
* **Modern Chat View with Contact Matching:**
  * Implements a custom **GSM 03.40 SMS PDU parser** supporting both incoming (`SMS-DELIVER`) and outgoing (`SMS-SUBMIT`) messages, bit-level **7-bit septet unpacking** (with `UDHI` header skipping), and UCS-2 Unicode decoding (`6F3C`).
  * Normalizes international/local phone number formats (e.g., `+381...` / `0...`) to automatically match sender/recipient numbers against the card's phonebook and display contact names chronologically.

## Project Structure

* **`Program.cs`**: Application entry point.
* **`MainForm.cs`**: Dark-themed WinForms UI featuring the `TreeView` file explorer, chronological chat bubble renderer, and PIN unlock dialog.
* **`SmartCardConnection.cs`**: `IDisposable` Win32 PC/SC wrapper, APDU transmitter, and PIN verification logic.
* **`Iso7816FileSystem.cs`**: Hierarchical smart card file system parser (`SELECT`, `GET RESPONSE`, `READ BINARY`, `READ RECORD`).
* **`GsmDecoders.cs`**: Swapped-nibble BCD decoders, 7-bit GSM character mapping, phone number normalizer, and SMS PDU parser.

## Prerequisites & Running

* **OS:** Windows 10 / 11
* **Hardware:** Any PC/SC-compliant USB SmartCard / SIM Reader
* **SDK:** .NET 8.0 / 10.0 Windows Desktop SDK

```bash
git clone https://github.com<your-username>/SimCardReader.git
cd SimCardReader
dotnet run
```

## Disclaimer

This software is intended strictly for educational purposes, hardware research, and personal data recovery on SIM cards you own. Never commit personal card dumps (ICCID, IMSI, contacts, or SMS logs) to public repositories.
