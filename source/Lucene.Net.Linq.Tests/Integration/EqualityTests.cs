using System.Collections.Generic;
using System.Linq;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Core;
using Lucene.Net.Analysis.En;
using Lucene.Net.Linq.Analysis;
using Lucene.Net.Linq.Mapping;
using NUnit.Framework;

namespace Lucene.Net.Linq.Tests.Integration
{
    /// <summary><c>==</c> on a tokenized field looks for the words of the value; quoted text in a query string is a phrase.</summary>
    [TestFixture]
    public class EqualityTests : IntegrationTestBase
    {
        protected override Analyzer GetAnalyzer(Net.Util.LuceneVersion version)
        {
            var analyzer = new PerFieldAnalyzer(new EnglishAnalyzer(version));
            analyzer.AddAnalyzer("Key", new KeywordAnalyzer());
            return analyzer;
        }

        [SetUp]
        public void AddNames()
        {
            foreach (var name in new[] { "John Smith", "john smith", "John Smith Jr", "Smith John", "John Howard Smith", "John and Mary Smith", "To be or not to be" })
                AddDocument(new Named { Name = name, Key = name, Tags = new List<string> { "x", name } });
        }

        private static readonly string[] Together = { "John Smith", "john smith", "John Smith Jr" };

        private static readonly string[] AnyWord = Together.Concat(new[] { "Smith John", "John Howard Smith", "John and Mary Smith" }).ToArray();

        private IQueryable<Named> Names => provider.AsQueryable<Named>();

        private static string[] Of(IQueryable<Named> query) => query.ToList().Select(n => n.Name).ToArray();

        [Test]
        public void Equal_IsAnyOfTheWords()
        {
            AddDocument(new Named { Name = "Jane Smith" });
            Assert.That(Of(Names.Where(n => n.Name == "John Smith")), Is.EquivalentTo(AnyWord.Append("Jane Smith")));
        }

        [Test]
        public void Equal_IsAllTheWords_WhenTheFieldSaysSo()
        {
            AddDocument(new Named { All = "John Smith" });
            AddDocument(new Named { All = "Smith, John" });
            AddDocument(new Named { All = "Jane Smith" });
            Assert.That(Names.Where(n => n.All == "John Smith").ToList().Select(n => n.All), Is.EquivalentTo(new[] { "John Smith", "Smith, John" }));
        }

        [Test]
        public void Equal_OfALocal_BesideAnotherCondition()
        {
            var name = "John Smith";
            Assert.That(Of(Names.Where(n => n.Name == name && n.Key != "john smith")), Is.EquivalentTo(AnyWord.Where(n => n != "john smith")));
        }

        [Test]
        public void NotEqual_ExcludesAnyOfTheWords() =>
            Assert.That(Of(Names.Where(n => n.Name != "John Smith")), Is.EqualTo(new[] { "To be or not to be" }));

        [Test]
        public void ACollectionContains_IsAnyOfTheWords() => Assert.That(Of(Names.Where(n => n.Tags.Contains("John Smith"))), Is.EquivalentTo(AnyWord));

        [Test]
        public void AKeyword_IsItsWholeValue() => Assert.That(Of(Names.Where(n => n.Key == "John Smith")), Is.EqualTo(new[] { "John Smith" }));

        [Test]
        public void OneWord_AndAWordTheAnalyzerSplits()
        {
            AddDocument(new Named { Name = "wi-fi password" });
            AddDocument(new Named { Name = "fi and wi" });

            Assert.That(Of(Names.Where(n => n.Name == "howard")), Is.EqualTo(new[] { "John Howard Smith" }));
            Assert.That(Of(Names.Where(n => n.Name == "wi-fi")), Is.EquivalentTo(new[] { "wi-fi password", "fi and wi" }));
        }

        [Test]
        public void StopWordsAlone_AreNoTerms_SoNothingIsFound_NotAnException()
        {
            Assert.That(Of(Names.Where(n => n.Name == "to be or not to be")), Is.Empty);
            Assert.That(Of(Names.Where(n => n.Name != "to be or not to be")), Has.Length.EqualTo(7));
        }

        [Test]
        public void QuerySyntaxInAValue_IsText() => Assert.That(Of(Names.Where(n => n.Name == "\"John\" (Smith)* ")), Is.EquivalentTo(AnyWord));

        [Test]
        public void AQueryString_QuotedIsThePhrase_AndSlopIsKept()
        {
            string[] Parsed(string text) => Of(Names.Where(provider.CreateQueryParser<Named>().Parse(text)));

            Assert.That(Parsed("Name:\"John Smith\""), Is.EquivalentTo(Together));
            Assert.That(Parsed("Name:\"John Smith\"~1"), Is.EquivalentTo(Together.Append("John Howard Smith")));
            Assert.That(Parsed("Name:(+john +smith)"), Has.Length.EqualTo(6), "unquoted: both words, anywhere");
        }

        public class Named
        {
            public string Name { get; set; }

            [Field(DefaultParserOperator = Lucene.Net.QueryParsers.Classic.Operator.AND)]
            public string All { get; set; }

            [Field(IndexMode.NotAnalyzed)]
            public string Key { get; set; }

            public List<string> Tags { get; set; }
        }
    }
}
