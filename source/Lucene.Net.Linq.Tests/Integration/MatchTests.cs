using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Linq.Mapping;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Store;
using NUnit.Framework;

namespace Lucene.Net.Linq.Tests.Integration
{
    /// <summary>The <c>*Match</c> operators, and how query strings are read.</summary>
    [TestFixture]
    public class MatchTests
    {
        private LuceneDataProvider provider;

        [SetUp]
        public void SetUp() => provider = new LuceneDataProvider(new RAMDirectory(), Net.Util.LuceneVersion.LUCENE_48);

        [TearDown]
        public void TearDown() => provider.Dispose();

        private void Add(params Doc[] docs)
        {
            using (var session = provider.OpenSession<Doc>()) session.Add(docs);
        }

        /// <summary>Documents whose id and every text field are the given text.</summary>
        private void AddTexts(params string[] texts) => Add(texts.Select(t => new Doc
        {
            Id = t, Text = t, Stemmed = t, Default = t, Exact = t, Tags = new List<string> { "other", t }, Words = new[] { t }
        }).ToArray());

        private IQueryable<Doc> Docs => provider.AsQueryable<Doc>();

        private string[] Where(Expression<Func<Doc, bool>> predicate)
        {
            var found = Docs.Where(predicate).ToList().Select(d => d.Id).OrderBy(i => i, StringComparer.Ordinal).ToArray();
            Assert.That(Docs.Count(predicate), Is.EqualTo(found.Length), "Count");
            return found;
        }

        private static readonly string[] Dogs = { "big dog", "dog big", "my big dog", "big red dog", "big cat" };

        [Test]
        public void AllMatch_IsEveryWordInAnyOrder()
        {
            AddTexts(Dogs);
            Assert.That(Where(d => d.Text.AllMatch("DOG big")), Is.EquivalentTo(new[] { "big dog", "dog big", "my big dog", "big red dog" }));
        }

        [Test]
        public void AnyMatch_IsAtLeastOneWord()
        {
            AddTexts(Dogs);
            Assert.That(Where(d => d.Text.AnyMatch("red cat")), Is.EquivalentTo(new[] { "big red dog", "big cat" }));
        }

        [Test]
        public void PhraseMatch_IsTogetherAndInOrder_WithinTheSlop()
        {
            AddTexts(Dogs);
            Assert.That(Where(d => d.Text.PhraseMatch("big dog")), Is.EquivalentTo(new[] { "big dog", "my big dog" }));
            Assert.That(Where(d => d.Text.PhraseMatch("big dog", 1)), Is.EquivalentTo(new[] { "big dog", "my big dog", "big red dog" }));
        }

        [Test]
        public void PhrasePrefixMatch_TakesTheLastWordAsAPrefix()
        {
            AddTexts("quick brown fox", "quick broken fox", "quick red bro", "bro quick", "quick", "quicker");
            Assert.That(Where(d => d.Text.PhrasePrefixMatch("quick bro")), Is.EquivalentTo(new[] { "quick brown fox", "quick broken fox" }));
            Assert.That(Where(d => d.Text.PhrasePrefixMatch("quicke")), Is.EqualTo(new[] { "quicker" }));
            Assert.That(Where(d => d.Text.PhrasePrefixMatch("quick zz")), Is.Empty);
            Assert.That(Where(d => !d.Text.PhrasePrefixMatch("quick zz")), Has.Length.EqualTo(6));
        }

        [Test]
        public void PhrasePrefixMatch_ExpandsToEveryWord()
        {
            AddTexts(Enumerable.Range(0, 1500).Select(i => "go w" + i).ToArray());
            Assert.That(Docs.Count(d => d.Text.PhrasePrefixMatch("go w")), Is.EqualTo(1500));
        }

        [Test]
        public void FuzzyMatch_AllowsEditsInEachWord()
        {
            AddTexts("john smith", "jon smyth", "jhon smith", "jane smith");
            Assert.That(Where(d => d.Text.FuzzyMatch("john smith", 0)), Is.EqualTo(new[] { "john smith" }));
            Assert.That(Where(d => d.Text.FuzzyMatch("john smith", 1)), Is.EquivalentTo(new[] { "john smith", "jon smyth", "jhon smith" }));
            Assert.That(Where(d => d.Text.FuzzyMatch("smithers")), Is.Empty);
            Assert.That(Where(d => d.Text.FuzzyMatch("smithe")), Has.Length.EqualTo(4));
        }

        [Test]
        public void FuzzyMatch_IsNotLimitedToTheClosestWords()
        {
            AddTexts(Enumerable.Range(0, 100).Select(i => "word" + i.ToString("00")).ToArray());
            Assert.That(Docs.Count(d => d.Text.FuzzyMatch("wordxx")), Is.EqualTo(100));
        }

        /// <summary>1296 words, more than a FuzzyQuery searches for: "word" and two characters.</summary>
        private static string[] ManyWords()
        {
            const string characters = "abcdefghijklmnopqrstuvwxyz0123456789";
            return characters.SelectMany(a => characters.Select(b => "word" + a + b)).ToArray();
        }

        [Test]
        public void FuzzyMatch_FindsMoreWordsThanAreRanked()
        {
            AddTexts(ManyWords());
            Add(new Doc { Id = "unrelated", Text = "unrelated", Words = new[] { "unrelated" } });

            Assert.That(Where(d => d.Text.FuzzyMatch("word__")), Has.Length.EqualTo(1296));
            Assert.That(Where(d => d.Text.FuzzyMatch("word__ wrd__")), Has.Length.EqualTo(0), "wrd__ is 3 edits away");
            Assert.That(Where(d => d.Text.FuzzyMatch("word__ word--")), Has.Length.EqualTo(1296), "several words");
            Assert.That(Where(d => d.Words.FuzzyMatch("word__")), Has.Length.EqualTo(1296), "a collection");
            Assert.That(Where(d => d.FuzzyMatch("word__")), Has.Length.EqualTo(1296), "the document");
            Assert.That(Where(d => !d.Text.FuzzyMatch("word__")), Is.EqualTo(new[] { "unrelated" }));
            Assert.That(Where(d => d.Text.FuzzyMatch("word__") && d.Exact != "wordaa"), Has.Length.EqualTo(1295));
            Assert.That(Where(d => d.Text.FuzzyMatch("word__") || d.Text.AllMatch("unrelated")), Has.Length.EqualTo(1297));
            Assert.That(Where(d => d.Text.FuzzyMatch("word__").Boost(3f)), Has.Length.EqualTo(1296));
            Assert.That(Where(d => d.Text.Boost(3f).FuzzyMatch("word__")), Has.Length.EqualTo(1296));
        }

        [Test]
        public void FuzzyMatch_RanksCloserWordsFirst()
        {
            // The closest are added last, so that the order is not that of the index.
            AddTexts(ManyWords().Where(w => w != "word99").Concat(new[] { "word99" }).ToArray());

            int Edits(string word) => (word[4] == '9' ? 0 : 1) + (word[5] == '9' ? 0 : 1);

            var found = Docs.Where(d => d.Text.FuzzyMatch("word99")).ToList().Select(d => Edits(d.Id)).ToArray();

            Assert.That(found, Has.Length.EqualTo(1296));
            Assert.That(found.Take(72), Is.EqualTo(new[] { 0 }.Concat(Enumerable.Repeat(1, 70)).Concat(new[] { 2 })));
            Assert.That(found, Is.Ordered);

            Assert.That(Docs.Where(d => d.Text.FuzzyMatch("word99").Boost(2f)).First().Id, Is.EqualTo("word99"));
            Assert.That(Docs.Where(d => d.Text.FuzzyMatch("word99") || d.Text.FuzzyMatch("wordaa").Boost(5f)).First().Id, Is.EqualTo("wordaa"));
        }

        [Test]
        public void OnlyTheFieldsAnalyzerDecides_CaseStemsAndStopWords()
        {
            AddTexts("The Running Dogs");
            Assert.That(Where(d => d.Stemmed.AllMatch("dog run the")), Has.Length.EqualTo(1));
            Assert.That(Where(d => d.Text.AllMatch("run")), Is.Empty, "not stemmed");
            Assert.That(Where(d => d.Default.AllMatch("the running dogs")), Has.Length.EqualTo(1), "one term, any case");
            Assert.That(Where(d => d.Default.AllMatch("running")), Is.Empty);
            Assert.That(Where(d => d.Default.PhrasePrefixMatch("the run")), Has.Length.EqualTo(1));
            Assert.That(Where(d => d.Exact.AllMatch("The Running Dogs")), Has.Length.EqualTo(1));
            Assert.That(Where(d => d.Exact.AllMatch("the running dogs")), Is.Empty);
        }

        [Test]
        public void TextWithoutTerms_MatchesNothing_AndItsNegationEverything()
        {
            AddTexts("the", "a dog");
            Assert.That(Where(d => d.Text.AllMatch("the")), Is.Empty);
            Assert.That(Where(d => d.Text.AnyMatch("the")), Is.Empty);
            Assert.That(Where(d => d.Text.PhraseMatch("the")), Is.Empty);
            Assert.That(Where(d => d.Text.PhrasePrefixMatch("the")), Is.Empty);
            Assert.That(Where(d => d.Text.FuzzyMatch("the")), Is.Empty);
            Assert.That(Where(d => !d.Text.AllMatch("the")), Has.Length.EqualTo(2));
            Assert.That(Where(d => d.Text.AllMatch("the") || d.Text.AllMatch("dog")), Is.EqualTo(new[] { "a dog" }));
            Assert.That(Where(d => d.Text.AllMatch("the") && d.Text.AllMatch("dog")), Is.Empty);
            Assert.That(Where(d => d.Text.AllMatch("the").Boost(2f)), Is.Empty);
        }

        [TestCase(@"c:\temp\new file.txt")]
        [TestCase("what? *all* of \"it\"")]
        [TestCase("(a AND b) OR +c -d ~2 ^3 [x TO y] {z} !")]
        [TestCase("field:value")]
        public void NothingInTheTextIsSyntax(string text)
        {
            AddTexts(text, "unrelated");
            Assert.That(Where(d => d.Exact.AllMatch(text)), Is.EqualTo(new[] { text }));
            Assert.That(Where(d => d.Default.PhraseMatch(text)), Is.EqualTo(new[] { text }));
            Assert.That(Where(d => d.Default.PhrasePrefixMatch(text.Substring(0, text.Length - 1))), Is.EqualTo(new[] { text }));
            Assert.That(Where(d => d.Text.AllMatch(text)), Is.EqualTo(new[] { text }));
            Assert.That(Where(d => d.Text.PhraseMatch(text)), Is.EqualTo(new[] { text }));
        }

        [Test]
        public void ACollection_WhateverItsType_IsSearched_NotTheDefaultProperty()
        {
            AddTexts("big dog", "cat");
            Assert.That(Where(d => d.Tags.AllMatch("big dog")), Is.EqualTo(new[] { "big dog" }));
            Assert.That(Where(d => d.Words.AllMatch("dog")), Is.EqualTo(new[] { "big dog" }));
            Assert.That(Where(d => d.Tags.AllMatch("other")), Has.Length.EqualTo(2));
        }

        [Test]
        public void TheDocument_IsItsDefaultSearchProperty_ByItsMappedName()
        {
            AddTexts("big dog", "cat");
            Assert.That(Where(d => d.AllMatch("dog")), Is.EqualTo(new[] { "big dog" }));
            Assert.That(Where(d => d.PhraseMatch("big dog", 1)), Is.EqualTo(new[] { "big dog" }));
            Assert.That(Where(d => d.FuzzyMatch("dig", 1)), Is.EqualTo(new[] { "big dog" }));
        }

        [Test]
        public void ComposesWithOtherConditions()
        {
            AddTexts(Dogs);
            Assert.That(Where(d => d.Text.AllMatch("dog") && !d.Text.AnyMatch("red my")), Is.EquivalentTo(new[] { "big dog", "dog big" }));
            Assert.That(Where(d => d.Text.AllMatch("cat") || d.Exact == "dog big"), Is.EquivalentTo(new[] { "big cat", "dog big" }));
            Assert.That(Where(d => !(d.Text.AllMatch("dog") || d.Exact == "x")), Is.EqualTo(new[] { "big cat" }));
            Assert.That(Where(d => !d.Text.AllMatch("dog").Boost(3f)), Is.EqualTo(new[] { "big cat" }));
        }

        [Test]
        public void Boost_OnTheConditionOrTheProperty_RanksIt()
        {
            AddTexts("cat", "dog");

            string First(Expression<Func<Doc, bool>> predicate) => Docs.Where(predicate).First().Id;

            Assert.That(First(d => d.Text.AllMatch("cat") || d.Text.AllMatch("dog").Boost(5f)), Is.EqualTo("dog"));
            Assert.That(First(d => d.Text.AllMatch("cat").Boost(5f) || d.Text.AllMatch("dog")), Is.EqualTo("cat"));
            Assert.That(First(d => d.Text.AllMatch("cat") || d.Text.Boost(5f).PhrasePrefixMatch("do")), Is.EqualTo("dog"));
        }

        [Test]
        public void BadArguments_Throw()
        {
            string none = null;
            Assert.That(() => Where(d => d.Text.AllMatch(none)), Throws.ArgumentException);
            Assert.That(() => Where(d => d.Text.AnyMatch("")), Throws.ArgumentException);
            Assert.That(() => Where(d => d.Text.FuzzyMatch("a", 3)), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => Where(d => d.Text.FuzzyMatch("a", -1)), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => Where(d => d.Text.PhraseMatch("a", -1)), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => Where(d => d.Number.AllMatch("1")), Throws.InstanceOf<NotSupportedException>());
            Assert.That(() => Where(d => d.Text.ToLower().AllMatch("a")), Throws.InstanceOf<NotSupportedException>());
        }

        [Test]
        public void OnAJoinedSource()
        {
            AddTexts(Dogs);
            var joined = from a in Docs join b in Docs.Where(x => x.Text.AllMatch("red")) on a.Id equals b.Id select a.Id + b.Id;
            Assert.That(joined.ToList(), Is.EqualTo(new[] { "big red dogbig red dog" }));
        }

        /// <summary>The query string finds the same documents, in the same order, wherever it is written.</summary>
        private string[] Found(string query)
        {
            var found = Docs.Where(d => d.Query(query)).ToList().Select(d => d.Id).ToArray();
            Assert.That(provider.AsQueryable<Doc>(query).ToList().Select(d => d.Id), Is.EqualTo(found), "AsQueryable: " + query);
            Assert.That(Docs.Where(provider.CreateQueryParser<Doc>().Parse(query)).ToList().Select(d => d.Id), Is.EqualTo(found), "CreateQueryParser: " + query);
            if (query.Contains(":")) Assert.That(Docs.Where(d => d.Exact.Query(query)).ToList().Select(d => d.Id), Is.EquivalentTo(found), "on a property: " + query);
            return found;
        }

        [Test]
        public void ReadmeTable()
        {
            string a = "Big Dog", b = "my big dog", c = "dog big", e = "big red dog";
            AddTexts(a, b, c, e);
            Assert.That(Where(d => d.Text.ExactMatch("Big Dog")), Is.EquivalentTo(new[] { a }));
            Assert.That(Where(d => d.Text.AllMatch("big dog")), Is.EquivalentTo(new[] { a, b, c, e }));
            Assert.That(Where(d => d.Text.AnyMatch("red my")), Is.EquivalentTo(new[] { b, e }));
            Assert.That(Where(d => d.Text.PhraseMatch("big dog")), Is.EquivalentTo(new[] { a, b }));
            Assert.That(Where(d => d.Text.PhraseMatch("big dog", 1)), Is.EquivalentTo(new[] { a, b, e }));
            Assert.That(Where(d => d.Text.PhrasePrefixMatch("big do")), Is.EquivalentTo(new[] { a, b }));
            Assert.That(Where(d => d.Text.FuzzyMatch("biig dogg")), Is.EquivalentTo(new[] { a, b, c, e }));
            Assert.That(Where(d => d.Text.FuzzyMatch("rad dog", 1)), Is.EquivalentTo(new[] { e }));
            Assert.That(Where(d => d.Text.Query("re* OR my")), Is.EquivalentTo(new[] { b, e }));
            Assert.That(Where(d => d.Text == "big dog"), Is.EquivalentTo(new[] { a, b, c, e }));
            Assert.That(Where(d => d.Stemmed == "red my"), Is.EquivalentTo(new[] { b, e }));
            Assert.That(Where(d => d.Tags.Query("other")), Has.Length.EqualTo(4));
            Assert.That(Docs.Take(4).Where(d => d.Text.ExactMatch("Big Dog")).ToList(), Has.Count.EqualTo(1));
        }

        [Test]
        public void AmongTheFirstRows_ByAJoin_InTheirOrder()
        {
            Add(Enumerable.Range(0, 20).Select(i => new Doc { Id = "k" + i, Number = i, Text = i % 3 == 0 ? "hello bob" : "hello ann" }).ToArray());

            int[] Among(IQueryable<Doc> rows) => (from first in rows
                join match in Docs.Where(d => d.Text.FuzzyMatch("bobb", 1)) on first.Id equals match.Id
                select first).ToList().Select(d => d.Number).ToArray();

            Assert.That(Among(Docs.OrderByDescending(d => d.Number).Take(10)), Is.EqualTo(new[] { 18, 15, 12 }));
            Assert.That(Among(Docs.OrderByDescending(d => d.Number).Skip(3).Take(5)), Is.EqualTo(new[] { 15, 12 }));
        }

        [Test]
        public void OnLoadedRows_ThrowsAndSaysWhy()
        {
            AddTexts(Dogs);
            var query = provider.CreateQueryParser<Doc>().Parse("dog");

            void Throws(string method, IQueryable<Doc> docs) => Assert.That(() => docs.ToList(),
                NUnit.Framework.Throws.InstanceOf<NotSupportedException>().With.Message.StartsWith(method + " only runs in Lucene").And.Message.Contains("Take").And.Message.Contains("join match in"), method);

            Throws("AllMatch()", Docs.Take(4).Where(d => d.Text.AllMatch("dog")));
            Throws("AnyMatch()", Docs.Skip(1).Where(d => d.Number > 5 || d.Tags.AnyMatch("dog")));
            Throws("PhraseMatch()", Docs.Take(4).Where(d => !d.PhraseMatch("dog")));
            Throws("PhrasePrefixMatch()", Docs.Take(4).Where(d => d.Text.PhrasePrefixMatch("dog")));
            Throws("FuzzyMatch()", Docs.Take(4).Where(d => d.Text.FuzzyMatch("dog", 1)));
            Throws("Query()", Docs.Take(4).Where(d => d.Text.Query("dog")));
            Throws("Similar()", Docs.Take(4).Where(d => d.Text.Similar("dog")));
            Throws("Where(Query)", Docs.Take(4).Where(query));

            Assert.That(() => Docs.Take(4).Count(d => d.Text.AllMatch("dog")), NUnit.Framework.Throws.InstanceOf<NotSupportedException>());
            Assert.That(() => Docs.Take(4).ToList().Where(d => d.Text.AllMatch("dog")).ToList(),
                NUnit.Framework.Throws.InvalidOperationException.With.Message.StartsWith("AllMatch() only runs in Lucene").And.Message.Contains("ToList()"));
        }

        [Test]
        public void QueryString_IsReadTheSameEverywhere()
        {
            AddTexts(Dogs);
            Add(new Doc { Id = "Dog", Exact = "Dog", Default = "Dog", Number = 7 }, new Doc { Id = "a:b", Exact = "a:b", Default = "a b*" });

            Assert.That(Found("cat"), Is.EqualTo(new[] { "big cat" }), "default search property");
            Assert.That(Found("Text:cat OR Text:\"dog big\""), Is.EquivalentTo(new[] { "big cat", "dog big" }));
            Assert.That(Found("Text:\"big dog\"~1"), Is.EquivalentTo(new[] { "big dog", "my big dog", "big red dog" }));
            Assert.That(Found("Text:re*"), Is.EqualTo(new[] { "big red dog" }), "prefix");
            Assert.That(Found("Text:c?t"), Is.EqualTo(new[] { "big cat" }), "wildcard");
            Assert.That(Found("Text:*ed"), Is.EqualTo(new[] { "big red dog" }), "leading wildcard");
            Assert.That(Found("Text:/r.d/"), Is.EqualTo(new[] { "big red dog" }), "regular expression");
            Assert.That(Found("Text:ret~1"), Is.EqualTo(new[] { "big red dog" }), "fuzzy");
            Assert.That(Found("Text:[my TO red]"), Is.EquivalentTo(new[] { "my big dog", "big red dog" }), "range");
            Assert.That(Found("Text:[a TO bz]"), Has.Length.EqualTo(5), "a bound that is a stop word");
            Assert.That(Found("Text:[big TO the]"), Has.Length.EqualTo(5), "a bound that is a stop word");
            Assert.That(Found("Exact:Do*"), Is.EqualTo(new[] { "Dog" }), "case-sensitive");
            Assert.That(Found("Exact:do*"), Is.EqualTo(new[] { "dog big" }), "case-sensitive");
            Assert.That(Found("Default:Do*"), Is.EquivalentTo(new[] { "dog big", "Dog" }), "not case-sensitive");
            Assert.That(Found("Exact:Do* AND Default:DO*"), Is.EqualTo(new[] { "Dog" }), "each field its own case");
            Assert.That(Found("Exact:a\\:b"), Is.EqualTo(new[] { "a:b" }), "escaped");
            Assert.That(Found("Default:\"a b*\""), Is.EqualTo(new[] { "a:b" }), "quoted");
            Assert.That(Found("Exact:\"b*\""), Is.Empty, "quoted");
            Assert.That(Found("Number:7"), Is.EqualTo(new[] { "Dog" }), "numeric");
            Assert.That(Found("Number:[5 TO *]"), Is.EqualTo(new[] { "Dog" }), "numeric range");
            Assert.That(Found("*:*"), Has.Length.EqualTo(7));
        }

        /// <summary>The ids found by a query string on <see cref="Converted"/>, the same wherever it is written.</summary>
        private string[] FoundConverted(string query)
        {
            var docs = provider.AsQueryable<Converted>();
            var found = docs.Where(d => d.Query(query)).ToList().Select(d => d.Id).OrderBy(i => i).ToArray();
            Assert.That(provider.AsQueryable<Converted>(query).ToList().Select(d => d.Id), Is.EquivalentTo(found), "AsQueryable: " + query);
            Assert.That(docs.Where(provider.CreateQueryParser<Converted>().Parse(query)).ToList().Select(d => d.Id), Is.EquivalentTo(found), "CreateQueryParser: " + query);
            return found;
        }

        // The converters of these properties do not take text: that of the query string is the text in the index.
        [TestCase("When:\"2020-01-02T10:30:00\"", "1")]
        [TestCase("When:2020\\-01\\-02T10\\:30\\:00", "1")]
        [TestCase("When:2020*", "1")]
        [TestCase("When:[2019 TO 2020-12-31]", "1")]
        [TestCase("When:[2020-01-02T10\\:30\\:00 TO 2020-01-02T10\\:30\\:00]", "1")]
        [TestCase("When:{2020-01-02T10\\:30\\:00 TO *]", "2")]
        [TestCase("When:[* TO 2022]", "1,2")]
        [TestCase("Maybe:[2019 TO 2021]", "1")]
        [TestCase("Maybe:\"2020-01-02T10:30:00\"", "1")]
        [TestCase("Offset:[2019 TO 2021]", "1")]
        [TestCase("Offset:\"2021-01-02T10:30:00\"", "2")]
        [TestCase("AnyCase:\"2020-01-02T10:30:00\"", "1")]
        [TestCase("AnyCase:[2020-01-02T10\\:30\\:00 TO 2020-01-02T10\\:30\\:00]", "1")]
        [TestCase("Sizes:Small", "2")]
        [TestCase("Size:Large", "1")]
        [TestCase("Size:(Large OR Small)", "1,2")]
        [TestCase("Size:[Large TO Medium]", "1")]
        [TestCase("Link:\"http://example.com/a\"", "1")]
        [TestCase("Link:http\\:\\/\\/example.com\\/b", "2")]
        [TestCase("Count:5", "1")]
        [TestCase("Flag:True", "1")]
        [TestCase("When:[2019 TO 2022] AND NOT Size:Large", "2")]
        public void QueryString_OnAConvertedProperty_IsTheTextInTheIndex(string query, string ids)
        {
            Converted Create(string id, int year, Size size, string link, int count) => new Converted
            {
                Id = id, When = new DateTime(year, 1, 2, 10, 30, 0, DateTimeKind.Utc), Maybe = id == "1" ? new DateTime(year, 1, 2, 10, 30, 0, DateTimeKind.Utc) : (DateTime?) null,
                Offset = new DateTimeOffset(year, 1, 2, 10, 30, 0, TimeSpan.Zero), AnyCase = new DateTime(year, 1, 2, 10, 30, 0, DateTimeKind.Utc),
                Size = size, Sizes = new List<Size> { Size.Medium, size }, Link = new Uri(link), Count = count, Flag = id == "1"
            };

            using (var session = provider.OpenSession<Converted>())
            {
                session.Add(Create("1", 2020, Size.Large, "http://example.com/a", 5), Create("2", 2021, Size.Small, "http://example.com/b", 6));
            }

            Assert.That(FoundConverted(query), Is.EqualTo(ids.Split(',')));
        }

        [Test]
        public void QueryString_OnAnyField_StillNamesProperties()
        {
            AddTexts(Dogs);
            Assert.That(Where(d => d.AnyField().Query("Text:cat")), Is.EqualTo(new[] { "big cat" }));
        }

        [Test]
        public void AsQueryableOfAQueryString_BuildsOneMapper()
        {
            using (var session = provider.OpenSession<Counted>()) session.Add(new Counted { Text = "cat" });
            CountedAnalyzer.Created = 0;
            Assert.That(provider.AsQueryable<Counted>("cat").Count(), Is.EqualTo(1));
            Assert.That(CountedAnalyzer.Created, Is.EqualTo(1));
        }

        // This converter does take text, so 5 is looked for as 0005.
        [TestCase("Code:5", "1")]
        [TestCase("Code:0005", "1")]
        [TestCase("Code:\"5\"", "1")]
        [TestCase("Code:[4 TO 12]", "1,2")]
        [TestCase("Code:{5 TO *]", "2")]
        [TestCase("Code:000*", "1")]
        [TestCase("Code:5 OR Code:12", "1,2")]
        public void QueryString_IsConverted_IfTheConverterTakesText(string query, string ids)
        {
            using (var session = provider.OpenSession<Converted>())
            {
                session.Add(new Converted { Id = "1", Code = 5 }, new Converted { Id = "2", Code = 12 });
            }

            Assert.That(FoundConverted(query), Is.EqualTo(ids.Split(',')));
        }

        [Test]
        public void QueryString_UsesTheOperatorOfTheDefaultProperty()
        {
            AddTexts(Dogs);
            Assert.That(Found("red dog"), Is.EqualTo(new[] { "big red dog" }), "AND");
            Assert.That(Docs.Where(provider.CreateQueryParser<Doc>("Stemmed").Parse("red cat")).Count(), Is.EqualTo(2), "OR");
            Assert.That(Where(d => d.Stemmed.Query("red cat")), Has.Length.EqualTo(2), "OR");
        }

        [Test]
        public void QueryString_ComposesInAWhere()
        {
            AddTexts(Dogs);
            Assert.That(Docs.OrderBy(d => d.Exact).Where(d => d.Query("Text:dog") && d.Exact != "big dog").Take(2).ToList().Select(d => d.Id), Is.EqualTo(new[] { "big red dog", "dog big" }));
            Assert.That(Where(d => d.Query("Text:cat") || d.Exact == "dog big"), Is.EqualTo(new[] { "big cat", "dog big" }));
            using (var session = provider.OpenSession<Doc>()) Assert.That(session.Query().Count(d => d.Query("Text:cat")), Is.EqualTo(1));
        }

        [Test]
        public void QueryString_NamesOfFieldsInTheIndex_OnlyWorkInACondition()
        {
            AddTexts(Dogs);
            Assert.That(Where(d => d.Query("body:cat")), Is.EqualTo(new[] { "big cat" }));
            Assert.That(Where(d => d.Exact.Query("body:*at")), Is.EqualTo(new[] { "big cat" }));
            Assert.That(Where(d => d.Query("nothing:cat")), Is.Empty);
            Assert.That(() => provider.AsQueryable<Doc>("body:cat"), Throws.InstanceOf<ParseException>());
        }

        [Test]
        public void Query_ParsesAsTheFieldIsConfigured()
        {
            AddTexts("big dog", "big cat", "Dog");
            Assert.That(Where(d => d.Text.Query("big dog")), Is.EqualTo(new[] { "big dog" }), "DefaultParserOperator = AND, and the mapped name");
            Assert.That(Where(d => d.Words.Query("big dog")), Is.EqualTo(new[] { "big dog" }), "on a collection too");
            Assert.That(Where(d => d.Text.Query("*og")), Is.EquivalentTo(new[] { "big dog", "Dog" }), "leading wildcard");
            Assert.That(Where(d => d.Exact.Query("Do*")), Is.EqualTo(new[] { "Dog" }), "case-sensitive");
            Assert.That(Where(d => d.Query("*at")), Is.EqualTo(new[] { "big cat" }), "default search property");
        }

        public enum Size { Small, Medium, Large }

        /// <summary>Pads to four digits, and accepts a number or its text.</summary>
        public class PaddingConverter : TypeConverter
        {
            public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType) => sourceType == typeof(string);

            public override bool CanConvertTo(ITypeDescriptorContext context, Type destinationType) => destinationType == typeof(string);

            public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value) => int.Parse((string) value, CultureInfo.InvariantCulture);

            public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType) =>
                Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString("0000", CultureInfo.InvariantCulture);
        }

        public class Converted
        {
            [Field(Key = true, Default = true)]
            public string Id { get; set; }

            public DateTime When { get; set; }

            public DateTime? Maybe { get; set; }

            public DateTimeOffset Offset { get; set; }

            [Field("any_case")]
            public DateTime AnyCase { get; set; }

            public List<Size> Sizes { get; set; }

            public Size Size { get; set; }

            public Uri Link { get; set; }

            public int Count { get; set; }

            [Field(Converter = typeof(PaddingConverter))]
            public int Code { get; set; }

            public bool Flag { get; set; }
        }

        /// <summary>Counts how often a mapper is built: each builds its own.</summary>
        public class CountedAnalyzer : PorterStemAnalyzer
        {
            public static int Created;

            public CountedAnalyzer() : base(Net.Util.LuceneVersion.LUCENE_48) => Created++;
        }

        public class Counted
        {
            [Field("body", Analyzer = typeof(CountedAnalyzer), Default = true)]
            public string Text { get; set; }
        }

        public class Doc
        {
            [Field(Key = true, CaseSensitive = true)]
            public string Id { get; set; }

            [Field("body", Analyzer = typeof(StandardAnalyzer), DefaultParserOperator = Operator.AND, Default = true)]
            public string Text { get; set; }

            [Field(Analyzer = typeof(PorterStemAnalyzer))]
            public string Stemmed { get; set; }

            public string Default { get; set; }

            [Field("exact_value", IndexMode.NotAnalyzed)]
            public string Exact { get; set; }

            public List<string> Tags { get; set; }

            [Field("word_list", Analyzer = typeof(StandardAnalyzer), DefaultParserOperator = Operator.AND)]
            public string[] Words { get; set; }

            [NumericField]
            public int Number { get; set; }
        }
    }
}
