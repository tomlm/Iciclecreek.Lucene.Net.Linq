using System;
using System.Linq.Expressions;
using Lucene.Net.Linq.Clauses.Expressions;
using Lucene.Net.Linq.Tests.Translation.Visitors;
using Lucene.Net.Linq.Transformation.Visitors;
using NUnit.Framework;
using Remotion.Linq.Clauses;
using Remotion.Linq.Clauses.Expressions;

namespace Lucene.Net.Linq.Tests.Transformation.Visitors
{
    [TestFixture]
    public class QuerySourceReferencePropertyTransformingVisitorTests
    {
        private QuerySourceReferencePropertyTransformingVisitor visitor;

        [SetUp]
        public void SetUp()
        {
            visitor = new QuerySourceReferencePropertyTransformingVisitor();
        }

        [Test]
        public void Simple()
        {
            var expr = Expression.Property(new QuerySourceReferenceExpression(new MainFromClause("i", typeof(Record), Expression.Constant("r"))), "Name");

            var result = visitor.Visit(expr);

            Assert.That(result, Is.EqualTo(new LuceneQueryFieldExpression(typeof(string), "Name")));
        }

        [Test]
        public void Nested()
        {
            // where this.Convert(r).Name == "x"
            var queryRef = new QuerySourceReferenceExpression(new MainFromClause("i", typeof(Record), Expression.Constant("r")));
            var call = Expression.Call(Expression.Constant(this), GetType().GetMethod("Convert"), queryRef);
            var prop = Expression.Property(call, "Name");

            var result = visitor.Visit(prop);

            Assert.That(result, Is.EqualTo(new LuceneQueryFieldExpression(typeof(string), "Name")));
        }

        [Test]
        public void TheItemByItself_AsAMethodsArgument_IsNotSupported_SayingWhy()
        {
            // where IsDue(r): no property of r, so no field
            var queryRef = new QuerySourceReferenceExpression(new MainFromClause("r", typeof(Record), Expression.Constant("r")));
            var call = Expression.Call(GetType().GetMethod(nameof(IsDue)), queryRef);

            var thrown = Assert.Throws<NotSupportedException>(() => visitor.Visit(call));

            Assert.That(thrown.Message, Does.Contain("'r' is used by itself"));
        }

        [Test]
        public void APropertyVisitedBefore_IsNotTakenForTheItemByItselfAfter()
        {
            // where r.Name == "x" && IsDue(r): the r in IsDue is not .Name, left over from before
            var queryRef = new QuerySourceReferenceExpression(new MainFromClause("r", typeof(Record), Expression.Constant("r")));
            var both = Expression.AndAlso(
                Expression.Equal(Expression.Property(queryRef, "Name"), Expression.Constant("x")),
                Expression.Call(GetType().GetMethod(nameof(IsDue)), queryRef));

            Assert.Throws<NotSupportedException>(() => visitor.Visit(both));
        }

        public static bool IsDue(Record r) => r.Name == "x";

        public OtherRecord Convert(Record r)
        {
            return new OtherRecord { Name = r.Name };
        }
    }

    public class OtherRecord
    {
        public string Name { get; set; }
    }
}