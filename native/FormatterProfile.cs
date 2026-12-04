using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SpeechRestruct
{
    internal sealed class FormatterProfile
    {
        internal const string RecommendedModel = "qwen2.5:1.5b";
        internal const string RecommendedEndpoint = "";
        internal const string Key = @"Software\SpeechRestruct";

        public int Provider { get; private set; }
        public string Endpoint { get; private set; }
        public string Model { get; private set; }
        internal bool BundledRuntime { get { return Provider == 0 || Provider == 3; } }
        internal bool OpenAiCompatible { get { return Provider == 2; } }
        internal string ApiKey { get; private set; }
        internal string DisplayName
        {
            get { return Provider == 0 ? "Qwen2.5 1.5B Instruct" : Provider == 3 ? Path.GetFileNameWithoutExtension(Model) : Model; }
        }

        internal string LocalWeightPath
        {
            get
            {
                return Provider == 0 ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LocalAI",
                    "qwen2.5-1.5b-instruct-q4_k_m.gguf") : Model;
            }
        }

        internal long LocalWeightBytes()
        {
            try { return new FileInfo(LocalWeightPath).Length; }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
        }

        private FormatterProfile(int provider, string endpoint, string model)
        { Provider = provider; Endpoint = endpoint; Model = model; }

        internal static FormatterProfile Create(int provider, string endpoint, string model)
        {
            if (provider == 0) return new FormatterProfile(0, RecommendedEndpoint, RecommendedModel);
            if (provider == 3)
            {
                string path = (model ?? "").Trim();
                if (!Path.IsPathRooted(path) || path.StartsWith(@"\\") ||
                    !string.Equals(Path.GetExtension(path), ".gguf", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                    throw new ArgumentException("Choose an existing GGUF model file on this PC.");
                path = Path.GetFullPath(path);
                try
                {
                    using (var file = File.OpenRead(path))
                        if (file.ReadByte() != 'G' || file.ReadByte() != 'G' || file.ReadByte() != 'U' || file.ReadByte() != 'F')
                            throw new ArgumentException("That file does not have a valid GGUF header.");
                }
                catch (IOException) { throw new ArgumentException("SpeechRestruct could not open that GGUF file."); }
                catch (UnauthorizedAccessException) { throw new ArgumentException("SpeechRestruct could not read that GGUF file."); }
                return new FormatterProfile(3, "", path);
            }
            if (provider != 1 && provider != 2) throw new ArgumentException("Choose a local model connection.");
            Uri uri;
            if (!Uri.TryCreate((endpoint ?? "").Trim(), UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttp ||
                !(uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || uri.Host == "127.0.0.1") ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.Port <= 0)
                throw new ArgumentException("Use a local HTTP address on 127.0.0.1 or localhost.");
            var apiPath = uri.AbsolutePath.TrimEnd('/');
            if ((provider == 1 && apiPath.Length != 0) || (provider == 2 && apiPath.Length != 0 && apiPath != "/v1"))
                throw new ArgumentException(provider == 1 ? "Use the Ollama server address without an API path." :
                    "Use the local server address or its /v1 base address.");
            model = (model ?? "").Trim();
            if (model.Length == 0 || model.Length > 200 || model.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0 ||
                model.EndsWith(":cloud", StringComparison.OrdinalIgnoreCase) || model.EndsWith("-cloud", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Enter the exact ID of a locally installed model.");
            return new FormatterProfile(provider, "http://127.0.0.1:" + uri.Port + (provider == 2 ? "/v1" : ""), model);
        }

        internal static FormatterProfile BundledConnection(int port, string key)
        {
            return new FormatterProfile(2, "http://127.0.0.1:" + port + "/v1", "speechrestruct-local") { ApiKey = key };
        }

        internal static FormatterProfile Load()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Key))
            {
                if (key == null) return Create(0, null, null);
                int provider = 0;
                int.TryParse(Convert.ToString(key.GetValue("FormatterProvider", "0")), out provider);
                return Create(provider, key.GetValue("FormatterEndpoint", "") as string, key.GetValue("FormatterModel", "") as string);
            }
        }

        internal void Save()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key))
            {
                key.SetValue("FormatterProvider", Provider);
                key.SetValue("FormatterEndpoint", Endpoint);
                key.SetValue("FormatterModel", Model);
            }
        }
    }

    internal static class FormatterSettings
    {
        internal static FormatterProfile Pick(IWin32Window owner, FormatterProfile current, Icon icon)
        {
            using (var view = new Form { Text = "Local AI", Icon = icon, ClientSize = new Size(560, 342), FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent,
                BackColor = Color.FromArgb(25, 27, 31), ForeColor = Color.FromArgb(239, 240, 244), Font = new Font("Segoe UI", 10) })
            using (var cancellation = new CancellationTokenSource())
            {
                var providers = new ComboBox { Bounds = new Rectangle(20, 25, 520, 29), DropDownStyle = ComboBoxStyle.DropDownList };
                providers.Items.AddRange(new object[] { "Recommended — Qwen2.5 1.5B Instruct (included)",
                    "My installed Ollama model", "My OpenAI-compatible local server", "My GGUF model file" });
                providers.SelectedIndex = current.Provider;
                var help = Label("", 20, 68, 520, 54);
                var endpoint = new TextBox { Bounds = new Rectangle(20, 148, 520, 28), MaxLength = 200 };
                var model = new TextBox { Bounds = new Rectangle(20, 211, 520, 28), MaxLength = 1024 };
                var modelLabel = Label("Model ID", 20, 188, 520, 20);
                var status = Label("", 20, 293, 520, 35);
                var browse = new Button { Text = "Browse…", Bounds = new Rectangle(20, 251, 108, 31) };
                var test = new Button { Text = "Test model", Bounds = new Rectangle(224, 251, 114, 31) };
                var save = new Button { Text = "Save", Bounds = new Rectangle(433, 251, 107, 31) };
                var last = new string[4, 2] { { FormatterProfile.RecommendedEndpoint, FormatterProfile.RecommendedModel },
                    { "http://127.0.0.1:11434", "" }, { "http://127.0.0.1:1234/v1", "" }, { "", "" } };
                last[current.Provider, 0] = current.Endpoint;
                last[current.Provider, 1] = current.Model;
                int displayed = current.Provider;
                Action render = delegate
                {
                    int next = providers.SelectedIndex;
                    endpoint.Text = last[next, 0];
                    model.Text = last[next, 1];
                    endpoint.Enabled = next == 1 || next == 2;
                    model.Enabled = next != 0;
                    browse.Visible = next == 3;
                    modelLabel.Text = next == 3 ? "Local GGUF file" : "Model ID";
                    help.Text = next == 0 ? "The included CPU model is ready to use offline. No separate Ollama installation is required."
                        : next == 1 ? "Start Ollama and install your model first. Enter its exact tag from ollama list."
                        : next == 2 ? "Start the server in LM Studio or llama.cpp. Use the exact ID shown by the local /v1/models endpoint."
                        : "Select an instruction-tuned GGUF file. SpeechRestruct uses it in place; moving the file means choosing it again.";
                    displayed = next;
                };
                providers.SelectedIndexChanged += delegate
                {
                    last[displayed, 0] = endpoint.Text;
                    last[displayed, 1] = model.Text;
                    status.Text = "";
                    render();
                };
                Func<FormatterProfile> get = () => FormatterProfile.Create(providers.SelectedIndex, endpoint.Text, model.Text);
                FormatterProfile result = null;
                save.Click += delegate
                {
                    try { result = get(); result.Save(); view.DialogResult = DialogResult.OK; }
                    catch (ArgumentException e) { status.Text = e.Message; }
                    catch (UnauthorizedAccessException) { status.Text = "Windows could not save the model settings."; }
                };
                browse.Click += delegate
                {
                    using (var picker = new OpenFileDialog { Filter = "Local model (*.gguf)|*.gguf", CheckFileExists = true })
                        if (picker.ShowDialog(view) == DialogResult.OK) model.Text = picker.FileName;
                };
                test.Click += async delegate
                {
                    FormatterProfile selected;
                    try { selected = get(); }
                    catch (ArgumentException e) { status.Text = e.Message; return; }
                    view.UseWaitCursor = true;
                    save.Enabled = test.Enabled = providers.Enabled = false;
                    endpoint.Enabled = model.Enabled = browse.Enabled = false;
                    status.Text = "Testing with sample text…";
                    var token = cancellation.Token;
                    try
                    {
                        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                        {
                            deadline.CancelAfter(TimeSpan.FromSeconds(75));
                            var value = await Task.Run(() => LocalFormatter.Format("Um, the local model is ready.", 1, deadline.Token, selected));
                            if (!view.IsDisposed) status.Text = value.Length == 0 ? "The model returned no text." : "Local model is ready.";
                        }
                    }
                    catch (OperationCanceledException) { if (!view.IsDisposed) status.Text = "The model test timed out."; }
                    catch (WebException) { if (!view.IsDisposed) status.Text = "Could not reach the local API. Check the address and server."; }
                    catch (Exception e) { if (!view.IsDisposed) status.Text = e is InvalidOperationException ? e.Message : "The model could not edit the sample."; }
                    finally
                    {
                        if (!view.IsDisposed)
                        {
                            view.UseWaitCursor = false;
                            save.Enabled = test.Enabled = providers.Enabled = true;
                            endpoint.Enabled = displayed == 1 || displayed == 2;
                            model.Enabled = displayed != 0;
                            browse.Enabled = true;
                        }
                    }
                };
                view.FormClosing += delegate { cancellation.Cancel(); };
                view.Controls.AddRange(new Control[] {
                    providers, help, Label("Server address", 20, 125, 520, 20), endpoint,
                    modelLabel, model, browse, test, save, status
                });
                render();
                return view.ShowDialog(owner) == DialogResult.OK ? result : null;
            }
        }

        private static Label Label(string text, int x, int y, int width, int height)
        { return new Label { Text = text, Bounds = new Rectangle(x, y, width, height) }; }
    }
}
