using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Minibar
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--claude-sample") return AcceptClaude(args[1]);
            if (args.Length != 0) return 1;
            using (var mutex = new Mutex(false, @"Local\LlmUsageMinibar"))
            {
                if (!mutex.WaitOne(0)) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try { using (var app = new MinibarContext()) Application.Run(app); }
                catch (Exception) { MessageBox.Show("Could not start LLM Usage Minibar. Check the local settings folder.", "LLM Usage Minibar"); return 1; }
            }
            return 0;
        }

        private static int AcceptClaude(string id)
        {
            if (!Data.ValidId(id)) return 1;
            try
            {
                var input = new char[1048577];
                int count = Console.In.ReadBlock(input, 0, input.Length);
                if (count == input.Length) return 1;
                var reading = Sources.ParseClaude(Data.Json().DeserializeObject(new string(input, 0, count)));
                Data.WithSnapshotLock(id, () =>
                {
                    var accounts = Data.Read<List<Account>>(Data.ConfigPath);
                    if (reading != null && accounts != null && accounts.Any(a => a.Id == id && a.Provider == "Claude"))
                        Data.Save(Data.Snapshot(id), reading);
                });
                return 0;
            }
            catch (Exception) { return 1; }
        }
    }

    internal sealed class MinibarContext : ApplicationContext
    {
        private static readonly Color Background = Color.FromArgb(19, 24, 33);
        private static readonly Color Card = Color.FromArgb(29, 37, 49);
        private static readonly Color Muted = Color.FromArgb(164, 178, 196);
        private static readonly Color[] Accents = {
            Color.FromArgb(118, 231, 186), Color.FromArgb(255, 169, 123),
            Color.FromArgb(155, 181, 255), Color.FromArgb(219, 195, 255)
        };
        private readonly List<Account> accounts;
        private readonly Dictionary<string, Reading> readings = new Dictionary<string, Reading>();
        private readonly Dictionary<string, string> errors = new Dictionary<string, string>();
        private readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer { Interval = 180000 };
        private readonly System.Windows.Forms.Timer placement = new System.Windows.Forms.Timer { Interval = 1000 };
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly Dictionary<IntPtr, Strip> strips = new Dictionary<IntPtr, Strip>();
        private SummaryItem[] summary = new SummaryItem[0];
        private readonly Form details = new Form();
        private readonly FlowLayoutPanel cards = new FlowLayoutPanel();
        private readonly Label status = new Label();
        private bool busy;
        private bool docking = true;

        public MinibarContext()
        {
            accounts = Data.Read<List<Account>>(Data.ConfigPath) ?? new List<Account>();
            accounts.RemoveAll(a => a == null || !Data.ValidId(a.Id) || !Data.Providers.Contains(a.Provider));
            ConfigureDetails();
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open usage", null, (s, e) => ToggleDetails());
            menu.Items.Add("Refresh", null, async (s, e) => await Refresh());
            menu.Items.Add("Locate Codex…", null, async (s, e) => await LocateCodex());
            menu.Items.Add("Use automatic Codex detection", null, async (s, e) =>
            {
                if (busy) return;
                try { File.Delete(Data.CodexExecutablePath); }
                catch (IOException) { MessageBox.Show("Could not clear the saved Codex location."); return; }
                catch (UnauthorizedAccessException) { MessageBox.Show("Could not clear the saved Codex location."); return; }
                await Refresh();
            });
            var dock = new ToolStripMenuItem("Clock-side minibar") { Checked = true, CheckOnClick = true };
            dock.CheckedChanged += (s, e) => { docking = dock.Checked; PlaceStrip(); };
            menu.Items.Add(dock);
            menu.Items.Add("Exit", null, (s, e) => ExitThread());
            tray.Icon = SystemIcons.Information;
            tray.Text = "LLM Usage Minibar";
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleDetails(); };
            tray.Visible = true;
            refresh.Tick += async (s, e) => await Refresh();
            placement.Tick += (s, e) =>
            {
                if (LoadSnapshots()) Draw();
                else UpdateStrips();
            };
            refresh.Start();
            placement.Start();
            Draw();
            Application.Idle += FirstRefresh;
        }

        private async void FirstRefresh(object sender, EventArgs args)
        {
            Application.Idle -= FirstRefresh;
            await Refresh();
        }

        private void ConfigureDetails()
        {
            details.Text = "LLM Usage Minibar";
            details.BackColor = Background;
            details.ForeColor = Color.WhiteSmoke;
            details.Font = new Font("Segoe UI", 10);
            details.ShowInTaskbar = false;
            details.FormBorderStyle = FormBorderStyle.FixedToolWindow;
            details.StartPosition = FormStartPosition.Manual;
            details.Size = new Size(465, 445);
            details.TopMost = true;
            details.FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; details.Hide(); } };
            details.KeyPreview = true;
            details.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) details.Hide(); };

            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 47, Padding = new Padding(9, 7, 4, 0) };
            toolbar.Controls.Add(Button("Add account", AddAccount));
            toolbar.Controls.Add(Button("Refresh", async () => await Refresh()));
            status.AutoSize = true;
            status.ForeColor = Muted;
            status.Margin = new Padding(10, 8, 0, 0);
            toolbar.Controls.Add(status);
            cards.Dock = DockStyle.Fill;
            cards.FlowDirection = FlowDirection.TopDown;
            cards.WrapContents = false;
            cards.AutoScroll = true;
            cards.Padding = new Padding(9);
            details.Controls.Add(cards);
            details.Controls.Add(toolbar);
        }

        private static Button Button(string text, Action click)
        {
            var button = new Button { Text = text, AutoSize = true, Height = 29, BackColor = Card,
                ForeColor = Color.WhiteSmoke, FlatStyle = FlatStyle.Flat, TabStop = true, UseMnemonic = false };
            button.FlatAppearance.BorderColor = Color.FromArgb(62, 75, 92);
            button.Click += (s, e) => click();
            return button;
        }

        private void PlaceStrip()
        {
            var taskbars = docking && summary.Length > 0 ? Strip.Taskbars().ToArray() : new IntPtr[0];
            foreach (IntPtr handle in strips.Keys.Except(taskbars).ToArray())
            {
                strips[handle].Dispose();
                strips.Remove(handle);
            }
            foreach (IntPtr handle in taskbars)
            {
                Strip bar;
                if (!strips.TryGetValue(handle, out bar))
                {
                    bar = new Strip();
                    bar.Click += (s, e) => ToggleDetails((Strip)s);
                    strips.Add(handle, bar);
                }
                bar.SetSummary(summary);
                Rectangle bounds;
                if (!bar.TryPosition(handle, out bounds))
                {
                    if (bar.Visible) bar.Hide();
                    continue;
                }
                if (bar.Bounds != bounds) bar.Bounds = bounds;
                if (!bar.Visible) bar.Show();
            }
        }

        private void ToggleDetails(Strip bar = null)
        {
            Point anchor = bar == null ? Cursor.Position : new Point(bar.Right - 1, bar.Top);
            var screen = bar == null ? Screen.FromPoint(anchor) : Screen.FromRectangle(bar.Bounds);
            if (details.Visible && Screen.FromRectangle(details.Bounds).DeviceName == screen.DeviceName)
            { details.Hide(); return; }
            Rectangle working = screen.WorkingArea;
            details.Location = new Point(Math.Max(working.Left, Math.Min(working.Right - details.Width, anchor.X - details.Width)),
                Math.Max(working.Top, Math.Min(working.Bottom - details.Height, anchor.Y - details.Height - 5)));
            details.Show();
            details.Activate();
        }

        private bool LoadSnapshots()
        {
            bool changed = false;
            foreach (Account account in accounts.Where(a => a.Provider == "Claude" || a.Provider == "Grok"))
            {
                try
                {
                    var latest = Data.Read<Reading>(Data.Snapshot(account.Id));
                    Reading previous;
                    bool hadValue = readings.TryGetValue(account.Id, out previous);
                    if (latest == null || latest.Windows == null) changed |= readings.Remove(account.Id);
                    else if (!hadValue || latest.Observed != previous.Observed)
                    { readings[account.Id] = latest; changed = true; }
                }
                catch (Exception) { changed |= readings.Remove(account.Id); }
            }
            return changed;
        }

        private async Task Refresh()
        {
            if (busy) return;
            busy = true;
            status.Text = "Refreshing…";
            var active = accounts.Where(a => a.Provider == "OpenAI" || a.Provider == "Gemini").ToArray();
            try
            {
                await Task.WhenAll(active.Select(async account =>
                {
                    try
                    {
                        var reading = await Task.Run(() => Sources.Poll(account));
                        if (accounts.Contains(account))
                        {
                            readings[account.Id] = reading;
                            errors.Remove(account.Id);
                        }
                    }
                    catch (Exception ex)
                    {
                        if (accounts.Contains(account))
                            errors[account.Id] = ex is InvalidOperationException || ex is TimeoutException ?
                                ex.Message : "Could not read quota. Check the CLI or sign-in.";
                    }
                }));
                LoadSnapshots();
                Draw();
            }
            finally { busy = false; if (!details.IsDisposed) status.Text = ""; }
        }

        private void Draw()
        {
            UpdateStrips();
            cards.SuspendLayout();
            int scroll = -cards.AutoScrollPosition.Y;
            while (cards.Controls.Count > 0) cards.Controls[0].Dispose();
            if (accounts.Count == 0) cards.Controls.Add(new Label { Text = "Add an account to see its remaining quota.",
                ForeColor = Muted, AutoSize = true, Margin = new Padding(6, 18, 0, 0) });
            foreach (var account in accounts.OrderBy(a => Array.IndexOf(Data.Providers, a.Provider)))
                cards.Controls.Add(AccountCard(account));
            cards.ResumeLayout(true);
            cards.AutoScrollPosition = new Point(0, scroll);
        }

        private void UpdateStrips()
        {
            summary = TaskbarSummary.Build(accounts, readings, errors.ContainsKey, DateTimeOffset.UtcNow);
            PlaceStrip();
            string tooltip = string.Join("  ", summary.Select(item => (item.Name + " " + item.Value).Trim()));
            string title = tooltip.Length == 0 || tooltip.Length > 63 ? "LLM Usage Minibar · Click for all accounts" : tooltip;
            if (tray.Text != title) tray.Text = title;
        }

        private Control AccountCard(Account account)
        {
            Color accent = Accents[Array.IndexOf(Data.Providers, account.Provider)];
            var card = new FlowLayoutPanel { BackColor = Card, Width = 418, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown,
                Padding = new Padding(10, 7, 10, 7), WrapContents = false, MinimumSize = new Size(418, 0) };
            var header = new Panel { Size = new Size(390, 34), Margin = new Padding(0) };
            var heading = new Label { Text = account.Provider + "  /  " + account.Label + (account.Pinned ? "  •" : ""),
                ForeColor = accent, AutoSize = false, AutoEllipsis = true, Size = new Size(310, 26),
                Location = new Point(3, 0), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
            var rename = Button("Rename", () => RenameAccount(account));
            rename.Location = new Point(316, 0);
            header.Controls.AddRange(new Control[] { heading, rename });
            card.Controls.Add(header);
            Reading reading;
            string error;
            if (readings.TryGetValue(account.Id, out reading))
            {
                foreach (var quota in reading.Windows.Where(q => q != null).Take(32))
                {
                    bool expired = quota.Resets.HasValue && quota.Resets <= DateTimeOffset.Now;
                    string time = quota.Resets.HasValue ? "  ·  " + quota.Resets.Value.ToLocalTime().ToString("MM/dd HH:mm") : "";
                    card.Controls.Add(new Label { Text = quota.Window + "  ·  " + (expired ? "Awaiting update" : Remaining(quota) + " remaining") + time,
                        ForeColor = Color.WhiteSmoke, Width = 390, Height = 23, AutoEllipsis = true, UseMnemonic = false });
                    if (!expired && quota.Remaining.HasValue) card.Controls.Add(new Meter(quota.Remaining.Value, accent));
                }
                card.Controls.Add(new Label { Text = (account.Provider == "Grok" ? "Manual entry  ·  " : "Last update  ·  ") +
                    reading.Observed.ToLocalTime().ToString("MM/dd HH:mm"), ForeColor = Muted, AutoSize = true });
            }
            if (errors.TryGetValue(account.Id, out error) || reading == null)
                card.Controls.Add(new Label { Text = error ?? SetupHint(account.Provider), ForeColor = Muted,
                    AutoSize = true, MaximumSize = new Size(385, 0), UseMnemonic = false });
            string credits = CreditText(account, reading);
            card.Controls.Add(new Label { Text = "Extra credits  ·  " + credits, ForeColor = accent,
                AutoSize = true, MaximumSize = new Size(385, 0), UseMnemonic = false });
            var actions = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 3, 0, 0),
                MaximumSize = new Size(390, 0), WrapContents = true };
            if (account.Provider == "OpenAI")
            {
                actions.Controls.Add(Button("Sign in", async () => await Login(account)));
                actions.Controls.Add(Button("Device code", async () => await LoginWithDevice(account)));
            }
            else actions.Controls.Add(Button("Credits", () => EditCredits(account)));
            if (account.Provider == "Claude" || account.Provider == "Gemini")
                actions.Controls.Add(Button("Sign in", () => OpenProviderLogin(account.Provider)));
            if (account.Provider == "Claude")
            {
                actions.Controls.Add(Button("Open Claude Code", () => OpenProviderLogin("Claude", true)));
                actions.Controls.Add(Button("Copy setup command", () => CopyClaude(account)));
            }
            if (account.Provider == "Grok")
            {
                actions.Controls.Add(Button("Enter usage", () => ManualGrok(account)));
                actions.Controls.Add(Button("Dashboard", () => Process.Start("https://grok.com/dashboard/usage")));
            }
            actions.Controls.Add(Button("Pin", () =>
            {
                foreach (var other in accounts.Where(a => a.Provider == account.Provider)) other.Pinned = other == account;
                Save(); Draw();
            }));
            actions.Controls.Add(Button("Remove", async () => await Remove(account)));
            card.Controls.Add(actions);
            return card;
        }

        private static string Remaining(Quota quota)
        {
            return quota.Remaining.HasValue ? quota.Remaining.Value.ToString("0.#") + "%" : quota.Amount ?? "—";
        }

        private static string SetupHint(string provider)
        {
            switch (provider)
            {
                case "Claude": return "Sign in to Claude Code, then connect its status line. Claude Desktop's bundled executable can be used.";
                case "Gemini": return "Sign in to Antigravity, then click Refresh.";
                default: return "Waiting for usage data";
            }
        }

        private void OpenProviderLogin(string provider, bool openClaudeSession = false)
        {
            bool claude = provider == "Claude";
            string service = claude ? "Claude Code" : "Antigravity CLI";
            try
            {
                if (Sources.OpenProviderLogin(provider, openClaudeSession)) return;
                if (MessageBox.Show(details, service + " was not found on this PC. Open its official setup guide?",
                    service, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    Process.Start(claude ? "https://code.claude.com/docs/en/setup" : "https://antigravity.google/docs/install/");
            }
            catch (Exception)
            {
                MessageBox.Show(details, "Could not open " + service + ".", service);
            }
        }

        private static string CreditText(Account account, Reading reading)
        {
            if (account.Provider == "OpenAI")
                return reading == null || reading.Credits == null ? "Balance unavailable" : reading.Credits;
            var credit = account.ExtraCredit;
            if (credit == null) return "No manual balance";
            DateTimeOffset? updated = Data.Reset(credit.RecordedAt);
            return credit.Amount.ToString("0.##") + " " + credit.Unit + " · Manual" +
                (updated.HasValue ? " " + updated.Value.ToLocalTime().ToString("MM/dd HH:mm") : "");
        }

        private void EditCredits(Account account)
        {
            if (busy) return;
            using (var dialog = new Form { Text = account.Provider + " extra credit balance", Size = new Size(355, 208),
                StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false })
            {
                var enabled = new CheckBox { Left = 14, Top = 12, Width = 310, Text = "Show a manually recorded balance",
                    Checked = account.ExtraCredit != null };
                var amount = new NumericUpDown { Left = 14, Top = 45, Width = 125, Maximum = 1000000000,
                    DecimalPlaces = 2, ThousandsSeparator = true, Enabled = enabled.Checked, AccessibleName = "Remaining balance" };
                var unit = new ComboBox { Left = 151, Top = 45, Width = 168, DropDownStyle = ComboBoxStyle.DropDownList,
                    Enabled = enabled.Checked, AccessibleName = "Balance unit" };
                unit.Items.AddRange(new object[] { "credits", "USD", "KRW", "EUR", "GBP", "JPY", "CAD", "AUD" });
                unit.SelectedItem = account.ExtraCredit == null ? account.Provider == "Gemini" ? "credits" : "USD" : account.ExtraCredit.Unit;
                if (unit.SelectedIndex < 0) unit.SelectedIndex = 0;
                if (account.ExtraCredit != null)
                    amount.Value = Math.Min(amount.Maximum, Math.Max(amount.Minimum, account.ExtraCredit.Amount));
                enabled.CheckedChanged += (s, e) => { amount.Enabled = enabled.Checked; unit.Enabled = enabled.Checked; };
                string source;
                switch (account.Provider)
                {
                    case "Claude": source = "https://claude.ai/settings/usage"; break;
                    case "Gemini": source = "https://antigravity.google/docs/cli/commands/credits/"; break;
                    default: source = "https://grok.com/dashboard/usage"; break;
                }
                var link = new LinkLabel { Text = "Where to check the balance", Left = 14, Top = 81, AutoSize = true };
                link.LinkClicked += (s, e) => Process.Start(source);
                var ok = new Button { Text = "Save", Left = 244, Top = 107, DialogResult = DialogResult.OK };
                dialog.Controls.AddRange(new Control[] { enabled, amount, unit, link, ok });
                dialog.AcceptButton = ok;
                if (dialog.ShowDialog(details) != DialogResult.OK) return;
                var previous = account.ExtraCredit;
                account.ExtraCredit = enabled.Checked ? new ManualCredit { Amount = amount.Value,
                    Unit = (string)unit.SelectedItem, RecordedAt = DateTimeOffset.UtcNow.ToString("O") } : null;
                try { Save(); }
                catch (Exception) { account.ExtraCredit = previous; MessageBox.Show(details, "Could not save the credit balance."); return; }
                Draw();
            }
        }

        private void AddAccount()
        {
            if (busy) return;
            using (var dialog = new Form { Text = "Add account", ClientSize = new Size(367, 208), StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false })
            {
                var providerLabel = new Label { Text = "Service", Left = 15, Top = 12, AutoSize = true };
                var providers = new ComboBox { Left = 14, Top = 32, Width = 337, DropDownStyle = ComboBoxStyle.DropDownList,
                    AccessibleName = "Service" };
                providers.Items.AddRange(Data.Providers);
                providers.SelectedIndex = 0;
                var nameLabel = new Label { Text = "Nickname (optional)", Left = 15, Top = 67, AutoSize = true };
                var name = new TextBox { Left = 14, Top = 88, Width = 337, MaxLength = 36, AccessibleName = "Nickname (optional)" };
                var hint = new Label { Left = 15, Top = 117, Width = 334, Height = 48 };
                Action updateHint = () =>
                {
                    switch ((string)providers.SelectedItem)
                    {
                        case "OpenAI": hint.Text = "Use any display name, such as Personal or Work. Sign in on the new account card after adding it."; break;
                        case "Claude": hint.Text = "Use any display name. Sign in and link your Claude Code status line from the new card."; break;
                        case "Gemini": hint.Text = "Use any display name. Sign in to Antigravity from the new card, then refresh."; break;
                        default: hint.Text = "Use any display name. After adding it, enter the usage shown on your Grok dashboard."; break;
                    }
                };
                providers.SelectedIndexChanged += (s, e) => updateHint();
                updateHint();
                var ok = new Button { Text = "Add", Left = 275, Top = 171, Width = 76, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Cancel", Left = 193, Top = 171, Width = 76, DialogResult = DialogResult.Cancel };
                dialog.Controls.AddRange(new Control[] { providerLabel, providers, nameLabel, name, hint, cancel, ok });
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(details) != DialogResult.OK) return;
                string provider = (string)providers.SelectedItem;
                if (provider == "Gemini" && accounts.Any(a => a.Provider == provider))
                { MessageBox.Show(details, "Gemini follows the active Antigravity CLI sign-in."); return; }
                accounts.Add(new Account { Id = Guid.NewGuid().ToString("N"), Provider = provider,
                    Label = string.IsNullOrWhiteSpace(name.Text) ? "Account " + (accounts.Count(a => a.Provider == provider) + 1) : name.Text.Trim() });
                Save(); Draw();
            }
        }

        private void Save() { Data.Save(Data.ConfigPath, accounts); }

        private void RenameAccount(Account account)
        {
            if (busy) return;
            using (var dialog = new Form { Text = "Rename " + account.Provider + " account",
                ClientSize = new Size(337, 144), StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false })
            {
                var label = new Label { Text = "Nickname", Left = 14, Top = 13, AutoSize = true };
                var name = new TextBox { Text = account.Label, Left = 14, Top = 34, Width = 309,
                    MaxLength = 36, AccessibleName = "Nickname" };
                var hint = new Label { Text = "This name appears on the minibar and account card.",
                    Left = 14, Top = 63, Width = 309, Height = 28 };
                var save = new Button { Text = "Save", Left = 248, Top = 103, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Cancel", Left = 167, Top = 103, DialogResult = DialogResult.Cancel };
                name.TextChanged += (s, e) => save.Enabled = !string.IsNullOrWhiteSpace(name.Text);
                save.Enabled = !string.IsNullOrWhiteSpace(name.Text);
                dialog.Controls.AddRange(new Control[] { label, name, hint, cancel, save });
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                dialog.ActiveControl = name;
                name.SelectAll();
                if (dialog.ShowDialog(details) != DialogResult.OK || string.IsNullOrWhiteSpace(name.Text)) return;
                string previous = account.Label;
                account.Label = name.Text.Trim();
                try { Save(); }
                catch (Exception) { account.Label = previous; MessageBox.Show(details, "Could not save the nickname."); return; }
                Draw();
            }
        }

        private async Task LocateCodex()
        {
            if (busy) return;
            if (!details.Visible) ToggleDetails();
            using (var picker = new OpenFileDialog { Title = "Choose the official codex.exe",
                Filter = "Codex executable (codex.exe)|codex.exe", FileName = "codex.exe", RestoreDirectory = true })
            {
                if (picker.ShowDialog(details) != DialogResult.OK) return;
                if (!CodexDiscovery.IsCodexExecutable(picker.FileName) || !File.Exists(picker.FileName))
                {
                    MessageBox.Show(details, "Select the official codex.exe on this PC.");
                    return;
                }
                try { Data.Save(Data.CodexExecutablePath, picker.FileName); }
                catch (IOException) { MessageBox.Show(details, "Could not save the Codex location."); return; }
                catch (UnauthorizedAccessException) { MessageBox.Show(details, "Could not save the Codex location."); return; }
            }
            await Refresh();
        }

        private async Task Login(Account account)
        {
            if (busy) return;
            busy = true;
            status.Text = "Finish sign-in in your browser…";
            bool success = false;
            try { await Task.Run(() => Sources.CodexLogin(account, false)); success = true; }
            catch (Exception ex)
            { MessageBox.Show(details, ex is InvalidOperationException ? ex.Message : "Codex sign-in failed."); }
            finally { busy = false; status.Text = ""; }
            if (success) await Refresh();
        }

        private async Task LoginWithDevice(Account account)
        {
            if (busy) return;
            busy = true;
            bool signedIn = false;
            try
            {
                using (var cancellation = new CancellationTokenSource())
                using (var dialog = new Form { Text = "OpenAI device sign-in", Size = new Size(414, 216),
                    FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                    MaximizeBox = false, MinimizeBox = false })
                {
                    var message = new Label { Text = "Requesting a one-time code from Codex…", Left = 14, Top = 13,
                        Width = 365, Height = 40 };
                    var codeBox = new TextBox { Left = 14, Top = 59, Width = 365, ReadOnly = true,
                        AccessibleName = "One-time device code" };
                    var open = new Button { Left = 14, Top = 91, Width = 174, Text = "Open ChatGPT device page", Enabled = false };
                    open.Click += (s, e) => Process.Start(Sources.CodexDeviceUrl);
                    var close = new Button { Left = 304, Top = 91, Width = 75, Text = "Cancel", DialogResult = DialogResult.Cancel };
                    var hint = new Label { Left = 14, Top = 126, Width = 365, Height = 35,
                        Text = "Your ChatGPT account or workspace must allow device code sign-in." };
                    dialog.CancelButton = close;
                    dialog.Controls.AddRange(new Control[] { message, codeBox, open, close, hint });
                    var code = new Progress<string>(value =>
                    {
                        if (dialog.IsDisposed || !dialog.Visible) return;
                        codeBox.Text = value;
                        message.Text = "Enter this code on the official ChatGPT device page.";
                        open.Enabled = true;
                    });
                    Task completion = null;
                    dialog.Shown += (s, e) =>
                    {
                        completion = Task.Run(() => Sources.CodexDeviceLogin(account, code, cancellation.Token));
                        completion.ContinueWith(task =>
                        {
                            if (dialog.Visible) dialog.Close();
                        }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.FromCurrentSynchronizationContext());
                    };
                    dialog.ShowDialog(details);
                    if (completion != null)
                    {
                        if (!completion.IsCompleted) cancellation.Cancel();
                        await completion;
                        signedIn = true;
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                MessageBox.Show(details, error is InvalidOperationException || error is TimeoutException ?
                    error.Message : "Device sign-in could not complete.");
            }
            finally { busy = false; }
            if (signedIn) await Refresh();
        }

        private async Task Remove(Account account)
        {
            if (busy) return;
            if (MessageBox.Show(details, "Remove " + account.Label + " from the minibar?", "Remove account",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            busy = true;
            try
            {
                if (account.Provider == "OpenAI" && Directory.Exists(Data.CodexHome(account.Id)))
                    await Task.Run(() => Sources.CodexLogin(account, true));
                Data.WithSnapshotLock(account.Id, () =>
                {
                    int index = accounts.IndexOf(account);
                    accounts.RemoveAt(index);
                    try { Save(); }
                    catch { accounts.Insert(index, account); throw; }
                    File.Delete(Data.Snapshot(account.Id));
                });
                readings.Remove(account.Id);
                errors.Remove(account.Id);
                Draw();
            }
            catch (Exception) { MessageBox.Show(details, "Could not finish removal. Check that Codex is installed and try again."); }
            finally { busy = false; }
        }

        private void CopyClaude(Account account)
        {
            string command = "\"" + Application.ExecutablePath.Replace('\\', '/') + "\" --claude-sample " + account.Id;
            try { Clipboard.SetText(command); MessageBox.Show(details, "Command copied. Set it as the Claude Code statusLine command for this account.", "Claude Code"); }
            catch (Exception) { MessageBox.Show(details, "Could not copy the command."); }
        }

        private void ManualGrok(Account account)
        {
            using (var dialog = new Form { Text = "Grok remaining percentage", Size = new Size(325, 175),
                FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false, MinimizeBox = false })
            {
                var percent = new NumericUpDown { Left = 14, Top = 12, Width = 100, Maximum = 100, DecimalPlaces = 1 };
                var reset = new DateTimePicker { Left = 14, Top = 46, Width = 275, Format = DateTimePickerFormat.Custom,
                    CustomFormat = "'Reset'  yyyy-MM-dd HH:mm", ShowCheckBox = true, Checked = false };
                var ok = new Button { Text = "Save", Left = 214, Top = 79, DialogResult = DialogResult.OK };
                dialog.Controls.AddRange(new Control[] { percent, reset, ok });
                dialog.AcceptButton = ok;
                if (dialog.ShowDialog(details) != DialogResult.OK) return;
                var reading = Data.NewReading(new[] { new Quota { Window = "Subscription",
                    Remaining = (double)percent.Value, Resets = reset.Checked ? new DateTimeOffset(reset.Value) : (DateTimeOffset?)null } });
                Data.Save(Data.Snapshot(account.Id), reading);
                readings[account.Id] = reading;
                Draw();
            }
        }

        protected override void ExitThreadCore()
        {
            refresh.Stop(); placement.Stop();
            tray.Visible = false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            refresh.Dispose(); placement.Dispose();
            foreach (var bar in strips.Values) bar.Dispose();
            details.Dispose();
            base.ExitThreadCore();
        }

        private sealed class Meter : Control
        {
            private readonly double percentage;
            private readonly Color accent;
            public Meter(double value, Color color)
            { percentage = Math.Max(0, Math.Min(value, 100)); accent = color; Size = new Size(382, 4); Margin = new Padding(5, 0, 0, 4); }
            protected override void OnPaint(PaintEventArgs e)
            {
                using (var track = new SolidBrush(Color.FromArgb(52, 67, 83)))
                using (var fill = new SolidBrush(accent))
                {
                    e.Graphics.FillRectangle(track, ClientRectangle);
                    e.Graphics.FillRectangle(fill, 0, 0, (float)(ClientSize.Width * percentage / 100), ClientSize.Height);
                }
            }
        }

        private sealed class Strip : Form
        {
            [StructLayout(LayoutKind.Sequential)]
            private struct Rect { public int Left, Top, Right, Bottom; }
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string title);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
            [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out Rect rect);
            [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
            private SummaryItem[] summary = new SummaryItem[0];
            public Strip()
            {
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                BackColor = Background;
                Font = new Font("Segoe UI", 9);
                ClientSize = new Size(354, 29);
                Cursor = Cursors.Hand;
                DoubleBuffered = true;
                AccessibleName = "LLM usage, click for details";
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            public void SetSummary(SummaryItem[] items)
            {
                bool changed = !summary.Select(item => item.Name + "\n" + item.Value)
                    .SequenceEqual(items.Select(item => item.Name + "\n" + item.Value));
                summary = items;
                if (changed) Invalidate();
            }
            protected override CreateParams CreateParams
            {
                get { var value = base.CreateParams; value.ExStyle |= 0x08000000 | 0x00000080; return value; }
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                const TextFormatFlags options = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
                int left = 0;
                foreach (SummaryItem item in TaskbarSummary.Fit(summary, ClientSize.Width))
                {
                    Color color = item.ProviderIndex < 0 ? Muted : Accents[item.ProviderIndex];
                    if (left != 0) e.Graphics.DrawLine(Pens.DimGray, left, 8, left, ClientSize.Height - 8);
                    int valueWidth = string.IsNullOrEmpty(item.Value) ? 0 :
                        Math.Min(item.Width - 10, TextRenderer.MeasureText(e.Graphics, item.Value, Font, new Size(1000, ClientSize.Height), options).Width + 4);
                    int nameWidth = item.Width - 10 - valueWidth;
                    if (!string.IsNullOrEmpty(item.Name) && nameWidth > 0)
                        TextRenderer.DrawText(e.Graphics, item.Name, Font, new Rectangle(left + 5, 0, nameWidth, ClientSize.Height),
                        color, options | TextFormatFlags.EndEllipsis);
                    if (valueWidth > 0)
                        TextRenderer.DrawText(e.Graphics, item.Value, Font,
                            new Rectangle(left + (string.IsNullOrEmpty(item.Name) ? 5 : item.Width - 5 - valueWidth), 0, valueWidth, ClientSize.Height),
                            color, options | TextFormatFlags.EndEllipsis);
                    left += item.Width;
                }
            }
            public static IEnumerable<IntPtr> Taskbars()
            {
                IntPtr primary = FindWindow("Shell_TrayWnd", null);
                if (primary != IntPtr.Zero) yield return primary;
                IntPtr handle = IntPtr.Zero;
                while ((handle = FindWindowEx(IntPtr.Zero, handle, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                    yield return handle;
            }

            public bool TryPosition(IntPtr taskbar, out Rectangle bounds)
            {
                bounds = Rectangle.Empty;
                Rect bar, tray;
                if (taskbar == IntPtr.Zero || !IsWindowVisible(taskbar) || !GetWindowRect(taskbar, out bar)) return false;
                int height = Height;
                if (bar.Right - bar.Left < 2 * (bar.Bottom - bar.Top) || bar.Bottom - bar.Top < height) return false;
                Rectangle screen = Screen.FromHandle(taskbar).Bounds;
                if (Math.Min(bar.Bottom, screen.Bottom) - Math.Max(bar.Top, screen.Top) < height) return false;
                IntPtr area = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
                int right = area != IntPtr.Zero && GetWindowRect(area, out tray) && tray.Left > bar.Left && tray.Left <= bar.Right
                    ? tray.Left : bar.Right - 160;
                int available = (right - bar.Left - 6) / 2;
                int width = TaskbarSummary.Fit(summary, available).Sum(item => item.Width);
                if (width == 0) return false;
                bounds = new Rectangle(right - width - 6, bar.Top + (bar.Bottom - bar.Top - height) / 2, width, height);
                return true;
            }
        }
    }
}
