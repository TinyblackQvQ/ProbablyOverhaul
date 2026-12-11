using System.Collections.Generic;
using ProbablyOverhaul.I18n;

namespace SupplyPack;

public static class InlineFallbackTexts
{
    public static void Register(TextCatalog texts)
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
}
