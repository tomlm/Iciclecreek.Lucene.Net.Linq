using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Lucene.Net.Analysis;
using Lucene.Net.Linq.Clauses.Expressions;
using Lucene.Net.Linq.Mapping;
using Lucene.Net.Linq.Search;

namespace Lucene.Net.Linq.Transformation.Visitors
{
    /// <summary>
    /// Detects calls to <see cref="LuceneMethods.Query{T}(T, string)"/> and
    /// <see cref="LuceneMethods.Query(string, string)"/> and transforms them
    /// into <see cref="LuceneQueryExpression"/> nodes by parsing the query
    /// string with a <see cref="FieldMappingQueryParser"/>.
    /// </summary>
    internal class QueryMethodCallVisitor : MethodInfoMatchingVisitor
    {
        private static readonly MethodInfo QueryStringMethod =
            Util.Reflection.MethodOf<bool>(() => LuceneMethods.Query(null, null));

        private static readonly MethodInfo QueryObjectMethod =
            typeof(LuceneMethods).GetMethods()
                .First(m => m.Name == "Query" && m.IsGenericMethod);

        private readonly IFieldMappingInfoProvider mappings;
        private readonly Analyzer analyzer;
        private readonly string defaultSearchProperty;

        internal QueryMethodCallVisitor(IFieldMappingInfoProvider mappings, Analyzer analyzer, string defaultSearchProperty)
        {
            AddMethod(QueryStringMethod);
            AddMethod(QueryObjectMethod);
            this.mappings = mappings;
            this.analyzer = analyzer;
            this.defaultSearchProperty = defaultSearchProperty;
        }

        protected override Expression VisitSupportedMethodCallExpression(MethodCallExpression expression)
        {
            var target = SearchTarget.Resolve(expression, mappings, defaultSearchProperty);
            var queryText = SearchTarget.Evaluate<string>(expression.Arguments[1]);

            if (string.IsNullOrEmpty(queryText))
            {
                throw new InvalidOperationException(
                    "Query() requires a non-null, non-empty query text.");
            }

            var parser = new FieldMappingQueryParser(Lucene.Net.Util.LuceneVersion.LUCENE_48, target.PropertyName, analyzer, mappings)
            {
                AcceptIndexedFieldNames = true
            };
            parser.UseOperatorOfDefaultProperty();

            var query = parser.Parse(queryText);

            return new LuceneQueryExpression(target.Boost == 1f ? query : query.WithBoost(target.Boost));
        }
    }
}
