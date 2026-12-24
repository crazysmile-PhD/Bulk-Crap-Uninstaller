/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Collections;
using System.Collections.Generic;

namespace UninstallTools.Junk.Confidence
{
    public sealed class ConfidenceCollection : IEnumerable<ConfidenceRecord>
    {
        private readonly List<ConfidenceRecord> _items = new();

        internal ConfidenceCollection()
        {
        }

        private bool _owns;
        private bool _ambiguous;

        public IEnumerable<ConfidenceRecord> ConfidenceParts => _items;
        public int RawConfidence { get; private set; }
        internal bool HasDirectEvidence => _owns && !_ambiguous;

        // Names and directory shape alone are leads for manual review.
        // They must never become recommended just by accumulating bonuses.
        public ConfidenceLevel Level => RawConfidence switch
        {
            _ when _items.Count == 0 => ConfidenceLevel.Unknown,
            < 0 => ConfidenceLevel.Bad,
            < 2 => ConfidenceLevel.Questionable,
            _ when !HasDirectEvidence => ConfidenceLevel.Questionable,
            < 5 => ConfidenceLevel.Good,
            _ => ConfidenceLevel.VeryGood
        };

        internal void Add(int value) => Add(new ConfidenceRecord(value));

        internal void Add(ConfidenceRecord value)
        {
            _items.Add(value);
            RawConfidence += value.Change;
            _owns |= value.ConfirmsOwnership;
            _ambiguous |= value.Ambiguous;
        }

        internal void AddRange(IEnumerable<ConfidenceRecord> values)
        {
            foreach (var value in values)
                if (!_items.Contains(value)) Add(value);
        }

        public IEnumerator<ConfidenceRecord> GetEnumerator() => _items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
