using System.Linq.Expressions;
using Lucene.Net.Linq.Clauses.Expressions;
using Lucene.Net.Linq.Util;

namespace Lucene.Net.Linq.Transformation.Visitors
{
    /// <summary>
    /// Takes the mark off a <see cref="SearchConditionExpression"/>: the query is on its way to Lucene.
    /// </summary>
    internal class SearchConditionVisitor : LuceneExpressionVisitor
    {
        protected override Expression VisitExtension(Expression expression)
        {
            return expression is SearchConditionExpression search ? Visit(search.Predicate) : base.VisitExtension(expression);
        }
    }
}
