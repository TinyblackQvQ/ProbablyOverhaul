using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Settings;

namespace ProbablyOverhaul.Players;

public sealed class PlayerPropertyKey<T>
{
    public ResourceId Id { get; }
    public PlayerPropertyKey(string id) : this(ResourceId.Parse(id)) { }
    public PlayerPropertyKey(ResourceId id)
    {
        if (id.Kind != "player_property") throw new ArgumentException("Expected a player_property resource.", nameof(id));
        Id = id;
    }
}

public sealed class PlayerPropertyWriter : ContentContext
{
    internal PlayerPropertyWriter(ContentContext context) : base(context) { }

    /// <summary>Attach permanent components to each initialized player before scenario setup and state restoration.
    /// Create the component in the callback so its state belongs to this player.</summary>
    public void OnPlayerCreated(Action<Player> assemble)
    {
        RequireActive();
        Registration.PlayerProperties.OnPlayerCreated(assemble ?? throw new ArgumentNullException(nameof(assemble)));
    }

    /// <summary>Bind a registered capability on each mount. Supply cleanup to the binding before mounting it.</summary>
    public void OnPlayerMounted(Action<PlayerEffectBinding> bind)
    {
        RequireActive();
        Registration.PlayerProperties.OnPlayerMounted(bind ?? throw new ArgumentNullException(nameof(bind)));
    }

    /// <summary>Combine folds the base and active contributions in attachment order. Supply a codec for custom immutable types.</summary>
    public void Define<T>(PlayerPropertyKey<T> key, T defaultValue, Func<T,T,T> combine = null, SettingCodec<T> codec = null)
    {
        RequireActive();
        if (key == null) throw new ArgumentNullException(nameof(key));
        var definition = new PropertyDefinition<T>(key, defaultValue, combine, codec ?? SettingCodecs.Default<T>());
        Registration.PlayerProperties.Register(key, definition);
        Record(key.Id, key.Id, "Definition");
    }
}

public sealed class PlayerPropertyRegistry
{
    public static ContentFlow<PlayerPropertyWriter, PlayerPropertyRegistry> Flow { get; } =
        new(ResourceId.Parse("ps::flow/player_properties"));
    internal FlowOrdering DefineFlow(RegistrationPlan plan) =>
        plan.Define(Flow, context => new PlayerPropertyWriter(context), () => this);

    private Action<Player> assemblePlayer;
    private Action<PlayerEffectBinding> mountPlayer;
    internal void OnPlayerMounted(Action<PlayerEffectBinding> mount) => mountPlayer += mount;
    internal void Mount(PlayerEffectBinding binding) => mountPlayer?.Invoke(binding);
    internal void OnPlayerCreated(Action<Player> assemble) => assemblePlayer += assemble;
    internal void Assemble(Player player) => assemblePlayer?.Invoke(player);
    private readonly Dictionary<ResourceId,int> ids = new();
    private readonly Dictionary<object,int> keys = new();
    private readonly List<PropertyDefinition> definitions = new();
    internal int Count => definitions.Count;
    internal PropertyDefinition this[int slot] => definitions[slot];
    internal bool Find<T>(PlayerPropertyKey<T> key, out int slot) => keys.TryGetValue(key, out slot);
    internal void Register<T>(PlayerPropertyKey<T> key, PropertyDefinition<T> definition)
    {
        if (ids.TryGetValue(key.Id, out int index))
        {
            if (definitions[index] is not PropertyDefinition<T>) throw new ArgumentException("Property type changed: " + key.Id);
            definitions[index] = definition;
        }
        else
        {
            index = definitions.Count;
            ids.Add(key.Id, index);
            definitions.Add(definition);
        }
        keys[key] = index;
    }
    public bool TryResolve<T>(ResourceId id, out PlayerPropertyKey<T> key)
    {
        key = ids.TryGetValue(id, out int index) && definitions[index] is PropertyDefinition<T> definition ? definition.Key : null;
        return key != null;
    }
    internal bool Find(ResourceId id, out int slot) => ids.TryGetValue(id, out slot);
}

internal abstract class PropertyDefinition
{
    public abstract ResourceId Id { get; }
    internal abstract IPlayerPropertyValue Read(Player owner, IPlayerPropertyValue existing, JToken token);
}

internal sealed class PropertyDefinition<T> : PropertyDefinition
{
    internal PlayerPropertyKey<T> Key { get; }
    internal T Default { get; }
    internal Func<T,T,T> Combine { get; }
    internal SettingCodec<T> Codec { get; }
    internal PropertyDefinition(PlayerPropertyKey<T> key, T value, Func<T,T,T> combine, SettingCodec<T> codec)
    {
        Key = key; Default = value; Combine = combine; Codec = codec;
        Validate(value);
    }
    public override ResourceId Id => Key.Id;
    internal void Validate(T value)
    {
        if (Codec.IsValid?.Invoke(value) == false) throw new ArgumentOutOfRangeException(nameof(value), Id.FullId);
    }
    internal override IPlayerPropertyValue Read(Player owner, IPlayerPropertyValue existing, JToken token)
    {
        if (!Codec.TryRead(token, out T value)) throw new FormatException("Invalid saved player property: " + Id);
        if (existing is PropertyValue<T> cell)
        {
            cell.SetBase(value);
            return cell;
        }
        return new PropertyValue<T>(owner, this, value);
    }
}
