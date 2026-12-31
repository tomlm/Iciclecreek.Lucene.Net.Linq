using System;
using System.Collections.Generic;
using System.Linq;
using Lucene.Net.Index;
using Lucene.Net.Linq.Mapping;
using Lucene.Net.Search;
using Lucene.Net.Util;

namespace Lucene.Net.Linq.Search
{
    /// <summary>
    /// Of the documents a query finds, those whose stored value is exactly a given string. The query has to
    /// find every document that holds the value; it may find others, which are read and left out.
    /// </summary>
    internal sealed class ExactValueFilter : Filter
    {
        private readonly Query candidates;
        private readonly string field;
        private readonly string value;
        private readonly ITextSearchMapping mapping;

        public ExactValueFilter(Query candidates, string field, string value, ITextSearchMapping mapping)
        {
            this.candidates = candidates;
            this.field = field;
            this.value = value;
            this.mapping = mapping;
        }

        public override DocIdSet GetDocIdSet(AtomicReaderContext context, IBits acceptDocs)
        {
            var found = new QueryWrapperFilter(candidates).GetDocIdSet(context, acceptDocs);

            return found == null ? null : new Verified(found, this, context.AtomicReader);
        }

        private bool HasValue(AtomicReader reader, int docId, ISet<string> fields)
        {
            var stored = reader.Document(docId, fields).GetFields(field);

            // A property that is not a collection is loaded from the first field.
            return (mapping.IsCollection ? stored : stored.Take(1))
                .Any(f => string.Equals(mapping.ReadValue(f), value, StringComparison.Ordinal));
        }

        public override bool Equals(object obj)
        {
            return obj is ExactValueFilter other && other.field == field && other.value == value
                && ReferenceEquals(other.mapping, mapping) && other.candidates.Equals(candidates);
        }

        public override int GetHashCode()
        {
            return unchecked(StringComparer.Ordinal.GetHashCode(field) * 31 + StringComparer.Ordinal.GetHashCode(value));
        }

        public override string ToString() => field + " is \"" + value + "\" among " + candidates;

        private sealed class Verified : FilteredDocIdSet
        {
            private readonly ExactValueFilter filter;
            private readonly AtomicReader reader;
            private readonly ISet<string> fields;

            public Verified(DocIdSet found, ExactValueFilter filter, AtomicReader reader)
                : base(found)
            {
                this.filter = filter;
                this.reader = reader;
                fields = new HashSet<string> { filter.field };
            }

            protected override bool Match(int docId) => filter.HasValue(reader, docId, fields);
        }
    }
}
