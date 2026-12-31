using System;
using System.Linq;
using System.Linq.Expressions;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Core;
using Lucene.Net.Index;
using Lucene.Net.Linq.Clauses.Expressions;
using Lucene.Net.Linq.Mapping;
using Lucene.Net.Linq.Search;
using Lucene.Net.Search;
using Lucene.Net.Util;

namespace Lucene.Net.Linq.Transformation.Visitors
{
    /// <summary>
    /// Turns <c>AllMatch</c>, <c>AnyMatch</c>, <c>PhraseMatch</c>, <c>PhrasePrefixMatch</c> and
    /// <c>FuzzyMatch</c> into queries, from the terms the field's analyzer makes of the text.
    /// No query syntax is involved, so any text can be searched for as it is.
    /// </summary>
    internal class MatchMethodCallVisitor : MethodInfoMatchingVisitor
    {
        private static readonly string[] Names =
        {
            nameof(LuceneMethods.AllMatch), nameof(LuceneMethods.AnyMatch), nameof(LuceneMethods.PhraseMatch),
            nameof(LuceneMethods.PhrasePrefixMatch), nameof(LuceneMethods.FuzzyMatch)
        };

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

            if (string.IsNullOrEmpty(text))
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
            var query = CreateQuery(name, target.FieldName, text, option, fieldAnalyzer) ?? new BooleanQuery();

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

        private static Query CreateFuzzyQuery(string field, string text, int maxEdits, Analyzer analyzer)
        {
            if (maxEdits < 0 || maxEdits > 2)
            {
                throw new ArgumentOutOfRangeException(nameof(maxEdits), maxEdits, "FuzzyMatch() allows 0, 1 or 2 edits.");
            }

            var all = new BooleanQuery();

            foreach (var position in AnalyzedPosition.Analyze(analyzer, field, text))
            {
                var any = new BooleanQuery(true);

                foreach (var term in position.Terms)
                {
                    // By default only the 50 closest words of the index are searched for, which would miss documents silently.
                    any.Add(new FuzzyQuery(new Term(field, term), maxEdits, 0, BooleanQuery.MaxClauseCount, true), Occur.SHOULD);
                }

                all.Add(any, Occur.MUST);
            }

            return all.Clauses.Count == 0 ? null : all;
        }
    }
}
