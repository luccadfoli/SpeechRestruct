using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Speech.Recognition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace SpeechRestruct
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            EnableAccurateScreenCoordinates();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool layoutPreview = Array.IndexOf(args, "--layout-preview") >= 0;
            bool smoke = layoutPreview || Array.IndexOf(args, "--smoke-test") >= 0;
            if (smoke) Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            bool showSettings = Array.IndexOf(args, "--show-settings") >= 0 ||
                Array.IndexOf(args, "--background") < 0;
            int modelTest = Array.IndexOf(args, "--model-test");
            try
            {
                if (modelTest >= 0) return TestModelProfile(args, modelTest);
                if (Array.IndexOf(args, "--insert-test") >= 0) return TestNativeInsertion();
                if (Array.IndexOf(args, "--pipeline-test") >= 0) return TestPipeline();
                if (Array.IndexOf(args, "--fidelity-test") >= 0) return TestFidelity();
                if (Array.IndexOf(args, "--revision-test") >= 0) return TestSpokenRevision();
                if (Array.IndexOf(args, "--structure-test") >= 0) return TestStructure();
                if (Array.IndexOf(args, "--stream-test") >= 0) return TestStreaming();
                if (Array.IndexOf(args, "--fullscreen-test") >= 0) return TestFullscreenIndicator();
                if (Array.IndexOf(args, "--recovery-test") >= 0) return TestRecovery();
                if (Array.IndexOf(args, "--ask-ai-test") >= 0) return TestAskAi();
                if (Array.IndexOf(args, "--microphone-test") >= 0) return TestMicrophone();
                if (Array.IndexOf(args, "--history-test") >= 0) return TestHistory();
                if (Array.IndexOf(args, "--input-tools-test") >= 0) return TestInputTools();
                using (var showWindow = smoke ? null : new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SpeechRestruct.ShowSettings"))
                using (var mutex = new Mutex(false, @"Local\SpeechRestruct.Desktop"))
                {
                    if (!smoke && !mutex.WaitOne(0))
                    {
                        if (showSettings) showWindow.Set();
                        return 0;
                    }
                    try
                    {
                        using (var app = new DesktopApp(smoke, layoutPreview, showSettings, showWindow))
                        {
                            Application.Run(app);
                            if (smoke && !layoutPreview && !app.WindowsClosed) return 34;
                            return app.ExitCode;
                        }
                    }
                    finally { if (!smoke) mutex.ReleaseMutex(); }
                }
            }
            catch (Exception error)
            {
                if (smoke) Console.Error.WriteLine(error);
                if (!smoke && modelTest < 0 && Array.IndexOf(args, "--pipeline-test") < 0 && Array.IndexOf(args, "--microphone-test") < 0 &&
                    Array.IndexOf(args, "--fidelity-test") < 0 && Array.IndexOf(args, "--history-test") < 0 &&
                    Array.IndexOf(args, "--input-tools-test") < 0 && Array.IndexOf(args, "--revision-test") < 0 &&
                    Array.IndexOf(args, "--structure-test") < 0 && Array.IndexOf(args, "--stream-test") < 0 &&
                    Array.IndexOf(args, "--fullscreen-test") < 0 && Array.IndexOf(args, "--recovery-test") < 0 &&
                    Array.IndexOf(args, "--ask-ai-test") < 0)
                    MessageBox.Show(error.Message, "SpeechRestruct", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static int TestAskAi()
        {
            try
            {
                using (var memory = new MemoryStream())
                using (var voice = new System.Speech.Synthesis.SpeechSynthesizer())
                {
                    var profile = FormatterProfile.Create(0, null, null);
                    voice.SetOutputToAudioStream(memory, new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,
                        System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono));
                    voice.Speak("What color is fresh grass? Please answer with one word.");
                    voice.SetOutputToNull();
                    var question = new Whisper(Application.StartupPath).Transcribe(memory.ToArray(), CancellationToken.None);
                    if (question.IndexOf("grass", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        Console.Error.WriteLine("The test question was transcribed as: " + question);
                        return 77;
                    }
                    var answer = LocalFormatter.Ask(question, profile, CancellationToken.None);
                    if (answer.IndexOf("green", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        answer.IndexOf("fresh grass?", StringComparison.OrdinalIgnoreCase) < 0) return 0;
                    Console.Error.WriteLine("Question: " + question + Environment.NewLine + "Answer: " + answer);
                    return 78;
                }
            }
            catch (Exception error) { Console.Error.WriteLine(error.Message); return 79; }
        }

        private static int TestRecovery()
        {
            const string transcript = "Um, first, bring the chairs. Second, book a table at 715. Oh, and don't invite Sam yet.";
            string expected = LocalFormatter.BasicEdit(transcript);
            if (!expected.Contains("- Bring the chairs.") || !expected.Contains("- Book a table at 7:15.") ||
                !expected.Contains(Environment.NewLine + Environment.NewLine + "Oh, and don't invite Sam yet.")) return 72;
            var socket = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork,
                System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
            using (socket)
            {
                // Reserve the port without accepting requests, to force a local connection failure.
                socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                int port = ((IPEndPoint)socket.LocalEndPoint).Port;
                var unavailable = FormatterProfile.Create(2, "http://127.0.0.1:" + port, "test");
                if (LocalFormatter.FormatLong(transcript, 2, CancellationToken.None, unavailable) != expected) return 73;
            }
            using (var session = new LocalFormatter.ModelSession(FormatterProfile.Create(0, null, null)))
            {
                var connection = session.GetProfile(CancellationToken.None);
                if (!object.ReferenceEquals(connection, session.GetProfile(CancellationToken.None))) return 74;
                using (var app = Process.GetCurrentProcess())
                    if (SpeechRestructMemory.WorkingSetBytes() < app.WorkingSet64 + 32 * 1024 * 1024) return 76;
                string edited = LocalFormatter.FormatLong(transcript, 2, CancellationToken.None, null, session: session);
                return LocalFormatter.PreservesWords(expected, edited) && edited.Contains("7:15") ? 0 : 75;
            }
        }

        private static int TestFullscreenIndicator()
        {
            using (var preview = new FloatingControl { Size = new Size(68, 22) })
            using (var foreground = new Form { Text = "SpeechRestruct fullscreen test", TopMost = true })
            using (var timer = new Timer { Interval = 250 })
            {
                int stage = 0, result = 67;
                preview.Controls.Add(preview.Indicator);
                preview.Show();
                foreground.Shown += delegate
                {
                    foreground.WindowState = FormWindowState.Maximized;
                    timer.Start();
                };
                timer.Tick += delegate
                {
                    var screen = Screen.FromHandle(foreground.Handle);
                    preview.Location = FloatingControl.Clamp(screen.WorkingArea.Location, preview.Size, screen.WorkingArea);
                    preview.UpdateFullscreenVisibility(foreground.Handle);
                    if (preview.IsIndicatorVisible != (stage != 1))
                    {
                        Console.Error.WriteLine("Stage {0}: visible={1}, window={2}, screen={3}.",
                            stage, preview.IsIndicatorVisible, foreground.Bounds, screen.Bounds);
                        result = 67 + stage;
                        foreground.Close();
                        return;
                    }
                    if (stage == 0)
                    {
                        foreground.WindowState = FormWindowState.Normal;
                        foreground.FormBorderStyle = FormBorderStyle.None;
                        foreground.Bounds = screen.Bounds;
                    }
                    else if (stage == 1)
                    {
                        foreground.FormBorderStyle = FormBorderStyle.Sizable;
                        foreground.Bounds = new Rectangle(screen.WorkingArea.Location, new Size(500, 320));
                    }
                    else
                    {
                        result = 0;
                        foreground.Close();
                    }
                    stage++;
                };
                Application.Run(foreground);
                return result;
            }
        }

        private static int TestStreaming()
        {
            const string opening = "We should check the front door.";
            const string after = "The delivery will arrive very early tomorrow.";
            string rest;
            if (LocalFormatter.StableOpening(opening + " The delivery will arrive very early") != opening ||
                LocalFormatter.StableOpening("Ask Dr. Smith to check the front door") != "" ||
                LocalFormatter.StableOpening("Three quick things. First, check the door. Second, the truck is due any moment.") != "" ||
                LocalFormatter.StableOpening("Here's what we need to do. Check the door. Send the notes to Maya before dinner.") != "" ||
                !LocalFormatter.TryUnsentText(opening.ToUpperInvariant() + " Please please lock it.", opening, out rest) ||
                rest != "Please please lock it." ||
                LocalFormatter.TryUnsentText("We should check the back door. " + after, opening, out rest)) return 55;
            if (DraftTranscription.Merge("The package is very very heavy.", "very very heavy and fragile.") !=
                "The package is very very heavy and fragile." ||
                DraftTranscription.Merge("Remember the package is very heavy.", "member the package is very heavy and fragile.") !=
                "Remember the package is very heavy and fragile." ||
                DraftTranscription.Merge("Listen now now now now.", "now now now now and stop.") != null) return 56;
            var longText = string.Join(" ", Enumerable.Repeat(opening + " " + after, 75));
            var windows = LocalFormatter.EditingWindows(longText).ToArray();
            if (windows.Length < 2 || windows.Any(window => window.Length > 6000) ||
                string.Join(" ", windows) != longText) return 57;
            try
            {
                using (var memory = new MemoryStream())
                using (var voice = new System.Speech.Synthesis.SpeechSynthesizer())
                using (var draft = new DraftTranscription(new Whisper(Application.StartupPath)))
                {
                    voice.SetOutputToAudioStream(memory, new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,
                        System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono));
                    voice.Speak(opening + " " + after + " Please bring the paperwork down to the lobby before you leave. " +
                        "After lunch, call the manager and ask about the appointment on Thursday. " +
                        "I will meet you at the library and bring the blue folder with the signed invoice. " +
                        "Remember to lock the north entrance before you take the elevator to the basement. " +
                        "The driver will wait beside the entrance until the end of the afternoon.");
                    voice.SetOutputToNull();
                    var audio = memory.ToArray();
                    Func<int, int, byte[]> read = (offset, length) =>
                    {
                        var buffer = new byte[length];
                        Buffer.BlockCopy(audio, offset, buffer, 0, length);
                        return buffer;
                    };
                    if (audio.Length <= 640000) return 58;
                    draft.Advance(320000, read);
                    if (!SpinWait.SpinUntil(() => draft.Latest != null, 30000)) return 59;
                    var first = draft.Latest;
                    var committed = LocalFormatter.StableOpening(first);
                    if (!committed.StartsWith(opening, StringComparison.OrdinalIgnoreCase)) return 60;
                    var edited = LocalFormatter.FormatLong(committed, 2, CancellationToken.None, null);
                    if (!LocalFormatter.PreservesWords(committed, edited)) return 61;
                    draft.Advance(640000, read);
                    var final = draft.Finish(audio, CancellationToken.None);
                    if (!LocalFormatter.TryUnsentText(final, committed, out rest) ||
                        rest.IndexOf("afternoon", StringComparison.OrdinalIgnoreCase) < 0 ||
                        rest.IndexOf("front door", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        !LocalFormatter.FollowingText(edited, after).Equals(" " + after, StringComparison.Ordinal)) return 62;
                    var editedTail = LocalFormatter.FormatLong(rest, 2, CancellationToken.None, null, edited);
                    return LocalFormatter.PreservesWords(rest, editedTail) ? 0 : 63;
                }
            }
            catch (Exception e) { Console.Error.WriteLine(e.Message); return 64; }
        }

        private static int TestStructure()
        {
            const string numbered = "Two items: Number one, check the mic and number two, send the notes. By the way, keep the recording private.";
            const string next = "First, buy coffee. Don't buy decaf. Next, pick up milk and lastly, book for five.";
            const string ordinary = "Try the number one option. See you next week.";
            const string quotation = "Maya said, \"First, read it. Next, test it.\"";
            string prepared = LocalFormatter.Prepare(numbered, true);
            if (!prepared.Contains("\n- check the mic.\n- send the notes.\n\nBy the way") ||
                !LocalFormatter.Prepare(next, true).Contains("- buy coffee. Don't buy decaf.\n- pick up milk.\n- book for five.") ||
                LocalFormatter.Prepare(ordinary, true) != ordinary ||
                LocalFormatter.Prepare(quotation, true) != quotation)
                return 51;

            const string correct = "Two items.\n- Check the mic.\n- Send the notes.\n\nBy the way, keep the recording private.";
            const string shifted = "Two items.\n- Check the mic. Send\n- the notes. By the way, keep the recording private.";
            const string wrapped = "Two items.\n• Check\n  the mic.\n• Send the notes.\n\nBy the way, keep the recording private.";
            if (!LocalFormatter.PreservesWords(correct, shifted) ||
                LocalFormatter.PreservesListBoundaries(correct, shifted) ||
                !LocalFormatter.PreservesListBoundaries(correct, wrapped)) return 52;
            const string shopping = "Get apples and pears, two lemons and oat milk.";
            const string shoppingList = "Get:\n- Apples and pears\n- Two lemons\n- Oat milk.";
            if (LocalFormatter.ValidateUnnumberedList(shopping, shoppingList) != shoppingList ||
                LocalFormatter.ValidateUnnumberedList(shopping, shoppingList.Replace("Apples and pears", "Apples pears")) != null ||
                LocalFormatter.ValidateUnnumberedList(shopping, shoppingList.Replace("Two lemons", "Three lemons")) != null ||
                LocalFormatter.ValidateUnnumberedList(shopping.Replace("milk.", "milk for Maya."), shoppingList) !=
                    shoppingList.Replace("milk.", "milk for Maya.") ||
                LocalFormatter.ValidateUnnumberedList(shopping.Replace("milk.", "milk for Maya. Send the invoice."), shoppingList) != null) return 52;
            try
            {
                var profile = FormatterProfile.Create(0, null, null);
                using (var session = new LocalFormatter.ModelSession(profile))
                {
                    var edited = LocalFormatter.FormatLong(numbered, 2, CancellationToken.None, profile, session: session);
                    if (!LocalFormatter.PreservesWords(prepared, edited) || !LocalFormatter.PreservesListBoundaries(prepared, edited)) return 53;

                    const string errands = "For Saturday, text Priya about the keys, pick up milk before 11:30 and book a table for five.";
                    const string supplies = "We need paper cups, two bags of ice and extra napkins for the party.";
                    const string prose = "I called Priya and she told me the shop was already closed.";
                    foreach (string input in new[] { errands, supplies, prose })
                    {
                        var result = LocalFormatter.FormatLong(input, 2, CancellationToken.None, profile, session: session);
                        int expectedBullets = input == prose ? 0 : 3;
                        int bullets = System.Text.RegularExpressions.Regex.Matches(result, @"(?m)^[-•] ").Count;
                        if (bullets == expectedBullets && (LocalFormatter.PreservesWords(input, result) ||
                            LocalFormatter.ValidateUnnumberedList(input, result) == result)) continue;
                        Console.Error.WriteLine("Unexpected list formatting for: " + input + "\nResult: " + result);
                        return 53;
                    }
                }
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error.Message); return 54; }
        }

        private static int TestSpokenRevision()
        {
            const string spoken = "Alright, so I'm testing and let's just see two things. The first thing is if I can actually use the voice to text feature. " +
                "And second thing, if I could get some burritos. Oh wait, nevermind. If I could actually send it to GitHub.";
            const string quoted = "She said, \"Try burritos. Oh wait, never mind. Have tacos.\"";
            const string standalone = "It's been a long day. Never mind.";
            const string ordinary = "Bring the notes. Never mind the formatting for now.";
            const string bookingCorrection = "From Saturday I text Priya about the keys, pick up milk before 11:30, and book a table for 5, actually book two tables, one for 5 and one for 7.";
            const string correctedBooking = "From Saturday I text Priya about the keys, pick up milk before 11:30, and book two tables, one for 5 and one for 7.";
            const string addedBooking = "Book a table for Friday. Actually, book a table for Saturday too.";
            const string anotherTable = "Book a table for five, actually book another table for two.";
            const string quotedBooking = "She said, \"Book one table, actually book two tables.\"";
            const string joined = "Alright, let's test two things the first thing is if I can actually use the voice to text feature " +
                "and second thing if I could get some burritos. Oh wait, nevermind. If I could actually send it to GitHub.";
            const string missingCue = "The first thing is if I can use voice to text and if I can get some burritos. Oh wait, never mind. Send it to GitHub.";
            if (LocalFormatter.ApplySpokenRevisions(quoted) != quoted ||
                LocalFormatter.ApplySpokenRevisions(standalone) != standalone ||
                LocalFormatter.ApplySpokenRevisions(ordinary) != ordinary ||
                LocalFormatter.ApplySpokenRevisions(missingCue) != missingCue ||
                LocalFormatter.ApplySpokenRevisions(bookingCorrection) != correctedBooking ||
                LocalFormatter.ApplySpokenRevisions(addedBooking) != addedBooking ||
                LocalFormatter.ApplySpokenRevisions(anotherTable) != anotherTable ||
                LocalFormatter.ApplySpokenRevisions(quotedBooking) != quotedBooking ||
                LocalFormatter.ApplySpokenRevisions("Please send it to Mia. Actually, send it to Priya.") != "Please send it to Priya." ||
                LocalFormatter.ApplySpokenRevisions("Book a table. Actually, we already have one.") != "Book a table. Actually, we already have one." ||
                LocalFormatter.ApplySpokenRevisions("I'll ask Dr. Smith. Scratch that, I'll ask Dr. Jones.") != "I'll ask Dr. Jones." ||
                LocalFormatter.ApplySpokenRevisions("First, book a table at 7.15. Second, get burritos. Scratch that. Bring coffee.") !=
                    "First, book a table at 7.15. Second, Bring coffee.") return 46;
            string prepared = LocalFormatter.Prepare(spoken, true);
            if (prepared.IndexOf("burritos", StringComparison.OrdinalIgnoreCase) >= 0 ||
                !prepared.Contains("\n- if I can actually use") || !prepared.Contains("\n- If I could actually send it to GitHub.")) return 47;
            var expectedJoined = LocalFormatter.Prepare(joined, true);
            var uninterrupted = LocalFormatter.Prepare("First, check the mic and then second thing test the app and finally, send it to Zach.", true);
            var missingComma = LocalFormatter.Prepare("First, test the mic. Second thing if I can get burritos. Oh wait, never mind. Send it to GitHub.", true);
            if (!expectedJoined.Contains("\n- if I can actually use the voice to text feature.") ||
                !expectedJoined.Contains("\n- If I could actually send it to GitHub.") || expectedJoined.Contains("burritos") ||
                !uninterrupted.Contains("- check the mic.\n- test the app.\n- send it to Zach.") ||
                missingComma != "- test the mic.\n- Send it to GitHub.") return 50;
            try
            {
                var result = LocalFormatter.Format(joined, 2, CancellationToken.None);
                int bullets = System.Text.RegularExpressions.Regex.Matches(result, @"(?m)^[-•] ").Count;
                if (!LocalFormatter.PreservesWords(expectedJoined, result) || !result.Contains("GitHub") || bullets != 2) return 48;
                var booking = LocalFormatter.Format(bookingCorrection, 2, CancellationToken.None);
                if (booking.Contains("a table for 5") || booking.Contains("actually") ||
                    System.Text.RegularExpressions.Regex.Matches(booking, @"(?m)^[-•] ").Count != 3 ||
                    !System.Text.RegularExpressions.Regex.IsMatch(booking, @"(?im)^[-•] .+two tables[^\r\n]+one for 5 and one for 7") ||
                    (!LocalFormatter.PreservesWords(correctedBooking, booking) && LocalFormatter.ValidateUnnumberedList(correctedBooking, booking) != booking))
                {
                    Console.Error.WriteLine("Unexpected booking correction: " + booking);
                    return 48;
                }
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error.Message); return 49; }
        }

        private static int TestModelProfile(string[] args, int index)
        {
            if (args.Length - index != 4) return 41;
            try
            {
                var profile = FormatterProfile.Create(int.Parse(args[index + 1]), args[index + 2], args[index + 3]);
                var sample = LocalFormatter.Format("Um, the local model is ready.", 1, CancellationToken.None, profile);
                return LocalFormatter.PreservesWords("The local model is ready.", sample) ? 0 : 42;
            }
            catch (ArgumentException e) { Console.Error.WriteLine(e.Message); return 43; }
            catch (WebException e) { Console.Error.WriteLine(e.Status); return 45; }
            catch (InvalidOperationException e) { Console.Error.WriteLine(e.Message); return 44; }
        }

        private static int TestInputTools()
        {
            var folder = Path.Combine(Path.GetTempPath(), "SpeechRestruct-DictionaryTest-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(folder, "dictionary.bin");
            try
            {
                var initial = new PersonalDictionary(path);
                initial.Save(new[] {
                    new VocabularyEntry { Spelling = "Tessera", HeardAs = "tee Sarah" },
                    new VocabularyEntry { Spelling = "Tessera Cloud", HeardAs = "tee Sarah cloud" },
                    new VocabularyEntry { Spelling = "Priya", HeardAs = "" }
                });
                var reopened = new PersonalDictionary(path);
                reopened.Load();
                var vocabulary = reopened.Snapshot();
                if (reopened.Entries.Length != 3 || !vocabulary.Prompt.Contains("Tessera") ||
                    System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("Tessera")) return 35;
                if (vocabulary.Apply("Try TEE SARAH CLOUD and ask priya. https://example.org/tee and priya@example.org.") !=
                    "Try Tessera Cloud and ask Priya. https://example.org/tee and priya@example.org.") return 36;
                if (vocabulary.Apply("Atee Sarah") != "Atee Sarah" || Whisper.Quote("a\"b\\") != "\"a\\\"b\\\\\"") return 37;
                var devices = InputDevice.List();
                if (devices.Count == 0 || InputDevice.Find("").Index != InputDevice.WindowsDefault ||
                    InputDevice.Find("missing-" + Guid.NewGuid().ToString()) != null) return 38;
                for (int i = 1; i < devices.Count; i++)
                    if (InputDevice.Find(devices[i].Key) == null) return 39;
                return 0;
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        private static void EnableAccurateScreenCoordinates()
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch (EntryPointNotFoundException) { SetProcessDPIAware(); }
        }

        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

        private static int TestHistory()
        {
            var directory = Path.Combine(Path.GetTempPath(), "SpeechRestruct-HistoryTest-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(directory, "history.bin");
            try
            {
                var first = new DictationHistory(path);
                for (int i = 1; i <= 105; i++) first.Add("Edited test entry " + i.ToString());
                var reopened = new DictationHistory(path);
                reopened.Load();
                if (reopened.Entries.Count != 100 || reopened.Latest != "Edited test entry 105" ||
                    reopened.Entries[99].Text != "Edited test entry 6" ||
                    System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("Edited test entry"))
                    return 31;
                var preview = new HistoryEntry { Text = "Sunday plans.\n- Pick up blueberries and oat milk.\n- Book the table." };
                if (preview.Description() != "2-item list" || !preview.Preview().StartsWith("Sunday plans.", StringComparison.Ordinal) ||
                    !preview.Preview().EndsWith("…", StringComparison.Ordinal)) return 33;
                reopened.Clear();
                var emptied = new DictationHistory(path);
                emptied.Load();
                return emptied.Entries.Count == 0 ? 0 : 32;
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        private static int TestFidelity()
        {
            const string reference = "Okay, um, three quick things for Saturday. First, text Mia and ask if she can bring six cups. Second, uh, pick up strawberries and oat milk before eleven. And finally, book a table for four at seven thirty. Oh, and don’t invite Sam yet. I’ll check with Mia first.";
            const string edited = "Okay, three quick things for Saturday.\n- Text Mia and ask if she can bring six cups.\n- Pick up strawberries and oat milk before eleven.\n- Book a table for four at seven thirty.\n\nOh, and don't invite Sam yet. I'll check with Mia first.";
            const string bad = "Okay, three quick things for Saturday. First, tell Mia and Anne that she brought six cups. Second, pick up the strawberries. And finally, book a table for four at seven thirty. Don't invite Sam yet. I'll check with you first.";
            string prepared = LocalFormatter.Prepare(reference, true);
            if (!LocalFormatter.PreservesWords(prepared, edited) || LocalFormatter.PreservesWords(prepared, bad) ||
                LocalFormatter.PreservesWords(edited, edited.Replace("oat milk before eleven", "oat milk")) ||
                LocalFormatter.PreservesWords(edited, edited.Replace("don’t", "do").Replace("don't", "do")) ||
                LocalFormatter.PreservesWords("Pay $12.50 at 7:30.", "Pay $1250 at 7:30."))
                return 20;
            if (DraftTranscription.Merge("Pick up strawberries and oat milk.", "and oat milk before eleven.") !=
                "Pick up strawberries and oat milk before eleven." ||
                DraftTranscription.Merge("Bring six cups.", "Bring seven cups.") != null)
                return 23;
            const string schedule = "First, ask Priya to bring eight paper cups. Second, bring up blueberries and oat milk before 1130. " +
                "We already have coffee, so don't buy anymore. And finally, book a table for 5 at 7.15.";
            var normalized = LocalFormatter.Prepare(schedule, true);
            const string ambiguous = "Pay at 7.15. Use version 7.15. It happened before 1130. Book a table at 1130 Main Street. " +
                "Reserve a room priced at 7.15. Meet at 14.75.";
            if (!normalized.Contains("- bring up blueberries and oat milk before 11:30.") ||
                !normalized.Contains("- book a table for 5 at 7:15.") || LocalFormatter.Prepare(ambiguous, false) != ambiguous)
                return 28;
            try
            {
                // Explicit enumerations should also become bullets in Clean Up mode.
                var actual = LocalFormatter.Format(schedule, 1, CancellationToken.None);
                return LocalFormatter.PreservesWords(normalized, actual) && actual.Contains("\n- ") &&
                    actual.Contains("11:30") && actual.Contains("7:15") ? 0 : 21;
            }
            catch (WebException) { return 24; }
            catch (InvalidOperationException e) { return e.Message.Contains("layout") ? 25 : 26; }
            catch (Exception) { return 22; }
        }

        private static int TestPipeline()
        {
            var whisper = new Whisper(Application.StartupPath);
            if (!whisper.Available) return 10;
            using (var memory = new MemoryStream())
            using (var voice = new System.Speech.Synthesis.SpeechSynthesizer())
            {
                var vocabulary = new DictionarySnapshot(new[] {
                    new VocabularyEntry { Spelling = "spending plan", HeardAs = "budget" }
                });
                voice.SetOutputToAudioStream(memory, new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,
                    System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono));
                voice.Speak("Um, first, send the budget to Maya. Second, book the meeting room for Tuesday. Finally, buy oat milk.");
                voice.SetOutputToNull();
                string raw;
                try
                {
                    var audio = memory.ToArray();
                    using (var draft = new DraftTranscription(whisper, vocabulary.Prompt))
                    {
                        draft.Advance(audio.Length, (offset, length) =>
                        {
                            var part = new byte[length];
                            Buffer.BlockCopy(audio, offset, part, 0, length);
                            return part;
                        });
                        if (!draft.Started) return 27;
                        raw = draft.Finish(audio, CancellationToken.None);
                    }
                }
                catch (Exception) { return 11; }
                if (raw.IndexOf("budget", StringComparison.OrdinalIgnoreCase) < 0 ||
                    raw.IndexOf("milk", StringComparison.OrdinalIgnoreCase) < 0) return 12;
                string edited;
                try { edited = LocalFormatter.Format(vocabulary.Apply(raw), 2, CancellationToken.None); }
                catch (WebException) { return 16; }
                catch (InvalidOperationException e)
                {
                    if (e.Message.Contains("installed")) return 17;
                    if (e.Message.Contains("number")) return 18;
                    return 19;
                }
                catch (Exception) { return 13; }
                if (edited.IndexOf("spending plan", StringComparison.OrdinalIgnoreCase) < 0 ||
                    edited.IndexOf("Tuesday", StringComparison.OrdinalIgnoreCase) < 0 ||
                    edited.IndexOf("milk", StringComparison.OrdinalIgnoreCase) < 0 ||
                    !edited.Contains("\n")) return 14;
                return 0;
            }
        }

        private static int TestMicrophone()
        {
            var inputs = InputDevice.List();
            var selected = inputs.Count > 1 ? InputDevice.Find(inputs[1].Key) : InputDevice.Find("");
            if (selected == null) return 15;
            using (var microphone = new Microphone(selected.Index, captureAudio: false))
            {
                Thread.Sleep(320);
                microphone.Read(true);
                return microphone.AudioBytesRead >= 3200 && microphone.Length == 0 ? 0 : 15;
            }
        }

        private static int TestNativeInsertion()
        {
            const string sample = "SpeechRestruct insertion test";
            using (var form = new Form { Text = sample, Width = 420, Height = 150, TopMost = true })
            using (var edit = new TextBox { Dock = DockStyle.Top })
            using (var other = new TextBox { Dock = DockStyle.Bottom })
            using (var timer = new Timer { Interval = 200 })
            {
                IDataObject previous = null;
                uint sequence = 0;
                int ticks = 0, result = 3;
                form.Controls.Add(edit);
                form.Controls.Add(other);
                form.Shown += delegate { form.Activate(); edit.Focus(); timer.Start(); };
                timer.Tick += delegate
                {
                    ticks++;
                    if (sequence == 0)
                    {
                        var target = FocusTarget.Current();
                        if (!edit.Focused || !form.ContainsFocus || target == null || !target.CaptureField() || !target.CanInsert())
                        {
                            if (ticks >= 30) form.Close();
                            return;
                        }
                        if (!target.TryInsertDirect("First sentence.") || edit.Text != "First sentence.")
                        {
                            result = 65;
                            form.Close();
                            return;
                        }
                        other.Focus();
                        if (target.TryInsertDirect("Wrong field") || other.Text.Length != 0 || edit.Text != "First sentence.")
                        {
                            result = 66;
                            form.Close();
                            return;
                        }
                        edit.Focus();
                        edit.SelectionStart = edit.Text.Length;
                        previous = Clipboard.GetDataObject();
                        DesktopApp.SetDictationClipboard(" " + sample);
                        sequence = GetClipboardSequenceNumber();
                        result = 4;
                        if (!target.CanInsert() || !WindowsInput.Paste()) form.Close();
                    }
                    else if (edit.Text == "First sentence. " + sample)
                    {
                        result = 0;
                        form.Close();
                    }
                    else if (ticks >= 10) form.Close();
                };
                try { Application.Run(form); }
                finally
                {
                    if (sequence != 0 && sequence == GetClipboardSequenceNumber())
                    {
                        if (previous == null) Clipboard.Clear();
                        else Clipboard.SetDataObject(previous, true);
                    }
                }
                return result;
            }
        }

        [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    }

    internal sealed class DesktopApp : ApplicationContext
    {
        private static readonly Color Background = Color.FromArgb(22, 26, 34);
        private static readonly Color SidebarColor = Color.FromArgb(17, 21, 28);
        private static readonly Color Surface = Color.FromArgb(34, 41, 53);
        private static readonly Color Foreground = Color.FromArgb(239, 244, 252);
        private static readonly Color Muted = Color.FromArgb(173, 186, 204);
        private static readonly Color Accent = Color.FromArgb(159, 206, 251);
        private const string PreferenceKey = @"Software\SpeechRestruct";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const int DefaultMode = 2;
        private readonly Form settings = new Form();
        private readonly Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        private readonly FloatingControl floating = new FloatingControl();
        private readonly FloatingControl arrowWindow = new FloatingControl(false);
        private readonly FloatingControl bubbleMenu = new FloatingControl(false);
        private readonly OverlayButton bubbleArrow = new OverlayButton(true);
        private readonly BubbleMenuSurface menuSurface = new BubbleMenuSurface();
        private DateTime keepBubbleMenuUntil, keepArrowUntil;
        private AskAnswerWindow askWindow;
        private ChatWindow chatWindow;
        private bool asking;
        private readonly CheckBox startup = new CheckBox(), warm = new CheckBox();
        private readonly CheckBox rememberPill = new CheckBox();
        private Button resetPill, quitButton;
        private readonly Label status = new Label(), memory = new Label();
        private readonly ProgressBar generationProgress = new ProgressBar();
        private readonly Panel ramTrack = new Panel(), ramFill = new Panel(), appRamFill = new Panel();
        private readonly Label appMemory = new Label(), modelMemory = new Label();
        private FormatterProfile estimatedProfile;
        private Task<long> modelSizeQuery;
        private long modelBytes;
        private DateTime nextModelSizeQuery;
        private readonly ListBox historyList = new ListBox();
        private readonly Label historyCount = new Label();
        private readonly Panel homePage = new Panel(), homeContent = new Panel(), historyPage = new Panel(), reader = new Panel();
        private readonly Label readerText = new Label(), readerTitle = new Label(), readerMeta = new Label(), readerStatus = new Label();
        private Button backToHome;
        private HistoryEntry openEntry;
        private readonly RadioButton[] modes = new RadioButton[2];
        private readonly Timer refresh = new Timer { Interval = 1000 };
        private readonly Timer pasteDelay = new Timer { Interval = 25 };
        private readonly Timer clipboardDelay = new Timer { Interval = 650 };
        private readonly Timer animation = new Timer { Interval = 35 };
        private readonly Timer fullscreen = new Timer { Interval = 200 };
        private readonly List<string> phrases = new List<string>();
        private readonly bool smoke;
        private readonly Whisper whisper = new Whisper(Application.StartupPath);
        private Microphone microphone;
        private LocalFormatter.ModelSession recordingEditor;
        private CancellationTokenSource inference;
        private Task inferenceTask;
        private WindowsInput keyboard;
        private SpeechRecognitionEngine engine;
        private FocusTarget destination, pasteTarget, pendingHandsFreeTarget;
        private string pasteText;
        private DateTime pasteDeadline;
        private IDataObject savedClipboard;
        private uint clipboardSequence;
        private bool restoringClipboard, recording, completing, cancelled, handsFree, engineUnavailable, pendingHandsFree;
        private volatile bool quitting;
        private int selectedMode = DefaultMode, sessionMode;
        private DateTime lastTap, holdStarted;
        private int microphoneLevel, peakLevel;
        private DictationHistory history;

        private PersonalDictionary dictionary;
        private DictionarySnapshot sessionDictionary;
        private string microphoneKey = "";
        private bool inputDialogOpen;
        private FormatterProfile formatterProfile = FormatterProfile.Create(0, null, null);
        private Point? savedPillLocation;
        private Point pillDragOrigin, pillMouseOrigin;
        private bool pillMouseDown, pillDragging;
        public int ExitCode { get; private set; }
        internal bool WindowsClosed { get { return settings.IsDisposed && floating.IsDisposed; } }

        public DesktopApp(bool smoke, bool layoutPreview, bool showSettings, EventWaitHandle showWindow)
        {
            this.smoke = smoke;
            history = new DictationHistory(smoke ? null : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpeechRestruct", "history.bin"));
            dictionary = new PersonalDictionary(smoke ? null : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpeechRestruct", "dictionary.bin"));
            BuildSettings();
            BuildFloating();
            if (!smoke)
            {
                LoadPreferences();
                try { history.Load(); }
                catch (Exception error)
                {
                    if (!IsHistoryError(error)) throw;
                    history = new DictationHistory(null);
                    SetStatus("Saved history could not be opened. New entries will last until you quit.", "History unavailable");
                }
                try { dictionary.Load(); }
                catch (Exception error)
                {
                    if (!IsHistoryError(error)) throw;
                    dictionary = new PersonalDictionary(null);
                    SetStatus("Saved dictionary could not be opened. Changes will last until you quit.", "Dictionary unavailable");
                }
            }
            else { startup.Checked = true; warm.Checked = true; rememberPill.Checked = true; }
            RefreshHistory();
            modes[selectedMode - 1].Checked = true;
            warm.Enabled = startup.Checked && !whisper.Available;
            if (whisper.Available) warm.Checked = false;
            startup.Click += delegate { SetStartupPreference(); };
            warm.Click += delegate { SavePreferences(); ApplyStandby(); };
            rememberPill.Click += delegate { SavePreferences(); };
            settings.FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; settings.Hide(); }
            };
            PlaceFloating();
            floating.Show();
            arrowWindow.InitializeHidden();
            bubbleMenu.InitializeHidden();
            if (!smoke)
            {
                floating.UpdateFullscreenVisibility();
                fullscreen.Tick += delegate { floating.UpdateFullscreenVisibility(); };
                fullscreen.Start();
            }
            if (smoke || showSettings) floating.Indicator.PerformClick();
            if (layoutPreview)
            {
                settings.Text = "SpeechRestruct · Layout preview";
                history.Add("Hi Morgan, I can meet at 2:30 tomorrow. I'll bring the printed notes.");
                history.Add("Sunday errands\r\n\r\n- Ask Priya to bring paper cups.\r\n- Pick up coffee before lunch.\r\n- Book the table for five.");
                RefreshHistory();
            }
            refresh.Tick += delegate
            {
                PlaceFloating();
                if (showWindow != null && showWindow.WaitOne(0)) ShowSettings();
                if (layoutPreview) return;
                if (smoke)
                {
                    using (var probe = new WindowsInput())
                    {
                        SetStatus("Transcribing locally…", "Processing…");
                        Point centered = FloatingControl.DefaultLocation(floating.Size);
                        savedPillLocation = new Point(centered.X + 32, centered.Y - 36);
                        PlaceFloating();
                        bool moved = floating.Location != centered;
                        resetPill.PerformClick();
                        bool emptyHistory = historyList.Items.Count == 0;
                        history.Add("Weekend plan.\n- Book the table.\n- Pick up coffee.");
                        RefreshHistory();
                        historyList.SelectedIndex = 0;
                        OpenHistoryEntry();
                        bool opened = historyPage.Visible && !homePage.Visible &&
                            readerTitle.Text == "2-item list" && readerText.Text == history.Latest;
                        var initialReader = reader.Size;
                        var initialListHeight = historyList.Height;
                        settings.ClientSize = new Size(1006, 628);
                        bool expands = reader.Width > initialReader.Width && reader.Height > initialReader.Height &&
                            historyList.Height > initialListHeight;
                        settings.ClientSize = new Size(750, 450);
                        bool shrinks = reader.Width < initialReader.Width && reader.Height < initialReader.Height &&
                            historyList.Height < initialListHeight && readerText.MaximumSize.Width < reader.Width;
                        backToHome.PerformClick();
                        homePage.PerformLayout();
                        bool compactHome = homePage.VerticalScroll.Visible && quitButton.Right <= homeContent.ClientSize.Width;
                        bool askPreview;
                        var hoverAt = DateTime.UtcNow;
                        var away = new Point(floating.Left, floating.Top - 400);
                        UpdateBubbleOptions(away, hoverAt);
                        bool hoverOpened = !arrowWindow.NativeVisible && !bubbleMenu.NativeVisible;
                        UpdateBubbleOptions(new Point(floating.Left + floating.Width / 2, floating.Top + floating.Height / 2),
                            hoverAt.AddSeconds(1));
                        hoverOpened = hoverOpened && arrowWindow.NativeVisible && !bubbleMenu.NativeVisible;
                        UpdateBubbleOptions(new Point(floating.Right + 3, floating.Top + floating.Height / 2),
                            hoverAt.AddSeconds(1).AddMilliseconds(100));
                        hoverOpened = hoverOpened && arrowWindow.NativeVisible && !bubbleMenu.NativeVisible;
                        var arrowCenter = new Point(arrowWindow.Left + arrowWindow.Width / 2, arrowWindow.Top + arrowWindow.Height / 2);
                        UpdateBubbleOptions(arrowCenter, hoverAt.AddSeconds(1).AddMilliseconds(150));
                        hoverOpened = hoverOpened && arrowWindow.NativeVisible && arrowWindow.Region != null &&
                            arrowWindow.Bounds.Left > floating.Right && bubbleMenu.NativeVisible;
                        UpdateBubbleOptions(new Point(bubbleMenu.Left + 10, bubbleMenu.Top + 10), hoverAt.AddSeconds(2));
                        hoverOpened = hoverOpened && bubbleMenu.NativeVisible;
                        UpdateBubbleOptions(away, hoverAt.AddSeconds(3));
                        hoverOpened = hoverOpened && !bubbleMenu.NativeVisible && !arrowWindow.NativeVisible;
                        using (var answer = new AskAnswerWindow(AskLabel))
                        {
                            answer.ShowNear(floating.Bounds);
                            var submit = answer.Controls.OfType<OverlayButton>().Single();
                            bool submitted = false;
                            answer.Submit += delegate { submitted = true; };
                            submit.PerformClick();
                            bool cleanSubmit = submitted && answer.AcceptButton == submit && submit.CornersBlendWithParent();
                            answer.SetWaiting("Waiting for the local model…");
                            cleanSubmit = cleanSubmit && !submit.Enabled && submit.CornersBlendWithParent();
                            answer.Complete("Example answer", null);
                            askPreview = hoverOpened && cleanSubmit && bubbleArrow.Parent == arrowWindow && menuSurface.AskText == answer.Text &&
                                menuSurface.CornersBlendWithBackground() &&
                                menuSurface.AccessibilityObject.GetChildCount() == 4 &&
                                menuSurface.AccessibilityObject.GetChild(0).Name == answer.Text &&
                                quitButton.Region != null && ramTrack.Region != null &&
                                answer.Controls.OfType<RichTextBox>().Single().Text == "Example answer" &&
                                !answer.Controls.OfType<Button>().Single().Visible;
                            answer.Close();
                        }
                        ExitCode = floating.Visible && settings.Visible && settings.BackColor == Background &&
                            askPreview &&
                            ramFill.Width > 0 && appRamFill.Width > 0 && appRamFill.Parent == ramFill &&
                            appRamFill.Width <= ramFill.Width && appMemory.Text.Contains("of total RAM") &&
                            MemoryColor(.249) == MemoryColor(.01) && MemoryColor(.25) == MemoryColor(.50) &&
                            MemoryColor(.249) != MemoryColor(.25) && MemoryColor(.50) != MemoryColor(.501) &&
                            !OfferSmallerModel(.75, false) && OfferSmallerModel(.751, false) &&
                            !OfferSmallerModel(.90, true) && ModelMemoryShare(7L * 1024 * 1024 * 1024, 8) > .75 &&
                            probe.Available && generationProgress.Visible &&
                            generationProgress.Style == ProgressBarStyle.Marquee && moved &&
                            floating.Location == centered && !savedPillLocation.HasValue &&
                            floating.Width == 68 && emptyHistory && opened && expands && shrinks && compactHome &&
                            modes[DefaultMode - 1].Checked && modes[DefaultMode - 1].Text == "Restruct-Sure (recommended)" &&
                            homePage.Visible && !historyPage.Visible ? 0 : 2;
                    }
                    quitButton.PerformClick();
                    return;
                }
                ApplyStandby();
            };
            pasteDelay.Tick += delegate { TryInsert(); };
            clipboardDelay.Tick += delegate { RestoreClipboard(); };
            animation.Tick += delegate
            {
                UpdateBubbleOptions(Cursor.Position, DateTime.UtcNow);
                if (microphone != null)
                {
                    try
                    {
                        microphone.Read(true);
                        Volatile.Write(ref microphoneLevel, microphone.Level);
                        if (microphone.Level > peakLevel) peakLevel = microphone.Level;
                        // A quick tap can be part of the hands-free shortcut. Warm the model once dictation starts.
                        if (recording && recordingEditor == null && formatterProfile.BundledRuntime &&
                            (handsFree || microphone.Length >= 6400))
                            recordingEditor = new LocalFormatter.ModelSession(formatterProfile);
                        if (microphone.AtLimit) StopRecording(false);
                    }
                    catch (InvalidOperationException) { StopRecording(false, captureInterrupted: true); }
                }
                floating.Indicator.Sample(recording, Volatile.Read(ref microphoneLevel));
            };
            UpdateMemory();
            if (!smoke)
            {
                keyboard = new WindowsInput();
                keyboard.CanPaste = history.Latest.Length > 0;
                keyboard.Command += delegate(string command, FocusTarget focus)
                {
                    floating.BeginInvoke(new Action(delegate { HandleCommand(command, focus); }));
                };
                if (!keyboard.Available) SetStatus("Global shortcut unavailable.", "Shortcut unavailable");
            }
            refresh.Start();
            animation.Start();
        }

        private void BuildSettings()
        {
            settings.Text = "SpeechRestruct";
            settings.Icon = appIcon;
            settings.StartPosition = FormStartPosition.CenterScreen;
            settings.FormBorderStyle = FormBorderStyle.Sizable;
            settings.MaximizeBox = true;
            settings.ClientSize = new Size(866, 596);
            settings.MinimumSize = new Size(740, 432) + (settings.Size - settings.ClientSize);
            settings.KeyPreview = true;
            settings.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape && openEntry != null) { ShowHome(); e.Handled = true; }
            };
            settings.BackColor = Background;
            settings.ForeColor = Foreground;
            settings.Font = new Font("Segoe UI", 10);
            settings.HandleCreated += delegate
            {
                int enabled = 1;
                DwmSetWindowAttribute(settings.Handle, 20, ref enabled, sizeof(int));
                int rounded = 2;
                DwmSetWindowAttribute(settings.Handle, 33, ref rounded, sizeof(int));
            };
            var sidebar = new Panel { Bounds = new Rectangle(0, 0, 278, 596), BackColor = SidebarColor,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left };
            settings.Controls.Add(sidebar);
            homePage.Bounds = historyPage.Bounds = new Rectangle(278, 0, 588, 596);
            homePage.Anchor = historyPage.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            homePage.BackColor = historyPage.BackColor = Background;
            homePage.AutoScroll = true;
            homePage.AutoScrollMinSize = new Size(0, 596);
            homeContent.Dock = DockStyle.Top;
            homeContent.Height = 596;
            homePage.Controls.Add(homeContent);
            historyPage.Visible = false;
            settings.Controls.Add(homePage);
            settings.Controls.Add(historyPage);

            sidebar.Controls.Add(NewLabel("Dictations", 20, 27, 180, 30, 15, Foreground));
            historyCount.Bounds = new Rectangle(20, 62, 238, 23);
            historyCount.ForeColor = Muted;
            sidebar.Controls.Add(historyCount);
            historyList.Bounds = new Rectangle(12, 96, 254, 400);
            historyList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            historyList.IntegralHeight = false;
            historyList.BorderStyle = BorderStyle.None;
            historyList.BackColor = SidebarColor;
            historyList.ForeColor = Foreground;
            historyList.DrawMode = DrawMode.OwnerDrawFixed;
            historyList.ItemHeight = 61;
            historyList.AccessibleName = "Edited dictation history";
            historyList.DrawItem += DrawHistory;
            historyList.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                int index = historyList.IndexFromPoint(e.Location);
                if (e.Button != MouseButtons.Left || index == ListBox.NoMatches) return;
                historyList.SelectedIndex = index;
                OpenHistoryEntry();
            };
            historyList.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { OpenHistoryEntry(); e.SuppressKeyPress = true; }
            };
            sidebar.Controls.Add(historyList);
            var clear = NewButton("Clear history", 20, 550, 119, 28);
            clear.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            clear.Click += delegate { ClearHistory(); };
            sidebar.Controls.Add(clear);
            var updates = NewButton("Check for Updates", 148, 550, 110, 28);
            updates.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            updates.Click += delegate { OpenWebsite(); };
            sidebar.Controls.Add(updates);
            var chat = NewButton("Chat with AI", 20, 508, 238, 32);
            chat.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            chat.Click += delegate { OpenChat(); };
            sidebar.Controls.Add(chat);

            homeContent.Controls.Add(NewLabel("SpeechRestruct", 28, 25, 435, 45, 23, Foreground));
            homeContent.Controls.Add(NewLabel("Hold Ctrl + Win to dictate", 30, 72, 524, 25, 12, Foreground));
            homeContent.Controls.Add(NewLabel("Double-tap for hands-free   ·   Esc to cancel", 30, 100, 524, 24, 10, Muted));
            var headerRule = new Panel { Bounds = new Rectangle(30, 134, 528, 1), BackColor = Surface,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            homeContent.Controls.Add(headerRule);
            homeContent.Controls.Add(NewLabel("Dictation mode", 30, 147, 525, 25, 11, Foreground));

            var labels = new[] { "Clean up", "Restruct-Sure (recommended)" };
            var modeGroup = new Panel { Bounds = new Rectangle(30, 179, 528, 40),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            homeContent.Controls.Add(modeGroup);
            for (int i = 0; i < modes.Length; i++)
            {
                int modeId = i + 1;
                var mode = new RadioButton
                {
                    Appearance = Appearance.Button, Text = labels[i], TextAlign = ContentAlignment.MiddleCenter,
                    Bounds = new Rectangle(i * 268, 0, 260, 38), FlatStyle = FlatStyle.Flat, BackColor = Surface
                };
                mode.FlatAppearance.BorderSize = 0;
                mode.FlatAppearance.CheckedBackColor = Color.FromArgb(55, 78, 109);
                mode.FlatAppearance.MouseOverBackColor = Color.FromArgb(49, 60, 77);
                mode.UseVisualStyleBackColor = false;
                RoundCorners(mode, 11);
                mode.CheckedChanged += delegate { if (mode.Checked) { selectedMode = modeId; SavePreferences(); } };
                modes[i] = mode;
                modeGroup.Controls.Add(mode);
            }
            homeContent.Controls.Add(NewLabel("Preferences", 30, 243, 525, 24, 11, Foreground));
            ConfigureCheck(startup, "Start at Windows sign-in", 278);
            ConfigureCheck(warm, "Keep speech engine ready", 311);
            warm.Visible = !whisper.Available;
            rememberPill.Text = "Remember indicator position";
            rememberPill.Bounds = new Rectangle(297, 278, 260, 28);
            homeContent.Controls.Add(rememberPill);
            resetPill = NewButton("Reset position", 297, 311, 136, 27);
            resetPill.Click += delegate
            {
                savedPillLocation = null;
                PlaceFloating();
                SavePreferences();
            };
            homeContent.Controls.Add(resetPill);
            Action layoutModeControls = delegate
            {
                int available = Math.Max(2, modeGroup.ClientSize.Width - 8);
                modes[0].Width = available * 3 / 8;
                modes[1].Width = available - modes[0].Width;
                modes[1].Left = modes[0].Width + 8;
                int preferenceWidth = available / 2;
                startup.Width = warm.Width = rememberPill.Width = preferenceWidth;
                rememberPill.Left = resetPill.Left = modeGroup.Left + preferenceWidth + 8;
            };
            modeGroup.Resize += delegate { layoutModeControls(); };
            layoutModeControls();
            memory.Bounds = new Rectangle(30, 356, 528, 25);
            memory.ForeColor = Muted;
            homeContent.Controls.Add(memory);
            appMemory.Bounds = new Rectangle(30, 380, 528, 24);
            appMemory.ForeColor = Muted;
            homeContent.Controls.Add(appMemory);
            ramTrack.Bounds = new Rectangle(30, 408, 528, 7);
            ramTrack.BackColor = Surface;
            ramTrack.Controls.Add(ramFill);
            ramFill.Controls.Add(appRamFill);
            RoundCorners(ramTrack, 4);
            ramTrack.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            ramTrack.Resize += delegate { UpdateMemory(); };
            homeContent.Controls.Add(ramTrack);
            modelMemory.Bounds = new Rectangle(30, 420, 528, 41);
            modelMemory.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            homeContent.Controls.Add(modelMemory);
            status.Bounds = new Rectangle(30, 461, 528, 27);
            status.Text = "Ready";
            homeContent.Controls.Add(status);
            generationProgress.Bounds = new Rectangle(30, 490, 528, 5);
            generationProgress.Style = ProgressBarStyle.Marquee;
            generationProgress.AccessibleName = "Local transcription and editing progress";
            generationProgress.MarqueeAnimationSpeed = 30;
            generationProgress.Visible = false;
            generationProgress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            homeContent.Controls.Add(generationProgress);

            var privacy = new Panel { Bounds = new Rectangle(30, 503, 528, 42), BackColor = Color.FromArgb(30, 47, 42),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            RoundCorners(privacy, 11);
            privacy.Controls.Add(new PrivacyMark { Bounds = new Rectangle(11, 9, 24, 24) });
            privacy.Controls.Add(NewLabel("Your voice stays on this computer.", 45, 12, 462, 24, 10, Color.FromArgb(197, 231, 215)));
            homeContent.Controls.Add(privacy);
            var setup = NewButton("Local AI", 30, 556, 135, 28);
            setup.Click += delegate { OpenFormatterSettings(); };
            var editDictionary = NewButton("Dictionary", 173, 556, 104, 28);
            editDictionary.Click += delegate { OpenInputSettings(false); };
            var chooseMicrophone = NewButton("Microphone", 285, 556, 120, 28);
            chooseMicrophone.Click += delegate { OpenInputSettings(true); };
            quitButton = NewButton("Quit", 485, 33, 73, 28);
            quitButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            quitButton.Click += delegate { ExitThread(); };
            homeContent.Controls.Add(setup);
            homeContent.Controls.Add(editDictionary);
            homeContent.Controls.Add(chooseMicrophone);
            homeContent.Controls.Add(quitButton);
            BuildHistoryPage();
            DarkScrollbars.Attach(historyList);
            DarkScrollbars.Attach(reader);
            DarkScrollbars.Attach(homePage);
        }

        private void BuildHistoryPage()
        {
            backToHome = NewButton("‹  Back to main", 30, 26, 144, 32);
            backToHome.Click += delegate { ShowHome(); };
            historyPage.Controls.Add(backToHome);
            readerTitle.Bounds = new Rectangle(30, 84, 528, 42);
            readerTitle.Font = new Font("Segoe UI", 23);
            readerMeta.Bounds = new Rectangle(32, 131, 526, 24);
            readerMeta.ForeColor = Muted;
            historyPage.Controls.Add(readerTitle);
            historyPage.Controls.Add(readerMeta);
            reader.Bounds = new Rectangle(30, 173, 528, 301);
            reader.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            reader.BackColor = Surface;
            RoundCorners(reader, 13);
            reader.AutoScroll = true;
            readerText.Location = new Point(18, 16);
            readerText.MaximumSize = new Size(476, 0);
            reader.Resize += delegate { readerText.MaximumSize = new Size(Math.Max(1, reader.ClientSize.Width - 48), 0); };
            readerText.AutoSize = true;
            readerText.UseMnemonic = false;
            readerText.Font = new Font("Segoe UI", 12);
            reader.Controls.Add(readerText);
            historyPage.Controls.Add(reader);
            var copy = NewButton("Copy text", 30, 496, 102, 34);
            copy.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            copy.Click += delegate { CopyHistoryEntry(); };
            historyPage.Controls.Add(copy);
            var delete = NewButton("Delete", 148, 496, 90, 34);
            delete.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            delete.Click += delegate
            {
                if (openEntry == null || MessageBox.Show(settings, "Delete this dictation from saved history?", "Delete dictation",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                try { history.Delete(openEntry); ShowHome(); RefreshHistory(); }
                catch (Exception error) { readerStatus.Text = "Could not delete: " + error.Message; }
            };
            historyPage.Controls.Add(delete);
            readerStatus.Bounds = new Rectangle(250, 503, 308, 25);
            readerStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            readerStatus.ForeColor = Muted;
            historyPage.Controls.Add(readerStatus);
        }

        private void RefreshHistory()
        {
            historyList.BeginUpdate();
            try
            {
                historyList.Items.Clear();
                foreach (var entry in history.Entries) historyList.Items.Add(entry);
                if (openEntry != null && historyList.Items.Contains(openEntry)) historyList.SelectedItem = openEntry;
                else if (openEntry != null) ShowHome();
            }
            finally { historyList.EndUpdate(); }
            historyCount.Text = historyList.Items.Count == 0 ? "No dictation yet" :
                historyList.Items.Count + " / " + DictationHistory.Capacity + " saved";
        }

        private void DrawHistory(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= historyList.Items.Count) return;
            var entry = (HistoryEntry)historyList.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var background = new SolidBrush(SidebarColor))
                e.Graphics.FillRectangle(background, e.Bounds);
            var card = new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 2, e.Bounds.Width - 5, e.Bounds.Height - 5);
            var smoothing = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var outline = RoundedPath(card, 10))
            using (var fill = new SolidBrush(selected ? Color.FromArgb(51, 70, 96) : Surface))
                e.Graphics.FillPath(fill, outline);
            e.Graphics.SmoothingMode = smoothing;
            var description = new Rectangle(card.X + 10, card.Y + 6, card.Width - 82, 19);
            var date = new Rectangle(card.Right - 72, card.Y + 6, 63, 19);
            var excerpt = new Rectangle(card.X + 10, card.Y + 29, card.Width - 20, 20);
            var clipped = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, entry.Description(), e.Font, description, Foreground, clipped);
            TextRenderer.DrawText(e.Graphics, entry.CreatedUtc.ToLocalTime().ToString("d MMM"), e.Font, date, Muted, clipped | TextFormatFlags.Right);
            TextRenderer.DrawText(e.Graphics, entry.Preview(), e.Font, excerpt, Muted, clipped);
            e.DrawFocusRectangle();
        }

        private void OpenHistoryEntry()
        {
            var entry = historyList.SelectedItem as HistoryEntry;
            if (entry == null) return;
            openEntry = entry;
            readerTitle.Text = entry.Description();
            readerMeta.Text = entry.CreatedUtc.ToLocalTime().ToString("f");
            readerText.Text = entry.Text;
            reader.AutoScrollPosition = Point.Empty;
            readerStatus.Text = "";
            homePage.Hide();
            historyPage.Show();
        }

        private void ShowHome()
        {
            openEntry = null;
            readerText.Text = "";
            historyList.ClearSelected();
            historyPage.Hide();
            homePage.Show();
        }

        private void CopyHistoryEntry()
        {
            var entry = openEntry;
            if (entry == null) return;
            try { SetDictationClipboard(entry.Text); readerStatus.Text = "Copied to clipboard."; }
            catch (ExternalException) { readerStatus.Text = "Clipboard busy. Try again."; }
        }

        private void ClearHistory()
        {
            if (history.Latest.Length == 0 ||
                MessageBox.Show(settings, "Remove all saved edited dictation from this device?", "Clear history",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { history.Clear(); RefreshHistory(); keyboard.CanPaste = false; }
            catch (Exception error)
            {
                if (!IsHistoryError(error)) throw;
                SetStatus("Could not clear saved history.", "History unavailable");
            }
        }

        private static bool IsHistoryError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is CryptographicException ||
                error is ArgumentException || error is InvalidOperationException;
        }

        private void OpenFormatterSettings()
        {
            if (recording || completing)
            {
                SetStatus("Finish dictation before changing your local model.", "Ready");
                return;
            }
            inputDialogOpen = true;
            try
            {
                var selected = FormatterSettings.Pick(settings, formatterProfile, appIcon);
                if (selected != null)
                {
                    formatterProfile = selected;
                    UpdateMemory();
                    SetStatus("Local model preference saved.", "Ready");
                }
            }
            finally { inputDialogOpen = false; }
        }

        private void OpenInputSettings(bool microphonePicker)
        {
            if (recording || completing)
            {
                SetStatus("Finish the current dictation before changing input settings.", "Processing…");
                return;
            }
            inputDialogOpen = true;
            try
            {
                if (!microphonePicker) PreferencesUi.EditDictionary(settings, dictionary);
                else if (!whisper.Available)
                    SetStatus("The Windows fallback uses the default microphone. Set up the local speech engine to choose another.", "Ready");
                else
                {
                    var selection = PreferencesUi.PickMicrophone(settings, microphoneKey);
                    if (selection != null)
                    {
                        microphoneKey = selection;
                        SavePreferences();
                        SetStatus("Microphone preference saved.", "Ready");
                    }
                }
            }
            finally { inputDialogOpen = false; }
        }

        private static Label NewLabel(string text, int x, int y, int width, int height, int size, Color color)
        {
            return new Label { Text = text, Bounds = new Rectangle(x, y, width, height), ForeColor = color,
                Font = new Font("Segoe UI", size), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        }

        private void ConfigureCheck(CheckBox box, string label, int y)
        {
            box.Text = label;
            box.Bounds = new Rectangle(30, y, 260, 28);
            homeContent.Controls.Add(box);
        }

        private static Button NewButton(string label, int x, int y, int width, int height)
        {
            var button = new Button { Text = label, Bounds = new Rectangle(x, y, width, height), FlatStyle = FlatStyle.Flat,
                BackColor = Surface, ForeColor = Foreground, Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 61, 78);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(57, 77, 105);
            RoundCorners(button, 9);
            return button;
        }

        private static GraphicsPath RoundedPath(Rectangle bounds, int radius)
        {
            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void RoundCorners(Control control, int radius)
        {
            Action update = delegate
            {
                var area = control.ClientRectangle;
                if (area.Width <= 0 || area.Height <= 0) return;
                var previous = control.Region;
                using (var path = RoundedPath(area, radius)) control.Region = new Region(path);
                if (previous != null) previous.Dispose();
            };
            control.SizeChanged += delegate { update(); };
            update();
        }

        private void BuildFloating()
        {
            floating.BackColor = Background;
            floating.ClientSize = new Size(68, 28);
            floating.Opacity = 0.94;
            floating.Font = settings.Font;
            using (var outline = FloatingControl.Pill(new RectangleF(PointF.Empty, floating.ClientSize)))
                floating.Region = new Region(outline);
            floating.Indicator.Dock = DockStyle.Fill;
            floating.Indicator.AccessibleName = "SpeechRestruct options";
            floating.Indicator.Cursor = Cursors.Hand;
            floating.Indicator.Click += delegate { bubbleMenu.SetOverlayVisible(false); ShowSettings(); };
            floating.Indicator.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                pillMouseDown = true;
                pillDragging = false;
                floating.Indicator.SuppressClick = false;
                pillMouseOrigin = Control.MousePosition;
                pillDragOrigin = floating.Location;
                floating.Indicator.Capture = true;
            };
            floating.Indicator.MouseMove += delegate
            {
                if (!pillMouseDown || (Control.MouseButtons & MouseButtons.Left) == MouseButtons.None) return;
                var position = Control.MousePosition;
                var movement = new Size(position.X - pillMouseOrigin.X, position.Y - pillMouseOrigin.Y);
                var threshold = SystemInformation.DragSize;
                if (!pillDragging && Math.Abs(movement.Width) < threshold.Width / 2 &&
                    Math.Abs(movement.Height) < threshold.Height / 2) return;
                pillDragging = true;
                floating.Indicator.SuppressClick = true;
                floating.Location = FloatingControl.Clamp(Point.Add(pillDragOrigin, movement), floating.Size, Screen.FromPoint(position).WorkingArea);
            };
            floating.Indicator.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right) { OpenBubbleMenu(); return; }
                if (e.Button != MouseButtons.Left) return;
                pillMouseDown = false;
                if (pillDragging)
                {
                    savedPillLocation = floating.Location;
                    SavePreferences();
                }
                pillDragging = false;
                floating.Indicator.BeginInvoke(new Action(delegate { floating.Indicator.SuppressClick = false; }));
            };
            floating.Controls.Add(floating.Indicator);
            bubbleArrow.AccessibleName = "Open bubble menu";
            arrowWindow.ClientSize = new Size(28, 28);
            arrowWindow.BackColor = Surface;
            RoundCorners(arrowWindow, 14);
            bubbleArrow.Dock = DockStyle.Fill;
            bubbleArrow.BackColor = Surface;
            bubbleArrow.ForeColor = Foreground;
            bubbleArrow.Click += delegate { OpenBubbleMenu(); };
            arrowWindow.Controls.Add(bubbleArrow);
            bubbleMenu.ClientSize = new Size(306, 158);
            bubbleMenu.BackColor = Color.FromArgb(28, 33, 42);
            bubbleMenu.ForeColor = Foreground;
            RoundCorners(bubbleMenu, 15);
            menuSurface.Dock = DockStyle.Fill;
            menuSurface.BackColor = bubbleMenu.BackColor;
            menuSurface.ForeColor = Foreground;
            AddBubbleOption(AskLabel, StartAskAi);
            AddBubbleOption("Microphone", delegate { ShowSettings(); OpenInputSettings(true); });
            AddBubbleOption("Dictionary", delegate { ShowSettings(); OpenInputSettings(false); });
            AddBubbleOption("Open SpeechRestruct", ShowSettings);
            bubbleMenu.Controls.Add(menuSurface);
            floating.Hint.SetToolTip(floating.Indicator, "SpeechRestruct  ·  Hold Ctrl + Win");
        }

        private void AddBubbleOption(string label, Action action)
        {
            menuSurface.AddItem(label, delegate
            {
                keepBubbleMenuUntil = DateTime.MinValue;
                bubbleMenu.SetOverlayVisible(false);
                action();
            });
        }

        private string AskLabel { get { return "Ask AI (" + formatterProfile.DisplayName + ")"; } }

        private void UpdateBubbleOptions(Point pointer, DateTime now)
        {
            bool idle = !recording && !completing && !pillMouseDown && !inputDialogOpen && floating.IsIndicatorVisible;
            if (!idle)
            {
                arrowWindow.SetOverlayVisible(false);
                bubbleMenu.SetOverlayVisible(false);
                keepBubbleMenuUntil = DateTime.MinValue;
                keepArrowUntil = DateTime.MinValue;
                return;
            }
            var work = Screen.FromRectangle(floating.Bounds).WorkingArea;
            int x = floating.Right + 7;
            if (x + arrowWindow.Width > work.Right) x = floating.Left - arrowWindow.Width - 7;
            var location = FloatingControl.Clamp(new Point(x, floating.Top + (floating.Height - arrowWindow.Height) / 2),
                arrowWindow.Size, work);
            if (arrowWindow.Location != location)
            {
                arrowWindow.Location = location;
                bubbleMenu.SetOverlayVisible(false);
            }
            bool overArrow = arrowWindow.NativeVisible && arrowWindow.Bounds.Contains(pointer);
            bool overMenu = bubbleMenu.NativeVisible && bubbleMenu.Bounds.Contains(pointer);
            if (floating.Bounds.Contains(pointer) || overArrow || overMenu)
                keepArrowUntil = now.AddMilliseconds(280);
            arrowWindow.SetOverlayVisible(now < keepArrowUntil);
            if (!arrowWindow.NativeVisible)
            {
                bubbleMenu.SetOverlayVisible(false);
                return;
            }
            if (overArrow)
            {
                if (!bubbleMenu.NativeVisible) OpenBubbleMenu();
                keepBubbleMenuUntil = now.AddMilliseconds(280);
            }
            else if (overMenu)
                keepBubbleMenuUntil = now.AddMilliseconds(280);
            else if (now >= keepBubbleMenuUntil) bubbleMenu.SetOverlayVisible(false);
        }

        private void OpenBubbleMenu()
        {
            if (recording || completing || inputDialogOpen || !floating.IsIndicatorVisible) return;
            menuSurface.AskText = AskLabel;
            var work = Screen.FromRectangle(arrowWindow.Bounds).WorkingArea;
            int above = arrowWindow.Top - bubbleMenu.Height - 8;
            int top = above >= work.Top ? above : arrowWindow.Bottom + 8;
            bubbleMenu.Location = FloatingControl.Clamp(new Point(arrowWindow.Right - bubbleMenu.Width, top), bubbleMenu.Size, work);
            keepBubbleMenuUntil = DateTime.UtcNow.AddMilliseconds(280);
            keepArrowUntil = keepBubbleMenuUntil;
            arrowWindow.SetOverlayVisible(true);
            bubbleMenu.SetOverlayVisible(true);
        }

        private void OpenWebsite()
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://luccadfoli.github.io/SpeechRestruct/") { UseShellExecute = true });
            }
            catch { SetStatus("Could not open the SpeechRestruct website.", "Browser unavailable"); }
        }

        private void OpenChat()
        {
            if (chatWindow != null) { chatWindow.Show(); chatWindow.WindowState = FormWindowState.Normal; chatWindow.Activate(); return; }
            if (recording || completing) { SetStatus("Finish dictation first, then open Chat with AI.", "Dictation active"); return; }
            try
            {
                chatWindow = new ChatWindow(() => formatterProfile, delegate
                {
                    var input = InputDevice.Find(microphoneKey);
                    if (input == null) throw new InvalidOperationException("Selected microphone is disconnected. Choose an input in Microphone.");
                    return input.Index;
                }, () => !recording && !completing, smoke ? null : Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpeechRestruct", "chats.bin"));
                chatWindow.FormClosed += delegate { chatWindow = null; };
                chatWindow.Show();
            }
            catch (Exception error) { chatWindow = null; SetStatus("Chat could not open: " + error.Message, "Chat unavailable"); }
        }

        private void StartAskAi()
        {
            if (chatWindow != null && chatWindow.Busy) { ShowSettings(); SetStatus("Finish your AI chat first.", "Chat active"); return; }
            if (smoke || recording || completing || inputDialogOpen) return;
            if (askWindow != null) askWindow.Close();
            askWindow = new AskAnswerWindow(AskLabel);
            askWindow.Submit += delegate { if (asking && recording) StopRecording(false); };
            askWindow.FormClosed += delegate
            {
                askWindow = null;
                if (!quitting && asking) StopRecording(true);
            };
            asking = handsFree = true;
            lastTap = DateTime.MinValue;
            pendingHandsFree = false;
            askWindow.ShowNear(floating.Bounds);
            StartRecording(null);
            if (!recording)
            {
                asking = handsFree = false;
                askWindow.Complete("", status.Text);
            }
        }

        private void PlaceFloating()
        {
            if (pillMouseDown) return;
            if (savedPillLocation.HasValue)
            {
                var location = savedPillLocation.Value;
                var display = Screen.FromRectangle(new Rectangle(location, floating.Size));
                floating.Location = FloatingControl.Clamp(location, floating.Size, display.WorkingArea);
            }
            else floating.Location = FloatingControl.DefaultLocation(floating.Size);
        }

        private void ShowSettings() { settings.Show(); settings.WindowState = FormWindowState.Normal; settings.Activate(); }

        private void LoadPreferences()
        {
            try { formatterProfile = FormatterProfile.Load(); }
            catch (ArgumentException) { SetStatus("Local model settings are invalid. Open Local AI to fix them.", "Model settings"); }
            using (var key = Registry.CurrentUser.OpenSubKey(PreferenceKey))
            {
                startup.Checked = key == null || (int)key.GetValue("Startup", 1) != 0;
                warm.Checked = startup.Checked && (key == null || (int)key.GetValue("Warm", 1) != 0);
                rememberPill.Checked = key == null || (int)key.GetValue("RememberPill", 1) != 0;
                if (key != null) selectedMode = Math.Max(1, Math.Min(2, (int)key.GetValue("Mode", DefaultMode)));
                if (key != null) microphoneKey = key.GetValue("MicrophoneKey", "") as string ?? "";
                if (rememberPill.Checked && key != null && key.GetValue("PillX") is int && key.GetValue("PillY") is int)
                    savedPillLocation = new Point((int)key.GetValue("PillX"), (int)key.GetValue("PillY"));
            }
            UpdateRunEntry();
        }

        private void SetStartupPreference()
        {
            if (!startup.Checked)
            {
                warm.Checked = false;
                pendingHandsFree = false;
                if (recording || completing) StopRecording(true);
            }
            warm.Enabled = startup.Checked && !whisper.Available;
            SavePreferences();
            UpdateRunEntry();
            ApplyStandby();
        }

        private void SavePreferences()
        {
            if (smoke) return;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(PreferenceKey))
                {
                    key.SetValue("Startup", startup.Checked ? 1 : 0);
                    key.SetValue("Warm", warm.Checked ? 1 : 0);
                    key.SetValue("Mode", selectedMode);
                    key.SetValue("MicrophoneKey", microphoneKey);
                    key.SetValue("RememberPill", rememberPill.Checked ? 1 : 0);
                    if (rememberPill.Checked && savedPillLocation.HasValue)
                    {
                        key.SetValue("PillX", savedPillLocation.Value.X);
                        key.SetValue("PillY", savedPillLocation.Value.Y);
                    }
                    else
                    {
                        key.DeleteValue("PillX", false);
                        key.DeleteValue("PillY", false);
                    }
                }
            }
            catch (UnauthorizedAccessException) { SetStatus("Windows could not save your settings.", "Settings unavailable"); }
            catch (System.Security.SecurityException) { SetStatus("Windows could not save your settings.", "Settings unavailable"); }
        }

        private void UpdateRunEntry()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (startup.Checked) key.SetValue("SpeechRestruct", "\"" + Application.ExecutablePath + "\" --background");
                    else key.DeleteValue("SpeechRestruct", false);
                }
            }
            catch (UnauthorizedAccessException) { SetStatus("Windows could not update sign-in startup.", "Startup unavailable"); }
            catch (System.Security.SecurityException) { SetStatus("Windows could not update sign-in startup.", "Startup unavailable"); }
        }

        private void ApplyStandby()
        {
            var ram = PhysicalMemory.Read();
            if (!recording && !completing)
            {
                if (whisper.Available || !warm.Checked || ram.Available < 1.0) ReleaseEngine();
                else if (startup.Checked && ram.Available >= 1.5 && !engineUnavailable) GetEngine();
            }
            UpdateMemory();
        }

        private void UpdateMemory()
        {
            var ram = PhysicalMemory.Read();
            if (ram.Total == 0) { memory.Text = "Windows memory reading unavailable"; return; }
            double appBytes = SpeechRestructMemory.WorkingSetBytes();
            double appShare = appBytes / (ram.Total * PhysicalMemory.BytesPerGiB);
            double systemShare = Math.Max(appShare, 1 - ram.Available / ram.Total);
            memory.Text = string.Format("System RAM   {0:0.0} GB available of {1:0.0} GB", ram.Available, ram.Total);
            appMemory.Text = string.Format("SpeechRestruct   {0:0} MB  ·  {1:0.0%} of total RAM", appBytes / 1048576.0, appShare);
            ramFill.Width = MeterWidth(ramTrack.Width, systemShare);
            ramFill.Height = ramTrack.Height;
            ramFill.BackColor = Accent;
            appRamFill.Size = new Size(Math.Min(ramFill.Width, MeterWidth(ramTrack.Width, appShare)), ramTrack.Height);
            appRamFill.BackColor = MemoryColor(appShare);
            appMemory.ForeColor = appRamFill.BackColor;
            UpdateModelMemory(ram.Total);
        }

        private static int MeterWidth(int width, double share)
        {
            return share <= 0 || width <= 0 ? 0 : Math.Min(width, Math.Max(1, (int)(width * Math.Min(1, share))));
        }

        private static Color MemoryColor(double share)
        {
            if (share > .50) return Color.FromArgb(247, 113, 121);
            return share >= .25 ? Color.FromArgb(255, 177, 94) : Color.FromArgb(105, 218, 156);
        }

        private static double ModelMemoryShare(long weights, double totalGiB)
        {
            return weights > 0 && totalGiB > 0 ? (weights / PhysicalMemory.BytesPerGiB * 1.15 + .5) / totalGiB : 0;
        }

        private static bool OfferSmallerModel(double share, bool recommended) { return share > .75 && !recommended; }

        private void UpdateModelMemory(double totalGiB)
        {
            if (estimatedProfile != formatterProfile)
            {
                estimatedProfile = formatterProfile;
                modelBytes = 0;
                modelSizeQuery = null;
                nextModelSizeQuery = DateTime.MinValue;
            }
            if (modelSizeQuery != null && modelSizeQuery.IsCompleted)
            {
                modelBytes = modelSizeQuery.GetAwaiter().GetResult();
                modelSizeQuery = null;
            }
            if (settings.Visible && modelSizeQuery == null && DateTime.UtcNow >= nextModelSizeQuery)
            {
                nextModelSizeQuery = DateTime.UtcNow.AddSeconds(15);
                var profile = estimatedProfile;
                if (profile.BundledRuntime) modelBytes = profile.LocalWeightBytes();
                else if (profile.Provider == 1) modelSizeQuery = Task.Run(() => LocalFormatter.OllamaWeightBytes(profile));
            }
            double share = ModelMemoryShare(modelBytes, totalGiB);
            bool recommend = OfferSmallerModel(share, estimatedProfile.Provider == 0);
            modelMemory.ForeColor = recommend ? MemoryColor(1) : Muted;
            modelMemory.Text = recommend
                ? string.Format("Estimated model RAM: {0:0%} of total. Switch to the recommended Qwen model in Local AI.", share)
                : share > 0 ? string.Format("Estimated model RAM: {0:0%} of total", share)
                : estimatedProfile.BundledRuntime ? "" : "Model RAM estimate unavailable from the local server.";
        }
        private SpeechRecognitionEngine GetEngine()
        {
            if (engine != null) return engine;
            SpeechRecognitionEngine candidate = null;
            try
            {
                candidate = new SpeechRecognitionEngine();
                candidate.LoadGrammar(new DictationGrammar());
                candidate.SpeechRecognized += Recognized;
                candidate.RecognizeCompleted += Completed;
                candidate.AudioLevelUpdated += LevelChanged;
                engine = candidate;
                engineUnavailable = false;
                return engine;
            }
            catch (Exception error)
            {
                if (candidate != null) candidate.Dispose();
                if (!(error is InvalidOperationException) && !(error is ArgumentException) &&
                    !(error is UnauthorizedAccessException) && !(error is COMException)) throw;
                engineUnavailable = true;
                SetStatus(error is UnauthorizedAccessException ?
                    "Windows denied access to local speech recognition." :
                    "Windows local speech is unavailable. Check your speech language pack.", "Speech unavailable");
                return null;
            }
        }

        private void ReleaseEngine()
        {
            if (engine == null) return;
            engine.SpeechRecognized -= Recognized;
            engine.RecognizeCompleted -= Completed;
            engine.AudioLevelUpdated -= LevelChanged;
            engine.Dispose();
            engine = null;
        }

        private void HandleCommand(string command, FocusTarget focus)
        {
            if (inputDialogOpen) return;
            DateTime now = DateTime.UtcNow;
            switch (command)
            {
                case "down":
                    if (handsFree) { StopRecording(false); return; }
                    if (completing)
                    {
                        if ((now - lastTap).TotalMilliseconds < 500)
                        {
                            pendingHandsFree = true;
                            pendingHandsFreeTarget = focus;
                            lastTap = DateTime.MinValue;
                        }
                        return;
                    }
                    if (recording) return;
                    handsFree = (now - lastTap).TotalMilliseconds < 500;
                    lastTap = DateTime.MinValue;
                    holdStarted = now;
                    StartRecording(focus);
                    break;
                case "up":
                    if (!recording || handsFree) return;
                    bool tap = (now - holdStarted).TotalMilliseconds < 135 && Volatile.Read(ref peakLevel) < 9;
                    if (tap) lastTap = now;
                    StopRecording(tap);
                    break;
                case "cancel":
                    pendingHandsFree = false;
                    lastTap = DateTime.MinValue;
                    StopRecording(true);
                    break;
                case "paste":
                    if (history.Latest.Length > 0 && focus != null && focus.CaptureField()) QueueInsert(focus, history.Latest);
                    else SetStatus("Focus an editable field before pasting.", "Ready");
                    break;
            }
        }

        private void StartRecording(FocusTarget focus)
        {
            if (chatWindow != null && chatWindow.Busy) { SetStatus("Finish your AI chat first.", "Chat active"); return; }
            sessionDictionary = dictionary.Snapshot();
            if (whisper.Available)
            {
                try
                {
                    var input = InputDevice.Find(microphoneKey);
                    if (input == null)
                        throw new InvalidOperationException("Selected microphone is disconnected. Choose an input in Microphone.");
                    microphone = new Microphone(input.Index);
                    recordingEditor = null;
                    sessionMode = selectedMode;
                    peakLevel = 0;
                    Volatile.Write(ref microphoneLevel, 0);
                    destination = focus != null && focus.CaptureField() ? focus : null;
                    cancelled = false;
                    recording = true;
                    keyboard.CanCancel = true;
                    SetStatus(handsFree ? "Listening hands-free…" : "Listening…", "●  Listening");
                }
                catch (InvalidOperationException e)
                {
                    if (microphone != null) microphone.Dispose();
                    microphone = null;
                    if (recordingEditor != null) recordingEditor.Dispose();
                    recordingEditor = null;
                    handsFree = false;
                    SetStatus(e.Message, "Microphone unavailable");
                }
                return;
            }
            var recognizer = GetEngine();
            if (recognizer == null) { handsFree = false; return; }
            sessionMode = selectedMode;
            phrases.Clear();
            cancelled = false;
            Volatile.Write(ref microphoneLevel, 0);
            Volatile.Write(ref peakLevel, 0);
            try
            {
                recognizer.SetInputToDefaultAudioDevice();
                recognizer.RecognizeAsync(RecognizeMode.Multiple);
                recording = true;
                keyboard.CanCancel = true;
                SetStatus(handsFree ? "Listening hands-free…" : "Listening…", "●  Listening");
                UpdateMemory();
                destination = focus != null && focus.CaptureField() ? focus : null;
            }
            catch (Exception e)
            {
                if (!(e is InvalidOperationException) && !(e is COMException) && !(e is UnauthorizedAccessException)) throw;
                ReleaseEngine();
                handsFree = false;
                SetStatus("Could not open the default microphone.", "Microphone unavailable");
            }
        }

        private void StopRecording(bool discard, bool captureInterrupted = false)
        {
            if (completing)
            {
                if (discard)
                {
                    cancelled = true;
                    if (inference != null) inference.Cancel();
                }
                return;
            }
            if (!recording) return;
            cancelled = discard;
            completing = true;
            recording = false;
            handsFree = false;
            SetStatus(discard ? "Dictation cancelled." : "Finishing dictation…", discard ? "Ready" : "Finishing…");
            if (asking && !discard && askWindow != null) askWindow.SetWaiting("Transcribing your question…");
            if (microphone != null)
            {
                byte[] pcm = null;
                try
                {
                    if (!discard)
                    {
                        pcm = captureInterrupted ? microphone.BufferedAudio() : microphone.Finish();
                        if (Math.Max(peakLevel, microphone.Level) < 2) pcm = new byte[0];
                    }
                }
                catch (InvalidOperationException)
                {
                    captureInterrupted = true;
                    pcm = microphone.BufferedAudio();
                }
                finally { microphone.Dispose(); microphone = null; }
                var editor = recordingEditor;
                recordingEditor = null;
                if (discard)
                {
                    if (editor != null) editor.Dispose();
                    FinishPipeline("", null, true);
                    return;
                }
                BeginPipeline(pcm, null, editor, captureInterrupted);
                return;
            }
            if (discard) engine.RecognizeAsyncCancel();
            else engine.RecognizeAsyncStop();
        }

        private void Recognized(object sender, SpeechRecognizedEventArgs e)
        {
            if (quitting) return;
            string text = e.Result.Text;
            floating.BeginInvoke(new Action(delegate { if (sender == engine && !cancelled) phrases.Add(text); }));
        }

        private void LevelChanged(object sender, AudioLevelUpdatedEventArgs e)
        {
            Volatile.Write(ref microphoneLevel, e.AudioLevel);
            if (e.AudioLevel > Volatile.Read(ref peakLevel)) Volatile.Write(ref peakLevel, e.AudioLevel);
        }

        private void Completed(object sender, RecognizeCompletedEventArgs e)
        {
            if (quitting) return;
            floating.BeginInvoke(new Action(delegate
            {
                if (sender != engine) return;
                recording = handsFree = false;
                engine.SetInputToNull();
                if (!warm.Checked) ReleaseEngine();
                string raw = string.Join(" ", phrases);
                phrases.Clear();
                if (cancelled) FinishPipeline("", null, true);
                else if (e.Error != null) FinishPipeline("", "Speech recognition stopped. Check your microphone.", false);
                else BeginPipeline(null, raw);
            }));
        }

        private void BeginPipeline(byte[] pcm, string rawText, LocalFormatter.ModelSession editor = null,
            bool captureInterrupted = false)
        {
            completing = true;
            var cancellation = new CancellationTokenSource();
            inference = cancellation;
            int mode = sessionMode;
            var vocabulary = sessionDictionary;
            var localModel = formatterProfile;
            bool ask = asking;
            bool destinationLost = !ask && (destination == null || !destination.CanInsert());
            SetStatus(pcm == null ? "Formatting transcript…" : "Transcribing locally…", "Processing…");
            inferenceTask = Task.Run(delegate
            {
                string raw = rawText ?? "", result = "";
                string notice = captureInterrupted ? "Microphone stopped. Any captured speech is in History." : null;
                string toInsert = "";
                try
                {
                    if (pcm != null && pcm.Length > 0)
                        raw = whisper.TranscribeWithRetry(pcm, cancellation.Token, ask ? null : vocabulary.Prompt, null);
                    if (ask)
                    {
                        if (captureInterrupted) notice = "The microphone stopped. Please try asking again.";
                        else if (string.IsNullOrWhiteSpace(raw)) notice = "No question heard. Close this window and try again.";
                        else
                        {
                            if (!quitting) floating.BeginInvoke(new Action(delegate
                            {
                                if (askWindow != null) askWindow.SetWaiting("Waiting for the local model…");
                                SetStatus("Waiting for the local model…", "Processing…");
                            }));
                            result = LocalFormatter.Ask(raw.Trim(), localModel, cancellation.Token, editor);
                        }
                    }
                    else
                    {
                        raw = vocabulary.Apply(raw);
                        if (!string.IsNullOrWhiteSpace(raw))
                        {
                            if (!quitting) floating.BeginInvoke(new Action(delegate { SetStatus("Restructuring with the local model…", "Processing…"); }));
                            result = LocalFormatter.FormatLong(raw, mode, cancellation.Token, localModel, session: editor);
                            if (!captureInterrupted && !destinationLost) toInsert = result;
                        }
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception error)
                {
                    notice = raw.Length > 0 ? (error is InvalidOperationException ? error.Message :
                        "Could not reach the local formatter.") :
                        error is InvalidOperationException ? error.Message : "Local transcription failed.";
                }
                finally
                {
                    if (editor != null) editor.Dispose();
                }
                if (!ask && captureInterrupted && string.IsNullOrWhiteSpace(result))
                    notice = "Microphone stopped before speech could be recovered.";
                if (!quitting) floating.BeginInvoke(new Action(delegate
                {
                    bool discard = cancellation.IsCancellationRequested;
                    cancellation.Dispose();
                    inference = null;
                    inferenceTask = null;
                    FinishPipeline(result, notice, discard, toInsert);
                }));
            });
        }

        private void FinishPipeline(string text, string notice, bool discard, string toInsert = "")
        {
            recording = completing = handsFree = false;
            keyboard.CanCancel = false;
            if (asking)
            {
                asking = false;
                if (askWindow != null)
                {
                    if (discard) askWindow.Close();
                    else askWindow.Complete(text, notice);
                }
                SetStatus("Ready", "Ready");
                UpdateMemory();
                return;
            }
            if (discard) SetStatus("Ready", "Ready");
            else if (string.IsNullOrWhiteSpace(text)) SetStatus(notice ?? "No speech recognized.", "Ready");
            else
            {
                try { history.Add(text); }
                catch (Exception error)
                {
                    if (!IsHistoryError(error)) throw;
                    SetStatus("Edited text is ready. Windows could not save this history entry.", "History unavailable");
                }
                RefreshHistory();
                keyboard.CanPaste = true;
                if (toInsert.Length > 0) QueueInsert(destination, toInsert);
                else if (notice != null) SetStatus(notice, "Transcript ready");
                else SetStatus("Saved to history. Open the entry to copy it.", "Transcript ready");
            }
            UpdateMemory();
            if (pendingHandsFree)
            {
                pendingHandsFree = false;
                handsFree = true;
                StartRecording(pendingHandsFreeTarget);
                pendingHandsFreeTarget = null;
            }
        }

        private void QueueInsert(FocusTarget target, string text)
        {
            if (target == null) { SetStatus("Saved to history. Open the entry to copy it.", "Transcript ready"); return; }
            pasteTarget = target;
            pasteText = text;
            pasteDeadline = DateTime.UtcNow.AddSeconds(2);
            pasteDelay.Start();
        }

        private void TryInsert()
        {
            if (WindowsInput.ModifiersDown && DateTime.UtcNow < pasteDeadline) return;
            pasteDelay.Stop();
            if (WindowsInput.ModifiersDown || !pasteTarget.CanInsert())
            { SetStatus("Could not verify the text field. Transcript ready to copy.", "Transcript ready"); return; }
            if (PasteEdited(pasteTarget, pasteText)) SetStatus("Text sent to the active app.", "Ready");
            else SetStatus("Insert unavailable. Transcript ready to copy.", "Transcript ready");
        }

        private bool PasteEdited(FocusTarget target, string text)
        {
            if (!target.CanInsert() || WindowsInput.ModifiersDown) return false;
            RestoreClipboard();
            try
            {
                savedClipboard = Clipboard.GetDataObject();
                SetDictationClipboard(text);
                clipboardSequence = GetClipboardSequenceNumber();
                restoringClipboard = true;
                clipboardDelay.Start();
                return target.CanInsert() && !WindowsInput.ModifiersDown && WindowsInput.Paste();
            }
            catch (ExternalException) { return false; }
        }

        internal static void SetDictationClipboard(string text)
        {
            var payload = new DataObject(DataFormats.UnicodeText, text);
            // Zero asks Windows to exclude this temporary payload from history and sync.
            using (var history = new MemoryStream(new byte[4]))
            using (var cloud = new MemoryStream(new byte[4]))
            {
                payload.SetData("CanIncludeInClipboardHistory", false, history);
                payload.SetData("CanUploadToCloudClipboard", false, cloud);
                Clipboard.SetDataObject(payload, true);
            }
        }

        private void RestoreClipboard()
        {
            clipboardDelay.Stop();
            if (!restoringClipboard) return;
            restoringClipboard = false;
            if (GetClipboardSequenceNumber() == clipboardSequence)
            {
                try
                {
                    if (savedClipboard == null) Clipboard.Clear();
                    else Clipboard.SetDataObject(savedClipboard, true);
                }
                catch (ExternalException) { SetStatus("Windows could not restore the clipboard.", "Clipboard busy"); }
            }
            savedClipboard = null;
        }

        private void SetStatus(string full, string brief)
        {
            status.Text = full;
            generationProgress.Visible = brief == "Processing…";
            floating.Hint.SetToolTip(floating.Indicator, brief == "Ready" ? "SpeechRestruct  ·  Hold Ctrl + Win" : full);
            floating.Indicator.SetStatus(brief);
        }

        protected override void ExitThreadCore()
        {
            if (quitting) return;
            quitting = true;
            refresh.Stop();
            pasteDelay.Stop();
            animation.Stop();
            fullscreen.Stop();
            RestoreClipboard();
            if (keyboard != null) keyboard.Dispose();
            if (microphone != null) microphone.Dispose();
            if (recordingEditor != null) recordingEditor.Dispose();
            if (inference != null)
            {
                var active = inference;
                active.Cancel();
                var task = inferenceTask;
                if (task == null) active.Dispose();
                else
                {
                    try { task.Wait(2000); }
                    catch (AggregateException) { }
                    finally
                    {
                        if (task.IsCompleted) active.Dispose();
                        else task.ContinueWith(completed => active.Dispose(), TaskScheduler.Default);
                    }
                }
            }
            if ((recording || completing) && engine != null) engine.RecognizeAsyncCancel();
            ReleaseEngine();
            if (askWindow != null) askWindow.Close();
            if (chatWindow != null) chatWindow.Close();
            bubbleMenu.Close();
            arrowWindow.Close();
            settings.Close();
            floating.Close();
            refresh.Dispose();
            pasteDelay.Dispose();
            fullscreen.Dispose();
            clipboardDelay.Dispose();
            animation.Dispose();
            base.ExitThreadCore();
        }

        [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        private sealed class BubbleMenuSurface : Control
        {
            private sealed class MenuItem
            {
                public string Label;
                public Action Select;
            }

            private readonly List<MenuItem> items = new List<MenuItem>();
            private int hovered = -1, pressed = -1;

            public BubbleMenuSurface()
            {
                Font = new Font("Segoe UI", 10);
                AccessibleName = "SpeechRestruct quick options";
                AccessibleRole = AccessibleRole.MenuPopup;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            }

            public string AskText
            {
                get { return items[0].Label; }
                set { items[0].Label = value; Invalidate(); }
            }

            public void AddItem(string label, Action select) { items.Add(new MenuItem { Label = label, Select = select }); }

            private Rectangle RowBounds(int index) { return new Rectangle(8, 8 + 36 * index, ClientSize.Width - 16, 32); }

            protected override AccessibleObject CreateAccessibilityInstance() { return new MenuAccessibility(this); }

            private sealed class MenuAccessibility : ControlAccessibleObject
            {
                private readonly BubbleMenuSurface menu;

                public MenuAccessibility(BubbleMenuSurface menu) : base(menu) { this.menu = menu; }

                public override int GetChildCount() { return menu.items.Count; }

                public override AccessibleObject GetChild(int index)
                {
                    return index >= 0 && index < menu.items.Count ? new ItemAccessibility(menu, index) : null;
                }
            }

            private sealed class ItemAccessibility : AccessibleObject
            {
                private readonly BubbleMenuSurface menu;
                private readonly int index;

                public ItemAccessibility(BubbleMenuSurface menu, int index) { this.menu = menu; this.index = index; }
                public override string Name { get { return menu.items[index].Label; } }
                public override AccessibleRole Role { get { return AccessibleRole.MenuItem; } }
                public override AccessibleObject Parent { get { return menu.AccessibilityObject; } }
                public override Rectangle Bounds { get { return menu.RectangleToScreen(menu.RowBounds(index)); } }
                public override string DefaultAction { get { return "Open"; } }
                public override void DoDefaultAction() { menu.items[index].Select(); }
            }

            private int RowAt(Point point)
            {
                for (int i = 0; i < items.Count; i++)
                    if (RowBounds(i).Contains(point)) return i;
                return -1;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(BackColor);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                if (ClientSize.Width <= 16) return;
                for (int i = 0; i < items.Count; i++)
                {
                    var row = RowBounds(i);
                    var tone = i == hovered && i == pressed ? Color.FromArgb(64, 85, 114) :
                        i == hovered ? Color.FromArgb(48, 63, 85) :
                        i == 0 ? Color.FromArgb(55, 78, 109) : Surface;
                    using (var shape = RoundedPath(row, 9))
                    using (var brush = new SolidBrush(tone)) e.Graphics.FillPath(brush, shape);
                    row.Inflate(-10, 0);
                    TextRenderer.DrawText(e.Graphics, items[i].Label, Font, row, ForeColor,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }

            public bool CornersBlendWithBackground()
            {
                using (var image = new Bitmap(Width, Height))
                {
                    DrawToBitmap(image, ClientRectangle);
                    for (int i = 0; i < items.Count; i++)
                    {
                        var row = RowBounds(i);
                        if (image.GetPixel(row.Left, row.Top).ToArgb() != BackColor.ToArgb() ||
                            image.GetPixel(row.Right - 1, row.Top).ToArgb() != BackColor.ToArgb() ||
                            image.GetPixel(row.Left, row.Bottom - 1).ToArgb() != BackColor.ToArgb() ||
                            image.GetPixel(row.Right - 1, row.Bottom - 1).ToArgb() != BackColor.ToArgb() ||
                            image.GetPixel(row.Right - 9, row.Top + row.Height / 2).ToArgb() == BackColor.ToArgb())
                            return false;
                    }
                }
                return true;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int row = RowAt(e.Location);
                if (hovered == row) return;
                hovered = row;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                hovered = -1;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                pressed = hovered = RowAt(e.Location);
                Capture = pressed >= 0;
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left) return;
                int row = RowAt(e.Location);
                bool selected = row >= 0 && row == pressed;
                pressed = -1;
                Capture = false;
                Invalidate();
                if (selected) items[row].Select();
            }
        }

        private sealed class OverlayButton : Button
        {
            private readonly bool chevron;
            private bool hovered, pressed;

            public OverlayButton(bool chevron)
            {
                this.chevron = chevron;
                Cursor = Cursors.Hand;
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                UseVisualStyleBackColor = false;
                SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.AllPaintingInWmPaint, true);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(Parent == null ? BackColor : Parent.BackColor);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (ClientSize.Width <= 1 || ClientSize.Height <= 1) return;
                e.Graphics.Clear(Parent == null ? BackColor : Parent.BackColor);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var tone = !Enabled ? BackColor : pressed ? Color.FromArgb(64, 85, 114) :
                    hovered || Focused ? Color.FromArgb(48, 63, 85) : BackColor;
                using (var brush = new SolidBrush(tone))
                {
                    if (chevron) e.Graphics.FillEllipse(brush, ClientRectangle);
                    else using (var shape = RoundedPath(ClientRectangle, 9)) e.Graphics.FillPath(brush, shape);
                }
                if (!chevron)
                {
                    TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    return;
                }
                float x = ClientSize.Width / 2f, y = ClientSize.Height / 2f;
                using (var pen = new Pen(ForeColor, 1.8f))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    e.Graphics.DrawLines(pen, new[] { new PointF(x - 4, y + 2), new PointF(x, y - 2),
                        new PointF(x + 4, y + 2) });
                }
            }

            public bool CornersBlendWithParent()
            {
                using (var image = new Bitmap(Width, Height))
                {
                    DrawToBitmap(image, ClientRectangle);
                    int backdrop = Parent.BackColor.ToArgb();
                    return image.GetPixel(0, 0).ToArgb() == backdrop &&
                        image.GetPixel(Width - 1, 0).ToArgb() == backdrop &&
                        image.GetPixel(0, Height - 1).ToArgb() == backdrop &&
                        image.GetPixel(Width - 1, Height - 1).ToArgb() == backdrop &&
                        image.GetPixel(12, Height / 2).ToArgb() != backdrop;
                }
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = pressed = false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
            protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); Invalidate(); }
        }

        private sealed class AskAnswerWindow : Form
        {
            private readonly RichTextBox response = new RichTextBox();
            private readonly OverlayButton submit = new OverlayButton(false);
            public event Action Submit;

            public AskAnswerWindow(string title)
            {
                Text = title;
                Font = new Font("Segoe UI", 11);
                StartPosition = FormStartPosition.Manual;
                FormBorderStyle = FormBorderStyle.FixedToolWindow;
                ShowInTaskbar = false;
                TopMost = true;
                BackColor = Background;
                ForeColor = Foreground;
                ClientSize = new Size(466, 270);
                HandleCreated += delegate
                {
                    int dark = 1;
                    DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
                    int rounded = 2;
                    DwmSetWindowAttribute(Handle, 33, ref rounded, sizeof(int));
                };
                response.Bounds = new Rectangle(16, 16, 434, 196);
                response.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                response.BorderStyle = BorderStyle.None;
                response.BackColor = Background;
                response.ForeColor = Foreground;
                response.ReadOnly = true;
                response.DetectUrls = false;
                response.AccessibleName = "Local AI answer";
                response.Text = "Listening. Speak your question, then select Stop and ask.";
                DarkScrollbars.Attach(response);
                Controls.Add(response);
                submit.Text = "Stop and ask";
                submit.Bounds = new Rectangle(306, 223, 144, 32);
                submit.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                submit.BackColor = Surface;
                submit.ForeColor = Foreground;
                submit.Click += delegate { if (Submit != null) Submit(); };
                Controls.Add(submit);
                AcceptButton = submit;
            }

            public void ShowNear(Rectangle bubble)
            {
                var work = Screen.FromRectangle(bubble).WorkingArea;
                Width = Math.Min(Width, work.Width);
                Height = Math.Min(Height, work.Height);
                int above = bubble.Top - Height - 12;
                int top = above >= work.Top ? above : bubble.Bottom + 12;
                Location = FloatingControl.Clamp(new Point(bubble.Left + (bubble.Width - Width) / 2, top), Size, work);
                Show();
            }

            public void SetWaiting(string text)
            {
                submit.Enabled = false;
                response.Text = text;
            }

            public void Complete(string text, string notice)
            {
                submit.Hide();
                response.Height = ClientSize.Height - response.Top - 16;
                response.Text = text.Length > 0 ? text : notice ?? "No answer received.";
                response.Select(0, 0);
            }

            protected override bool ProcessDialogKey(Keys keyData)
            {
                if (keyData != Keys.Escape) return base.ProcessDialogKey(keyData);
                Close();
                return true;
            }
        }
    }

    internal sealed class PrivacyMark : Control
    {
        public PrivacyMark()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Color.FromArgb(30, 47, 42);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.FromArgb(161, 221, 195), 1.65f))
            using (var shield = new GraphicsPath())
            {
                shield.AddLines(new[] { new PointF(12, 2.5f), new PointF(20, 6), new PointF(20, 11) });
                shield.AddBezier(20, 11, 20, 16, 16, 19.5f, 12, 21);
                shield.AddBezier(12, 21, 8, 19.5f, 4, 16, 4, 11);
                shield.AddLine(4, 11, 4, 6);
                shield.CloseFigure();
                e.Graphics.DrawPath(pen, shield);
                pen.StartCap = pen.EndCap = LineCap.Round;
                e.Graphics.DrawLines(pen, new[] { new PointF(8.5f, 11.5f), new PointF(11, 14), new PointF(16, 9) });
            }
        }
    }

    internal sealed class FloatingControl : Form
    {
        public readonly AudioIndicator Indicator;
        public readonly ToolTip Hint = new ToolTip();
        public FloatingControl(bool withIndicator = true)
        {
            if (withIndicator) Indicator = new AudioIndicator();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var parameters = base.CreateParams; parameters.ExStyle |= 0x08000080; return parameters; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int noRound = 1, noBorder = unchecked((int)0xfffffffe);
            DwmSetWindowAttribute(Handle, 33, ref noRound, sizeof(int));
            DwmSetWindowAttribute(Handle, 34, ref noBorder, sizeof(int));
        }

        internal void UpdateFullscreenVisibility()
        {
            UpdateFullscreenVisibility(GetForegroundWindow());
        }

        internal void UpdateFullscreenVisibility(IntPtr window)
        {
            var screen = Screen.FromRectangle(Bounds);
            SetOverlayVisible(!CoversScreen(window, screen.Bounds));
        }

        internal void InitializeHidden()
        {
            Opacity = 0;
            Show();
            SetOverlayVisible(false);
            Opacity = .98;
        }

        internal bool NativeVisible { get { return IsHandleCreated && IsWindowVisible(Handle); } }

        internal void SetOverlayVisible(bool show)
        {
            if (show == NativeVisible) return;
            const uint noMoveOrActivation = 0x0001 | 0x0002 | 0x0010;
            if (show)
            {
                // Restore the native window without taking focus from the current app.
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, noMoveOrActivation | 0x0040);
                return;
            }
            if (Indicator != null) Hint.Hide(Indicator);
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, noMoveOrActivation | 0x0004 | 0x0080);
        }

        internal bool IsIndicatorVisible { get { return IsWindowVisible(Indicator.Handle); } }

        private static bool CoversScreen(IntPtr window, Rectangle screen)
        {
            if (window == IntPtr.Zero || window == GetShellWindow() || !IsWindowVisible(window) || IsIconic(window))
                return false;
            // A normal maximized window should still show the indicator, even with an auto-hidden taskbar.
            const int captionAndSizingFrame = 0x00C40000;
            if (IsZoomed(window) && (GetWindowLong(window, -16) & captionAndSizingFrame) == captionAndSizingFrame)
                return false;
            TrayRect bounds;
            if (DwmGetWindowAttribute(window, 9, out bounds, Marshal.SizeOf(typeof(TrayRect))) != 0 &&
                !GetWindowRect(window, out bounds)) return false;
            return bounds.Left <= screen.Left && bounds.Top <= screen.Top &&
                bounds.Right >= screen.Right && bounds.Bottom >= screen.Bottom;
        }

        internal static Point DefaultLocation(Size size)
        {
            var primary = Screen.PrimaryScreen;
            var monitor = primary.Bounds;
            var area = primary.WorkingArea;
            var tray = FindWindow("Shell_TrayWnd", null);
            TrayRect taskbar;
            int bottom = area.Bottom;
            if (tray != IntPtr.Zero && GetWindowRect(tray, out taskbar) &&
                Math.Min(taskbar.Right, monitor.Right) - Math.Max(taskbar.Left, monitor.Left) >= monitor.Width / 2 &&
                taskbar.Top > monitor.Top + monitor.Height * 3 / 4 && taskbar.Top < monitor.Bottom)
                bottom = Math.Min(bottom, taskbar.Top);
            return Clamp(new Point(monitor.Left + (monitor.Width - size.Width) / 2, bottom - size.Height - 5), size, area);
        }

        internal static Point Clamp(Point point, Size size, Rectangle area)
        {
            return new Point(Math.Max(area.Left, Math.Min(area.Right - size.Width, point.X)),
                Math.Max(area.Top, Math.Min(area.Bottom - size.Height, point.Y)));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TrayRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string text);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out TrayRect rect);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr order, int x, int y,
            int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out TrayRect value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static GraphicsPath Pill(RectangleF bounds)
        {
            float diameter = bounds.Height;
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 90, 180);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 180);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Hint.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class AudioIndicator : Button
    {
        private readonly float[] bars = new float[7];
        private bool active, hovered;
        private string status = "Ready";
        private int frame;
        public bool SuppressClick { get; set; }

        public AudioIndicator()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.FromArgb(30, 30, 33);
            UseVisualStyleBackColor = false;
            TabStop = false;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        public void SetStatus(string value) { status = value; Invalidate(); }

        public void Sample(bool listening, int level)
        {
            if (!active && !listening && status != "Processing…") return;
            active = listening;
            for (int i = 0; i < bars.Length; i++)
            {
                float envelope = (float)(0.56 + 0.44 * Math.Sin(frame * 0.63 + i * 1.07));
                float gain = (float)Math.Sqrt(Math.Min(1, level / 48f));
                float target = 2.5f + (Height - 7f) * gain * envelope;
                float response = target > bars[i] ? 0.83f : 0.58f;
                bars[i] += (target - bars[i]) * response;
            }
            frame++;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void OnClick(EventArgs e) { if (!SuppressClick) base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var background = new SolidBrush(hovered ? Color.FromArgb(54, 55, 60) : Color.FromArgb(34, 35, 39)))
            using (var outline = FloatingControl.Pill(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1)))
            {
                graphics.FillPath(background, outline);
            }
            Color ink = active ? Color.FromArgb(175, 213, 255) : Color.FromArgb(224, 226, 232);
            if (status == "Transcript ready") ink = Color.FromArgb(242, 209, 151);
            using (var pen = new Pen(ink, 2.5f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (status == "Processing…")
                {
                    float left = Width / 2f - 22;
                    float y = Height / 2f;
                    using (var track = new Pen(Color.FromArgb(86, 89, 100), 2.5f))
                        graphics.DrawLine(track, left, y, left + 44, y);
                    float start = left + (float)(0.5 + 0.5 * Math.Sin(frame * 0.23)) * 31;
                    graphics.DrawLine(pen, start, y, start + 13, y);
                    return;
                }
                int count = active ? bars.Length : 3;
                for (int i = 0; i < count; i++)
                {
                    float x = Width / 2f + (i - (count - 1) / 2f) * 5.5f;
                    float height = active ? bars[i] : i == 1 ? 13 : 7;
                    graphics.DrawLine(pen, x, (Height - height) / 2f, x, (Height + height) / 2f);
                }
            }
        }
    }

    internal static class SpeechRestructMemory
    {
        private static readonly HashSet<int> workers = new HashSet<int>();

        public static IDisposable Track(Process process)
        {
            int id = process.Id;
            lock (workers) workers.Add(id);
            return new TrackedWorker(id);
        }

        public static long WorkingSetBytes()
        {
            long bytes;
            using (var app = Process.GetCurrentProcess()) bytes = app.WorkingSet64;
            int[] ids;
            lock (workers) ids = workers.ToArray();
            foreach (int id in ids)
            {
                try
                {
                    using (var worker = Process.GetProcessById(id)) bytes += worker.WorkingSet64;
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
            return bytes;
        }

        private sealed class TrackedWorker : IDisposable
        {
            private readonly int id;

            public TrackedWorker(int id) { this.id = id; }

            public void Dispose() { lock (workers) workers.Remove(id); }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PhysicalMemory
    {
        internal const double BytesPerGiB = 1073741824.0;
        private uint size, load;
        private ulong total, available, page, freePage, virtualTotal, virtualFree, virtualExtended;
        public double Total { get { return total / BytesPerGiB; } }
        public double Available { get { return available / BytesPerGiB; } }
        public static PhysicalMemory Read()
        {
            var memory = new PhysicalMemory { size = (uint)Marshal.SizeOf(typeof(PhysicalMemory)) };
            GlobalMemoryStatusEx(ref memory);
            return memory;
        }
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref PhysicalMemory memory);
    }
}
