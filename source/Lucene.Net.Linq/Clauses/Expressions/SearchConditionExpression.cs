using System;
using System.Linq.Expressions;

namespace Lucene.Net.Linq.Clauses.Expressions
{
    /// <summary>
    /// Marks the condition of a <see cref="LuceneMethods.Search{T}"/> as one that only Lucene may run.
    /// </summary>
    internal class SearchConditionExpression : Expression
    {
        internal SearchConditionExpression(Expression predicate)
        {
            Predicate = predicate;
        }

        public Expression Predicate { get; }

        public override ExpressionType NodeType => ExpressionType.Extension;
        public override Type Type => typeof(bool);
        public override bool CanReduce => false;

        protected override Expression VisitChildren(ExpressionVisitor visitor)
        {
            var predicate = visitor.Visit(Predicate);
            return predicate == Predicate ? this : new SearchConditionExpression(predicate);
        }

        public override string ToString() => "Search(" + Predicate + ")";
    }
}
