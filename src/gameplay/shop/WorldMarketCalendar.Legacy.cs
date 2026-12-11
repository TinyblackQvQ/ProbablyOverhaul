using System.Collections;
using System.Collections.Generic;

namespace ProbablyOverhaul.Shop;

public sealed partial class WorldMarketCalendar
{
    // Original public view. Both views read the same list of occurrences.
    public IReadOnlyList<Entry> Entries { get; }
    public readonly struct Entry
    {
        private readonly MarketOccurrence occurrence;
        internal Entry(MarketOccurrence occurrence) => this.occurrence = occurrence;
        public MarketEventDefinition Definition => occurrence.Definition;
        public bool Announced => occurrence.Announced;
        public int Start => occurrence.Start;
        public long End => occurrence.End;
        public string Description(bool newspaper = false) => occurrence.Description(newspaper);
    }

    private sealed class EntryList : IReadOnlyList<Entry>
    {
        private readonly IReadOnlyList<MarketOccurrence> occurrences;
        internal EntryList(IReadOnlyList<MarketOccurrence> occurrences) => this.occurrences = occurrences;
        public int Count => occurrences.Count;
        public Entry this[int index] => new(occurrences[index]);
        public IEnumerator<Entry> GetEnumerator()
        {
            foreach (var occurrence in occurrences) yield return new Entry(occurrence);
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
