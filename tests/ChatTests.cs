using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Threading;
using System.Windows.Forms;

namespace SpeechRestruct
{
    internal static class ChatTests
    {
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            string folder = Path.Combine(Path.GetTempPath(), "SpeechRestruct-ChatTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "chats.bin");
                var store = new ChatHistory(path);
                var first = store.Create("Remember the private test name Juniper.");
                store.Append(first.Id, "assistant", "I will remember Juniper.");
                store.Pin(first.Id); store.Rename(first.Id, "Pinned test");
                var reopened = new ChatHistory(path); reopened.Load();
                Check(reopened.Entries.Single().Pinned && reopened.Entries.Single().Title == "Pinned test", "Pin/title did not persist");
                Check(reopened.Entries.Single().Messages.Count == 2, "Conversation messages did not persist");
                Check(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("Juniper"), "Chat history is plaintext");
                for (int i = 0; i < 100; i++) store.Create("Question " + i);
                Check(store.Entries.Count() == 100 && store.Find(first.Id) != null, "Pinned chat was evicted or capacity exceeded");
                Check(!store.Entries.Any(c => c.Title == "Question 0"), "Oldest unpinned chat was retained instead of newer one");
                foreach (var c in store.Entries.Where(c => !c.Pinned).ToArray()) store.Pin(c.Id);
                bool blocked = false;
                try { store.Create("Must not evict a pinned chat"); } catch (InvalidOperationException) { blocked = true; }
                Check(blocked && store.Entries.Count() == 100 && store.Find(first.Id) != null, "All-pinned cap not protected");
                store.Delete(first.Id); reopened.Load();
                Check(reopened.Entries.Count() == 99 && reopened.Find(first.Id) == null, "Individual chat deletion did not persist");
                // Separate dictation file and independent deletion/capacity.
                var dictations = new DictationHistory(Path.Combine(folder, "dictations.bin"));
                for (int i = 0; i < 105; i++) dictations.Add("Dictation " + i);
                Check(dictations.Entries.Count == 100 && dictations.Entries.Last().Text == "Dictation 5", "Dictation capacity is incorrect");
                var remove = dictations.Entries[40]; dictations.Delete(remove);
                var restoredDictations = new DictationHistory(Path.Combine(folder, "dictations.bin")); restoredDictations.Load();
                Check(restoredDictations.Entries.Count == 99 && !restoredDictations.Entries.Any(e => e.Text == remove.Text), "Individual dictation deletion did not persist");
                Check(reopened.Entries.Count() == 99, "Dictation changes affected chat history");
                // A failed disk save must roll back changes and preserve the previous encrypted file.
                var before = File.ReadAllBytes(path);
                using (var locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    bool failed = false;
                    try { store.Rename(store.Entries.First().Id, "Should roll back"); } catch (IOException) { failed = true; }
                    Check(failed && !store.Entries.Any(c => c.Title == "Should roll back"), "Failed save mutated in-memory history");
                }
                Check(before.SequenceEqual(File.ReadAllBytes(path)), "Failed save damaged previous file");
                bool shortened;
                var messages = new[] { new ChatMessage { Role = "user", Content = new string('a', 5000) },
                    new ChatMessage { Role = "assistant", Content = new string('b', 2000) }, new ChatMessage { Role = "user", Content = "Newest question" } };
                var context = ChatHistory.Context(messages, out shortened);
                Check(shortened && context.Count == 2 && (string)context[1]["content"] == "Newest question", "Context did not preserve newest user turn or dropped partial turns");
                context = ChatHistory.Context(new[] { new ChatMessage { Role = "user", Content = "My test name is Juniper." }, new ChatMessage { Role = "assistant", Content = "Hello Juniper." }, new ChatMessage { Role = "user", Content = "What is my test name?" } }, out shortened);
                Check(!shortened && context.Count == 4 && (string)context[2]["role"] == "assistant", "Multi-turn roles/context lost");
                TestProvider(1); TestProvider(2);
                using (var cancelled = new CancellationTokenSource())
                {
                    cancelled.Cancel(); bool stopped = false;
                    try { LocalFormatter.Chat(messages, FormatterProfile.Create(2, "http://127.0.0.1:12345/v1", "unit"), cancelled.Token); }
                    catch (OperationCanceledException) { stopped = true; }
                    Check(stopped, "Cancelled chat request was not stopped");
                }
                using (var window = new ChatWindow(() => FormatterProfile.Create(0, null, null), () => InputDevice.WindowsDefault, () => true, null))
                {
                    window.Show(); Application.DoEvents();
                    Check(window.Visible && window.MinimumSize.Width >= 760, "Chat window did not open");
                    window.Size = new System.Drawing.Size(780, 540); Application.DoEvents();
                    window.Close();
                }
                if (args.Contains("--model"))
                {
                    var turns = new[] { new ChatMessage { Role = "user", Content = "My test name is Juniper. Please remember it for this conversation." }, new ChatMessage { Role = "assistant", Content = "Your test name is Juniper." }, new ChatMessage { Role = "user", Content = "What is my test name? Answer with only the name." } };
                    string answer = LocalFormatter.Chat(turns, FormatterProfile.Create(0, null, null), CancellationToken.None);
                    Check(answer.IndexOf("Juniper", StringComparison.OrdinalIgnoreCase) >= 0, "Bundled model did not use prior-turn context: " + answer);
                    Console.WriteLine("PASS: bundled Qwen follow-up answer: " + answer);
                }
                Console.WriteLine("PASS: encrypted persistence, rename/pin, 100-chat retention, all-pinned protection, independent 100-dictation history, individual deletion, disk-failure rollback, context trimming and resizable UI");
                return 0;
            }
            finally { Directory.Delete(folder, true); }
        }

        private static void TestProvider(int provider)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(delegate
            {
                for (int request = 0; request < 2; request++)
                using (var client = listener.AcceptTcpClient())
                using (var stream = client.GetStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, true))
                {
                    client.ReceiveTimeout = 10000;
                    string firstLine = reader.ReadLine(), line; int length = 0;
                    while (!string.IsNullOrEmpty(line = reader.ReadLine())) if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line.Substring(15).Trim());
                    string response;
                    if (request == 0) response = provider == 1 ? "{\"models\":[{\"name\":\"unit\",\"size\":1,\"digest\":\"local-unit\"}]}" : "{\"data\":[{\"id\":\"unit\"}]}";
                    else
                    {
                        Check(firstLine.Contains(provider == 1 ? "/api/chat" : "/v1/chat/completions"), "Incorrect provider chat route");
                        var data = new char[length]; int offset = 0;
                        while (offset < data.Length) { int read = reader.Read(data, offset, data.Length - offset); if (read == 0) throw new IOException("Incomplete request"); offset += read; }
                        var body = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(new string(data));
                        var sent = ((ArrayList)body["messages"]).Cast<Dictionary<string, object>>().ToArray();
                        Check(sent.Length == 4 && (string)sent[1]["content"] == "Remember Juniper" && (string)sent[2]["role"] == "assistant" && (string)sent[3]["content"] == "What name?", "Provider lost conversation roles or content");
                        response = provider == 1 ? "{\"message\":{\"content\":\"Juniper\"}}" : "{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"content\":\"Juniper\"}}]}";
                    }
                    byte[] bytes = Encoding.UTF8.GetBytes(response);
                    byte[] headers = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + bytes.Length + "\r\nConnection: close\r\n\r\n");
                    stream.Write(headers, 0, headers.Length); stream.Write(bytes, 0, bytes.Length); stream.Flush();
                }
            });
            try
            {
                var turns = new[] { new ChatMessage { Role = "user", Content = "Remember Juniper" }, new ChatMessage { Role = "assistant", Content = "OK" }, new ChatMessage { Role = "user", Content = "What name?" } };
                var profile = FormatterProfile.Create(provider, "http://127.0.0.1:" + port + (provider == 2 ? "/v1" : ""), "unit");
                Check(LocalFormatter.Chat(turns, profile, CancellationToken.None) == "Juniper", "Provider response was not parsed");
                server.GetAwaiter().GetResult();
                Console.WriteLine("PASS: " + (provider == 1 ? "Ollama" : "OpenAI-compatible") + " chat protocol with prior user/assistant turns");
            }
            finally { listener.Stop(); }
        }
    }
}
