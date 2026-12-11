// TEMP-PARITY: 101-rev4
using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

int assertions = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    assertions++;
}

foreach (var layout in new[] { (0,120f,28f), (8,120f,28f), (9,120f,15f), (10,112f,8f), (20,64f,8f) })
    Check(ProbablyOverhaul.Unity.ShopRunSummary.PerkRowMetrics(layout.Item1) == (layout.Item2, layout.Item3),
        "rev4 summary perk rows use the reference width and spacing");
Rev4ParityChecks.Run(Check);
Rev2DifficultyParity.Run(Check);
using var bus = new EventBus(e => throw e);
var content = new ContentRegistration(new ItemRegistry(), bus);
content.Load(new[] { new BaseGameContent() });
Rev4ManufacturingCatalogChecks.Run(content, Check);
Console.WriteLine($"101-rev4 manual content parity passed ({assertions} checks).");
