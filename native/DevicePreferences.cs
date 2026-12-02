using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SpeechRestruct
{
    internal static class PreferencesUi
    {
        private static readonly Color Background = Color.FromArgb(25, 27, 31);
        private static readonly Color Surface = Color.FromArgb(34, 37, 43);
        private static readonly Color Text = Color.FromArgb(239, 240, 244);
        private static readonly Color Muted = Color.FromArgb(168, 174, 186);

        internal static string PickMicrophone(IWin32Window owner, string current)
        {
            using (var dialog = Window("Microphone", new Size(482, 245)))
            using (var tick = new Timer { Interval = 60 })
            {
                var help = Label("Choose the input SpeechRestruct uses for dictation.", 20, 18, 441, 25);
                var picker = new ComboBox { Bounds = new Rectangle(20, 52, 440, 28), DropDownStyle = ComboBoxStyle.DropDownList };
                var meter = new ProgressBar { Bounds = new Rectangle(20, 137, 440, 10), AccessibleName = "Microphone level" };
                var status = Label("", 20, 156, 440, 31);
                var test = Button("Test microphone", 20, 92, 146);
                var refresh = Button("Refresh devices", 174, 92, 143);
                var save = Button("Use microphone", 313, 200, 147);
                Microphone preview = null;
                DateTime stopAt = DateTime.MinValue;

                Action stop = delegate
                {
                    tick.Stop();
                    if (preview != null) preview.Dispose();
                    preview = null;
                    meter.Value = 0;
                    test.Text = "Test microphone";
                };
                Action load = delegate
                {
                    var currentItem = picker.SelectedItem as InputDevice;
                    var wanted = currentItem == null ? current : currentItem.Key;
                    picker.Items.Clear();
                    var inputs = InputDevice.List();
                    foreach (var input in inputs) picker.Items.Add(input);
                    int index = inputs.FindIndex(input => string.Equals(input.Key, wanted, StringComparison.OrdinalIgnoreCase));
                    picker.SelectedIndex = Math.Max(0, index);
                    status.Text = index < 0 && !string.IsNullOrEmpty(wanted) ?
                        "Previous microphone unavailable. Choose a connected input." : "Test uses a level meter only.";
                };
                picker.SelectedIndexChanged += delegate { stop(); status.Text = "Test uses a level meter only."; };
                refresh.Click += delegate { stop(); load(); };
                save.Click += delegate { if (picker.SelectedItem != null) dialog.DialogResult = DialogResult.OK; };
                test.Click += delegate
                {
                    if (preview != null) { stop(); status.Text = "Microphone test stopped."; return; }
                    var device = picker.SelectedItem as InputDevice;
                    if (device == null) return;
                    var connected = InputDevice.Find(device.Key);
                    if (connected == null) { status.Text = "Input disconnected. Refresh devices and try again."; return; }
                    try
                    {
                        preview = new Microphone(connected.Index, captureAudio: false);
                        test.Text = "Stop test";
                        status.Text = "Speak normally to check the level.";
                        stopAt = DateTime.UtcNow.AddSeconds(15);
                        tick.Start();
                    }
                    catch (InvalidOperationException) { status.Text = "Could not open this microphone. Check its connection."; }
                };
                tick.Tick += delegate
                {
                    if (DateTime.UtcNow >= stopAt) { stop(); status.Text = "Microphone test finished."; return; }
                    try { preview.Read(true); meter.Value = preview.Level; }
                    catch (InvalidOperationException) { stop(); status.Text = "Input stopped. Refresh devices and try again."; }
                };
                dialog.Controls.AddRange(new Control[] { help, picker, meter, status, test, refresh, save });
                dialog.AcceptButton = save;
                load();
                try
                {
                    return dialog.ShowDialog(owner) == DialogResult.OK ? ((InputDevice)picker.SelectedItem).Key : null;
                }
                finally { stop(); }
            }
        }

        internal static void EditDictionary(IWin32Window owner, PersonalDictionary dictionary)
        {
            using (var dialog = Window("Personal dictionary", new Size(540, 403)))
            {
                var items = new List<VocabularyEntry>(dictionary.Entries);
                var list = new ListBox { Bounds = new Rectangle(20, 51, 498, 148), BackColor = Surface, ForeColor = Text };
                var preferred = new TextBox { Bounds = new Rectangle(20, 234, 242, 27), MaxLength = 80 };
                var heard = new TextBox { Bounds = new Rectangle(276, 234, 242, 27), MaxLength = 80 };
                var status = Label("Select an entry to edit it, or choose New.", 20, 315, 497, 28);
                var add = Button("New", 20, 278, 68);
                var apply = Button("Add entry", 96, 278, 113);
                var remove = Button("Remove", 218, 278, 91);
                var done = Button("Save and close", 368, 352, 150);
                bool dirtyFields = false;
                bool updating = false;
                Action refresh = delegate
                {
                    list.Items.Clear();
                    foreach (var item in items) list.Items.Add(item);
                };
                Action update = delegate
                {
                    var entry = list.SelectedItem as VocabularyEntry;
                    updating = true;
                    preferred.Text = entry == null ? "" : entry.Spelling;
                    heard.Text = entry == null ? "" : entry.HeardAs;
                    apply.Text = entry == null ? "Add entry" : "Update entry";
                    remove.Enabled = entry != null;
                    updating = false;
                    dirtyFields = false;
                };
                Action put = delegate
                {
                    if (string.IsNullOrWhiteSpace(preferred.Text))
                        throw new ArgumentException("Enter the spelling you want to keep.");
                    var entry = new VocabularyEntry { Spelling = preferred.Text.Trim(), HeardAs = heard.Text.Trim() };
                    var index = list.SelectedIndex;
                    var proposed = new List<VocabularyEntry>(items);
                    if (index < 0) { index = proposed.Count; proposed.Add(entry); }
                    else proposed[index] = entry;
                    new PersonalDictionary(null).Save(proposed);
                    items = proposed;
                    refresh();
                    list.SelectedIndex = index;
                    dirtyFields = false;
                    status.Text = "Entry ready to save.";
                };
                list.SelectedIndexChanged += delegate { update(); };
                preferred.TextChanged += delegate { if (!updating) dirtyFields = true; };
                heard.TextChanged += delegate { if (!updating) dirtyFields = true; };
                add.Click += delegate { list.ClearSelected(); update(); preferred.Focus(); };
                remove.Click += delegate
                {
                    if (list.SelectedIndex < 0) return;
                    items.RemoveAt(list.SelectedIndex);
                    refresh();
                    update();
                    status.Text = "Entry removed. Save to apply.";
                };
                apply.Click += delegate
                {
                    try { put(); }
                    catch (ArgumentException error) { status.Text = error.Message; }
                };
                done.Click += delegate
                {
                    try
                    {
                        if (dirtyFields) put();
                        dictionary.Save(items);
                        dialog.DialogResult = DialogResult.OK;
                    }
                    catch (Exception error)
                    {
                        if (error is ArgumentException) status.Text = error.Message;
                        else if (error is System.IO.IOException || error is UnauthorizedAccessException ||
                            error is System.Security.Cryptography.CryptographicException)
                            status.Text = "Could not save the dictionary on this computer.";
                        else throw;
                    }
                };
                dialog.Controls.AddRange(new Control[] {
                    Label("Teach SpeechRestruct names, jargon, and recurring corrections.", 20, 18, 498, 25),
                    list, Label("Preferred spelling", 20, 207, 242, 24), preferred,
                    Label("Often heard as (optional)", 276, 207, 242, 24), heard, add, apply, remove, status, done
                });
                refresh();
                update();
                dialog.ShowDialog(owner);
            }
        }

        private static Form Window(string title, Size size)
        {
            return new Form
            {
                Text = title, ClientSize = size, StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false,
                ShowInTaskbar = false, BackColor = Background, ForeColor = Text, Font = new Font("Segoe UI", 10)
            };
        }

        private static Label Label(string text, int x, int y, int width, int height)
        {
            return new Label { Text = text, Bounds = new Rectangle(x, y, width, height), ForeColor = Muted };
        }

        private static Button Button(string text, int x, int y, int width)
        {
            var button = new Button { Text = text, Bounds = new Rectangle(x, y, width, 31),
                FlatStyle = FlatStyle.Flat, BackColor = Surface, ForeColor = Text };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }
    }
}
