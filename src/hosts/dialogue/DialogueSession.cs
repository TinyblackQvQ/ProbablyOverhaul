using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Dialogue;

/// <summary>Text may be literal or a localized resource. Resolution belongs to the presentation.</summary>
public sealed class DialogueText
{
    private readonly ProbablyOverhaul.I18n.TextRef resource;
    private readonly string resourceSource, localKey;
    private readonly string suffix;
    public string Table { get; }
    public string Key { get; }
    private readonly object[] arguments;
    public string Fallback { get; set; }
    public DialogueText(string table, string key, params object[] arguments)
    { Table = table; Key = key ?? throw new ArgumentNullException(nameof(key)); this.arguments = arguments; }
    /// <summary>For shared action captions that may be shown in different content catalogs.</summary>
    public DialogueText(ResourceId id, string field, string fallback)
    {
        ResourceId.ValidatePart(field, nameof(field), false);
        resourceSource = id.Source ?? throw new ArgumentException("A resource is required.", nameof(id));
        localKey = id.LocalId + ":" + field;
        Key = id.FullId + ":" + field;
        Fallback = fallback;
    }
    internal DialogueText(ProbablyOverhaul.I18n.TextRef resource, string suffix = null, params object[] arguments)
    { this.resource = resource; Key = resource.FullKey; this.suffix = suffix; this.arguments = arguments; }
    public static implicit operator DialogueText(ProbablyOverhaul.I18n.TextRef resource) => resource == null ? null : new(resource);
    public static implicit operator DialogueText(string literal) => new((string)null, literal);
    public string ResolveIn(I18n.I18n texts, Func<string, string, string> translate = null) =>
        resourceSource != null && texts?.ForSource(resourceSource).TryGet(localKey, out var caption) == true
            ? caption : Resolve(translate);
    public string Resolve(Func<string, string, string> translate)
    {
        if (resource != null) return string.Concat(arguments?.Length > 0 ? resource.Format(arguments) : resource.Value, suffix);
        if (resourceSource != null) return Fallback ?? Key;
        var text = Table == null ? Key : translate?.Invoke(Table, Key) ?? Key;
        if (Fallback != null && text == Key) text = Fallback;
        return arguments?.Length > 0 ? string.Format(text, arguments) : text;
    }
}

public sealed class DialogueChoice
{
    public DialogueText Label { get; }
    public string Next { get; }
    private readonly Func<bool> allowed;
    internal Action Select { get; }
    public bool Available => allowed?.Invoke() != false;
    public DialogueChoice(DialogueText label, string next, Action select = null, Func<bool> allowed = null)
    { Label = label; Next = next; Select = select; this.allowed = allowed; }
}

public enum DialogueSpeakerPosition { Customer, Player, Security }

public sealed class DialogueLine
{
    public DialogueText Speaker { get; }
    public DialogueSpeakerPosition Position { get; set; }
    public DialogueText Text { get; }
    public string Next { get; }
    public IReadOnlyList<DialogueChoice> Choices { get; }
    internal Action Leave { get; }
    public Action Enter { get; set; }
    public bool AllowsTrade { get; set; }
    /// <summary>Override the conversation dismissal rule while this line is active.</summary>
    public bool? AllowsDismiss { get; set; }
    public DialogueLine(DialogueText speaker, DialogueText text, string next = null, Action leave = null, params DialogueChoice[] choices)
    {
        Speaker = speaker; Text = text; Next = next; Leave = leave; Choices = Array.AsReadOnly(choices);
        if (speaker?.Table == null && speaker?.Key == "PLAYER") Position = DialogueSpeakerPosition.Player;
        else if (speaker?.Table == null && speaker?.Key == "SEC") Position = DialogueSpeakerPosition.Security;
    }
}

/// <summary>The component owns its script and the position to resume.</summary>
public interface IConversation : IComponent
{
    string FirstLine { get; }
    string Cursor { get; set; }
    bool Finished { get; set; }
    bool AllowsDismiss { get; }
    DialogueLine Build(string key);
}

public class Conversation : IConversation
{
    private readonly Func<string, DialogueLine> build;
    public string FirstLine { get; }
    public string Cursor { get; set; }
    public bool Finished { get; set; }
    public bool AllowsDismiss { get; }
    public Conversation(string firstLine, Func<string, DialogueLine> build, bool allowsDismiss = false)
    {
        FirstLine = firstLine ?? throw new ArgumentNullException(nameof(firstLine));
        this.build = build ?? throw new ArgumentNullException(nameof(build));
        AllowsDismiss = allowsDismiss;
    }
    public DialogueLine Build(string key) => build(key);
}

/// <summary>Executes the supplied conversation. Only the active UI binding is local to the executor.</summary>
public sealed class DialogueSession : Components.IComponent
{
    private Binding active;
    private bool advancing;
    public event Action Completed;
    public event Action<DialogueLine> LineEntered;
    public DialogueLine Current => active?.Line;
    public bool IsActive => active != null;
    public bool AllowsDismiss => active?.Line.AllowsDismiss ?? (active?.Model.AllowsDismiss != false);
    public void Close() => active?.Dispose();

    public IDisposable Open(IConversation model, Action completed = null, Action<string> cursorChanged = null)
    {
        if (active != null) throw new InvalidOperationException("A conversation is already open.");
        if (model == null || model.Finished) throw new InvalidOperationException("Expected a pending conversation.");
        var binding = new Binding(this, model, completed, cursorChanged);
        active = binding;
        try { binding.Move(model.Cursor ?? model.FirstLine, model.Cursor == null); }
        catch { binding.Dispose(); throw; }
        return binding;
    }

    public bool TryContinueAt(IConversation model, string key, bool flushLeave = false)
    {
        var binding = active;
        if (binding == null || advancing || !ReferenceEquals(binding.Model, model) || string.IsNullOrEmpty(key)) return false;
        advancing = true;
        try
        {
            if (flushLeave)
            {
                binding.Line?.Leave?.Invoke();
                if (active != binding) return true;
            }
            binding.Move(key, true);
        }
        finally { advancing = false; }
        return true;
    }

    public bool Advance() => Step(null);
    public bool Choose(int index) => Step(index);

    private bool Step(int? index)
    {
        var binding = active;
        if (binding == null || advancing) return false;
        var line = binding.Line;
        DialogueChoice choice = null;
        if (index.HasValue)
        {
            if ((uint)index.Value >= (uint)line.Choices.Count) return false;
            choice = line.Choices[index.Value];
            if (!choice.Available) return false;
        }
        else if (line.Choices.Count != 0) return false;

        advancing = true;
        try
        {
            line.Leave?.Invoke();
            choice?.Select?.Invoke();
            if (active != binding) return true;
            var next = choice == null ? line.Next : choice.Next;
            if (next != null) binding.Move(next, true);
            else
            {
                binding.Model.Cursor = null;
                binding.Model.Finished = true;
                binding.Dispose();
                binding.Completed?.Invoke();
                Completed?.Invoke();
            }
            return true;
        }
        finally { advancing = false; }
    }

    private sealed class Binding : IDisposable
    {
        private readonly DialogueSession owner;
        internal readonly IConversation Model;
        internal readonly Action Completed;
        internal DialogueLine Line;
        private readonly Action<string> cursorChanged;
        internal Binding(DialogueSession owner, IConversation model, Action completed, Action<string> cursorChanged)
        { this.owner = owner; Model = model; Completed = completed; this.cursorChanged = cursorChanged; }
        internal void Move(string key, bool enter)
        {
            Line = Model.Build(key) ?? throw new InvalidOperationException("Unknown dialogue line " + key);
            Model.Cursor = key;
            cursorChanged?.Invoke(key);
            if (enter)
            {
                owner.LineEntered?.Invoke(Line);
                Line.Enter?.Invoke();
            }
        }
        public void Dispose() { if (owner.active == this) owner.active = null; }
    }
}
