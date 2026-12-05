using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SpeechRestruct
{
    internal sealed class ChatWindow : Form
    {
        private static readonly Color Background = Color.FromArgb(23, 28, 36), Surface = Color.FromArgb(34, 42, 54), Muted = Color.FromArgb(170, 187, 207);
        private readonly ChatHistory history;
        private readonly Func<FormatterProfile> profile;
        private readonly Func<uint> device;
        private readonly Func<bool> available;
        private readonly ListBox chats = new ListBox();
        private readonly RichTextBox transcript = new RichTextBox();
        private readonly TextBox draft = new TextBox();
        private readonly Label heading = new Label(), status = new Label(), count = new Label();
        private readonly Button send, talk, cancel, retry, pin, rename, remove, create;
        private readonly ProgressBar progress = new ProgressBar();
        private readonly System.Windows.Forms.Timer audio = new System.Windows.Forms.Timer { Interval = 40 };
        private string selected;
        private bool rendering, working, closing;
        private CancellationTokenSource operation;
        private Microphone microphone;
        private int voicePeak;
        internal bool Busy { get { return working || microphone != null; } }

        internal ChatWindow(Func<FormatterProfile> getProfile, Func<uint> getDevice, Func<bool> canStart, string historyPath)
        {
            profile = getProfile; device = getDevice; available = canStart;
            history = new ChatHistory(historyPath); history.Load();
            Text = "Chat with AI"; BackColor = Background; ForeColor = Color.WhiteSmoke;
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Segoe UI", 10); Size = new Size(960, 680); MinimumSize = new Size(760, 520);
            StartPosition = FormStartPosition.CenterScreen;
            HandleCreated += delegate { int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4); int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); };
            var sidebar = new Panel { Dock = DockStyle.Left, Width = 230, Padding = new Padding(12), BackColor = Color.FromArgb(16, 21, 28) };
            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 88, WrapContents = true };
            create = Button("New chat", delegate { selected = null; draft.Clear(); RefreshChats(); });
            rename = Button("Rename", Rename);
            pin = Button("Pin", delegate { Change(delegate { history.Pin(selected); }); });
            remove = Button("Delete", Delete);
            tools.Controls.AddRange(new Control[] { create, rename, pin, remove });
            count.Dock = DockStyle.Bottom; count.Height = 48; count.ForeColor = Muted;
            chats.Dock = DockStyle.Fill; chats.BorderStyle = BorderStyle.None; chats.BackColor = sidebar.BackColor; chats.ForeColor = ForeColor;
            chats.IntegralHeight = false; chats.DrawMode = DrawMode.OwnerDrawFixed; chats.ItemHeight = 52;
            chats.AccessibleName = "AI conversations";
            chats.DrawItem += delegate(object sender, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                var c = (Conversation)chats.Items[e.Index];
                using (var fill = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Color.FromArgb(48, 67, 91) : sidebar.BackColor)) e.Graphics.FillRectangle(fill, e.Bounds);
                TextRenderer.DrawText(e.Graphics, c.ToString(), Font, new Rectangle(e.Bounds.X + 7, e.Bounds.Y + 5, e.Bounds.Width - 14, 23), ForeColor,
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, c.UpdatedUtc.ToLocalTime().ToString("d MMM · HH:mm"), Font,
                    new Rectangle(e.Bounds.X + 7, e.Bounds.Y + 28, e.Bounds.Width - 14, 20), Muted, TextFormatFlags.NoPrefix);
            };
            chats.SelectedIndexChanged += delegate
            {
                if (rendering || Busy) return;
                var c = chats.SelectedItem as Conversation; selected = c == null ? null : c.Id; draft.Clear(); Render();
            };
            sidebar.Controls.Add(chats); sidebar.Controls.Add(tools); sidebar.Controls.Add(count);
            var main = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 6 };
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var row in new[] { 44, -1, 42, 90, 46, 4 }) main.RowStyles.Add(row < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, row));
            heading.Dock = DockStyle.Fill; heading.Font = new Font("Segoe UI", 14); heading.AutoEllipsis = true;
            transcript.Dock = DockStyle.Fill; transcript.ReadOnly = true; transcript.BorderStyle = BorderStyle.None;
            transcript.BackColor = Background; transcript.ForeColor = ForeColor; transcript.Font = new Font("Segoe UI", 11); transcript.DetectUrls = false;
            transcript.AccessibleName = "AI conversation messages";
            status.Dock = DockStyle.Fill; status.ForeColor = Muted; status.AutoEllipsis = true; status.TextAlign = ContentAlignment.MiddleLeft;
            draft.Dock = DockStyle.Fill; draft.Multiline = true; draft.MaxLength = 3000; draft.BackColor = Surface; draft.ForeColor = ForeColor;
            draft.BorderStyle = BorderStyle.FixedSingle; draft.ScrollBars = ScrollBars.Vertical; draft.AccessibleName = "Message to local AI";
            draft.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; if (!Busy) Send(false); } };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            send = Button("Send", delegate { Send(false); }); talk = Button("Talk", ToggleVoice);
            cancel = Button("Stop", Stop); retry = Button("Retry", delegate { Send(true); });
            actions.Controls.AddRange(new Control[] { send, talk, cancel, retry });
            progress.Dock = DockStyle.Fill; progress.Style = ProgressBarStyle.Marquee; progress.Visible = false;
            main.Controls.Add(heading, 0, 0); main.Controls.Add(transcript, 0, 1); main.Controls.Add(status, 0, 2);
            main.Controls.Add(draft, 0, 3); main.Controls.Add(actions, 0, 4); main.Controls.Add(progress, 0, 5);
            Controls.Add(main); Controls.Add(sidebar);
            DarkScrollbars.Attach(chats); DarkScrollbars.Attach(transcript); DarkScrollbars.Attach(draft);
            audio.Tick += delegate
            {
                try { if (microphone != null) { microphone.Read(true); voicePeak = Math.Max(voicePeak, microphone.Level); status.Text = "Listening…  " + new string('▮', Math.Min(20, microphone.Level / 3)); if (microphone.AtLimit) ToggleVoice(); } }
                catch (Exception error) { Stop(); status.Text = error.Message; }
            };
            FormClosing += delegate { closing = true; Stop(); };
            FormClosed += delegate { audio.Dispose(); };
            RefreshChats();
        }

        private static Button Button(string text, Action action)
        {
            var b = new Button { Text = text, Width = 94, Height = 32, FlatStyle = FlatStyle.Flat, BackColor = Surface, ForeColor = Color.WhiteSmoke };
            b.FlatAppearance.BorderSize = 0; b.Click += delegate { action(); };
            b.Resize += delegate
            {
                using (var path = new GraphicsPath())
                {
                    int d = 12; var r = b.ClientRectangle;
                    path.AddArc(0, 0, d, d, 180, 90); path.AddArc(r.Right - d, 0, d, d, 270, 90);
                    path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(0, r.Bottom - d, d, d, 90, 90); path.CloseFigure();
                    var old = b.Region; b.Region = new Region(path); if (old != null) old.Dispose();
                }
            };
            // Trigger initial rounding after installing the resize handler.
            b.Width++;
            return b;
        }
        private void RefreshChats()
        {
            rendering = true; chats.BeginUpdate();
            try { chats.Items.Clear(); foreach (var c in history.Entries) chats.Items.Add(c); for (int i = 0; i < chats.Items.Count; i++) if (((Conversation)chats.Items[i]).Id == selected) chats.SelectedIndex = i; }
            finally { chats.EndUpdate(); rendering = false; }
            count.Text = "AI chats · " + history.Entries.Count() + " / 100\nPinned chats are kept.";
            Render();
        }
        private void Render()
        {
            var c = history.Find(selected);
            heading.Text = (c == null ? "New chat" : c.Title) + " · " + profile().DisplayName;
            transcript.Clear();
            if (c == null) transcript.Text = "Talk or type to your local model.\n\nChats stay on this computer. At 100 conversations, the oldest unpinned chat is removed when you start another.";
            else foreach (var message in c.Messages)
            {
                transcript.SelectionColor = message.Role == "user" ? Color.FromArgb(164, 208, 255) : Muted;
                transcript.AppendText(message.Role == "user" ? "You\n" : "AI\n");
                transcript.SelectionColor = ForeColor; transcript.AppendText(message.Content + "\n\n");
            }
            transcript.SelectionStart = transcript.TextLength; transcript.ScrollToCaret();
            pin.Text = c != null && c.Pinned ? "Unpin" : "Pin";
            if (!Busy)
            {
                bool shortened = c != null && c.Messages.Sum(m => m.Content.Length + 24) > 6000;
                status.Text = shortened ? "Older messages are saved, but only recent turns fit the model context." : "Local chat · Enter to send · Shift+Enter for a new line";
            }
            ControlsState();
        }
        private void ControlsState()
        {
            chats.Enabled = create.Enabled = !Busy;
            pin.Enabled = rename.Enabled = remove.Enabled = !Busy && history.Find(selected) != null;
            draft.Enabled = send.Enabled = !Busy;
            talk.Enabled = !working; talk.Text = microphone == null ? "Talk" : "Stop & send";
            cancel.Enabled = Busy;
            var c = history.Find(selected);
            retry.Enabled = !Busy && c != null && c.Messages.LastOrDefault() != null && c.Messages.Last().Role == "user";
            progress.Visible = working;
        }
        private void Change(Action action)
        {
            try { action(); RefreshChats(); }
            catch (Exception error) { RefreshChats(); status.Text = "Could not save change: " + error.Message; }
        }
        private void Rename()
        {
            var c = history.Find(selected); if (c == null) return;
            using (var dialog = new Form { Text = "Rename conversation", ClientSize = new Size(380, 112), BackColor = Background, ForeColor = ForeColor,
                StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false })
            using (var input = new TextBox { Text = c.Title, MaxLength = 80, Bounds = new Rectangle(16, 16, 348, 26), BackColor = Surface, ForeColor = ForeColor })
            {
                var save = Button("Save", delegate { dialog.DialogResult = DialogResult.OK; }); save.Location = new Point(269, 62);
                dialog.Controls.Add(input); dialog.Controls.Add(save); dialog.AcceptButton = save;
                if (dialog.ShowDialog(this) == DialogResult.OK) Change(delegate { history.Rename(selected, input.Text); });
            }
        }
        private void Delete()
        {
            if (history.Find(selected) == null) return;
            if (MessageBox.Show(this, "Delete this conversation from saved chat history?", "Delete conversation", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Change(delegate { history.Delete(selected); selected = null; });
        }
        private async void Send(bool retrying)
        {
            if (Busy) return;
            if (!available()) { status.Text = "Finish dictation or Ask AI before sending a chat message."; return; }
            string text = draft.Text.Trim();
            if (!retrying && text.Length == 0) return;
            if (!retrying && text.Length > 3000) { status.Text = "Shorten this message to 3,000 characters before sending. Your draft is kept."; return; }
            try
            {
                var c = history.Find(selected);
                if (retrying) { if (c == null || c.Messages.Count == 0 || c.Messages.Last().Role != "user") return; }
                else
                {
                    if (c == null) { c = history.Create(text); selected = c.Id; }
                    else history.Append(c.Id, "user", text);
                    draft.Clear();
                }
                c = history.Find(selected);
                var request = c.Messages.Select(m => new ChatMessage { Role = m.Role, Content = m.Content }).ToArray();
                string id = selected; var settings = profile();
                working = true; operation = new CancellationTokenSource(); var token = operation.Token;
                RefreshChats(); status.Text = "Generating locally…";
                string answer = await Task.Run(() => LocalFormatter.Chat(request, settings, token));
                if (closing || token.IsCancellationRequested) return;
                // Keep a generated answer visible if the disk becomes unavailable; never silently discard it.
                try { history.Append(id, "assistant", answer); RefreshChats(); status.Text = request.Sum(m => m.Content.Length + 24) > 6000 ? "Older messages are saved; recent turns used for context." : "Ready · Enter to send · Shift+Enter for a new line"; }
                catch (Exception error) { transcript.AppendText("AI (not saved)\n" + answer); status.Text = "Answer generated but could not be saved: " + error.Message; }
            }
            catch (OperationCanceledException) { if (!closing) status.Text = "Stopped. Your message is saved; use Retry to ask again."; }
            catch (Exception error) { if (!closing) status.Text = "Chat failed: " + error.Message + " Your message is kept; use Retry."; }
            finally { working = false; if (operation != null) { operation.Dispose(); operation = null; } if (!closing) ControlsState(); }
        }
        private async void ToggleVoice()
        {
            if (working) return;
            if (microphone == null)
            {
                if (!available()) { status.Text = "Finish dictation or Ask AI before recording a chat."; return; }
                try { voicePeak = 0; microphone = new Microphone(device()); audio.Start(); status.Text = "Listening…"; ControlsState(); }
                catch (Exception error) { Stop(); status.Text = error.Message; }
                return;
            }
            byte[] pcm;
            try { pcm = microphone.Finish(); }
            catch (Exception error) { Stop(); status.Text = error.Message; return; }
            voicePeak = Math.Max(voicePeak, microphone.Level);
            microphone.Dispose(); microphone = null; audio.Stop();
            if (voicePeak < 2) { Array.Clear(pcm, 0, pcm.Length); status.Text = "No speech detected. Try again or type a message."; ControlsState(); return; }
            working = true; operation = new CancellationTokenSource(); var token = operation.Token; ControlsState(); status.Text = "Transcribing locally…";
            string raw = null;
            try { raw = await Task.Run(() => new Whisper(Application.StartupPath).Transcribe(pcm, token)); }
            catch (OperationCanceledException) { if (!closing) status.Text = "Voice message cancelled."; }
            catch (Exception error) { if (!closing) status.Text = "Transcription failed: " + error.Message; }
            finally { Array.Clear(pcm, 0, pcm.Length); working = false; operation.Dispose(); operation = null; if (!closing) ControlsState(); }
            if (closing || token.IsCancellationRequested) return;
            if (string.IsNullOrWhiteSpace(raw)) { status.Text = "No speech detected. Try again or type a message."; return; }
            if (draft.TextLength + raw.Length > draft.MaxLength) { draft.Text = draft.Text + " " + raw; status.Text = "Voice draft kept. Shorten it to 3,000 characters before sending."; return; }
            draft.AppendText((draft.TextLength == 0 ? "" : " ") + raw);
            Send(false);
        }
        private void Stop()
        {
            if (operation != null) operation.Cancel();
            audio.Stop(); if (microphone != null) { microphone.Dispose(); microphone = null; }
            if (!closing) { status.Text = "Stopped."; ControlsState(); }
        }
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
