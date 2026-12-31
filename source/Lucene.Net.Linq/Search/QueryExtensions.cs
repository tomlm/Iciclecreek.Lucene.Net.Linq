using System.Linq;
using Lucene.Net.Search;

namespace Lucene.Net.Linq.Search
{
    internal static class QueryExtensions
    {
        /// <summary>
        /// A query of only prohibited clauses, like <c>-field:a</c>, means everything except them, but matches
        /// nothing once it is nested. Gives it the match-all clause it gets as a whole query
        /// (see <c>QueryBuildingExpressionVisitor.Query</c>).
        /// </summary>
        public static Query WithMatchAll(this Query query)
        {
            var booleanQuery = query as BooleanQuery;

            if (booleanQuery == null || !booleanQuery.GetClauses().All(c => c.Occur == Occur.MUST_NOT))
            {
                return query;
            }

            booleanQuery = (BooleanQuery) booleanQuery.Clone();
            booleanQuery.Add(new MatchAllDocsQuery(), Occur.SHOULD);

            return booleanQuery;
        }

        /// <summary>
        /// The query as the one required clause of another, so that neither its boost nor its being empty
        /// is lost when it is combined with other conditions.
        /// </summary>
        public static Query AsRequiredClause(this Query query) => new BooleanQuery { { query, Occur.MUST } };

        /// <summary>A copy of the query with its score multiplied by <paramref name="boost"/>.</summary>
        public static Query WithBoost(this Query query, float boost)
        {
            var boosted = (Query) query.WithMatchAll().Clone();
            boosted.Boost *= boost;
            return boosted.AsRequiredClause();
        }
    }
}
