using System;
using System.Linq.Expressions;
using System.Reflection;
using Lucene.Net.Linq.Clauses.Expressions;
using Remotion.Linq.Clauses.Expressions;
using Lucene.Net.Linq.Util;

namespace Lucene.Net.Linq.Transformation.Visitors
{
    /// <summary>
    /// Replaces MemberExpression instances like [QuerySourceReferenceExpression].PropertyName with <c ref="LuceneQueryFieldExpression"/>
    /// </summary>
    internal class QuerySourceReferencePropertyTransformingVisitor : LuceneExpressionVisitor
    {
        private MemberExpression parent;
        private LuceneQueryFieldExpression queryField;

        protected override Expression VisitMember(MemberExpression expression)
        {
            // The member the query source is reached through, while inside it (Convert(r).Name: r is reached inside
            // .Name); the one outside it again after, so a member visited earlier is never taken for a later one.
            var outer = parent;
            parent = expression;
            try
            {
                var result = base.VisitMember(expression);

                return queryField ?? result;
            }
            finally
            {
                parent = outer;
            }
        }

        protected override Expression VisitQuerySourceReference(QuerySourceReferenceExpression expression)
        {
            if (parent == null)
            {
                // The item itself, not one of its properties: an argument to a method (IsDue(r)), say. No field names it.
                throw new NotSupportedException(
                    $"The query's item '{expression.ReferencedQuerySource.ItemName}' is used by itself, not through one of its properties " +
                    "(passed to a method, say), so no field of the index names it. A search can only compare the item's properties " +
                    "with values: write the condition with them (r.Name == \"x\").");
            }

            var propertyInfo = parent.Member as PropertyInfo;

            if (propertyInfo == null)
            {
                throw new NotSupportedException("Only MemberExpression of type PropertyInfo may be used on QuerySourceReferenceExpression.");
            }

            var propertyType = propertyInfo.PropertyType;
            if (propertyType.IsEnum)
            {
                propertyType = Enum.GetUnderlyingType(propertyType);
            }

            queryField = new LuceneQueryFieldExpression(propertyType, propertyInfo.Name);
            return base.VisitQuerySourceReference(expression);
        }
    }
}