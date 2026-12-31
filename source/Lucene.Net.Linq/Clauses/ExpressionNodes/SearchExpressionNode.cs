using System.Linq.Expressions;
using System.Reflection;
using Lucene.Net.Linq.Clauses.Expressions;
using Remotion.Linq;
using Remotion.Linq.Clauses;
using Remotion.Linq.Parsing.Structure.IntermediateModel;

namespace Lucene.Net.Linq.Clauses.ExpressionNodes
{
    internal class SearchExpressionNode : MethodCallExpressionNodeBase
    {
        public static readonly MethodInfo[] SupportedMethods =
        {
            Lucene.Net.Linq.Util.Reflection.MethodOf(() => LuceneMethods.Search<object>(null, (Expression<System.Func<object, bool>>) null))
        };

        private readonly LambdaExpression predicate;
        private readonly ResolvedExpressionCache<Expression> resolvedPredicate;

        public SearchExpressionNode(MethodCallExpressionParseInfo parseInfo, LambdaExpression predicate)
            : base(parseInfo)
        {
            this.predicate = predicate;
            resolvedPredicate = new ResolvedExpressionCache<Expression>(this);
        }

        public override Expression Resolve(ParameterExpression inputParameter, Expression expressionToBeResolved, ClauseGenerationContext clauseGenerationContext)
        {
            return Source.Resolve(inputParameter, expressionToBeResolved, clauseGenerationContext);
        }

        protected override void ApplyNodeSpecificSemantics(QueryModel queryModel, ClauseGenerationContext clauseGenerationContext)
        {
            queryModel.BodyClauses.Add(new WhereClause(new SearchConditionExpression(resolvedPredicate.GetOrCreate(
                r => r.GetResolvedExpression(predicate.Body, predicate.Parameters[0], clauseGenerationContext)))));
        }
    }
}
