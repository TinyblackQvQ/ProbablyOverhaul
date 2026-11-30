using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;

namespace Orchard;

public sealed class WindowExtension : ContentMod
{
    public static readonly ResourceId SceneId = new("counterpanels", "scene", "windows");
    public static readonly ResourceId Phone = new("ps", "window", "phone");
    public static readonly ResourceId Item = new("counterpanels", "item", "reader");
    public WindowExtension() : base("counterpanels", "ps") { }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, writer =>
        {
            writer.Register(new ItemDefinition(Item, ShapeGrid.SingleCell));
            writer.SetWindowBuilder(Item, item => new ItemHostedWindow(new Reader { Item = item }));
        });
        plan.OnPostRegister(BuiltInFlows.Scenes, writer =>
            writer.Scenes.Get<WindowScene>(SceneId).Extend(scene => scene.Windows.Register(Phone, () => new Reader())));
    }

    public sealed class WindowScene : IWindowScene
    {
        public WindowHost Windows { get; private set; }
        public void Mount(ItemRuntimeContext runtime) => Windows = new WindowHost(this);
        public void Unmount() => Windows.Dispose();
    }
    public sealed class Reader : IWindow, IWindowFocus, IUpdatable
    {
        public IGameItem Item;
        public int Mounted, Focused, Closed, Frames;
        public void Mount(WindowHost host) { Mounted++; }
        public void BringToFront() { Focused++; }
        public void Unmount() { Closed++; }
        public void OnUpdate(double elapsedSeconds) { Frames++; }
    }
}
