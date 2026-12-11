using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Dialogue;

namespace ProbablyOverhaul.Shop;

/// <summary>Lines recorded during this shop day in playback order, shared by all views of the recorder.</summary>
public class ShopDialogueHistory : Components.IComponent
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
        private readonly DialogueSession conversation;
        internal Recording(ShopDialogueHistory log, ShopSession shop)
        {
            this.log = log; this.shop = shop;
            arrivals = shop.CustomerArrived.Subscribe(_ =>
            {
                if (shop.CurrentVisit?.TryGet<IConversation>(out var dialogue) == true && !dialogue.Finished) log.Add("---");
            });
            conversation = shop.Get<DialogueSession>();
            conversation.LineEntered += Record;
        }
        private void Record(DialogueLine line)
        {
            string name = line.Speaker?.ResolveIn(shop.Texts,shop.Text) ?? (line.Position == DialogueSpeakerPosition.Player ? "Player" :
                line.Position == DialogueSpeakerPosition.Security ? shop.Text("ClientName","name_security_officer") :
                shop.CurrentCustomerName?.ResolveIn(shop.Texts,shop.Text));
            log.Add(formatting.Replace(name + ": " + line.Text.ResolveIn(shop.Texts,shop.Text),""));
        }
        public void Dispose() { arrivals.Dispose(); conversation.LineEntered -= Record; }
    }
}
