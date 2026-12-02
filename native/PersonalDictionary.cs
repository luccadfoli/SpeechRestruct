using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SpeechRestruct
{
    internal sealed class VocabularyEntry
    {
        public string Spelling { get; set; }
        public string HeardAs { get; set; }
        public override string ToString() { return string.IsNullOrEmpty(HeardAs) ? Spelling : HeardAs + "  →  " + Spelling; }
    }

    internal sealed class PersonalDictionary
    {
        private const int MaximumEntries = 100;
        private const int MaximumText = 80;
        private readonly string path;
        private VocabularyEntry[] entries = new VocabularyEntry[0];

        internal PersonalDictionary(string path) { this.path = path; }
        internal VocabularyEntry[] Entries { get { return entries.ToArray(); } }

        internal void Load()
        {
            if (!File.Exists(path)) return;
            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            try
            {
                var stored = new JavaScriptSerializer().Deserialize<VocabularyEntry[]>(Encoding.UTF8.GetString(plain));
                entries = Validate(stored);
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        internal void Save(IEnumerable<VocabularyEntry> proposed)
        {
            var next = Validate(proposed);
            if (path != null)
            {
                string directory = Path.GetDirectoryName(path);
                Directory.CreateDirectory(directory);
                string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                byte[] plain = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(next));
                try
                {
                    File.WriteAllBytes(temporary, ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser));
                    if (File.Exists(path)) File.Replace(temporary, path, null);
                    else File.Move(temporary, path);
                }
                finally
                {
                    Array.Clear(plain, 0, plain.Length);
                    File.Delete(temporary);
                }
            }
            entries = next;
        }

        internal DictionarySnapshot Snapshot() { return new DictionarySnapshot(entries); }

        private static VocabularyEntry[] Validate(IEnumerable<VocabularyEntry> values)
        {
            if (values == null) throw new ArgumentException("The dictionary could not be read.");
            var accepted = new List<VocabularyEntry>();
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in values)
            {
                if (value == null) throw new ArgumentException("A dictionary entry was empty.");
                var spelling = Normalize(value.Spelling);
                var heard = Normalize(value.HeardAs);
                if (spelling.Length == 0 || spelling.Length > MaximumText || heard.Length > MaximumText)
                    throw new ArgumentException("Use 1–80 characters for a spelling and at most 80 for a correction.");
                var key = heard.Length == 0 ? spelling : heard;
                if (!keys.Add(key)) throw new ArgumentException("That word or correction is already in the dictionary.");
                if (accepted.Count == MaximumEntries) throw new ArgumentException("The dictionary can hold 100 entries.");
                accepted.Add(new VocabularyEntry { Spelling = spelling, HeardAs = heard });
            }
            return accepted.ToArray();
        }

        private static string Normalize(string value)
        {
            return Regex.Replace(value ?? "", @"\s+", " ").Trim();
        }
    }

    internal sealed class DictionarySnapshot
    {
        private static readonly Regex Addresses = new Regex(@"\b(?:https?://|www\.)\S+|\S+@\S+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private readonly Dictionary<string, string> spellings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Regex matches;
        public readonly string Prompt;

        internal DictionarySnapshot(IEnumerable<VocabularyEntry> entries)
        {
            var preferred = new List<string>();
            int hintLength = 0;
            foreach (var item in entries)
            {
                var source = item.HeardAs.Length > 0 ? item.HeardAs : item.Spelling;
                spellings[source] = item.Spelling;
                if (hintLength + item.Spelling.Length + 2 <= 400)
                {
                    preferred.Add(item.Spelling);
                    hintLength += item.Spelling.Length + 2;
                }
            }
            Prompt = preferred.Count == 0 ? "" : "Vocabulary: " + string.Join(", ", preferred) + ".";
            if (spellings.Count > 0)
                matches = new Regex(@"(?<![\p{L}\p{M}\p{N}_])(?:" +
                    string.Join("|", spellings.Keys.OrderByDescending(value => value.Length).Select(Regex.Escape)) +
                    @")(?![\p{L}\p{M}\p{N}_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        internal string Apply(string text)
        {
            if (matches == null || string.IsNullOrEmpty(text)) return text;
            var protectedSpans = Addresses.Matches(text).Cast<Match>().ToArray();
            return matches.Replace(text, match =>
                protectedSpans.Any(span => span.Index < match.Index + match.Length && span.Index + span.Length > match.Index)
                ? match.Value : spellings[match.Value]);
        }
    }
}
