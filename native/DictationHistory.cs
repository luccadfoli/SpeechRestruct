using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SpeechRestruct
{
    internal sealed class HistoryEntry
    {
        public string Text { get; set; }
        public DateTime CreatedUtc { get; set; }

        internal string Description()
        {
            int bullets = Regex.Matches(Text, @"^[ \t]*(?:[-•]|\d+[.)])[ \t]+", RegexOptions.Multiline).Count;
            if (bullets >= 2) return bullets + "-item list";
            if (Text.TrimEnd().EndsWith("?", StringComparison.Ordinal)) return "Question";
            if (Regex.IsMatch(Text.TrimStart(), @"^(?:hi|hello|dear|hey)\b", RegexOptions.IgnoreCase)) return "Message";
            return "Note";
        }

        internal string Preview()
        {
            var words = Regex.Matches(Text.TrimStart().TrimStart('-', '•'), @"\S+");
            if (words.Count == 0) return "";
            int last = Math.Min(7, words.Count - 1);
            var excerpt = new StringBuilder(words[0].Value);
            for (int i = 1; i <= last; i++) excerpt.Append(' ').Append(words[i].Value);
            if (last + 1 < words.Count) excerpt.Append('…');
            return excerpt.ToString();
        }

        public override string ToString() { return Description() + ", " + Preview(); }
    }

    internal sealed class DictationHistory
    {
        public const int Capacity = 100;
        private readonly string path;
        private readonly List<HistoryEntry> items;

        public DictationHistory(string path)
        {
            this.path = path;
            items = new List<HistoryEntry>();
        }

        public IList<HistoryEntry> Entries { get { return items.AsReadOnly(); } }
        public string Latest { get { return items.Count == 0 ? "" : items[0].Text; } }

        public void Load()
        {
            if (!File.Exists(path)) return;
            byte[] clear = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            try
            {
                var restored = new JavaScriptSerializer().Deserialize<List<HistoryEntry>>(Encoding.UTF8.GetString(clear));
                if (restored == null) throw new InvalidDataException("The dictation history is invalid.");
                items.Clear();
                foreach (var entry in restored)
                {
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.Text)) items.Add(entry);
                    if (items.Count == Capacity) break;
                }
                if (restored.Count > Capacity) Save();
            }
            finally { Array.Clear(clear, 0, clear.Length); }
        }

        public void Add(string editedText)
        {
            if (string.IsNullOrWhiteSpace(editedText)) return;
            items.Insert(0, new HistoryEntry { Text = editedText, CreatedUtc = DateTime.UtcNow });
            if (items.Count > Capacity) items.RemoveAt(Capacity);
            Save();
        }

        public void Clear()
        {
            var backup = items.ToArray();
            items.Clear();
            try { Save(); }
            catch { items.AddRange(backup); throw; }
        }

        public void Delete(HistoryEntry entry)
        {
            int index = items.IndexOf(entry);
            if (index < 0) return;
            items.RemoveAt(index);
            try { Save(); }
            catch { items.Insert(index, entry); throw; }
        }

        private void Save()
        {
            if (path == null) return;
            var directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            byte[] clear = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(items));
            try
            {
                File.WriteAllBytes(temporary, ProtectedData.Protect(clear, null, DataProtectionScope.CurrentUser));
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                Array.Clear(clear, 0, clear.Length);
                File.Delete(temporary);
            }
        }
    }
}
