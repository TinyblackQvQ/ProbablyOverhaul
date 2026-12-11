using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class ShopServiceAccess : Components.IComponent
{
    public event Action NetworkServicesRequested;
    internal void OpenNetworkServices() => NetworkServicesRequested?.Invoke();
    private readonly ShopSession shop;
    internal ShopServiceAccess(ShopSession shop) => this.shop = shop;
    private readonly Dictionary<ResourceId, bool> introducedServices = new();
    public void IntroduceService(ResourceId service)
    {
        shop.RequireAccess();
        if (service.Kind != "store_service") throw new ArgumentException("Expected a store service.");
        introducedServices[service] = true;
    }
    public bool IsServiceIntroduced(ResourceId service) => introducedServices.ContainsKey(service);
    public bool IsServiceUnlocked(ResourceId service) => introducedServices.TryGetValue(service, out var enabled) && enabled;
    public void SetServiceUnlocked(ResourceId service, bool value)
    {
        shop.RequireAccess();
        if (!IsServiceIntroduced(service)) throw new InvalidOperationException("Introduce the service first.");
        introducedServices[service] = value;
    }

    internal void WriteIntroductions(JObject data)
    {
        if (introducedServices.Count == 0) return;
        var state = new JObject();
        foreach (var entry in introducedServices) state[entry.Key.FullId] = entry.Value;
        data["introducedServices"] = state;
    }
    internal void ReadIntroductions(JObject data)
    {
        introducedServices.Clear();
        if (data["introducedServices"] == null) return;
        if (data["introducedServices"] is not JObject state) throw new ArgumentException("Invalid store services.");
        foreach (var entry in state.Properties())
        {
            var id = ResourceId.Parse(entry.Name);
            if (id.Kind != "store_service" || entry.Value.Type != JTokenType.Boolean) throw new ArgumentException("Invalid store service.");
            introducedServices.Add(id, (bool)entry.Value);
        }
    }
}
