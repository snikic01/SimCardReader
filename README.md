# SIM Card Forensics & APDU Explorer

A modular, zero-dependency C# desktop application (Windows Forms) for low-level communication, forensic extraction, and EEPROM record management on GSM and USIM smart cards via the native Windows PC/SC (`winscard.dll`) API.

## Overview & Background

This project began as a hardware reverse-engineering exploration of an expired USB cryptographic banking token (Gemalto CCID SmartCard Reader). By repurposing its internal mini-SIM (2FF) slot as a standard ISO/IEC 7816-4 reader, this tool was engineered to communicate directly with smart card microcontrollers using raw hexadecimal **APDU (Application Protocol Data Unit)** commands—without relying on any external third-party libraries.

## Key Features

### 1. Low-Level Hardware & Protocol Layer (`SmartCardConnection.cs`)
* **Zero-Dependency Win32 PC/SC Interop:** Uses native P/Invoke calls (`SCardEstablishContext`, `SCardListReaders`, `SCardConnect`, `SCardTransmit`) with automatic USB reader discovery.
* **Dual-Protocol Support (2G GSM & 4G/5G USIM):** Automatically detects whether the inserted card uses legacy GSM class `0xA0` or modern ISO 7816-4 / USIM class `0x00` (`AID: A0 00 00 00 87 10 02`).
* **PIN1 Security Manager:**
  * Scans CHV/PIN slots without consuming retry counters (`VERIFY` with `Lc=0`).
  * Supports unlocking cards (`VERIFY` `0x20`), enabling/disabling PIN1 protection (`ENABLE`/`DISABLE CHV` `0x28`/`0x26`), and changing PIN1 codes (`CHANGE REFERENCE DATA` `0x24`).

### 2. ISO 7816-4 File System Extraction (`Iso7816FileSystem.cs`)
* **`[3F00]` Master File (MF):** Decodes swapped-nibble BCD **ICCID** (`2FE2`) including country and issuer identification.
* **`[7F20]` DF_GSM / USIM Registries:** Extracts Service Provider Name (`6F46`), **IMSI** (`6F07`), last registered network location & Base Station **LAC** (`6F7E`), session ciphering keys `Kc`/`KcGPRS` (`6F20`/`6F52`), Forbidden PLMNs (`6F7B`), and Preferred Roaming Networks (`6F30`).
* **`[7F10]` DF_TELECOM Storage:** Parses stored phonebook entries (**EF_ADN** `6F3A`), Last Number Dialed history (**EF_LND** `6F44`), and SMS PDU records (**EF_SMS** `6F3C`).

### 3. Bidirectional EEPROM Writer & Hard Wipe (`Iso7816FileWriter.cs`)
* **Contact & SMS Writing:** Encodes ASCII names, swapped-nibble BCD phone numbers, 7-bit packed GSM septets, and 7-byte GSM timestamps (`DateTime.Now`) back into binary EEPROM records using `UPDATE RECORD` (`0xDC`).
* **Slot-Level Editing & Deletion:** Allows modifying existing SMS records in-place or wiping individual slots.
* **Safe Hard Wipe with Countdown:** Overwrites all user storage (`EF_SMS`, `EF_ADN`, `EF_LND`) with `0x00`/`0xFF` bytes, protected by a confirmation dialog with a 3-second safety countdown timer.

### 4. Modern Desktop UI & JSON Backup (`MainForm.cs`, `GsmDecoders.cs`, `JsonExporter.cs`)
* **Responsive Split-Screen UI:** Dark-themed WinForms interface featuring a dynamic stretching toolbar, interactive `TreeView` file explorer on the left, and a chronological chat bubble renderer on the right.
* **Automatic Contact Matching:** Normalizes international and local phone number formats (`+381...` / `0...`) to match SMS sender/recipient numbers against the card's phonebook.
* **JSON Data Export:** Exports card metadata, contacts, and decoded SMS history into structured, UTF-8 formatted `.json` backup files inside an `Exports/` directory.

## Project Structure

```text
SimCardReader/
├── Program.cs               # Application entry point
├── MainForm.cs              # Responsive WinForms UI, TreeView, Chat renderer & dialogs
├── SmartCardConnection.cs   # IDisposable Win32 winscard.dll wrapper & PIN APDU commands
├── Iso7816FileSystem.cs     # Hierarchical ISO 7816-4 file reader & parser
├── Iso7816FileWriter.cs     # EEPROM record writer, slot editor & Hard Wipe engine
├── GsmDecoders.cs           # BCD encoders/decoders, 7-bit GSM packer & SMS PDU parser
├── JsonExporter.cs          # System.Text.Json backup exporter
├── .gitignore               # Excludes build artifacts and personal JSON exports
└── README.md
```

## Prerequisites & Running

* **OS:** Windows 10 / 11
* **Hardware:** Any PC/SC-compliant USB SmartCard / SIM Card Reader (e.g., Gemalto CCID)
* **SDK:** .NET 8.0 / 10.0 Windows Desktop SDK

```bash
git clone https://github.com<your-username>/SimCardReader.git
cd SimCardReader
dotnet run
```

## Disclaimer

This software is intended strictly for educational purposes, hardware research, and personal data recovery on SIM cards you own. Never commit personal card dumps or exported `.json` files (containing ICCID, IMSI, contacts, or SMS logs) to public repositories.
