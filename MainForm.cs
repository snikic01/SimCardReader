using System;
using System.Drawing;
using System.Windows.Forms;

namespace SimCardReader
{
    public class MainForm : Form
    {
        private Button _btnRead;
        private Label _lblStatus;
        private TreeView _treeData;
        private Panel _chatPanel;
        private SplitContainer _splitContainer;
        private SimDumpResult _lastData;

        public MainForm()
        {
            InitializeUi();
        }

        private void InitializeUi()
        {
            Text = "SIM Card Forensics & APDU Explorer";
            Size = new Size(1200, 750);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(24, 26, 31);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);

            var topPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 60,
                BackColor = Color.FromArgb(32, 35, 42),
                Padding = new Padding(15, 10, 15, 10)
            };

            _btnRead = new Button
            {
                Text = "⚡ Učitaj podatke sa SIM kartice",
                Width = 260,
                Height = 38,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnRead.FlatAppearance.BorderSize = 0;
            _btnRead.Click += BtnRead_Click;

                        var btnPin = new Button
            {
                Text = "🔒 Unesi PIN",
                Width = 140,
                Height = 38,
                Location = new Point(285, 10),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 60, 70),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnPin.FlatAppearance.BorderSize = 0;
            btnPin.Click += (s, e) =>
            {
                using var card = new SmartCardConnection();
                if (!card.ConnectFirstAvailableReader(out _, out string err))
                {
                    MessageBox.Show(err, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                var fs = new Iso7816FileSystem(card);
                fs.IsPinRequired(out int attempts); // Postavlja ispravan CLA (0x00 ili 0xA0) i čita broj pokušaja

                string pin = ShowPinPrompt(attempts > 0 ? attempts : 3);
                if (pin != null)
                {
                    if (card.VerifyPin(pin, out int rem, out string pinErr))
                    {
                        MessageBox.Show("Kartica je uspešno otključana! Sada kliknite na Učitaj podatke.", "Uspeh", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        MessageBox.Show(pinErr, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            };
            topPanel.Controls.Add(btnPin);

            _lblStatus = new Label
            {
                Text = "Spremno. Povežite USB čitač i kliknite na dugme.",
                AutoSize = true,
                Location = new Point(295, 19),
                ForeColor = Color.LightGray
            };

            topPanel.Controls.Add(_btnRead);
            topPanel.Controls.Add(_lblStatus);

            _splitContainer = new SplitContainer
            {
                Dock = DockStyle.Fill,
                FixedPanel = FixedPanel.Panel1,
                SplitterWidth = 6,
                BackColor = Color.FromArgb(45, 48, 56)
            };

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

            var rightHeader = new Label
            {
                Text = "  💬 SMS Poruke (Uparivanje sa imenikom)",
                Dock = DockStyle.Top,
                Height = 36,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.FromArgb(38, 41, 49),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };

            // Običan Panel sa AutoScroll umesto FlowLayoutPanel-a (rešava sužavanje širine)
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

            Controls.Add(_splitContainer);
            Controls.Add(topPanel);

            Load += (s, e) => { _splitContainer.SplitterDistance = 400; };
        }

                private void BtnRead_Click(object sender, EventArgs e)
        {
            _btnRead.Enabled = false;
            _lblStatus.Text = "Povezivanje sa čitačem...";
            Application.DoEvents();

            try
            {
                using var card = new SmartCardConnection();
                if (!card.ConnectFirstAvailableReader(out string readerName, out string error))
                {
                    _lblStatus.Text = "Greška: " + error;
                    MessageBox.Show(error, "SmartCard Čitač", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var fs = new Iso7816FileSystem(card);

                // Provera da li kartica traži PIN1 kod
                if (fs.IsPinRequired(out int attempts))
                {
                    if (attempts == 0)
                    {
                        MessageBox.Show("Ova SIM kartica je blokirana (0 preostalih PIN pokušaja). Potreban je PUK kod.", "Kartica blokirana", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        _lblStatus.Text = "Kartica blokirana (PUK required).";
                        return;
                    }

                    bool unlocked = false;
                    while (attempts > 0 && !unlocked)
                    {
                        string enteredPin = ShowPinPrompt(attempts);
                        if (enteredPin == null) // Korisnik je kliknuo Otkaži
                        {
                            _lblStatus.Text = "Unos PIN-a otkazan. Čitanje samo javnih podataka...";
                            break;
                        }

                        if (card.VerifyPin(enteredPin, out int rem, out string pinError))
                        {
                            unlocked = true;
                            _lblStatus.Text = "PIN prihvaćen! Čitanje podataka...";
                            Application.DoEvents();
                        }
                        else
                        {
                            attempts = rem >= 0 ? rem : attempts - 1;
                            MessageBox.Show(pinError, "Greška pri otključavanju", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }
                }

                _lblStatus.Text = "Čitanje EEPROM memorije kartice...";
                Application.DoEvents();

                _lastData = fs.ReadFullCardData();

                PopulateTree(_lastData);
                RenderChat(_lastData);

                _lblStatus.Text = $"Povezano: {readerName} | Kontakti: {_lastData.Contacts.Count} | Poruke: {_lastData.Messages.Count}";
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "Došlo je do greške pri čitanju.";
                MessageBox.Show(ex.Message, "Greška", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _btnRead.Enabled = true;
            }
        }

        private string ShowPinPrompt(int remainingAttempts)
        {
            using var prompt = new Form
            {
                Width = 380,
                Height = 200,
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
                Top = 18,
                Width = 325,
                Height = 40,
                Text = $"Unesite PIN1 kod (4–8 cifara).\nPreostalo pokušaja pre blokade: {remainingAttempts}",
                ForeColor = remainingAttempts == 1 ? Color.FromArgb(224, 108, 117) : Color.LightGray
            };

            var txtPin = new TextBox
            {
                Left = 20,
                Top = 68,
                Width = 325,
                MaxLength = 8,
                PasswordChar = '●',
                BackColor = Color.FromArgb(24, 26, 31),
                ForeColor = Color.White,
                Font = new Font("Consolas", 12f)
            };

            // Dozvoli unos samo cifara
            txtPin.KeyPress += (s, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                    e.Handled = true;
            };

            var btnOk = new Button
            {
                Text = "Otključaj",
                Left = 175,
                Top = 112,
                Width = 80,
                Height = 32,
                DialogResult = DialogResult.OK,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.White
            };
            btnOk.FlatAppearance.BorderSize = 0;

            var btnCancel = new Button
            {
                Text = "Otkaži",
                Left = 265,
                Top = 112,
                Width = 80,
                Height = 32,
                DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 60, 70),
                ForeColor = Color.White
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
            int bubbleWidth = (int)(totalWidth * 0.78); // Oblačić zauzima 78% širine radi modernog chat efekta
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