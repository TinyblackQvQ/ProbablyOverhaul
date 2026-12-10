using ProbablyOverhaul.Components;
namespace ProbablyOverhaul.Events {
 public interface IEventSource<T>{}
 public sealed class EventBus { public sealed class EventChannel<T>:IEventSource<T> { public EventChannel(Action<Exception> report){} public void Publish(T item){} } }
}
namespace ProbablyOverhaul.Items {
 public enum ItemLifecycle { Alive }
 public interface IGameItem{ItemLifecycle Lifecycle{get;}}
 public interface IItemComponent:IComponent{}
 public interface ISharableComponent:IItemComponent{}
}
namespace ProbablyOverhaul.Trading { public sealed class TradePriceLine{} }
namespace ProbablyOverhaul.Runtime { public sealed class ItemRuntimeContext { public void RequireMainThread() {} } }
namespace ProbablyOverhaul.Players {
 public sealed class PlayerPropertyKey<T> {}
 public sealed class PropertiesForTest {
  public ModifiableProperty<int> Cash {get;}=new(10,(a,b)=>a+b);
  public IWritableBaseProperty<T> GetProperty<T>(PlayerPropertyKey<T> key)=>(IWritableBaseProperty<T>)(object)Cash;
 }
 public sealed class Player { public PropertiesForTest Properties {get;}=new(); }
}
