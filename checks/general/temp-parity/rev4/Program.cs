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

Rev4ParityChecks.Run(Check);
Rev2DifficultyParity.Run(Check);
using var bus = new EventBus(e => throw e);
var content = new ContentRegistration(new ItemRegistry(), bus);
content.Load(new[] { new BaseGameContent() });
Rev4ManufacturingCatalogChecks.Run(content, Check);
Console.WriteLine($"101-rev4 manual content parity passed ({assertions} checks).");
