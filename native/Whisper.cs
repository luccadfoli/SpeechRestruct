using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SpeechRestruct
{
    internal sealed class Whisper
    {
        private readonly string cli, model;

        public Whisper(string installDirectory)
        {
            var folder = Path.Combine(installDirectory, "Whisper");
            cli = Path.Combine(folder, "whisper-cli.exe");
            var small = Path.Combine(folder, "ggml-small.en-q5_1.bin");
            var fullSmall = Path.Combine(folder, "ggml-small.en.bin");
            model = File.Exists(small) ? small : File.Exists(fullSmall) ? fullSmall : Path.Combine(folder, "ggml-base.en.bin");
        }

        public bool Available { get { return File.Exists(cli) && File.Exists(model); } }

        internal string TranscribeWithRetry(byte[] pcm, CancellationToken cancellation, string vocabulary, DraftTranscription draft)
        {
            try { return draft == null ? Transcribe(pcm, cancellation, vocabulary) : draft.Finish(pcm, cancellation); }
            catch (Exception error)
            {
                if (!(error is IOException) && !(error is InvalidOperationException) &&
                    !(error is System.ComponentModel.Win32Exception)) throw;
                cancellation.ThrowIfCancellationRequested();
                return Transcribe(pcm, cancellation, vocabulary);
            }
        }

        public string Transcribe(byte[] pcm, CancellationToken cancellation, string vocabulary = null)
        {
            if (pcm.Length < 4800) return "";
            cancellation.ThrowIfCancellationRequested();
            // A dash basename sends formatted output to CON on Windows. Use normal
            // segment callbacks on redirected stdout, with all file formats disabled.
            var arguments = "-ng -l en -nt -np -of speech -m " + Quote(model) + " -f -";
            if (!string.IsNullOrEmpty(vocabulary)) arguments += " --prompt " + Quote(vocabulary);
            var info = new ProcessStartInfo(cli, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
                RedirectStandardInput = true, RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(cli)
            };
            using (var process = Process.Start(info))
            using (SpeechRestructMemory.Track(process))
            using (cancellation.Register(delegate
            {
                try { if (!process.HasExited) process.Kill(); }
                catch (InvalidOperationException) { }
            }))
            {
                var recognized = process.StandardOutput.ReadToEndAsync();
                process.ErrorDataReceived += delegate { };
                process.BeginErrorReadLine();
                try
                {
                    using (var writer = new BinaryWriter(process.StandardInput.BaseStream))
                    {
                        WriteWaveHeader(writer, pcm.Length);
                        writer.Write(pcm);
                    }
                    process.WaitForExit();
                }
                catch (IOException) { cancellation.ThrowIfCancellationRequested(); throw; }
                cancellation.ThrowIfCancellationRequested();
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("Whisper could not transcribe this recording.");
                return recognized.GetAwaiter().GetResult().Trim();
            }
        }

        internal static string Quote(string value)
        {
            // Windows command-line parsing treats slashes before quotes specially.
            return "\"" + Regex.Replace(value, "(\\\\*)(\"|$)", match =>
                match.Groups[1].Value + match.Groups[1].Value +
                (match.Groups[2].Value.Length == 0 ? "" : "\\\"")) + "\"";
        }

        private static void WriteWaveHeader(BinaryWriter writer, int bytes)
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + bytes);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(16000);
            writer.Write(32000);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(bytes);
        }
    }

    internal sealed class DraftTranscription : IDisposable
    {
        private const int StepBytes = 32000 * 10;
        private const int OverlapBytes = 32000 * 3;
        private readonly Whisper whisper;
        private readonly string vocabulary;
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        private Task<string> draft;
        private int covered;

        public DraftTranscription(Whisper whisper, string vocabulary = null)
        {
            this.whisper = whisper;
            this.vocabulary = vocabulary;
        }
        public bool Started { get { return draft != null; } }

        public string Latest
        {
            get { return draft != null && draft.Status == TaskStatus.RanToCompletion ? draft.Result : null; }
        }

        public void Advance(int available, Func<int, int, byte[]> readAudio)
        {
            if (available - covered < StepBytes || (draft != null && !draft.IsCompleted)) return;

            var prefix = Latest;
            if (draft != null && draft.IsFaulted) { var observed = draft.Exception; }
            // Recover from disagreement on the next window without interrupting microphone capture.
            var start = string.IsNullOrWhiteSpace(prefix) ? 0 : Math.Max(0, covered - OverlapBytes);
            var end = start == 0 && covered > 0 ? available : covered + StepBytes;
            var audio = readAudio(start, end - start);
            var token = stop.Token;
            covered = end;
            draft = Task.Run(delegate
            {
                var words = whisper.Transcribe(audio, token, vocabulary);
                return start == 0 ? words : Merge(prefix, words);
            }, token);
        }

        public string Finish(byte[] complete, CancellationToken cancellation)
        {
            using (cancellation.Register(stop.Cancel))
            {
                if (draft != null)
                {
                    try
                    {
                        var prefix = draft.GetAwaiter().GetResult();
                        cancellation.ThrowIfCancellationRequested();
                        if (!string.IsNullOrWhiteSpace(prefix))
                        {
                            var offset = Math.Max(0, covered - OverlapBytes);
                            var tail = new byte[complete.Length - offset];
                            Buffer.BlockCopy(complete, offset, tail, 0, tail.Length);
                            var final = Merge(prefix, whisper.Transcribe(tail, stop.Token, vocabulary));
                            if (final != null) return final;
                        }
                    }
                    catch (OperationCanceledException) { cancellation.ThrowIfCancellationRequested(); }
                    catch (InvalidOperationException) { cancellation.ThrowIfCancellationRequested(); }
                    catch (IOException) { cancellation.ThrowIfCancellationRequested(); }
                }
                return whisper.Transcribe(complete, cancellation, vocabulary);
            }
        }

        internal static string Merge(string left, string right)
        {
            var a = Regex.Matches(left, @"\S+").Cast<Match>().ToArray();
            var b = Regex.Matches(right, @"\S+").Cast<Match>().ToArray();
            string[] wordsA = a.Select(Word).ToArray(), wordsB = b.Select(Word).ToArray();
            for (int skip = 0; skip <= 1; skip++)
            {
                int overlap = 0;
                for (int count = Math.Min(18, Math.Min(a.Length, b.Length - skip)); count >= 3 + skip; count--)
                {
                    bool match = true;
                    for (int i = 0; i < count; i++)
                    {
                        var word = wordsA[a.Length - count + i];
                        if (word.Length == 0 || word != wordsB[i + skip]) { match = false; break; }
                    }
                    if (!match) continue;
                    // Repeated phrases can make two different cuts look plausible.
                    if (overlap != 0) return null;
                    overlap = count;
                }
                if (overlap > 0)
                    return (left.Substring(0, a[a.Length - overlap].Index) + right.Substring(b[skip].Index)).Trim();
                // Try ignoring one leading word from a window that started mid-word.
            }
            return null;
        }

        private static string Word(Match match)
        {
            return match.Value.ToLowerInvariant().Replace('’', '\'').Trim('"', '“', '”', '(', ')', '.', ',', ';', '!', '?');
        }

        public void Dispose()
        {
            stop.Cancel();
            if (draft == null || draft.IsCompleted)
            {
                if (draft != null && draft.IsFaulted) { var ignored = draft.Exception; }
                stop.Dispose();
            }
            else draft.ContinueWith(completed =>
            {
                if (completed.IsFaulted) { var ignored = completed.Exception; }
                stop.Dispose();
            }, TaskScheduler.Default);
        }
    }

    internal sealed class InputDevice
    {
        internal const uint WindowsDefault = uint.MaxValue;
        public uint Index { get; private set; }
        public string Key { get; private set; }
        public string Name { get; private set; }

        internal InputDevice(uint index, string key, string name)
        { Index = index; Key = key; Name = name; }
        public override string ToString() { return Name; }

        internal static List<InputDevice> List()
        {
            var devices = new List<InputDevice> { new InputDevice(WindowsDefault, "", "Windows default") };
            uint count = waveInGetNumDevs();
            for (uint index = 0; index < count; index++)
            {
                DeviceCapabilities caps;
                if (waveInGetDevCaps(new UIntPtr(index), out caps, (uint)Marshal.SizeOf(typeof(DeviceCapabilities))) != 0) continue;
                string key = DeviceInterface(index);
                if (key.Length == 0) key = "device:" + caps.Manufacturer + ":" + caps.Product + ":" + caps.Name;
                devices.Add(new InputDevice(index, key, caps.Name));
            }
            return devices.Where(device => devices.Count(other =>
                string.Equals(other.Key, device.Key, StringComparison.OrdinalIgnoreCase)) == 1).ToList();
        }

        internal static InputDevice Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return new InputDevice(WindowsDefault, "", "Windows default");
            return List().Find(device => string.Equals(key, device.Key, StringComparison.OrdinalIgnoreCase));
        }

        private static string DeviceInterface(uint index)
        {
            const uint queryInterface = 0x080c, querySize = 0x080d;
            var handle = new IntPtr((long)index);
            var size = Marshal.AllocHGlobal(sizeof(int));
            try
            {
                if (waveInMessage(handle, querySize, size, IntPtr.Zero) != 0) return "";
                int bytes = Marshal.ReadInt32(size);
                if (bytes < 2 || bytes > 65536) return "";
                var buffer = Marshal.AllocHGlobal(bytes);
                try
                {
                    return waveInMessage(handle, queryInterface, buffer, new IntPtr(bytes)) == 0 ?
                        Marshal.PtrToStringUni(buffer, bytes / 2).TrimEnd('\0') : "";
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            finally { Marshal.FreeHGlobal(size); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DeviceCapabilities
        {
            public ushort Manufacturer, Product;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public uint Formats;
            public ushort Channels, Reserved;
        }
        [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern uint waveInGetDevCaps(UIntPtr id, out DeviceCapabilities caps, uint size);
        [DllImport("winmm.dll")] private static extern uint waveInMessage(IntPtr device, uint message, IntPtr first, IntPtr second);
    }

    internal sealed class Microphone : IDisposable
    {
        private const int BufferBytes = 3200;
        public const int MaximumBytes = 32000 * 300;
        private readonly IntPtr[] headers = new IntPtr[6];
        private readonly IntPtr[] buffers = new IntPtr[6];
        private readonly bool[] prepared = new bool[6];
        private readonly byte[] scratch = new byte[BufferBytes];
        private readonly MemoryStream pcm = new MemoryStream();
        private readonly bool captureAudio;
        private static readonly int HeaderSize = Marshal.SizeOf(typeof(Header));
        private IntPtr handle;
        private int next;
        public int Level { get; private set; }
        public int Length { get { return (int)pcm.Length; } }
        public int AudioBytesRead { get; private set; }
        public bool AtLimit { get { return pcm.Length >= MaximumBytes; } }

        public byte[] ReadRange(int offset, int length)
        {
            var copy = new byte[length];
            Buffer.BlockCopy(pcm.GetBuffer(), offset, copy, 0, length);
            return copy;
        }

        public Microphone(uint device = InputDevice.WindowsDefault, bool captureAudio = true)
        {
            this.captureAudio = captureAudio;
            var format = new WaveFormat { Tag = 1, Channels = 1, Rate = 16000, BytesPerSecond = 32000, Align = 2, Bits = 16 };
            try
            {
                Check(waveInOpen(out handle, device, ref format, IntPtr.Zero, IntPtr.Zero, 0));
                for (int i = 0; i < headers.Length; i++)
                {
                    headers[i] = Marshal.AllocHGlobal(HeaderSize);
                    buffers[i] = Marshal.AllocHGlobal(BufferBytes);
                    Marshal.StructureToPtr(new Header { Data = buffers[i], BufferLength = BufferBytes }, headers[i], false);
                    Check(waveInPrepareHeader(handle, headers[i], HeaderSize));
                    prepared[i] = true;
                    Check(waveInAddBuffer(handle, headers[i], HeaderSize));
                }
                Check(waveInStart(handle));
            }
            catch { Dispose(); throw; }
        }

        public void Read(bool requeue)
        {
            for (int i = 0; i < headers.Length; i++)
            {
                var header = (Header)Marshal.PtrToStructure(headers[next], typeof(Header));
                if ((header.Flags & 1) == 0) break;
                int bytes = Math.Min(header.BytesRecorded, BufferBytes) & ~1;
                if (bytes > 0 && !AtLimit)
                {
                    Marshal.Copy(header.Data, scratch, 0, bytes);
                    AudioBytesRead += bytes;
                    if (captureAudio) pcm.Write(scratch, 0, Math.Min(bytes, MaximumBytes - (int)pcm.Length));
                    double square = 0;
                    for (int sample = 0; sample < bytes; sample += 2)
                    {
                        double value = (short)(scratch[sample] | scratch[sample + 1] << 8) / 32768.0;
                        square += value * value;
                    }
                    Level = (int)Math.Min(100, Math.Sqrt(square / (bytes / 2)) * 440);
                }
                if (requeue) Check(waveInAddBuffer(handle, headers[next], HeaderSize));
                next = (next + 1) % headers.Length;
            }
        }

        public byte[] Finish()
        {
            Check(waveInReset(handle));
            Read(false);
            return pcm.ToArray();
        }

        public byte[] BufferedAudio() { return pcm.ToArray(); }

        public void Dispose()
        {
            if (handle != IntPtr.Zero)
            {
                waveInReset(handle);
                for (int i = 0; i < headers.Length; i++)
                    if (prepared[i]) waveInUnprepareHeader(handle, headers[i], HeaderSize);
                waveInClose(handle);
                handle = IntPtr.Zero;
            }
            for (int i = 0; i < headers.Length; i++)
            {
                if (headers[i] != IntPtr.Zero) Marshal.FreeHGlobal(headers[i]);
                if (buffers[i] != IntPtr.Zero) Marshal.FreeHGlobal(buffers[i]);
                headers[i] = buffers[i] = IntPtr.Zero;
            }
            pcm.Dispose();
        }

        private static void Check(uint code)
        {
            if (code != 0) throw new InvalidOperationException("Windows microphone capture failed (" + code + ").");
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort Align, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public IntPtr Data;
            public int BufferLength, BytesRecorded;
            public IntPtr User;
            public uint Flags, Loops;
            public IntPtr Next, Reserved;
        }
        [DllImport("winmm.dll")] private static extern uint waveInOpen(out IntPtr handle, uint device, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] private static extern uint waveInPrepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern uint waveInUnprepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern uint waveInStart(IntPtr handle);
        [DllImport("winmm.dll")] private static extern uint waveInReset(IntPtr handle);
        [DllImport("winmm.dll")] private static extern uint waveInClose(IntPtr handle);
    }
}
