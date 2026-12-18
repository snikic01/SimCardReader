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
            _lblStatus.Text = "Čitanje EEPROM memorije kartice...";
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
                _lastData = fs.ReadFullCardData();

                PopulateTree(_lastData);
                RenderChat(_lastData);

                _lblStatus.Text = $"Povezano: {readerName} | Učitano kontakata: {_lastData.Contacts.Count} | Poruka: {_lastData.Messages.Count}";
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