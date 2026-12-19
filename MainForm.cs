using System;
using System.Drawing;
using System.Windows.Forms;

namespace SimCardReader
{
    public class MainForm : Form
    {
        private Button _btnRead = null!;
        private Button _btnPin = null!;
        private Label _lblStatus = null!;
        private TreeView _treeData = null!;
        private Panel _chatPanel = null!;
        private SplitContainer _splitContainer = null!;
        private SimDumpResult? _lastData;

        public MainForm()
        {
            InitializeUi();
        }

                private void InitializeUi()
        {
            // Osnovna podešavanja glavnog prozora aplikacije
            Text = "SIM Card Forensics & APDU Explorer";
            Size = new Size(1250, 760);
            MinimumSize = new Size(650, 480);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(24, 26, 31);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);

            // Gornji responzivni kontejner sa 4 jednake kolone (svako dugme dobija 25% širine)
                        // Gornji responzivni kontejner sa 5 jednakih kolona (svako dugme dobija 20% širine)
            var buttonGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 56,
                ColumnCount = 5,
                RowCount = 1,
                BackColor = Color.FromArgb(32, 35, 42),
                Padding = new Padding(12, 9, 12, 9)
            };

            // Svaka od 5 kolona se ravnomerno rasteže i skuplja (20% ukupne širine prozora)
            for (int i = 0; i < 5; i++)
            {
                buttonGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
            }
            buttonGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // 1. Dugme za čitanje svih podataka sa SIM kartice
            _btnRead = CreateToolbarButton("⚡ Učitaj podatke", Color.FromArgb(0, 122, 204));
            _btnRead.Margin = new Padding(0, 0, 8, 0);
            _btnRead.Click += BtnRead_Click;

            // 2. Dugme za unos PIN1 koda
            _btnPin = CreateToolbarButton("🔒 Unesi PIN", Color.FromArgb(55, 60, 70));
            _btnPin.Margin = new Padding(0, 0, 8, 0);
            _btnPin.Click += BtnPin_Click;

            // 3. Dugme za upis novog kontakta (EF_ADN)
            var btnAddContact = CreateToolbarButton("➕ Dodaj kontakt", Color.FromArgb(46, 125, 50));
            btnAddContact.Margin = new Padding(0, 0, 8, 0);
            btnAddContact.Click += BtnAddContact_Click;

            // 4. Dugme za upis nove SMS poruke (EF_SMS)
            var btnAddSms = CreateToolbarButton("✉️ Upis poruke", Color.FromArgb(142, 68, 173));
            btnAddSms.Margin = new Padding(0);
            btnAddSms.Click += BtnAddSms_Click;

            // Ubacujemo dugmiće u njihove kolone (Dock = Fill ih rasteže i skuplja sa prozorom)
            buttonGrid.Controls.Add(_btnRead, 0, 0);
            buttonGrid.Controls.Add(_btnPin, 1, 0);
            buttonGrid.Controls.Add(btnAddContact, 2, 0);
            buttonGrid.Controls.Add(btnAddSms, 3, 0);

                        // 5. Dugme za eksport kontakata i poruka u .json fajl
            var btnExportJson = CreateToolbarButton("💾 Eksport JSON", Color.FromArgb(180, 110, 20));
            btnExportJson.Margin = new Padding(0);
            btnExportJson.Click += BtnExportJson_Click;

            // Ubacujemo svih 5 dugmića u njihove kolone
            buttonGrid.Controls.Add(_btnRead, 0, 0);
            buttonGrid.Controls.Add(_btnPin, 1, 0);
            buttonGrid.Controls.Add(btnAddContact, 2, 0);
            buttonGrid.Controls.Add(btnAddSms, 3, 0);
            buttonGrid.Controls.Add(btnExportJson, 4, 0);

            // Posebna statusna traka na dnu prozora (nikada ne prekriva dugmiće ni sadržaj)
            var statusBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 32,
                BackColor = Color.FromArgb(28, 31, 38),
                Padding = new Padding(15, 0, 15, 0)
            };

            _lblStatus = new Label
            {
                Text = "Spremno. Povežite USB čitač i kliknite na dugme.",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.LightGray,
                Font = new Font("Segoe UI", 9f),
                AutoEllipsis = true // Ako je prozor baš uzak, stavlja "..." umesto da seče tekst
            };
            statusBar.Controls.Add(_lblStatus);

            // Glavni podeljeni kontejner (levo stablo fajlova, desno chat poruke)
            _splitContainer = new SplitContainer
            {
                Dock = DockStyle.Fill,
                FixedPanel = FixedPanel.Panel1,
                SplitterWidth = 6,
                BackColor = Color.FromArgb(45, 48, 56)
            };

            // Zaglavlje levog panela (ISO 7816-4 stablo)
            var leftHeader = new Label
            {
                Text = "  📂 ISO 7816-4 Stablo strukture kartice",
                Dock = DockStyle.Top,
                Height = 36,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.FromArgb(38, 41, 49),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };

            _treeData = new TreeView
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(28, 30, 36),
                ForeColor = Color.WhiteSmoke,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9.5f),
                ShowLines = true,
                ShowPlusMinus = true
            };

            _splitContainer.Panel1.Controls.Add(_treeData);
            _splitContainer.Panel1.Controls.Add(leftHeader);

            // Zaglavlje desnog panela (Chat prikaz poruka)
            var rightHeader = new Label
            {
                Text = "  💬 SMS Poruke (Automatsko uparivanje sa imenikom)",
                Dock = DockStyle.Top,
                Height = 36,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.FromArgb(38, 41, 49),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };

            _chatPanel = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Color.FromArgb(20, 22, 27)
            };

            _chatPanel.SizeChanged += (s, e) =>
            {
                if (_lastData != null) RenderChat(_lastData);
            };

            _splitContainer.Panel2.Controls.Add(_chatPanel);
            _splitContainer.Panel2.Controls.Add(rightHeader);

            // Redosled dodavanja je bitan za WinForms Dock sistem (Fill ide prvi, pa Top i Bottom)
            Controls.Add(_splitContainer);
            Controls.Add(buttonGrid);
            Controls.Add(statusBar);

            // Prilagođavamo širinu levog stabla (maksimalno 38% širine prozora kad je prozor manji)
            Load += (s, e) => { _splitContainer.SplitterDistance = Math.Min(400, (int)(Width * 0.38)); };
        }

        // Pomoćna metoda koja kreira responzivno dugme koje se rasteže unutar ćelije
        private static Button CreateToolbarButton(string text, Color backColor)
        {
            var btn = new Button
            {
                Text = text,
                Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat,
                BackColor = backColor,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                AutoEllipsis = true
            };
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }

        private void BtnRead_Click(object? sender, EventArgs e)
        {
            SetButtonsEnabled(false);
            _lblStatus.Text = "Povezivanje sa čitačem...";
            Application.DoEvents();

            try
            {
                using var card = new SmartCardConnection();
                if (!card.ConnectFirstAvailableReader(out string? readerName, out string? error))
                {
                    _lblStatus.Text = "Greška: " + error;
                    MessageBox.Show(error, "SmartCard Čitač", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var fs = new Iso7816FileSystem(card);

                if (fs.IsPinRequired(out int attempts))
                {
                    if (!HandlePinUnlock(card, attempts))
                    {
                        _lblStatus.Text = "Unos PIN-a otkazan. Čitanje samo javnih podataka...";
                    }
                }

                LoadAndDisplayCardData(fs, readerName ?? "SmartCard Reader");
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "Došlo je do greške pri čitanju.";
                MessageBox.Show(ex.Message, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetButtonsEnabled(true);
            }
        }

        // Otvara kompletan PIN Menadžer (Otključavanje, Paljenje/Gašenje PIN-a i Promena PIN-a)
                private void BtnPin_Click(object? sender, EventArgs e)
        {
            using var card = new SmartCardConnection();
            if (!card.ConnectFirstAvailableReader(out string? readerName, out string? err))
            {
                MessageBox.Show(err, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var fs = new Iso7816FileSystem(card);
            bool isLocked = fs.IsPinRequired(out int attempts);

            // Povećane dimenzije prozora da svi tekstovi imaju dovoljno prostora na svakom DPI skaliranju
            using var dlg = new Form
            {
                Width = 460,
                Height = 415,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                Text = "🔒 PIN1 Bezbednosni Menadžer",
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Color.FromArgb(32, 35, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f)
            };

            // Statusna labela sa dovoljno visine za dva reda teksta
            var lblStatus = new Label
            {
                Left = 20,
                Top = 16,
                Width = 405,
                Height = 52,
                Text = isLocked
                    ? $"Status: Kartica je ZAKLJUČANA\nPreostalo pokušaja: {attempts}"
                    : $"Status: Kartica je OTKLJUČANA\nMaks. pokušaja: {(attempts > 0 ? attempts : 3)} (fiksirano u čipu)",
                ForeColor = isLocked ? Color.FromArgb(224, 108, 117) : Color.FromArgb(152, 195, 121),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };

            var lblPin1 = new Label
            {
                Left = 20,
                Top = 78,
                Width = 405,
                Height = 24,
                Text = "Trenutni PIN1 (4–8 cifara):"
            };

            var txtPin1 = new TextBox
            {
                Left = 20,
                Top = 104,
                Width = 405,
                MaxLength = 8,
                PasswordChar = '●',
                BackColor = Color.FromArgb(24, 26, 31),
                ForeColor = Color.White,
                Font = new Font("Consolas", 11.5f)
            };

            var lblNewPin = new Label
            {
                Left = 20,
                Top = 148,
                Width = 405,
                Height = 24,
                Text = "Novi PIN1 (samo ako menjate PIN, 4–8 cifara):"
            };

            var txtNewPin = new TextBox
            {
                Left = 20,
                Top = 174,
                Width = 405,
                MaxLength = 8,
                PasswordChar = '●',
                BackColor = Color.FromArgb(24, 26, 31),
                ForeColor = Color.White,
                Font = new Font("Consolas", 11.5f)
            };

            foreach (var tb in new[] { txtPin1, txtNewPin })
            {
                tb.KeyPress += (s, ev) =>
                {
                    if (!char.IsControl(ev.KeyChar) && !char.IsDigit(ev.KeyChar))
                        ev.Handled = true;
                };
            }

            // 1. Dugme: Otključaj (Verify PIN)
            var btnVerify = new Button
            {
                Text = "🔓 Otključaj",
                Left = 20,
                Top = 232,
                Width = 195,
                Height = 40,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnVerify.FlatAppearance.BorderSize = 0;

            // 2. Dugme: Promeni PIN (Change PIN)
            var btnChange = new Button
            {
                Text = "🔄 Promeni PIN",
                Left = 230,
                Top = 232,
                Width = 195,
                Height = 40,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(142, 68, 173),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnChange.FlatAppearance.BorderSize = 0;

            // 3. Dugme: Uključi PIN zaštitu (Enable PIN)
            var btnEnable = new Button
            {
                Text = "✅ Uključi PIN",
                Left = 20,
                Top = 286,
                Width = 195,
                Height = 40,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(46, 125, 50),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnEnable.FlatAppearance.BorderSize = 0;

            // 4. Dugme: Isključi PIN zaštitu (Disable PIN)
            var btnDisable = new Button
            {
                Text = "🚫 Isključi PIN",
                Left = 230,
                Top = 286,
                Width = 195,
                Height = 40,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(180, 75, 45),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnDisable.FlatAppearance.BorderSize = 0;

            btnVerify.Click += (s, ev) =>
            {
                if (card.VerifyPin(txtPin1.Text, out _, out string? vErr))
                {
                    MessageBox.Show("Kartica je uspešno otključana!", "Uspeh", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    LoadAndDisplayCardData(fs, readerName ?? "SmartCard Reader");
                    dlg.Close();
                }
                else MessageBox.Show(vErr, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            btnChange.Click += (s, ev) =>
            {
                if (card.ChangePin(txtPin1.Text, txtNewPin.Text, out _, out string? cErr))
                {
                    MessageBox.Show("PIN1 je uspešno promenjen!", "Uspeh", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    dlg.Close();
                }
                else MessageBox.Show(cErr, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            btnEnable.Click += (s, ev) =>
            {
                if (card.SetPinEnabled(true, txtPin1.Text, out _, out string? eErr))
                {
                    MessageBox.Show("PIN1 zaštita je sada UKLJUČENA na kartici!", "Uspeh", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    dlg.Close();
                }
                else MessageBox.Show(eErr, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            btnDisable.Click += (s, ev) =>
            {
                if (card.SetPinEnabled(false, txtPin1.Text, out _, out string? dErr))
                {
                    MessageBox.Show("PIN1 zaštita je sada ISKLJUČENA na kartici!", "Uspeh", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    dlg.Close();
                }
                else MessageBox.Show(dErr, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            dlg.Controls.AddRange(new Control[] { lblStatus, lblPin1, txtPin1, lblNewPin, txtNewPin, btnVerify, btnChange, btnEnable, btnDisable });
            dlg.ShowDialog(this);
        }

        // Otvara dijalog za unos imena i broja telefona i upisuje ih u EF_ADN na kartici
        private void BtnAddContact_Click(object? sender, EventArgs e)
        {
            if (!ShowTwoFieldDialog("➕ Novi kontakt na SIM kartici", "Ime kontakta (max 20 slova):", "Broj telefona (npr. +38164...):", out string name, out string phone))
                return;

            using var card = new SmartCardConnection();
            if (!card.ConnectFirstAvailableReader(out string? readerName, out string? err))
            {
                MessageBox.Show(err, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var fs = new Iso7816FileSystem(card);
            if (fs.IsPinRequired(out int attempts)) HandlePinUnlock(card, attempts);

            // Pozivamo našu novu klasu Iso7816FileWriter za upis u EEPROM
            var writer = new Iso7816FileWriter(card);
            if (writer.WriteContact(name, phone, out string resultMsg))
            {
                MessageBox.Show(resultMsg, "Uspešan upis", MessageBoxButtons.OK, MessageBoxIcon.Information);
                LoadAndDisplayCardData(fs, readerName ?? "SmartCard Reader"); // Odmah osvežava stablo i chat!
            }
            else
            {
                MessageBox.Show(resultMsg, "Greška pri upisu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

                // Otvara menadžer za poruke (Novi upis, Izmena slota, Brisanje slota ili Hard Wipe kartice)
        private void BtnAddSms_Click(object? sender, EventArgs e)
        {
            using var card = new SmartCardConnection();
            if (!card.ConnectFirstAvailableReader(out string? readerName, out string? err))
            {
                MessageBox.Show(err, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var fs = new Iso7816FileSystem(card);
            if (fs.IsPinRequired(out int attempts)) HandlePinUnlock(card, attempts);

            // Ako podaci još nisu učitani, učitavamo ih da bismo imali listu postojećih slotova za Edit/Delete
            if (_lastData == null)
            {
                LoadAndDisplayCardData(fs, readerName ?? "SmartCard Reader");
            }

            // Kreiramo dijalog sa izborom akcije
            using var dlg = new Form
            {
                Width = 460,
                Height = 360,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                Text = "✉️ SMS Menadžer & Brisanje EEPROM memorije",
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Color.FromArgb(32, 35, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f)
            };

            var lblMode = new Label { Left = 20, Top = 15, Width = 405, Text = "Izaberite akciju nad SIM karticom:" };

            // Padajući meni sa postojećim porukama ili opcijom za novu poruku
            var cmbSlot = new ComboBox
            {
                Left = 20,
                Top = 40,
                Width = 405,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(24, 26, 31),
                ForeColor = Color.White
            };

            cmbSlot.Items.Add("➕ [NOVO] Upiši u prvi slobodan slot");
            if (_lastData != null)
            {
                foreach (var m in _lastData.Messages)
                {
                    string preview = m.Text.Length > 25 ? m.Text.Substring(0, 25) + "..." : m.Text;
                    cmbSlot.Items.Add($"Slot #{m.Slot:D2} | {m.SenderNumber} | {preview}");
                }
            }
            cmbSlot.SelectedIndex = 0;

            var lblSender = new Label { Left = 20, Top = 78, Width = 405, Text = "Broj telefona (npr. +38164...):" };
            var txtSender = new TextBox { Left = 20, Top = 100, Width = 405, BackColor = Color.FromArgb(24, 26, 31), ForeColor = Color.White };

            var lblText = new Label { Left = 20, Top = 135, Width = 405, Text = "Tekst poruke (upisuje se sa trenutnim vremenom):" };
            var txtText = new TextBox { Left = 20, Top = 158, Width = 405, Height = 65, Multiline = true, BackColor = Color.FromArgb(24, 26, 31), ForeColor = Color.White };

            // Kada korisnik izabere postojeći slot iz liste, automatski popunjavamo broj i tekst radi lakšeg Edit-a
            cmbSlot.SelectedIndexChanged += (s, ev) =>
            {
                if (cmbSlot.SelectedIndex == 0)
                {
                    txtSender.Text = "";
                    txtText.Text = "";
                }
                else if (_lastData != null && cmbSlot.SelectedIndex - 1 < _lastData.Messages.Count)
                {
                    var selectedMsg = _lastData.Messages[cmbSlot.SelectedIndex - 1];
                    txtSender.Text = selectedMsg.SenderNumber;
                    txtText.Text = selectedMsg.Text;
                }
            };

            // Dugme 1: Sačuvaj (Novi upis ili Edit postojećeg slota)
            var btnSave = new Button
            {
                Text = "💾 Sačuvaj / Izmeni",
                Left = 20,
                Top = 240,
                Width = 140,
                Height = 36,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            btnSave.FlatAppearance.BorderSize = 0;

            // Dugme 2: Obriši izabrani slot
            var btnDeleteSlot = new Button
            {
                Text = "🗑️ Obriši slot",
                Left = 170,
                Top = 240,
                Width = 115,
                Height = 36,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(180, 95, 30),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            btnDeleteSlot.FlatAppearance.BorderSize = 0;

            // Dugme 3: HARD WIPE (Brisanje cele kartice sa 3s sigurnosnim tajmerom)
            var btnHardWipe = new Button
            {
                Text = "☢️ HARD WIPE",
                Left = 295,
                Top = 240,
                Width = 130,
                Height = 36,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(165, 35, 45),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            btnHardWipe.FlatAppearance.BorderSize = 0;

            var writer = new Iso7816FileWriter(card);

            // Logika za Upis / Edit
            btnSave.Click += (s, ev) =>
            {
                if (string.IsNullOrWhiteSpace(txtSender.Text) || string.IsNullOrWhiteSpace(txtText.Text))
                {
                    MessageBox.Show("Unesite broj telefona i tekst poruke.", "Upozorenje", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                bool ok;
                string resMsg;
                if (cmbSlot.SelectedIndex == 0)
                {
                    ok = writer.WriteSmsMessage(txtSender.Text.Trim(), txtText.Text.Trim(), DateTime.Now, out resMsg);
                }
                else
                {
                    int slotNum = _lastData!.Messages[cmbSlot.SelectedIndex - 1].Slot;
                    ok = writer.EditSmsMessage(slotNum, txtSender.Text.Trim(), txtText.Text.Trim(), DateTime.Now, out resMsg);
                }

                MessageBox.Show(resMsg, ok ? "Uspeh" : "Greška", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                if (ok)
                {
                    LoadAndDisplayCardData(fs, readerName ?? "SmartCard Reader");
                    dlg.Close();
                }
            };

            // Logika za brisanje pojedinačnog slota
            btnDeleteSlot.Click += (s, ev) =>
            {
                if (cmbSlot.SelectedIndex == 0)
                {
                    MessageBox.Show("Izaberite konkretan slot iz padajuće liste koji želite da obrišete.", "Info", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                int slotNum = _lastData!.Messages[cmbSlot.SelectedIndex - 1].Slot;
                if (writer.DeleteSmsMessage(slotNum, out string resMsg))
                {
                    MessageBox.Show(resMsg, "Obrisano", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    LoadAndDisplayCardData(fs, readerName ?? "SmartCard Reader");
                    dlg.Close();
                }
                else
                {
                    MessageBox.Show(resMsg, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            // Logika za HARD WIPE sa sigurnosnim tajmerom od 3 sekunde
            btnHardWipe.Click += (s, ev) =>
            {
                if (ShowHardWipeConfirmation())
                {
                    if (writer.HardWipeCard(out string wipeReport))
                    {
                        MessageBox.Show(wipeReport, "Hard Wipe Završен", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        LoadAndDisplayCardData(fs, readerName ?? "SmartCard Reader");
                        dlg.Close();
                    }
                    else
                    {
                        MessageBox.Show(wipeReport, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            };

            dlg.Controls.AddRange(new Control[] { lblMode, cmbSlot, lblSender, txtSender, lblText, txtText, btnSave, btnDeleteSlot, btnHardWipe });
            dlg.ShowDialog(this);
        }

        // Sigurnosni dijalog za HARD WIPE sa odbrojavanjem od 3 sekunde (sivo dugme -> crveno dugme)
        private bool ShowHardWipeConfirmation()
        {
            using var confirmDlg = new Form
            {
                Width = 440,
                Height = 230,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                Text = "⚠️ UPOZORENJE: Trajno brisanje SIM kartice",
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Color.FromArgb(32, 35, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f)
            };

            var lblWarn = new Label
            {
                Left = 20,
                Top = 18,
                Width = 385,
                Height = 75,
                Text = "Da li ste sigurni da želite da obrišete SVE korisničke podatke sa kartice?\n\nOva akcija trajno prepisuje sve SMS poruke, ceo imenik i istoriju poziva u EEPROM memoriji i ne može se poništiti!",
                ForeColor = Color.FromArgb(240, 200, 120)
            };

            int secondsLeft = 3;

            // Dugme za potvrdu: na početku je SIVO i onemogućeno (Enabled = false)
            var btnConfirm = new Button
            {
                Text = $"☢️ Potvrdi brisanje ({secondsLeft}s)",
                Left = 165,
                Top = 125,
                Width = 155,
                Height = 38,
                Enabled = false,
                DialogResult = DialogResult.OK,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(85, 88, 95), // Siva boja dok traje tajmer
                ForeColor = Color.LightGray,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
                btnConfirm.FlatAppearance.BorderSize = 0;
            var btnCancel = new Button
            {
                Text = "Odustani",
                Left = 330,
                Top = 125,
                Width = 80,
                Height = 38,
                DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 60, 70),
                ForeColor = Color.White
            };
                btnCancel.FlatAppearance.BorderSize = 0;
            // Tajmer koji otkucava svake 1 sekunde (1000 ms)
            var countdownTimer = new System.Windows.Forms.Timer { Interval = 1000 };
                countdownTimer.Tick += (s, e) =>
            {
                secondsLeft--;
                if (secondsLeft > 0)
                {
                btnConfirm.Text = $"Potvrdi brisanje ({secondsLeft}s)";
                }
                else
                {
            // Kada istekne 3 sekunde: zaustavljamo tajmer, bojimo dugme u CRVENO i omogućavamo klik!
                countdownTimer.Stop();
                btnConfirm.Text = "☢️ OBRIŠI SVE";
                btnConfirm.BackColor = Color.FromArgb(200, 35, 51); // Jarko crvena boja
                btnConfirm.ForeColor = Color.White;
                btnConfirm.Enabled = true;
                }
            };
                confirmDlg.Shown += (s, e) => countdownTimer.Start();
                confirmDlg.FormClosed += (s, e) => countdownTimer.Dispose();
                confirmDlg.Controls.AddRange(new Control[] { lblWarn, btnConfirm, btnCancel });
                confirmDlg.CancelButton = btnCancel;
                return confirmDlg.ShowDialog(this) == DialogResult.OK;
                }

        // Otvara prompt za unos imena .json fajla i eksportuje učitane kontakte i poruke
        private void BtnExportJson_Click(object? sender, EventArgs e)
        {
            // Ako podaci još nisu učitani sa kartice, prvo ih učitamo automatski
            if (_lastData == null)
            {
                using var card = new SmartCardConnection();
                if (!card.ConnectFirstAvailableReader(out string? readerName, out string? err))
                {
                    MessageBox.Show("Prvo povežite čitač ili učitajte podatke sa kartice.\n\nDetalji: " + err, "Nema učitanih podataka", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var fs = new Iso7816FileSystem(card);
                if (fs.IsPinRequired(out int attempts)) HandlePinUnlock(card, attempts);
                LoadAndDisplayCardData(fs, readerName ?? "SmartCard Reader");
            }

            if (_lastData == null) return;

            // Otvaramo dijalog za unos imena fajla (sa predloženim imenom npr. "sim_backup_20261219")
            string defaultName = $"sim_backup_{DateTime.Now:yyyyMMdd_HHmm}";
            string? fileName = ShowFileNamePrompt(defaultName);

            // Ako je korisnik kliknuo "Ugasi" ili zatvorio prozorčić, prekidamo
            if (fileName == null) return;

            // Pozivamo našu novu klasu JsonExporter
            if (JsonExporter.ExportToJson(_lastData, fileName, out string savedPath, out string exportError))
            {
                _lblStatus.Text = $"Eksportovano u: {savedPath}";
                MessageBox.Show($"Podaci su uspešno sačuvani!\n\nLokacija fajla:\n{savedPath}", "Uspešan JSON eksport", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(exportError, "Greška pri eksportu", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Mali tamni dijalog za unos naziva .json fajla sa dugmadima "OK" i "Ugasi"
        private string? ShowFileNamePrompt(string defaultFileName)
        {
            using var prompt = new Form
            {
                Width = 410,
                Height = 195,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                Text = "💾 Eksport podataka u .json",
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Color.FromArgb(32, 35, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f)
            };

            var lblInfo = new Label
            {
                Left = 20,
                Top = 18,
                Width = 355,
                Text = "Unesite naziv .json fajla (ekstenzija se dodaje automatski):"
            };

            var txtName = new TextBox
            {
                Left = 20,
                Top = 48,
                Width = 355,
                Text = defaultFileName,
                BackColor = Color.FromArgb(24, 26, 31),
                ForeColor = Color.White,
                Font = new Font("Consolas", 10.5f)
            };

            // Dugme OK (potvrđuje upis)
            var btnOk = new Button
            {
                Text = "OK",
                Left = 195,
                Top = 100,
                Width = 85,
                Height = 34,
                DialogResult = DialogResult.OK,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            btnOk.FlatAppearance.BorderSize = 0;

            // Dugme Ugasi (zatvara dijalog bez čuvanja)
            var btnClose = new Button
            {
                Text = "Ugasi",
                Left = 290,
                Top = 100,
                Width = 85,
                Height = 34,
                DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 60, 70),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f)
            };
            btnClose.FlatAppearance.BorderSize = 0;

            prompt.Controls.AddRange(new Control[] { lblInfo, txtName, btnOk, btnClose });
            prompt.AcceptButton = btnOk;
            prompt.CancelButton = btnClose;

            return prompt.ShowDialog(this) == DialogResult.OK ? txtName.Text : null;
        }

        // Univerzalni tamni dijalog sa dva polja za unos (koriste ga i kontakt i SMS)
        private bool ShowTwoFieldDialog(string title, string label1, string label2, out string val1, out string val2)
        {
            val1 = ""; val2 = "";
            using var dlg = new Form
            {
                Width = 420, Height = 260, FormBorderStyle = FormBorderStyle.FixedDialog,
                Text = title, StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false, MinimizeBox = false,
                BackColor = Color.FromArgb(32, 35, 42), ForeColor = Color.White, Font = new Font("Segoe UI", 9.5f)
            };

            var lbl1 = new Label { Left = 20, Top = 15, Width = 365, Text = label1 };
            var txt1 = new TextBox { Left = 20, Top = 38, Width = 365, BackColor = Color.FromArgb(24, 26, 31), ForeColor = Color.White };
            var lbl2 = new Label { Left = 20, Top = 75, Width = 365, Text = label2 };
            var txt2 = new TextBox { Left = 20, Top = 98, Width = 365, Height = 60, Multiline = true, BackColor = Color.FromArgb(24, 26, 31), ForeColor = Color.White };

            var btnSave = new Button { Text = "Sačuvaj na SIM", Left = 195, Top = 172, Width = 110, Height = 34, DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0, 122, 204), ForeColor = Color.White };
            btnSave.FlatAppearance.BorderSize = 0;
            var btnCancel = new Button { Text = "Otkaži", Left = 315, Top = 172, Width = 70, Height = 34, DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(55, 60, 70), ForeColor = Color.White };
            btnCancel.FlatAppearance.BorderSize = 0;

            dlg.Controls.AddRange(new Control[] { lbl1, txt1, lbl2, txt2, btnSave, btnCancel });
            dlg.AcceptButton = btnSave; dlg.CancelButton = btnCancel;

            if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(txt1.Text) && !string.IsNullOrWhiteSpace(txt2.Text))
            {
                val1 = txt1.Text.Trim();
                val2 = txt2.Text.Trim();
                return true;
            }
            return false;
        }

        private bool HandlePinUnlock(SmartCardConnection card, int attempts)
        {
            if (attempts == 0)
            {
                MessageBox.Show("Ova SIM kartica je blokirana (0 preostalih PIN pokušaja). Potreban je PUK kod.", "Kartica blokirana", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            while (attempts > 0)
            {
                string? enteredPin = ShowPinPrompt(attempts);
                if (enteredPin == null) return false;

                if (card.VerifyPin(enteredPin, out int rem, out string? pinError))
                {
                    _lblStatus.Text = "PIN prihvaćen! Čitanje podataka...";
                    Application.DoEvents();
                    return true;
                }

                attempts = rem >= 0 ? rem : attempts - 1;
                MessageBox.Show(pinError, "Greška pri otključavanju", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            return false;
        }

        private void LoadAndDisplayCardData(Iso7816FileSystem fs, string readerName)
        {
            _lblStatus.Text = "Čitanje EEPROM memorije kartice...";
            Application.DoEvents();

            _lastData = fs.ReadFullCardData();

            PopulateTree(_lastData);
            RenderChat(_lastData);

            _lblStatus.Text = $"Povezano: {readerName} | Kontakti: {_lastData.Contacts.Count} | Poruke: {_lastData.Messages.Count}";
        }

        private void SetButtonsEnabled(bool enabled)
        {
            _btnRead.Enabled = enabled;
            _btnPin.Enabled = enabled;
        }

                private string? ShowPinPrompt(int remainingAttempts)
        {
            using var prompt = new Form
            {
                Width = 420,
                Height = 235,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                Text = "🔒 SIM Kartica je zaključana PIN-om",
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Color.FromArgb(32, 35, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f)
            };

            var lblInfo = new Label
            {
                Left = 20,
                Top = 16,
                Width = 365,
                Height = 56,
                Text = $"Unesite PIN1 kod (4–8 cifara).\nPreostalo pokušaja pre blokade: {remainingAttempts}",
                ForeColor = remainingAttempts == 1 ? Color.FromArgb(224, 108, 117) : Color.LightGray
            };

            var txtPin = new TextBox
            {
                Left = 20,
                Top = 82,
                Width = 365,
                MaxLength = 8,
                PasswordChar = '●',
                BackColor = Color.FromArgb(24, 26, 31),
                ForeColor = Color.White,
                Font = new Font("Consolas", 12f)
            };

            txtPin.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                    e.Handled = true;
            };

            var btnOk = new Button
            {
                Text = "Otključaj",
                Left = 195,
                Top = 132,
                Width = 95,
                Height = 36,
                DialogResult = DialogResult.OK,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            btnOk.FlatAppearance.BorderSize = 0;

            var btnCancel = new Button
            {
                Text = "Otkaži",
                Left = 300,
                Top = 132,
                Width = 85,
                Height = 36,
                DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 60, 70),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f)
            };
            btnCancel.FlatAppearance.BorderSize = 0;

            prompt.Controls.Add(lblInfo);
            prompt.Controls.Add(txtPin);
            prompt.Controls.Add(btnOk);
            prompt.Controls.Add(btnCancel);
            prompt.AcceptButton = btnOk;
            prompt.CancelButton = btnCancel;

            return prompt.ShowDialog(this) == DialogResult.OK ? txtPin.Text : null;
        }

        private void PopulateTree(SimDumpResult data)
        {
                _treeData.BeginUpdate();
                _treeData.Nodes.Clear();
            var mfNode = new TreeNode("📁 [3F00] Master File (MF)");
               mfNode.Nodes.Add($"🔑 [2FE2] ICCID: {data.Iccid}");
               _treeData.Nodes.Add(mfNode);
            var gsmNode = new TreeNode("📁 [7F20] DF_GSM (Mrežni registri)");
               gsmNode.Nodes.Add($"📡 [6F46] Operater (SPN): {data.OperatorName}");
               gsmNode.Nodes.Add($"🆔 [6F07] IMSI: {data.Imsi}");
               gsmNode.Nodes.Add($"📍 [6F7E] Poslednja lokacija (LOCI): {data.LocationInfo}");
               gsmNode.Nodes.Add($"🔐 [6F20] GSM Ključ (Kc): {data.KcKey}");
               gsmNode.Nodes.Add($"🔐 [6F52] GPRS Ključ (KcGPRS): {data.KcGprsKey}");
            var fplmnNode = new TreeNode($"🚫 [6F7B] Zabranjene mreže ({data.ForbiddenNetworks.Count})");
               foreach (var net in data.ForbiddenNetworks) fplmnNode.Nodes.Add(net);
               gsmNode.Nodes.Add(fplmnNode);
            var plmnNode = new TreeNode($"🌐 [6F30] Preferirane mreže ({data.PreferredNetworks.Count})");
               foreach (var net in data.PreferredNetworks) plmnNode.Nodes.Add(net);
               gsmNode.Nodes.Add(plmnNode);
               _treeData.Nodes.Add(gsmNode);
            var telNode = new TreeNode("📁 [7F10] DF_TELECOM (Korisnički podaci)");
            var contactsNode = new TreeNode($"📒 [6F3A] Imenik - EF_ADN ({data.Contacts.Count})");
               foreach (var c in data.Contacts)
        {
        contactsNode.Nodes.Add($"{c.Name} ➔ {c.Number}");
        }
        telNode.Nodes.Add(contactsNode);
            var callsNode = new TreeNode($"📞 [6F44] Poslednji pozivi - EF_LND ({data.LastDialed.Count})");
               foreach (var num in data.LastDialed)
               {
               callsNode.Nodes.Add(num);
               }
        telNode.Nodes.Add(callsNode);
        _treeData.Nodes.Add(telNode);
        mfNode.Expand();
        gsmNode.Expand();
        telNode.Expand();
        _treeData.EndUpdate();
        }
        private void RenderChat(SimDumpResult data)
        {
            _chatPanel.SuspendLayout();
            _chatPanel.Controls.Clear();
            if (data.Messages.Count == 0)
            {
            _chatPanel.Controls.Add(new Label
            {
            Text = "Nema sačuvanih SMS poruka na ovoj kartici.",
            AutoSize = true,
            ForeColor = Color.Gray,
            Location = new Point(15, 15)
            });
            _chatPanel.ResumeLayout();
            return;
            }
        int totalWidth = Math.Max(400, _chatPanel.ClientSize.Width - 35);
        int bubbleWidth = (int)(totalWidth * 0.78);
        int currentY = 15;
            var headerFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            var bodyFont = new Font("Segoe UI", 10f);
                foreach (var msg in data.Messages)
            {
                string contactDisplay = !string.IsNullOrEmpty(msg.ContactName)
                    ? $"{msg.ContactName} ({msg.SenderNumber})"
                    : msg.SenderNumber;
                string headerText = msg.IsOutgoing
                    ? $"📤 Poslato za: {contactDisplay}   •   {msg.TimestampText}"
                    : $"👤 {contactDisplay}   •   🕒 {msg.TimestampText}{(msg.IsUnread ? "  [NEPROČITANO]" : "")}";
                int innerWidth = bubbleWidth - 24;
                    Size headerSize = TextRenderer.MeasureText(headerText, headerFont, new Size(innerWidth, 0), TextFormatFlags.WordBreak);
                    Size bodySize = TextRenderer.MeasureText(msg.Text, bodyFont, new Size(innerWidth, 0), TextFormatFlags.WordBreak);
                int bubbleHeight = headerSize.Height + bodySize.Height + 28;
                int xPos = msg.IsOutgoing ? (totalWidth - bubbleWidth + 15) : 15;
            var bubble = new Panel
            {
                Location = new Point(xPos, currentY),
                Size = new Size(bubbleWidth, bubbleHeight),
                BackColor = msg.IsOutgoing ? Color.FromArgb(24, 78, 119) : Color.FromArgb(37, 42, 52)
            };
            var lblHeader = new Label
            {
                Text = headerText,
                Location = new Point(12, 10),
                Size = new Size(innerWidth, headerSize.Height + 4),
                ForeColor = msg.IsOutgoing
                ? Color.FromArgb(144, 224, 239)
                : (!string.IsNullOrEmpty(msg.ContactName) ? Color.FromArgb(86, 182, 194) : Color.FromArgb(229, 192, 123)),
                Font = headerFont
            };
            var lblBody = new Label
            {
            Text = msg.Text,
            Location = new Point(12, 10 + headerSize.Height + 6),
            Size = new Size(innerWidth, bodySize.Height + 6),
            ForeColor = Color.White,
            Font = bodyFont
            };
            bubble.Controls.Add(lblHeader);
            bubble.Controls.Add(lblBody);
            _chatPanel.Controls.Add(bubble);
            currentY += bubbleHeight + 12;
            }
            _chatPanel.Controls.Add(new Panel { Location = new Point(0, currentY), Size = new Size(10, 10) });
            _chatPanel.ResumeLayout();
        }
    }
}