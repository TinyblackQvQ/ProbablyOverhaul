using System;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Players;

public sealed class PlayerWallet : IPlayerWallet
{
    private readonly Player player;
    public long Balance { get; private set; }

    public PlayerWallet(Player player, long startingBalance = 600)
    {
        this.player = player ?? throw new ArgumentNullException(nameof(player));
        SetBalance(startingBalance);
    }

    public void Add(long amount) => SetBalance(checked(Balance + amount));

    public void SetBalance(long amount)
    {
        player.RequireAccess();
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        Balance = amount;
    }

    internal static long ReadSavedBalance(JObject playerState)
    {
        if (playerState["credits"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Expected an integer player balance.");
        long balance = (long)playerState["credits"];
        if (balance < 0) throw new ArgumentOutOfRangeException(nameof(playerState), "Negative player balance.");
        return balance;
    }
}
