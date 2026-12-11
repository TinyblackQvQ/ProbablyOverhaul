using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

internal sealed class AugBuyerDialogue
{
    private readonly TextRef[] speakers, budgets;
    private readonly TextRef subject;
    private readonly TextRef[][][] groups;
    internal TextRef Civilian => speakers[2];

    internal AugBuyerDialogue(DefinitionWriter<CustomerDefinition> writer,ResourceId id)
    {
        TextRef Bind(string field) => writer.Texts.Bind(id,field);
        subject = Bind("request");
        speakers = Array.ConvertAll(new[]{"upper","market","lower"},Bind);
        budgets = new TextRef[6];
        for (int i=0; i<budgets.Length; i++) budgets[i]=Bind("budget_"+i);
        // Ordinary, clean, one verbal tell, two tells, a verbal tell plus a budget tell, and overt.
        int[] counts = {2,2,5,4,4,2};
        groups = new TextRef[counts.Length][][];
        for (int group=0;group<counts.Length;group++)
        {
            groups[group] = new TextRef[counts[group]][];
            for (int i=0;i<counts[group];i++)
            {
                var lines = groups[group][i] = new TextRef[group==5?3:2];
                for (int line=0;line<lines.Length;line++) lines[line]=Bind($"request_{group}_{i}_{line}");
            }
        }
    }
    internal void Attach(ShopVisit visit,int tier,int faction)
    {
        visit.DisplayName = speakers[faction];
        var data=visit.Data;
        bool showBudget = (bool)(data["showBudget"] ??= GameplayRandom.Current.Next(2)==0);
        bool budgetTell = (bool)(data["budgetTell"] ??= showBudget && GameplayRandom.Current.Next(2)==0 && tier is 2 or 3);
        int group=tier switch {1=>0,2=>budgetTell?1:2,3=>budgetTell?4:3,_=>5};
        var lines=groups[group][(int)(data["script"] ??= GameplayRandom.Current.Next(groups[group].Length))];
        int budgetLine = (int)(data["budgetLine"] ??= GameplayRandom.Current.Next(3)+(budgetTell?3:0));
        long openingBudget = (long)(data["openingBudget"] ??= visit.Get<VisitTrading>().Budget ?? 0);
        int length = lines.Length+(tier!=4 && showBudget?1:0);
        visit.Set<IConversation>(new Conversation("0",cursor =>
        {
            int i=int.Parse(cursor,CultureInfo.InvariantCulture);
            string line=i==lines.Length ? budgets[budgetLine].Format(openingBudget) :
                lines[i].Format(i==2 ? (object)openingBudget : subject.Value);
            return new DialogueLine(speakers[faction],line,i+1<length?(i+1).ToString(CultureInfo.InvariantCulture):null);
        },true));
    }
}
