using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Settings;

namespace ProbablyOverhaul.Players;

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
