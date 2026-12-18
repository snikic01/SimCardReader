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
        private FlowLayoutPanel _chatPanel;

        public MainForm()
        {
            InitializeUi();
        }

        private void InitializeUi()
        {
            Text = "SIM Card Forensics & APDU Explorer";
            Size = new Size(1150, 720);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(24, 26, 31);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);

            // Gornji panel sa dugmetom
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
                Width = 250,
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
                Location = new Point(285, 19),
                ForeColor = Color.LightGray
            };

            topPanel.Controls.Add(_btnRead);
            topPanel.Controls.Add(_lblStatus);

            // Podela ekrana na levo stablo i desni chat
            var splitContainer = new SplitContainer
            {
                Dock = DockStyle.Fill,
                SplitterDistance = 420,
                BackColor = Color.FromArgb(45, 48, 56)
            };

            // Levo: Stablo fajl sistema SIM kartice
            var leftHeader = new Label
            {
                Text = "  📂 ISO 7816-4 Stablo strukture kartice",
                Dock = DockStyle.Top,
                Height = 34,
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

            splitContainer.Panel1.Controls.Add(_treeData);
            splitContainer.Panel1.Controls.Add(leftHeader);

            // Desno: Moderni Chat prikaz poruka
            var rightHeader = new Label
            {
                Text = "  💬 SMS Poruke (Uparivanje sa imenikom)",
                Dock = DockStyle.Top,
                Height = 34,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.FromArgb(38, 41, 49),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };

            _chatPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Color.FromArgb(20, 22, 27),
                Padding = new Padding(15)
            };

            splitContainer.Panel2.Controls.Add(_chatPanel);
            splitContainer.Panel2.Controls.Add(rightHeader);

            Controls.Add(splitContainer);
            Controls.Add(topPanel);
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
                SimDumpResult data = fs.ReadFullCardData();

                PopulateTree(data);
                PopulateChat(data);

                _lblStatus.Text = $"Povezano: {readerName} | Učitano kontakata: {data.Contacts.Count} | Poruka: {data.Messages.Count}";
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

            // 3F00 Master File
            var mfNode = new TreeNode("📁 [3F00] Master File (MF)");
            mfNode.Nodes.Add($"🔑 [2FE2] ICCID: {data.Iccid}");
            _treeData.Nodes.Add(mfNode);

            // 7F20 DF_GSM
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

            // 7F10 DF_TELECOM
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
            _treeData.ExpandAll();
            _treeData.EndUpdate();
        }

        private void PopulateChat(SimDumpResult data)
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
                    Padding = new Padding(10)
                });
                _chatPanel.ResumeLayout();
                return;
            }

            foreach (var msg in data.Messages)
            {
                // Kartica poruke (Chat Bubble)
                var bubble = new Panel
                {
                    Width = _chatPanel.ClientSize.Width - 55,
                    AutoSize = true,
                    BackColor = Color.FromArgb(37, 42, 52),
                    Padding = new Padding(12),
                    Margin = new Padding(0, 0, 0, 12)
                };

                // Zaglavlje: Ime kontakta (ako postoji u imeniku) + broj i Timestamp
                string senderTitle = !string.IsNullOrEmpty(msg.ContactName)
                    ? $"👤 {msg.ContactName} ({msg.SenderNumber})"
                    : $"📱 {msg.SenderNumber}";

                var lblHeader = new Label
                {
                    Text = $"{senderTitle}   •   🕒 {msg.TimestampText}{(msg.IsUnread ? "  [NEPROČITANO]" : "")}",
                    AutoSize = true,
                    Dock = DockStyle.Top,
                    ForeColor = !string.IsNullOrEmpty(msg.ContactName) ? Color.FromArgb(86, 182, 194) : Color.FromArgb(229, 192, 123),
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    Padding = new Padding(0, 0, 0, 6)
                };

                var lblBody = new Label
                {
                    Text = msg.Text,
                    AutoSize = true,
                    MaximumSize = new Size(bubble.Width - 24, 0),
                    Dock = DockStyle.Top,
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 10f)
                };

                bubble.Controls.Add(lblBody);
                bubble.Controls.Add(lblHeader);
                _chatPanel.Controls.Add(bubble);
            }

            _chatPanel.ResumeLayout();
        }
    }
}
