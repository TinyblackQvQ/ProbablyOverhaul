using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using static ProbablyOverhaul.Shop.EquipmentOrderDefinition;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>One commission candidate for the named customer. Its requirements and fee are captured when issued.</summary>
public sealed class EquipmentOrderDefinition : IContentDefinition
{
    public enum Metric { Firepower, Style, Reliability, Recoil, Ergonomics, Accuracy, Size, Suppressed }
    public readonly struct Requirement
    {
        public Metric Metric { get; }
        public int Threshold { get; }
        public int Bonus { get; }
        public Requirement(Metric metric, int threshold, int bonus = 0)
        {
            if ((uint)metric > (uint)EquipmentOrderDefinition.Metric.Suppressed || bonus < 0)
                throw new ArgumentOutOfRangeException(nameof(metric));
            Metric = metric; Threshold = threshold; Bonus = bonus;
        }
        internal static int Value(IGameItem item, IEquipmentRatings ratings, Metric metric) => metric switch
        {
            Metric.Size => item.Shape.Grid.OccupiedCount,
            Metric.Suppressed => (int)ratings.Suppression,
            _ => ratings.Rating((EquipmentRating)metric)
        };
        internal bool Met(IGameItem item, IEquipmentRatings ratings) => Value(item, ratings, Metric) > Threshold;
    }
    public ResourceId Id { get; }
    public ResourceId Customer { get; }
    public TextRef Request { get; }
    public int Reward { get; }
    public ResourceId? Cartridge { get; }
    public IReadOnlyList<Requirement> Rules { get; }
    public EquipmentOrderDefinition(ResourceId id, ResourceId customer, TextRef request, int reward,
        ResourceId? cartridge, params Requirement[] rules)
    {
        if (id.Kind != "equipment_order" || customer.Kind != "customer" ||
            cartridge.HasValue && cartridge.Value.Kind != "cartridge_family") throw new ArgumentException("Invalid equipment order resource.");
        if (reward < 0) throw new ArgumentOutOfRangeException(nameof(reward));
        Id = id; Customer = customer; Request = request ?? throw new ArgumentNullException(nameof(request));
        Reward = reward; Cartridge = cartridge; Rules = Array.AsReadOnly((Requirement[])(rules ?? throw new ArgumentNullException(nameof(rules))).Clone());
    }
}

internal static partial class EquipmentOrderContent
{
    private static void RegisterOrders(DefinitionWriter<EquipmentOrderDefinition> writer, Dictionary<ResourceId, EquipmentOrderDefinition> legacyOrders)
    {
        ResourceId customer = buyers[0];
        void Order(string key, string request, int pay, ResourceId? family, params Requirement[] rules)
        {
            var id = new ResourceId("ps", "equipment_order", key);
            var definition = new EquipmentOrderDefinition(id, customer,
                writer.Texts.ForSource(id.Source).Bind(id, "request", request), pay, family, rules);
            legacyOrders.Add(id, definition);
            writer.Register(definition);
        }
        Order("basic_accurate", "Need something accurate.", 86, null,
            new(Metric.Firepower, 17), new(Metric.Accuracy, 20, 46), new(Metric.Accuracy, 24, 46),
            new(Metric.Accuracy, 30, 46), new(Metric.Reliability, 24, 46));
        Order("basic_firepower", "Need something with serious firepower.", 63, null,
            new(Metric.Firepower, 11), new(Metric.Firepower, 14, 34), new(Metric.Firepower, 17, 40),
            new(Metric.Firepower, 20, 40), new(Metric.Firepower, 22, 40));
        Order("basic_big", "Need something big and intimidating.", 98, null,
            new(Metric.Firepower, 11), new(Metric.Size, 10, 12), new(Metric.Size, 12, 17),
            new(Metric.Size, 14, 23));
        Order("basic_suppressed", "Got something accurate? Maybe a suppressed one?", 86, null,
            new(Metric.Firepower, 17), new(Metric.Accuracy, 20, 46), new(Metric.Accuracy, 24, 46),
            new(Metric.Accuracy, 30, 46), new(Metric.Reliability, 24, 46), new(Metric.Suppressed, 0, 22),
            new(Metric.Suppressed, 1, 53));
        Order("basic_stylish", "I need something stylish.", 69, null,
            new(Metric.Style, 4), new(Metric.Style, 7, 34), new(Metric.Style, 14, 63),
            new(Metric.Style, 17, 57), new(Metric.Style, 20, 52), new(Metric.Style, 23, 46));
        Order("basic_general", "Nothing fancy. A gun that shoots straight and does not jam.", 92, null,
            new(Metric.Firepower, 15), new(Metric.Reliability, 23), new(Metric.Accuracy, 23),
            new(Metric.Firepower, 21, 29), new(Metric.Style, 17, 29), new(Metric.Reliability, 32, 34),
            new(Metric.Recoil, 69, 29), new(Metric.Ergonomics, 54, 29), new(Metric.Accuracy, 32, 34),
            new(Metric.Size, 11, 23), new(Metric.Suppressed, 0, 17), new(Metric.Suppressed, 1, 40));
        Order("basic_handling", "I want something that handles well, steady and easy in the hand.", 100, null,
            new(Metric.Ergonomics, 44), new(Metric.Recoil, 54), new(Metric.Ergonomics, 59, 35),
            new(Metric.Ergonomics, 69, 40), new(Metric.Recoil, 74, 35), new(Metric.Recoil, 84, 40),
            new(Metric.Accuracy, 29, 25));
        customer = buyers[1];
        Order("mid_suppressed", "I need something reliable, bonus if it's suppressed.", 190, null,
            new(Metric.Reliability, 32), new(Metric.Reliability, 39, 37), new(Metric.Reliability, 41, 45),
            new(Metric.Reliability, 45, 50), new(Metric.Reliability, 47, 50), new(Metric.Suppressed, 0, 27),
            new(Metric.Suppressed, 1, 63));
        Order("mid_stylish", "I need something stylish.", 190, null,
            new(Metric.Style, 25), new(Metric.Style, 31, 25), new(Metric.Style, 34, 30),
            new(Metric.Style, 41, 35), new(Metric.Style, 47, 45), new(Metric.Style, 51, 55));
        Order("mid_big", "I need something intimidating, the bigger the better.", 190, null,
            new(Metric.Firepower, 25), new(Metric.Size, 10, 40), new(Metric.Size, 11, 45),
            new(Metric.Size, 12, 50), new(Metric.Size, 13, 55));
        Order("mid_firepower", "Need something with serious firepower.", 190, null,
            new(Metric.Firepower, 26), new(Metric.Firepower, 28, 40), new(Metric.Firepower, 32, 45),
            new(Metric.Firepower, 35, 50), new(Metric.Firepower, 38, 55));
        Order("mid_general", "I want a proper sidearm, well rounded.", 200, null,
            new(Metric.Firepower, 25), new(Metric.Reliability, 29), new(Metric.Accuracy, 33),
            new(Metric.Firepower, 35, 40), new(Metric.Style, 37, 35), new(Metric.Reliability, 41, 40),
            new(Metric.Recoil, 39, 35), new(Metric.Ergonomics, 49, 35), new(Metric.Accuracy, 47, 40),
            new(Metric.Size, 11, 30), new(Metric.Suppressed, 0, 22), new(Metric.Suppressed, 1, 53));
        Order("mid_handling", "I want something that handles well, steady and easy in the hand.", 200, Heavy,
            new(Metric.Ergonomics, 39), new(Metric.Recoil, 29), new(Metric.Ergonomics, 49, 35),
            new(Metric.Ergonomics, 59, 40), new(Metric.Recoil, 34, 35), new(Metric.Recoil, 44, 40),
            new(Metric.Recoil, 52, 45));
        customer = buyers[2];
        Order("high_firepower", "Need something with serious firepower.", 350, null,
            new(Metric.Firepower, 59), new(Metric.Firepower, 64, 65), new(Metric.Firepower, 69, 70),
            new(Metric.Firepower, 74, 75), new(Metric.Firepower, 79, 80));
        Order("high_style", "I need something stylish.", 350, null,
            new(Metric.Style, 52), new(Metric.Style, 55, 65), new(Metric.Style, 58, 70),
            new(Metric.Style, 63, 75), new(Metric.Style, 68, 80));
        Order("high_big", "Need something big and intimidating.", 350, null,
            new(Metric.Size, 16), new(Metric.Size, 17, 80), new(Metric.Size, 19, 85),
            new(Metric.Size, 22, 90), new(Metric.Size, 25, 95));
        Order("high_reliability", "I need something reliable, bonus if it's suppressed.", 350, null,
            new(Metric.Reliability, 59), new(Metric.Reliability, 64, 75), new(Metric.Reliability, 67, 80),
            new(Metric.Reliability, 70, 95), new(Metric.Reliability, 74, 100), new(Metric.Suppressed, 0, 33),
            new(Metric.Suppressed, 1, 77));
        Order("high_handling", "I want something that handles well, steady and easy in the hand.", 360, Heavy,
            new(Metric.Ergonomics, 54), new(Metric.Recoil, 24), new(Metric.Ergonomics, 69, 60),
            new(Metric.Ergonomics, 79, 65), new(Metric.Recoil, 39, 60), new(Metric.Recoil, 54, 65),
            new(Metric.Recoil, 69, 70));
        Order("high_general", "A serious piece, no weak spots. Every detail you get right adds to the price.", 360, null,
            new(Metric.Firepower, 57), new(Metric.Reliability, 57), new(Metric.Accuracy, 44),
            new(Metric.Firepower, 74, 65), new(Metric.Style, 64, 65), new(Metric.Reliability, 71, 70),
            new(Metric.Recoil, 39, 60), new(Metric.Ergonomics, 69, 60), new(Metric.Accuracy, 61, 65),
            new(Metric.Size, 19, 60), new(Metric.Suppressed, 0, 30), new(Metric.Suppressed, 1, 70));
    }
}
