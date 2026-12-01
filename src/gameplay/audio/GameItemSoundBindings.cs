using System.IO;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

internal sealed class GameItemSoundBindings : IItemInteractionSounds, ISharableComponent
{
    public ResourceId? Open { get; }
    public ResourceId? Close { get; }
    public ResourceId? Select { get; }
    public ResourceId? Activate { get; }
    public ResourceId? Target { get; }
    public ResourceId? Toggle { get; }
    public ResourceId? Examine { get; }
    private readonly ItemHandlingSound handling;
    private GameItemSoundBindings(string[] fields)
    {
        ResourceId? Sound(int column) => fields[column] == "-" ? null : ResourceId.Parse(fields[column]);
        var pickup = Sound(1);
        var drop = Sound(2);
        if ((pickup ?? drop) is ResourceId start) handling = new ItemHandlingSound(start,drop ?? start);
        Open = Sound(3); Close = Sound(4) ?? Open; Select = Sound(5); Activate = Sound(6);
        Target = Sound(7); Toggle = Sound(8); Examine = Sound(9);
    }
    internal static void Register(ItemWriter writer)
    {
        using var file = new StreamReader(writer.Assets.OpenRead(GameDataFiles.ItemSounds));
        file.ReadLine();
        while (file.ReadLine() is string line)
        {
            var fields = line.Split('\t');
            if (fields.Length != 10) throw new InvalidDataException("Invalid item sound binding: "+line);
            if (!writer.Items.TryGet(ResourceId.Parse(fields[0]),out var definition)) continue;
            var sounds = new GameItemSoundBindings(fields);
            definition.Extend(sounds.Apply);
        }
    }
    private void Apply(ItemBuilder builder)
    {
        if (handling != null && !builder.TryGet<IItemHandlingSound>(out _)) builder.Add<IItemHandlingSound>(handling);
        if (!builder.TryGet<IItemInteractionSounds>(out _)) builder.Add<IItemInteractionSounds>(this);
    }
}
