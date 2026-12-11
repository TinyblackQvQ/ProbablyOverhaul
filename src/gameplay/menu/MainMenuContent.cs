using ProbablyOverhaul.Content;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

internal static class MainMenuContent
{
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Settings, context => {
            var group = context.RegisterSettingGroup("scene_prototype");
            context.RegisterSetting("scene_prototype/volume", AudioListener.volume,
                value => AudioListener.volume = value, group, validate: value => value >= 0 && value <= 1);
            context.RegisterSetting("scene_prototype/show_help", true, group: group);
        });
        ConfigureScenes(plan);
    }

    internal static void ConfigureScenes(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Scenes, context =>
        {
            context.Register(new SceneDefinition<MainMenuScene>(UnitySceneApplication.MainMenuId, () => new MainMenuScene()));
            var shop = new SceneDefinition<UnityShopScene>(ShopSession.StoreScene, () => new UnityShopScene());
            var categories = context.Categories;
            shop.Extend(scene =>
            {
                var resources = scene.ViewResources;
                var art = resources.ArrestArtwork;
                if (art.Lead && art.Partner && art.Glass) resources.Arrest = new CounterArrestView(art.Lead,art.Partner,art.Glass,art.Closed);
            });
            shop.Extend(scene => ShopWindows.RegisterDefaults(scene, categories));
            context.Register(shop);
        });
    }
}
