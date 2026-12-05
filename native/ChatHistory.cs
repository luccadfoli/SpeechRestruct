using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace SpeechRestruct
{
    internal sealed class ChatMessage
    {
        public string Role { get; set; }
        public string Content { get; set; }
    }
    internal sealed class Conversation
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public bool Pinned { get; set; }
        public DateTime UpdatedUtc { get; set; }
        public List<ChatMessage> Messages { get; set; }
        public override string ToString() { return (Pinned ? "★  " : "") + Title; }
    }
    internal sealed class ChatHistory
    {
        internal const int Capacity = 100;
        private readonly string path;
        private List<Conversation> items = new List<Conversation>();
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
        internal ChatHistory(string file) { path = file; }
        internal IEnumerable<Conversation> Entries { get { return items.OrderByDescending(c => c.Pinned).ThenByDescending(c => c.UpdatedUtc); } }
        internal Conversation Find(string id) { return items.FirstOrDefault(c => c.Id == id); }
        internal void Load()
        {
            if (path == null || !File.Exists(path)) return;
            byte[] clear = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            try
            {
                var restored = json.Deserialize<List<Conversation>>(Encoding.UTF8.GetString(clear));
                if (restored == null || restored.Count > Capacity || restored.Any(c => c == null || string.IsNullOrEmpty(c.Id) ||
                    c.Messages == null || c.Messages.Any(m => m == null || (m.Role != "user" && m.Role != "assistant") || m.Content == null)) ||
                    restored.Select(c => c.Id).Distinct().Count() != restored.Count)
                    throw new InvalidDataException("Chat history could not be read. The saved file has been left unchanged.");
                items = restored;
            }
            finally { Array.Clear(clear, 0, clear.Length); }
        }
        internal Conversation Create(string firstMessage)
        {
            if (string.IsNullOrWhiteSpace(firstMessage)) throw new ArgumentException("Enter a message first.");
            var conversation = new Conversation { Id = Guid.NewGuid().ToString("N"), Title = firstMessage.Replace('\r', ' ').Replace('\n', ' ').Trim(),
                UpdatedUtc = DateTime.UtcNow, Messages = new List<ChatMessage> { new ChatMessage { Role = "user", Content = firstMessage } } };
            if (conversation.Title.Length > 60) conversation.Title = conversation.Title.Substring(0, 60) + "…";
            Change(delegate
            {
                if (items.Count == Capacity)
                {
                    var oldest = items.Where(c => !c.Pinned).OrderBy(c => c.UpdatedUtc).FirstOrDefault();
                    if (oldest == null) throw new InvalidOperationException("All 100 conversations are pinned. Unpin or delete one to start another.");
                    items.Remove(oldest);
                }
                items.Add(conversation);
            });
            return conversation;
        }
        internal void Append(string id, string role, string content)
        {
            if ((role != "user" && role != "assistant") || string.IsNullOrWhiteSpace(content)) throw new ArgumentException("Invalid chat message.");
            Change(delegate { var c = Require(id); c.Messages.Add(new ChatMessage { Role = role, Content = content }); c.UpdatedUtc = DateTime.UtcNow; });
        }
        internal void Rename(string id, string title)
        {
            title = (title ?? "").Trim();
            if (title.Length == 0 || title.Length > 80) throw new ArgumentException("Use a title between 1 and 80 characters.");
            Change(delegate { Require(id).Title = title; });
        }
        internal void Pin(string id) { Change(delegate { var c = Require(id); c.Pinned = !c.Pinned; }); }
        internal void Delete(string id) { Change(delegate { items.Remove(Require(id)); }); }
        private Conversation Require(string id) { var c = Find(id); if (c == null) throw new InvalidOperationException("Conversation no longer exists."); return c; }
        private void Change(Action action)
        {
            string before = json.Serialize(items);
            try { action(); Save(); }
            catch { items = json.Deserialize<List<Conversation>>(before); throw; }
        }
        private void Save()
        {
            if (path == null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            byte[] clear = Encoding.UTF8.GetBytes(json.Serialize(items));
            try
            {
                File.WriteAllBytes(temporary, ProtectedData.Protect(clear, null, DataProtectionScope.CurrentUser));
                if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
            }
            finally { Array.Clear(clear, 0, clear.Length); if (File.Exists(temporary)) File.Delete(temporary); }
        }
        // Full conversations remain saved. Only recent complete turns enter the small model context.
        internal static List<Dictionary<string, object>> Context(IEnumerable<ChatMessage> source, out bool shortened)
        {
            var all = source.ToList();
            var recent = new List<ChatMessage>();
            int remaining = 6000;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (all[i].Content.Length + 24 > remaining) break;
                recent.Insert(0, all[i]); remaining -= all[i].Content.Length + 24;
            }
            while (recent.Count > 0 && recent[0].Role != "user") recent.RemoveAt(0);
            shortened = recent.Count != all.Count;
            if (recent.Count == 0) throw new InvalidOperationException("This message is too long for the chat context. Please shorten it.");
            var messages = new List<Dictionary<string, object>> { new Dictionary<string, object> {
                { "role", "system" }, { "content", "You are a helpful conversational assistant. Answer the user directly. Use the recent conversation for context. Do not invent earlier conversation details. " +
                    (shortened ? "Older messages are outside your available context; ask the user to repeat details you need." : "") } } };
            foreach (var m in recent) messages.Add(new Dictionary<string, object> { { "role", m.Role }, { "content", m.Content } });
            return messages;
        }
    }
}
