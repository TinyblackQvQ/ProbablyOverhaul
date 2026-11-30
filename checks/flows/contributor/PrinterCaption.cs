using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace Orchard;

// Decorate only the output tray of the registered printer. Preserve the previous output builder too.
public sealed class PrinterCaption : ContentMod
{
    public PrinterCaption() : base("printer_caption", "ps") { }
    public override void ConfigureRegistration(RegistrationPlan plan) =>
        plan.OnPostRegister(BuiltInFlows.Items, items =>
        {
            var id = ResourceId.Parse("ps::item/bottle_printer");
            if (items.Items.GetShared<IItemWindow>(id) is BottlePrinterWindowBuilder printer)
                items.SetWindowBuilder(id, printer.WithOutputContent(controls =>
                    WindowUI.Column(2, printer.OutputContent(controls), WindowUI.ReactiveText(new WindowValue<string>(() => controls.Item.DisplayName, (mount, refresh) =>
                        {
                            controls.Item.Components.InformationChanged += refresh;
                            mount.OnClose(() => controls.Item.Components.InformationChanged -= refresh);
                        }), (_, name) => name, size: 12))
                        .WithStyle(new WindowStyle(padding: 2))));
        });
}
