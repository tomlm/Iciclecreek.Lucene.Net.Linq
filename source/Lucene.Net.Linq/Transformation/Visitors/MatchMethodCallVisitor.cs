using System;
using System.Linq;
using System.Linq.Expressions;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Core;
using Lucene.Net.Index;
using Lucene.Net.Linq.Analysis;
using Lucene.Net.Linq.Clauses.Expressions;
using Lucene.Net.Linq.Mapping;
using Lucene.Net.Linq.Search;
using Lucene.Net.Linq.Util;
using Lucene.Net.Search;
using Lucene.Net.Util;
using Microsoft.Extensions.Logging;

namespace Lucene.Net.Linq.Transformation.Visitors
{
    /// <summary>
    /// Turns <c>AllMatch</c>, <c>AnyMatch</c>, <c>PhraseMatch</c>, <c>PhrasePrefixMatch</c>,
    /// <c>FuzzyMatch</c> and <c>ExactMatch</c> into queries, from the terms the field's analyzer makes of the text.
    /// No query syntax is involved, so any text can be searched for as it is.
    /// </summary>
    internal class MatchMethodCallVisitor : MethodInfoMatchingVisitor
    {
        private static readonly string[] Names =
        {
            nameof(LuceneMethods.AllMatch), nameof(LuceneMethods.AnyMatch), nameof(LuceneMethods.PhraseMatch),
            nameof(LuceneMethods.PhrasePrefixMatch), nameof(LuceneMethods.FuzzyMatch), nameof(LuceneMethods.ExactMatch)
        };

        /// <summary>Enough words to narrow the documents by, well below the clause limit of a BooleanQuery.</summary>
        private const int MaxExactWords = 64;

        private static readonly ILogger Log = Logging.CreateLogger<MatchMethodCallVisitor>();

        private static readonly Analyzer Verbatim = new KeywordAnalyzer();

        private readonly IFieldMappingInfoProvider mappings;
        private readonly Analyzer analyzer;
        private readonly string defaultSearchProperty;

        internal MatchMethodCallVisitor(IFieldMappingInfoProvider mappings, Analyzer analyzer, string defaultSearchProperty)
        {
            foreach (var method in typeof(LuceneMethods).GetMethods().Where(m => Names.Contains(m.Name)))
            {
                AddMethod(method);
            }

            this.mappings = mappings;
            this.analyzer = analyzer;
            this.defaultSearchProperty = defaultSearchProperty;
        }

        protected override Expression VisitSupportedMethodCallExpression(MethodCallExpression expression)
        {
            var name = expression.Method.Name;
            var target = SearchTarget.Resolve(expression, mappings, defaultSearchProperty);
            var text = SearchTarget.Evaluate<string>(expression.Arguments[1]);
            var option = expression.Arguments.Count > 2 ? SearchTarget.Evaluate<int>(expression.Arguments[2]) : (int?) null;

            var exact = name == nameof(LuceneMethods.ExactMatch);

            if (exact && text == null)
            {
                throw new ArgumentNullException("value", "ExactMatch() requires a value. To find documents without one, use == null.");
            }

            if (!exact && string.IsNullOrEmpty(text))
            {
                throw new ArgumentException(name + "() requires a non-null, non-empty text.", nameof(text));
            }

            if (target.Mapping == null)
            {
                throw new NotSupportedException(name + "() cannot search " + target.PropertyName + ": it is not a mapped property.");
            }

            var mapping = target.Mapping as ITextSearchMapping;

            if (mapping != null && !mapping.IsSearchableText)
            {
                throw new NotSupportedException(name + "() cannot search " + target.PropertyName + ": it is not an indexed string or collection of strings.");
            }

            // An untokenized field holds its values as written even when the provider has an analyzer of its own.
            var fieldAnalyzer = mapping != null && mapping.IsVerbatim ? Verbatim : analyzer;
            var query = exact ? CreateExactQuery(target, mapping, text, fieldAnalyzer) : CreateQuery(name, target.FieldName, text, option, fieldAnalyzer) ?? new BooleanQuery();

            query.Boost *= target.Boost;

            return new LuceneQueryExpression(query.AsRequiredClause());
        }

        /// <summary>The query, or <c>null</c> when analysis leaves nothing of the text.</summary>
        private static Query CreateQuery(string name, string field, string text, int? option, Analyzer analyzer)
        {
            switch (name)
            {
                case nameof(LuceneMethods.AllMatch):
                    return new QueryBuilder(analyzer).CreateBooleanQuery(field, text, Occur.MUST);

                case nameof(LuceneMethods.AnyMatch):
                    return new QueryBuilder(analyzer).CreateBooleanQuery(field, text, Occur.SHOULD);

                case nameof(LuceneMethods.PhraseMatch):
                    var slop = option ?? 0;
                    if (slop < 0) throw new ArgumentOutOfRangeException(nameof(slop), slop, "PhraseMatch() requires a slop of 0 or more.");
                    return new QueryBuilder(analyzer).CreatePhraseQuery(field, text, slop);

                case nameof(LuceneMethods.PhrasePrefixMatch):
                    var positions = AnalyzedPosition.Analyze(analyzer, field, text);
                    return positions.Count == 0 ? null : new PhrasePrefixQuery(field, positions);

                case nameof(LuceneMethods.FuzzyMatch):
                    return CreateFuzzyQuery(field, text, option ?? 2, analyzer);

                default:
                    throw new NotSupportedException("Method " + name + " is not supported.");
            }
        }

        private static Query CreateExactQuery(SearchTarget target, ITextSearchMapping mapping, string value, Analyzer analyzer)
        {
            if (mapping == null)
            {
                throw new NotSupportedException("ExactMatch() cannot compare " + target.PropertyName + ": its custom mapping does not say how values are stored.");
            }

            var field = target.FieldName;

            if (!mapping.IsConverted && IndexesValuesAsWritten(field, analyzer))
            {
                return new ConstantScoreQuery(new TermQuery(new Term(field, value)));
            }

            if (!mapping.IsStored)
            {
                throw new NotSupportedException(
                    "ExactMatch() cannot compare " + target.PropertyName + ": its values are not stored, and the index holds only what the analyzer made of them. " +
                    "Store the field, or index it with IndexMode.NotAnalyzed.");
            }

            return new ConstantScoreQuery(new ExactValueFilter(FindCandidates(target, mapping, value, analyzer), field, value, mapping));
        }

        private static bool IndexesValuesAsWritten(string field, Analyzer analyzer)
        {
            while (analyzer is PerFieldAnalyzer perField) analyzer = perField[field];

            // The exact type: a subclass could change the terms.
            return analyzer != null && analyzer.GetType() == typeof(KeywordAnalyzer);
        }

        /// <summary>
        /// A query that finds every document holding <paramref name="value"/>, and as few others as it can.
        /// The same text gives the same terms, so such a document has all of them.
        /// </summary>
        private static Query FindCandidates(SearchTarget target, ITextSearchMapping mapping, string value, Analyzer analyzer)
        {
            // What a converter reads from the index as this value need not be the text it writes for it.
            var terms = mapping.IsConverted
                ? new string[0]
                : AnalyzedPosition.Analyze(analyzer, target.FieldName, value).SelectMany(p => p.Terms).Distinct().Take(MaxExactWords).ToArray();

            if (terms.Length == 0)
            {
                Log.LogWarning("ExactMatch on {Property}: the index has no terms for the value, so the stored value of every document is compared.", target.PropertyName);
                return new MatchAllDocsQuery();
            }

            var all = new BooleanQuery(true);
            foreach (var term in terms) all.Add(new TermQuery(new Term(target.FieldName, term)), Occur.MUST);
            return all;
        }

        private static Query CreateFuzzyQuery(string field, string text, int maxEdits, Analyzer analyzer)
        {
            if (maxEdits < 0 || maxEdits > 2)
            {
                throw new ArgumentOutOfRangeException(nameof(maxEdits), maxEdits, "FuzzyMatch() allows 0, 1 or 2 edits.");
            }

            var all = new BooleanQuery();

            foreach (var position in AnalyzedPosition.Analyze(analyzer, field, text))
            {
                // A FuzzyQuery scores closer words higher, but searches for a limited number of words, the closest ones,
                // and would miss the documents of the others silently. So it only ranks, and a filter, which has no
                // such limit and no score, decides what is found.
                var found = new BooleanQuery(true);
                var ranked = new BooleanQuery(true) { { found, Occur.MUST } };

                foreach (var term in position.Terms)
                {
                    found.Add(new FuzzyQuery(new Term(field, term), maxEdits)
                    {
                        MultiTermRewriteMethod = MultiTermQuery.CONSTANT_SCORE_FILTER_REWRITE,
                        Boost = 0f
                    }, Occur.SHOULD);

                    ranked.Add(new FuzzyQuery(new Term(field, term), maxEdits, 0, BooleanQuery.MaxClauseCount, true), Occur.SHOULD);
                }

                all.Add(ranked, Occur.MUST);
            }

            return all.Clauses.Count == 0 ? null : all;
        }
    }
}
