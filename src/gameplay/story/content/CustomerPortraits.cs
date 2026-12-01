using System;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class CustomerPortraits
{
    internal static readonly Action<ShopVisit> Medic = Pool("Med", 2, 2);
    internal static readonly Action<ShopVisit> Mercenary = Pool("Merc", 4, 4);
    internal static readonly Action<ShopVisit> Revolution = Pool("Rev", 4, 7);
    internal static readonly Action<ShopVisit> Upper = Pool("Upper", 9, 13);
    internal static readonly Action<ShopVisit> Scavenger = Pool("Scav", 13, 14);
    internal static readonly Action<ShopVisit> BlackMarket = Pool("BM", 6, 5);
    internal static readonly Action<ShopVisit> UpperMale = Pool("Upper", 9, 0);
    internal static readonly Action<ShopVisit> ScavengerMale = Pool("Scav", 13, 0);
    internal static readonly Action<ShopVisit> BlackMarketMale = Pool("BM", 6, 0);
    internal static readonly Action<ShopVisit> Miner = visit =>
    {
        visit.Data["ps::portrait"] ??= "maleScav" + GameplayRandom.Current.Next(1, 3);
        Fixed((string)visit.Data["ps::portrait"])(visit);
    };
    internal static readonly Action<ShopVisit> Farmer = Pool("Farmer", 4, 2);
    internal static readonly Action<ShopVisit> Chef = Pool("Chef", 3, 2);
    internal static readonly Action<ShopVisit> ScientistFemale = visit =>
    {
        visit.Data["ps::portrait"] ??= "femaleSci" + GameplayRandom.Current.Next(1, 3);
        visit.Set<ICustomerPortrait>(new CustomerPortrait((string)visit.Data["ps::portrait"]));
    };
    internal static readonly Action<ShopVisit> Scientist = Pool("Sci", 2, 2);
    internal static readonly Action<ShopVisit> Citizen = Pool("Lower", 11, 14);
    internal static readonly Action<ShopVisit> Engineer = Pool("Eng", 6, 2);
    internal static readonly Action<ShopVisit> Security = Pool("Sec", 6, 5);
    internal static readonly Action<ShopVisit> OffDuty = Pool("SecOff", 3, 2);

    internal static Action<ShopVisit> Fixed(string sprite)
    {
        var portrait = new CustomerPortrait(sprite);
        return visit => visit.Set<ICustomerPortrait>(portrait);
    }

    private static Action<ShopVisit> Pool(string group, int maleCount, int femaleCount) => visit =>
    {
        const string savedFace = "ps::portrait";
        string face = (string)visit.Data[savedFace];
        if (string.IsNullOrEmpty(face))
        {
            var random = GameplayRandom.Current;
            bool male = femaleCount == 0 || random.Next(2) == 0;
            face = (male ? "male" : "female") + group + random.Next(1, 1 + (male ? maleCount : femaleCount));
            visit.Data[savedFace] = face;
        }
        visit.Set<ICustomerPortrait>(new CustomerPortrait(face));
    };
}
