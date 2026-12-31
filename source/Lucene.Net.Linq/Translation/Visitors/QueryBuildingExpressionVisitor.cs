using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using Lucene.Net.Linq.Clauses.Expressions;
using Lucene.Net.Linq.Clauses.Visitors;
using Lucene.Net.Linq.Mapping;
using Lucene.Net.Linq.Search;
using Lucene.Net.Linq.Util;
using Lucene.Net.QueryParsers;
using Lucene.Net.Search;

namespace Lucene.Net.Linq.Translation.Visitors
{
    internal class QueryBuildingExpressionVisitor : LuceneCustomExpressionVisitor
    {
        private readonly IFieldMappingInfoProvider fieldMappingInfoProvider;
        private readonly Stack<Query> queries = new Stack<Query>();

        internal QueryBuildingExpressionVisitor(IFieldMappingInfoProvider fieldMappingInfoProvider)
        {
            this.fieldMappingInfoProvider = fieldMappingInfoProvider;
        }

        public Query Query
        {
            get
            {
                if (queries.Count == 0) return new MatchAllDocsQuery();
                var query = queries.Peek();
                if (query is BooleanQuery)
                {
                    var booleanQuery = (BooleanQuery)query.Clone();
                    if (booleanQuery.GetClauses().All(c => c.Occur == Occur.MUST_NOT))
                    {
                        booleanQuery.Add(new MatchAllDocsQuery(), Occur.SHOULD);
                        return booleanQuery;
                    }
                }
                return query;
            }
        }

        protected override Expression VisitBinary(BinaryExpression expression)
        {
            switch (expression.NodeType)
            {
                case ExpressionType.AndAlso:
                case ExpressionType.OrElse:
                    return MakeBooleanQuery(expression);
                default:
                    throw new NotSupportedException("BinaryExpression of type " + expression.NodeType + " is not supported.");
            }
        }

        /// <summary>
        /// A method call that survives transformation could not be translated to a Lucene query.
        /// Ignoring it would silently drop the filter and match every document, so fail instead.
        /// </summary>
        protected override Expression VisitMethodCall(MethodCallExpression expression)
        {
            throw new NotSupportedException(
                "Method " + expression.Method.DeclaringType?.Name + "." + expression.Method.Name +
                " cannot be translated to a Lucene query: " + expression);
        }

        protected override Expression VisitBoostBinaryExpression(BoostBinaryExpression expression)
        {
            var result = base.VisitBoostBinaryExpression(expression);

            var query = queries.Peek();

            query.Boost = expression.Boost;

            return result;
        }

        protected override Expression VisitLuceneQueryExpression(LuceneQueryExpression expression)
        {
            queries.Push(expression.Query);
            return expression;
        }

        protected override Expression VisitLuceneQueryPredicateExpression(LuceneQueryPredicateExpression expression)
        {
            if (expression.QueryField is LuceneQueryAnyFieldExpression)
            {
                AddMultiFieldQuery(expression);

                return base.VisitLuceneQueryPredicateExpression(expression);
            }

            var mapping = fieldMappingInfoProvider.GetMappingInfo(expression.QueryField.FieldName);

            var pattern = GetPattern(expression, mapping);

            var occur = expression.Occur;

            if (string.IsNullOrEmpty(pattern))
            {
                pattern = "*";
                occur = Negate(occur);
            }

            Query query;

            if (expression.QueryType == QueryType.GreaterThan || expression.QueryType == QueryType.GreaterThanOrEqual)
            {
                query = CreateRangeQuery(mapping, expression.QueryType, expression.QueryPattern, QueryType.LessThanOrEqual, null);
            }
            else if (expression.QueryType == QueryType.LessThan || expression.QueryType == QueryType.LessThanOrEqual)
            {
                query = CreateRangeQuery(mapping, QueryType.GreaterThanOrEqual, null, expression.QueryType, expression.QueryPattern);
            }
            else
            {
                query = IsAnalyzedAway(expression, mapping) ? new BooleanQuery() : mapping.CreateQuery(pattern);
            }

            var booleanQuery = new BooleanQuery();

            query.Boost = expression.Boost;
            booleanQuery.Add(query, occur);

            queries.Push(booleanQuery);

            return base.VisitLuceneQueryPredicateExpression(expression);
        }

        protected override Expression VisitLuceneVectorQueryExpression(LuceneVectorQueryExpression expression)
        {
            var deferred = new DeferredVectorQuery(expression.FieldName, expression.QueryVector);

            var booleanQuery = new BooleanQuery();
            booleanQuery.Add(deferred, Occur.MUST);
            queries.Push(booleanQuery);

            return expression;
        }

        protected override Expression VisitLuceneRangeQueryExpression(LuceneRangeQueryExpression expression)
        {
            var mapping = fieldMappingInfoProvider.GetMappingInfo(expression.QueryField.FieldName);

            var query = CreateRangeQuery(mapping, expression.LowerQueryType, expression.Lower, expression.UpperQueryType, expression.Upper);

            queries.Push(new BooleanQuery {{query, expression.Occur}});

            return base.VisitLuceneRangeQueryExpression(expression);
        }

        /// <summary>
        /// Whether analysis leaves nothing of the value compared with (only stop words), so that no document has it.
        /// </summary>
        private bool IsAnalyzedAway(LuceneQueryPredicateExpression expression, IFieldMappingInfo mapping)
        {
            if (expression.QueryType != QueryType.Default || expression.AllowSpecialCharacters || expression.Fuzzy.HasValue
                || !(mapping is ITextSearchMapping field) || !field.IsSearchableText || field.Analyzer == null)
                return false;

            var text = mapping.ConvertToQueryExpression(EvaluateExpression(expression));

            return !string.IsNullOrEmpty(text) && !field.Analyzer.GetTerms(mapping.FieldName, text).Any();
        }

        private string GetPattern(LuceneQueryPredicateExpression expression, IFieldMappingInfo mapping)
        {
            var pattern = EvaluateExpressionToString(expression, mapping);

            switch (expression.QueryType)
            {
                case QueryType.Prefix:
                    pattern += "*";
                    break;
                case QueryType.Wildcard:
                    pattern = "*" + pattern + "*";
                    break;
                case QueryType.Suffix:
                    pattern = "*" + pattern;
                    break;
            }

            if (expression.Fuzzy.HasValue)
            {
                pattern += string.Format(
                    CultureInfo.InvariantCulture,
                    "~{0}",
                    expression.Fuzzy.Value);
            }

            return pattern;
        }

        private void AddMultiFieldQuery(LuceneQueryPredicateExpression expression)
        {
            var query = new BooleanQuery();
            query.Add(new BooleanClause(fieldMappingInfoProvider.CreateMultiFieldQuery(GetPattern(expression, null)), expression.Occur));
            queries.Push(query);
        }

        private Query CreateRangeQuery(IFieldMappingInfo mapping, QueryType lowerQueryType, Expression lowerBoundExpression, QueryType upperQueryType, Expression upperBoundExpression)
        {
            var lowerBound = lowerBoundExpression == null ? null : EvaluateExpression(lowerBoundExpression);
            var upperBound = upperBoundExpression == null ? null : EvaluateExpression(upperBoundExpression);

            var lowerRange = (lowerQueryType == QueryType.LessThan || lowerQueryType == QueryType.GreaterThan) ? RangeType.Exclusive : RangeType.Inclusive;
            var upperRange = (upperQueryType == QueryType.LessThan || upperQueryType == QueryType.GreaterThan) ? RangeType.Exclusive : RangeType.Inclusive;

            return mapping.CreateRangeQuery(lowerBound, upperBound, lowerRange, upperRange);
        }

        private static Occur Negate(Occur occur)
        {
            return (occur == Occur.MUST_NOT)
                       ? Occur.MUST
                       : Occur.MUST_NOT;
        }

        private Expression MakeBooleanQuery(BinaryExpression expression)
        {
            var result = base.VisitBinary(expression);

            var second = AsBooleanQuery(queries.Pop());
            var first = AsBooleanQuery(queries.Pop());
            var occur = expression.NodeType == ExpressionType.AndAlso ? Occur.MUST : Occur.SHOULD;

            var query = new BooleanQuery();
            Combine(query, first, occur);
            Combine(query, second, occur);

            queries.Push(query);

            return result;
        }

        private static BooleanQuery AsBooleanQuery(Query query)
        {
            if (query is BooleanQuery bq) return bq;
            var wrapper = new BooleanQuery();
            wrapper.Add(query, Occur.MUST);
            return wrapper;
        }

        private void Combine(BooleanQuery target, BooleanQuery source, Occur occur)
        {
            if (source.GetClauses().Length == 1)
            {
                var clause = source.GetClauses().Single();
                if (clause.IsProhibited && occur == Occur.SHOULD)
                {
                    source = (BooleanQuery)source.Clone();
                    source.Add(new MatchAllDocsQuery(), Occur.SHOULD);
                    target.Add(source, occur);
                    return;
                }

                if (clause.Occur == Occur.MUST)
                {
                    clause.Occur = occur;
                }
                target.Add(clause);
            }
            else if (source.GetClauses().Length > 1 && source.GetClauses().All(c => c.IsProhibited))
            {
                // A group of only prohibited clauses, like (a != 1 && b != 2), matches nothing as a nested query.
                if (occur == Occur.SHOULD)
                {
                    source = (BooleanQuery)source.Clone();
                    source.Add(new MatchAllDocsQuery(), Occur.SHOULD);
                    target.Add(source, occur);
                    return;
                }

                foreach (var clause in source.GetClauses())
                {
                    target.Add(clause);
                }
            }
            else
            {
                target.Add(source, occur);
            }
        }

        private object EvaluateExpression(LuceneQueryPredicateExpression expression)
        {
            return EvaluateExpression(expression.QueryPattern);
        }

        private object EvaluateExpression(Expression expression)
        {
            var lambda = Expression.Lambda(expression).Compile();
            return lambda.DynamicInvoke();
        }

        private string EvaluateExpressionToString(LuceneQueryPredicateExpression expression, IFieldMappingInfo mapping)
        {
            var result = EvaluateExpression(expression);

            var str = mapping == null ? result.ToString() : mapping.ConvertToQueryExpression(result);

            if (expression.AllowSpecialCharacters)
                return str;

            return mapping != null ? mapping.EscapeSpecialCharacters(str) : str;
        }
    }
}
