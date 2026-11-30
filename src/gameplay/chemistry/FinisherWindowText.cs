using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;

namespace ProbablyOverhaul.Chemistry;

internal static class FinisherWindowText
{
    internal static void Add(ItemWriter writer, LaboratoryText texts)
    {
        var machine = StockItem.Item("chem_finisher");
        var catalog = writer.Texts.ForSource(machine.Source);
        var english = new Dictionary<string, string>();
        var chinese = new Dictionary<string, string>();

        void Field(string name, string en, string zh)
        {
            var text = catalog.Bind(machine, name, en);
            texts.Set(name, text);
            english.Add(text.LocalKey, en);
            chinese.Add(text.LocalKey, zh);
        }

        Field("recipes", "Product recipes", "成品配方");
        Field("match", "Match liquid", "匹配液体");
        Field("all_categories", "All categories", "全部分类");
        Field("product", "Product", "成品");
        Field("volume", "Liquid per unit", "每份耗液");
        Field("base_value", "Base price", "基础价");
        Field("name", "Name", "名称");
        Field("preview", "Expected output", "预计成品");
        Field("purity", "Purity", "纯度");
        Field("unit_value", "Unit price", "单价");
        Field("total_value", "Total {0}", "总价 {0}");
        Field("produce_count", "Output {0}", "输出 {0} 份");
        Field("produce_all", "Output all", "全部输出");
        Field("no_bottle", "Insert a container", "请放入容器");
        Field("empty", "Container is empty", "容器已空");
        Field("output_full", "No room in output tray", "输出区空间不足");

        catalog.Register("en", english);
        catalog.Register("zh", chinese);
    }
}
