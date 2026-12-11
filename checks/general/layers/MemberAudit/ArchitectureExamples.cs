using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class ArchitectureExamples
{
    // Each example is valid C#. Compare the diagnostic kind at the marked line, so a parse
    // failure or a diagnostic elsewhere cannot accidentally make a negative example pass.
    internal static void Verify()
    {
        var cases = new Dictionary<string, string>
        {
            ["core/contracts"] = @"
                namespace ProbablyOverhaul.Components {
                    public interface IComponent {}
                    public abstract class StatefulComponentHost { public T Get<T>() where T : class, IComponent => null; }
                    public interface IHost { T Get<T>() where T: IComponent; bool TryGet<T>(out T value) where T: IComponent; void Set<T>(T value) where T: IComponent; }
                }
                namespace ProbablyOverhaul.Resources {
                    public class ResourceId { public ResourceId(string source,string kind,string id) {} public static ResourceId Parse(string id) => null; }
                }
                ",
            ["hosts/store"] = @"
                namespace ProbablyOverhaul.NewGame { public interface IRunWorldCalendar {} }
                namespace ProbablyOverhaul.Players { public class PlayerPerks { public int[] Owned => null; } }
                namespace ProbablyOverhaul.Perks { public class PerkDefinition {} }
                namespace ProbablyOverhaul.Scenes { public interface IWindow {} }
                namespace ProbablyOverhaul.Shop {
                    public class ReceiptBook : ProbablyOverhaul.Components.IComponent {}
                    public class ShopSession : ProbablyOverhaul.Components.StatefulComponentHost {
                        public ProbablyOverhaul.NewGame.IRunWorldCalendar Calendar => null;
                        public ReceiptBook Book => Get<ReceiptBook>(); // PO-HOST-FORWARDER
                    }
                }
                namespace Shared {
                    public class Consumer {
                        public void Call() => Higher.Policy.Apply(); // PO-LAYER
                    }
                }
                ",
            ["gameplay/example"] = @"
                using ProbablyOverhaul.Components;
                using ProbablyOverhaul.NewGame;
                using ProbablyOverhaul.Shop;
                using Alias = Demo.Special;
                using ProbablyOverhaul.Content;
                using ProbablyOverhaul.Resources;
                namespace ProbablyOverhaul.Content {
                    public class RegistrationPlan { public void OnRegister(int flow,System.Action edit) {} }
                    public static class BuiltInFlows { public const int Perks=1; }
                }
                namespace Higher { public static class Policy { public static void Apply() {} } }
                namespace ProbablyOverhaul.Shop {
                    public interface IMarketPrices {}
                    public class WorldMarketCalendar: IRunWorldCalendar, IMarketPrices {}
                    public struct OpenedMarketDay {
                        public IMarketPrices Prices => null;
                        public WorldMarketCalendar Calendar => Prices as WorldMarketCalendar;
                    }
                    public static class MarketCalendars {
                        public static WorldMarketCalendar GetMarket(this ShopSession shop) => shop.Calendar as WorldMarketCalendar;
                    }
                }
                namespace Demo {
                    public class Base {
                        public virtual int Size => 0;
                        public int Good() => Size;
                        public bool Bad() => this is Alias; // PO-DERIVED
                        public Base Force() => new Alias(); // PO-DERIVED
                        public static void Register(RegistrationPlan plan) {
                            plan.OnRegister(BuiltInFlows.Perks, () => {
                                _ = new Alias();
                                _ = ResourceId.Parse(""ps::perk/test"");
                                System.Func<ResourceId> runtime = () => new ResourceId(""ps"",""perk"",""test""); // PO-PROVIDER
                            });
                        }
                    }
                    public class Special : Base { public override int Size => 10; }
                    public interface IPort : IComponent { int Size { get; } }
                    public class Shipped : IPort { public int Size => 1; }
                    public interface IPrices : IRunWorldCalendar { int Price { get; } }
                    public class Window: ProbablyOverhaul.Scenes.IWindow {
                        public void Draw(ProbablyOverhaul.Players.PlayerPerks actor) { foreach (var row in actor.Owned) {} }
                    }
                    public class Reads {
                        public int Raw(ProbablyOverhaul.Players.PlayerPerks actor) => actor.Owned.Length; // PO-PROVIDER
                        public string Caption() => ""perks.Owned; ps::perk/example"";
                        public int Good(IHost host) => host.Get<IPort>().Size;
                        public bool Bad(IHost host) {
                            host.TryGet<IPort>(out var alias);
                            return alias is Shipped; // PO-PROVIDER
                        }
                        public bool Other(IPort port) => port is IComponent;
                        public void Restore(IHost host) {
                            if (!host.TryGet<IPort>(out var current) || current is Shipped) {
                                current = new Shipped();
                                host.Set<IPort>(current);
                            }
                        }
                        public ResourceId Hardcoded() {
                            const string key = ""ps::"" + ""perk/test"";
                            return ResourceId.Parse(key); // PO-PROVIDER
                        }
                        public bool Legacy(ShopSession shop) => shop.GetMarket() != null; // PO-PROVIDER
                        public WorldMarketCalendar LegacyEvent(OpenedMarketDay day) => day.Calendar; // PO-PROVIDER
                        public object ConcretePrices(IMarketPrices prices) => prices as WorldMarketCalendar; // PO-PROVIDER
                        public object Select(IRunWorldCalendar calendar) => calendar switch {
                            IPrices prices => prices.Price,
                            WorldMarketCalendar implementation => implementation, // PO-PROVIDER
                            _ => null };
                    }
                }
                "
        };
        var trees = cases.Select(c => CSharpSyntaxTree.ParseText(c.Value,
            path: Path.Combine("src", c.Key.Replace('/', Path.DirectorySeparatorChar) + ".cs"))).ToArray();
        var compilation = CSharpCompilation.Create("Examples", trees, new[] {MetadataReference.CreateFromFile(typeof(object).Assembly.Location)},
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0) throw new InvalidOperationException(string.Join(Environment.NewLine, errors.Select(d => d.ToString())));
        var expected = new HashSet<string>();
        var actual = new List<string>();
        var audit = new ArchitectureAudit(compilation);
        foreach (var tree in trees)
        {
            foreach (var line in tree.GetText().Lines)
                if (line.ToString().Split("// ") is { Length: 2 } parts) expected.Add($"{tree.FilePath}:{line.LineNumber+1} {parts[1]}");
            audit.Check(tree, actual);
        }
        var detected = actual.Select(d => string.Join(' ', d.Split(' ').Take(2))).ToHashSet();
        if (!expected.SetEquals(detected))
            throw new InvalidOperationException("Architecture examples failed. Missing: " + string.Join(", ", expected.Except(detected)) +
                ". Unexpected: " + string.Join(", ", detected.Except(expected)));
    }
}
