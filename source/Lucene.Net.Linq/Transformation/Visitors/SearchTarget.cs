using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using Lucene.Net.Linq.Clauses.Expressions;
using Lucene.Net.Linq.Mapping;
using Remotion.Linq.Clauses.Expressions;

namespace Lucene.Net.Linq.Transformation.Visitors
{
    /// <summary>
    /// The field a search method like <c>x.Name.AllMatch("a")</c> or <c>x.AllMatch("a")</c> is called on.
    /// </summary>
    internal sealed class SearchTarget
    {
        private SearchTarget(string propertyName, IFieldMappingInfo mapping, float boost)
        {
            PropertyName = propertyName;
            Mapping = mapping;
            Boost = boost;
        }

        public string PropertyName { get; }

        /// <summary><c>null</c> when nothing maps the property.</summary>
        public IFieldMappingInfo Mapping { get; }

        public string FieldName => Mapping?.FieldName ?? PropertyName;

        /// <summary>The boost given to the property itself: <c>x.Name.Boost(2).AllMatch("a")</c>.</summary>
        public float Boost { get; }

        /// <summary>
        /// Reads the target from the expression rather than from the overload that was called: for a
        /// <c>List&lt;string&gt;</c> property C# prefers the overload meant for the document itself.
        /// </summary>
        public static SearchTarget Resolve(MethodCallExpression call, IFieldMappingInfoProvider mappings, string defaultSearchProperty)
        {
            var target = call.Arguments[0];
            var boost = 1f;

            while (true)
            {
                if (target is UnaryExpression unary && (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.TypeAs))
                {
                    target = unary.Operand;
                }
                else if (target is MethodCallExpression inner && inner.Method.DeclaringType == typeof(LuceneMethods)
                    && inner.Method.Name == nameof(LuceneMethods.Boost) && inner.Arguments[1] is ConstantExpression factor)
                {
                    boost *= (float) factor.Value;
                    target = inner.Arguments[0];
                }
                else
                {
                    break;
                }
            }

            string propertyName;

            if (target is QuerySourceReferenceExpression)
            {
                propertyName = defaultSearchProperty ?? throw new InvalidOperationException(
                    "Cannot use " + call.Method.Name + "() on the document without a default search property. " +
                    "Either call it on a specific string property, or mark a property with [Field(Default = true)].");
            }
            else if (target is LuceneQueryFieldExpression field)
            {
                // x.AnyField(), the one field that is already translated when these methods are.
                propertyName = field.FieldName;
            }
            else if (target is MemberExpression member && StripConvert(member.Expression) is QuerySourceReferenceExpression)
            {
                propertyName = member.Member.Name;
            }
            else
            {
                throw new NotSupportedException(call.Method.Name + "() must be called on a mapped property or on the document itself: " + call);
            }

            return new SearchTarget(propertyName, FindMapping(mappings, propertyName), boost);
        }

        private static Expression StripConvert(Expression expression)
        {
            while (expression is UnaryExpression unary && (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.TypeAs))
            {
                expression = unary.Operand;
            }

            return expression;
        }

        private static IFieldMappingInfo FindMapping(IFieldMappingInfoProvider mappings, string propertyName)
        {
            try
            {
                return mappings?.GetMappingInfo(propertyName);
            }
            catch (KeyNotFoundException)
            {
                return null;
            }
        }

        public static T Evaluate<T>(Expression expression)
        {
            return expression is ConstantExpression constant
                ? (T) constant.Value
                : Expression.Lambda<Func<T>>(expression).Compile()();
        }
    }
}
