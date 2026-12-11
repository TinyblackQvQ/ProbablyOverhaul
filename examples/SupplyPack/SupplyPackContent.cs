using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace SupplyPack;

#region content-mod-shell
public sealed class SupplyPackContent : ContentMod
{
    public SupplyPackContent() : base(SupplyIds.Source) { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        RegisterAssets(plan);
        RegisterAudio(plan);
        RegisterCategories(plan);
        RegisterItems(plan);
        PatchVanillaItems(plan);
        RegisterShopHost(plan);
    }
#endregion

    #region register-assets
    private static void RegisterAssets(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Assets, assets =>
        {
            // 单参数重载按约定路径读取：assets/drawable/items/field_ration.png
            assets.RegisterSprite(SupplyIds.RationSprite);

            // 需要自定义目录时传入相对于 Mod 根目录的显式路径
            assets.RegisterSprite(SupplyIds.RationAltSprite, "assets/drawable/custom_ration.png");

            // 别名直接复用目标精灵，不重复上传贴图
            assets.RegisterAlias(SupplyIds.RationAliasSprite, SupplyIds.RationSprite);

            // 登记自定义数据文件
            assets.RegisterFile(SupplyIds.BalanceTable, "assets/data/ration_balance.json");
        });
    }
    #endregion

    #region register-audio
    private static void RegisterAudio(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Audio, audio =>
        {
            audio.RegisterSound(SupplyIds.OpenSound, "assets/audio/ration_open.ogg");
        });
    }
    #endregion

    #region register-category
    private static void RegisterCategories(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Categories, categories =>
        {
            categories.RegisterCategory(SupplyIds.SupplyCategory);
        });
    }
    #endregion

    #region register-items
    private void RegisterItems(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            TextCatalog texts = items.Texts.ForSource(Source);
            RegisterInlineFallbackTexts(texts);

            TextRef name = texts.Bind(SupplyIds.RationItem, "name", "Field Ration Pack");
            TextRef description = texts.Bind(SupplyIds.RationItem, "description", "Shelf-stable shop rations.");
            TextRef titleText = texts.Bind(new(Source, "ui", "ration"), "panel_title", "Ration Status");
            TextRef remainingText = texts.Bind(new(Source, "ui", "ration"), "remaining", "Servings left: {0} / {1}");
            TextRef consumeText = texts.Bind(new(Source, "ui", "ration"), "consume", "Take One Serving");
            TextRef emptyText = texts.Bind(new(Source, "ui", "ration"), "empty", "Empty");

            var definition = new ItemDefinition(SupplyIds.RationItem, ShapeGrid.Rectangle(2, 1), builder =>
            {
                // 登记显式能力契约，外部与窗口通过 item.Get<IRationCharge>() 查询
                // 该实例同时实现 IItemStateComponent 与 IItemInfoProvider，由框架自动纳入存档与提示管线
                builder.Add<IRationCharge>(new FieldRationCharge(baseMaxCharges: 4, remainingText));
            })
            {
                DefaultName = "Field Ration Pack",
                DefaultUnitValue = 45,
                NameSource = _ => name.Value,
                DescriptionSource = _ => description.Value
            };

            definition.AddCategory(items.Categories.Get(SupplyIds.SupplyCategory));
            items.Register(definition);

            // 共享组件在同类物品实例间复用
            items.SetSharedComponent(SupplyIds.RationItem, new ShopSpriteReference(SupplyIds.RationSprite));
            items.SetSharedComponent<IShiftSupplyTag>(SupplyIds.RationItem, new ShiftSupplyTag("standard"));

            #region register-window
            items.SetWindowBuilder(
                SupplyIds.RationItem,
                item => RationWindowFactory.Build(item, titleText, remainingText, consumeText, emptyText));
            #endregion
        });
    }
    #endregion

    #region register-texts-code
    private static void RegisterInlineFallbackTexts(TextCatalog texts)
    {
        texts.Register("en", new Dictionary<string, string>
        {
            ["item/field_ration:name"] = "Field Ration Pack",
            ["item/field_ration:description"] = "Shelf-stable rations built for long shop shifts."
        });
        texts.Register("zh-CN", new Dictionary<string, string>
        {
            ["item/field_ration:name"] = "野战补给包",
            ["item/field_ration:description"] = "一份耐储存的守店口粮，可分多次取用。"
        });
    }
    #endregion

    #region patch-vanilla
    private static void PatchVanillaItems(RegistrationPlan plan)
    {
        plan.OnPostRegister(BuiltInFlows.Items, items =>
        {
            if (!items.Items.TryGet(SupplyIds.VanillaRedBeer, out ItemDefinition beer))
                return;

            beer.AddCategory(items.Categories.Get(SupplyIds.SupplyCategory));
            beer.DefaultUnitValue += 5;

            // 为每个新建实例追加初始化逻辑（读档还原时跳过）
            beer.Extend(builder =>
            {
                if (builder.TryGet<IRationCharge>(out var charge))
                    charge.MaxCharges.SetModifier("supplypack:bonus", 1);
            });
        });
    }
    #endregion

    #region register-shop-host
    private static void RegisterShopHost(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            items.OnShopCreated(shop =>
            {
                var ledger = new ShopSupplyLedger();
                shop.Set<ISupplyLedger>(ledger);

                // 运行期从宿主按精确契约类型取出扩展服务
                if (shop.TryGet<ISupplyLedger>(out var current))
                    current.RecordRestock(1);
            });
        });
    }
    #endregion
}
