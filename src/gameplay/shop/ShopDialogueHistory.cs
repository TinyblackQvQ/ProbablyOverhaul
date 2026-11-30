using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Dialogue;

namespace ProbablyOverhaul.Shop;

/// <summary>Lines recorded during this shop day in playback order, shared by all views of the recorder.</summary>
public sealed class ShopDialogueHistory
{
    private const int Limit = 100;
    private readonly Queue<string> entries = new();
    private static readonly Regex formatting = new("<(?!/?(?:b|u|i)\\b)[^>]*>",RegexOptions.CultureInvariant);
    public IEnumerable<string> Entries { get { foreach (var entry in entries) yield return entry; } }
    public event Action Changed;
    private void Add(string entry)
    {
        if (entries.Count == Limit) entries.Dequeue();
        entries.Enqueue(entry);
        Changed?.Invoke();
    }
    internal void Clear() { entries.Clear(); Changed?.Invoke(); }
    internal JArray Save() => new(entries);
    internal void Restore(JArray data)
    {
        entries.Clear();
        if (data == null) return;
        for (int i = Math.Max(0,data.Count-Limit); i < data.Count; i++) entries.Enqueue(data.Value<string>(i));
    }
    internal IDisposable Listen(ShopSession shop) => new Recording(this,shop);
    private sealed class Recording : IDisposable
    {
        private readonly ShopDialogueHistory log;
        private readonly ShopSession shop;
        private readonly IDisposable arrivals;
        internal Recording(ShopDialogueHistory log, ShopSession shop)
        {
            this.log = log; this.shop = shop;
            arrivals = shop.CustomerArrived.Subscribe(_ =>
            {
                if (shop.CurrentVisit?.TryGet<IConversation>(out var dialogue) == true && !dialogue.Finished) log.Add("---");
            });
            shop.Conversation.LineEntered += Record;
        }
        private void Record(DialogueLine line)
        {
            string name = line.Speaker?.Resolve(shop.Text) ?? (line.Position == DialogueSpeakerPosition.Player ? "Player" :
                line.Position == DialogueSpeakerPosition.Security ? shop.Text("ClientName","name_security_officer") :
                shop.CurrentCustomer?.LocalizedName?.Resolve(shop.Text) ?? shop.CurrentCustomer?.Name);
            log.Add(formatting.Replace(name + ": " + line.Text.Resolve(shop.Text),""));
        }
        public void Dispose() { arrivals.Dispose(); shop.Conversation.LineEntered -= Record; }
    }
}
