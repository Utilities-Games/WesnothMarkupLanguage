using System;
using System.Collections.Generic;

namespace WesnothMarkupLanguage
{
    // Expansion records cluster by output location, but their enclosing lines are
    // appended last. Bound each range of map entries so queries can skip entire
    // subtrees without assuming sorted offsets or changing the order of ties.
    internal sealed class ProvenanceIndex
    {
        private readonly IReadOnlyList<WmlSourceMapEntry> _entries;
        private readonly (int Start, int End)[] _bounds;

        internal ProvenanceIndex(IReadOnlyList<WmlSourceMapEntry> entries)
        {
            _entries = entries;
            _bounds = new (int, int)[entries.Count];
            Build(0, entries.Count);
        }

        private (int Start, int End) Build(int first, int end)
        {
            if (first == end) return (int.MaxValue, int.MinValue);
            int middle = first + (end - first) / 2;
            var entry = _entries[middle];
            var left = Build(first, middle);
            var right = Build(middle + 1, end);
            return _bounds[middle] = (
                Math.Min(entry.OutputStart, Math.Min(left.Start, right.Start)),
                Math.Max(entry.OutputStart + entry.OutputLength, Math.Max(left.End, right.End)));
        }

        internal WmlExpansionProvenance? Find(WmlSourceSpan? span)
        {
            if (span == null || span.Start < 0) return null;
            int start = span.Start;
            int end = start + Math.Max(1, span.Length);
            WmlSourceMapEntry? best = null;
            Search(0, _entries.Count);
            return best?.Provenance;

            void Search(int first, int limit)
            {
                if (first == limit) return;
                int middle = first + (limit - first) / 2;
                var bounds = _bounds[middle];
                if (bounds.End <= start || bounds.Start >= end) return;

                Search(first, middle);
                var entry = _entries[middle];
                if (entry.Provenance != null && entry.OutputLength > 0 &&
                    entry.OutputStart < end && entry.OutputStart + entry.OutputLength > start)
                {
                    int depth = entry.Provenance.ExpansionChain.Count;
                    int bestDepth = best?.Provenance?.ExpansionChain.Count ?? -1;
                    if (depth > bestDepth || (depth == bestDepth && entry.OutputLength < best!.OutputLength))
                        best = entry;
                }
                Search(middle + 1, limit);
            }
        }
    }
}
