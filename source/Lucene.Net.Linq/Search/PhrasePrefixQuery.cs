using System;
using System.Collections.Generic;
using System.Linq;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Util;

namespace Lucene.Net.Linq.Search
{
    /// <summary>
    /// A phrase whose last word is a prefix. The words it can stand for are read from the index when
    /// the query is rewritten, all of them: a short prefix on a large index is slow, but misses nothing.
    /// </summary>
    internal sealed class PhrasePrefixQuery : Query
    {
        private readonly string field;
        private readonly IReadOnlyList<AnalyzedPosition> positions;

        /// <param name="field">The field to search.</param>
        /// <param name="positions">The words of the phrase, at least one position.</param>
        public PhrasePrefixQuery(string field, IReadOnlyList<AnalyzedPosition> positions)
        {
            this.field = field;
            this.positions = positions;
        }

        public override Query Rewrite(IndexReader reader)
        {
            var prefixes = positions[positions.Count - 1];
            Query rewritten;

            if (positions.Count == 1)
            {
                var any = new BooleanQuery(true);
                foreach (var prefix in prefixes.Terms) any.Add(new PrefixQuery(new Term(field, prefix)), Occur.SHOULD);
                rewritten = any;
            }
            else
            {
                var expanded = prefixes.Terms.SelectMany(p => Expand(reader, p)).Distinct().ToArray();
                if (expanded.Length == 0) return new BooleanQuery();

                var phrase = new MultiPhraseQuery();
                foreach (var position in positions.Take(positions.Count - 1))
                {
                    phrase.Add(position.Terms.Select(t => new Term(field, t)).ToArray(), position.Position);
                }
                phrase.Add(expanded, prefixes.Position);
                rewritten = phrase;
            }

            rewritten.Boost = Boost;
            return rewritten;
        }

        private IEnumerable<Term> Expand(IndexReader reader, string prefix)
        {
            var terms = MultiFields.GetTerms(reader, field);
            if (terms == null) yield break;

            var start = new BytesRef(prefix);
            var enumerator = terms.GetEnumerator();
            if (enumerator.SeekCeil(start) == TermsEnum.SeekStatus.END) yield break;

            do
            {
                if (!StringHelper.StartsWith(enumerator.Term, start)) yield break;
                yield return new Term(field, BytesRef.DeepCopyOf(enumerator.Term));
            }
            while (enumerator.MoveNext());
        }

        public override string ToString(string defaultField)
        {
            var words = string.Join(" ", positions.Select(p => p.Terms.Count == 1 ? p.Terms[0] : "(" + string.Join(" ", p.Terms) + ")"));
            return (field == defaultField ? "" : field + ":") + "\"" + words + "*\"" + ToStringUtils.Boost(Boost);
        }

        public override bool Equals(object obj)
        {
            return base.Equals(obj) && obj is PhrasePrefixQuery other && other.field == field
                && other.positions.Count == positions.Count
                && other.positions.Zip(positions, (a, b) => a.Position == b.Position && a.Terms.SequenceEqual(b.Terms)).All(same => same);
        }

        public override int GetHashCode()
        {
            return positions.SelectMany(p => p.Terms).Aggregate(base.GetHashCode() ^ StringComparer.Ordinal.GetHashCode(field),
                (hash, term) => unchecked(hash * 31 + StringComparer.Ordinal.GetHashCode(term)));
        }
    }
}
