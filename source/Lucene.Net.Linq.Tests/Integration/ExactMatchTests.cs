using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Linq.Mapping;
using Lucene.Net.Store;
using NUnit.Framework;

namespace Lucene.Net.Linq.Tests.Integration
{
    /// <summary><c>ExactMatch</c> is string equality on every kind of field.</summary>
    [TestFixture]
    public class ExactMatchTests
    {
        private LuceneDataProvider provider;
        private List<Doc> added;

        [SetUp]
        public void SetUp()
        {
            provider = new LuceneDataProvider(new RAMDirectory(), Net.Util.LuceneVersion.LUCENE_48);
            added = new List<Doc>();
        }

        [TearDown]
        public void TearDown() => provider.Dispose();

        private void Add(params Doc[] docs)
        {
            using (var session = provider.OpenSession<Doc>()) session.Add(docs);
            added.AddRange(docs);
        }

        private void AddTexts(params string[] texts) => Add(texts.Select(NewDoc).ToArray());

        private static Doc NewDoc(string text, int number) => new Doc
        {
            Id = "d" + number, Number = number, Default = text, Exact = text, Cased = text, Standard = text, Stemmed = text, Reversed = text,
            Tags = text == null ? new List<string>() : new List<string> { "other", text }, Words = text == null ? new string[0] : new[] { text, "Other Words" }
        };

        private IQueryable<Doc> Docs => provider.AsQueryable<Doc>();

        /// <summary>The query gives what the same condition gives in C# on the same documents, however it is asked.</summary>
        private int Check(Expression<Func<Doc, bool>> predicate)
        {
            var expected = added.Where(predicate.Compile()).OrderBy(d => d.Number).Select(d => d.Id).ToArray();
            var query = Docs.Where(predicate).OrderBy(d => d.Number);
            var label = predicate.ToString();

            Assert.That(query.ToList().Select(d => d.Id), Is.EqualTo(expected), label);
            Assert.That(query.Count(), Is.EqualTo(expected.Length), label);
            Assert.That(query.Any(), Is.EqualTo(expected.Length > 0), label);
            Assert.That(query.Skip(1).Take(2).ToList().Select(d => d.Id), Is.EqualTo(expected.Skip(1).Take(2)), label);
            Assert.That(query.Skip(1).Count(), Is.EqualTo(expected.Skip(1).Count()), label);
            Assert.That(query.FirstOrDefault()?.Id, Is.EqualTo(expected.FirstOrDefault()), label);
            Assert.That(Docs.Search(predicate).Count(), Is.EqualTo(expected.Length), label);
            return expected.Length;
        }

        private void CheckEveryField(string value, int count)
        {
            Assert.That(Check(d => d.Default.ExactMatch(value)), Is.EqualTo(count));
            Assert.That(Check(d => d.Exact.ExactMatch(value)), Is.EqualTo(count));
            Assert.That(Check(d => d.Cased.ExactMatch(value)), Is.EqualTo(count));
            Assert.That(Check(d => d.Standard.ExactMatch(value)), Is.EqualTo(count));
            Assert.That(Check(d => d.Stemmed.ExactMatch(value)), Is.EqualTo(count));
            Assert.That(Check(d => d.Reversed.ExactMatch(value)), Is.EqualTo(count));
            Assert.That(Check(d => d.Tags.ExactMatch(value)), Is.EqualTo(count));
            Assert.That(Check(d => d.Words.ExactMatch(value)), Is.EqualTo(count));
            Check(d => !d.Default.ExactMatch(value));
            Check(d => !d.Exact.ExactMatch(value));
            Check(d => !d.Standard.ExactMatch(value));
            Check(d => !d.Stemmed.ExactMatch(value));
            Check(d => !d.Tags.ExactMatch(value));
            Check(d => !d.Words.ExactMatch(value));
        }

        [TestCase("big dog")]
        [TestCase("The")]
        [TestCase("the")]
        [TestCase("")]
        [TestCase(" ")]
        [TestCase("big  dog ")]
        [TestCase(@"c:\temp\*.txt ? ""quoted""")]
        [TestCase("dogs running")]
        [TestCase("\u0130stanbul")]
        [TestCase("cafe\u0301")]
        public void IsTheWholeValue_OnEveryField(string value)
        {
            AddTexts(new[] { "big dog", "my big dog", "dog big", "Big Dog", "big dogs", "big  dog ", "The", "the", "", " ", null,
                @"c:\temp\*.txt ? ""quoted""", @"c:\temp\a.txt ? ""quoted""", "dogs running", "dog run", "\u0130stanbul", "istanbul", "caf\u00e9", "cafe\u0301" });

            CheckEveryField(value, 1);
            CheckEveryField(value + "x", 0);
        }

        [Test]
        public void AVeryLongValue()
        {
            var text = string.Join(" ", Enumerable.Range(0, 3000).Select(i => "w" + i));
            AddTexts(text, text + " more");
            Assert.That(Check(d => d.Standard.ExactMatch(text)), Is.EqualTo(1));
        }

        [Test]
        public void EqualityIsUnchangedBesideIt()
        {
            AddTexts("big dog", "my big dog");
            Assert.That(Docs.Count(d => d.Standard == "big dog"), Is.EqualTo(2));
            Assert.That(Docs.Count(d => d.Standard == "big dog" && d.Standard.ExactMatch("big dog")), Is.EqualTo(1));
            Assert.That(Docs.Count(d => d.Standard.AllMatch("my") || d.Standard.ExactMatch("big dog")), Is.EqualTo(2));
        }

        [Test]
        public void AfterPaging_AndInAJoin()
        {
            AddTexts("a dog", "A dog", "a dog", "cat");
            Assert.That(Docs.OrderBy(d => d.Number).Take(2).Where(d => d.Standard.ExactMatch("a dog")).ToList().Select(d => d.Id), Is.EqualTo(new[] { "d0" }));

            foreach (var pushdown in new[] { true, false })
            {
                provider.Settings.EnableJoinPushdown = pushdown;
                var ids = (from a in Docs join b in Docs.Where(x => x.Standard.ExactMatch("a dog")) on a.Id equals b.Id orderby a.Number select a.Id).ToList();
                Assert.That(ids, Is.EqualTo(new[] { "d0", "d2" }));
                var both = (from a in Docs join b in Docs on a.Id equals b.Id where b.Standard.ExactMatch("a dog") || a.Number == 3 orderby a.Number select a.Id + b.Id).ToList();
                Assert.That(both, Is.EqualTo(new[] { "d0d0", "d2d2", "d3d3" }));
            }
        }

        [Test]
        public void Facets_CountTheMatchesOnly()
        {
            AddTexts("a dog", "A dog", "a dog");
            var found = Docs.Where(d => d.Standard.ExactMatch("a dog")).Facets(out var facets, f => f.Count(d => d.Kind)).ToList();
            Assert.That(found, Has.Count.EqualTo(2));
            Assert.That(facets.For(d => d.Kind).Single().Count, Is.EqualTo(2));
        }

        [Test]
        public void InASession_ComparesWhatIsIndexed()
        {
            AddTexts("a dog");
            using (var session = provider.OpenSession<Doc>())
            {
                var doc = session.Query().Single();
                doc.Standard = "changed";
                Assert.That(session.Query().Single(d => d.Standard.ExactMatch("a dog")), Is.SameAs(doc));
                Assert.That(session.Query().Any(d => d.Standard.ExactMatch("changed")), Is.False);
                session.Rollback();
            }
        }

        [Test]
        public void WhatCannotBeCompared_Throws()
        {
            AddTexts("a");
            string none = null;
            Assert.That(() => Docs.Where(d => d.Default.ExactMatch(none)).ToList(), Throws.InstanceOf<ArgumentNullException>());
            Assert.That(() => "a".ExactMatch(none), Throws.InstanceOf<ArgumentNullException>());
            Assert.That(() => Docs.Where(d => d.Unstored.ExactMatch("a")).ToList(), Throws.InstanceOf<NotSupportedException>().With.Message.Contains("not stored"));
            Assert.That(Docs.Count(d => d.UnstoredExact.ExactMatch("a")), Is.EqualTo(1));
        }

        [Test]
        public void Random_SameAsLinqToObjects([Values(1, 2, 3)] int seed)
        {
            var random = new Random(seed);
            var words = new[] { "the", "The", "dog", "Dog", "dogs", "big", "Big", "a*", "\\", "x:y", "" };
            string Text() => random.Next(8) == 0 ? null : string.Join(random.Next(6) == 0 ? "  " : " ", Enumerable.Range(0, random.Next(4)).Select(_ => words[random.Next(words.Length)]));

            // Several commits, so several index segments; and some deleted documents.
            for (var batch = 0; batch < 4; batch++)
                Add(Enumerable.Range(0, 60).Select(i => NewDoc(Text(), batch * 60 + i)).ToArray());
            var deleted = added.Where(d => d.Number % 9 == 0).ToArray();
            using (var session = provider.OpenSession<Doc>()) session.Delete(deleted);
            added.RemoveAll(deleted.Contains);

            var matched = 0;

            for (var i = 0; i < 40; i++)
            {
                string Value() => (random.Next(3) == 0 ? null : added[random.Next(added.Count)].Exact) ?? Text() ?? "";
                string a = Value(), b = Value();
                var n = random.Next(240);

                matched += Check(d => d.Standard.ExactMatch(a) || d.Tags.ExactMatch(b));
                matched += Check(d => !(d.Stemmed.ExactMatch(a) || d.Default.ExactMatch(b)) && d.Number > n);
                matched += Check(d => (d.Exact.ExactMatch(a) && d.Number < n) || !d.Words.ExactMatch(b));
                matched += Check(d => !(d.Reversed.ExactMatch(a) && !d.Cased.ExactMatch(b)));
            }

            Assert.That(matched, Is.GreaterThan(1000));
        }

        public class ReversingConverter : TypeConverter
        {
            public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType) => sourceType == typeof(string);
            public override bool CanConvertTo(ITypeDescriptorContext context, Type destinationType) => destinationType == typeof(string);
            public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value) => Reverse((string)value);
            public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType) => Reverse((string)value);
            private static string Reverse(string text) => text == null ? null : new string(Enumerable.Reverse(text).ToArray());
        }

        public class Doc
        {
            [Field(Key = true, CaseSensitive = true)]
            public string Id { get; set; }

            [NumericField]
            public int Number { get; set; }

            public string Default { get; set; }

            [Field("exact_value", IndexMode.NotAnalyzed)]
            public string Exact { get; set; }

            [Field(CaseSensitive = true)]
            public string Cased { get; set; }

            [Field("body", Analyzer = typeof(StandardAnalyzer))]
            public string Standard { get; set; }

            [Field(Analyzer = typeof(PorterStemAnalyzer))]
            public string Stemmed { get; set; }

            [Field(Converter = typeof(ReversingConverter))]
            public string Reversed { get; set; }

            public List<string> Tags { get; set; }

            [Field("word_list", Analyzer = typeof(StandardAnalyzer))]
            public string[] Words { get; set; }

            [Field(Facet = true)]
            public string Kind { get; set; } = "k";

            [Field(Store = StoreMode.No)]
            public string Unstored { get; set; } = "a";

            [Field(IndexMode.NotAnalyzed, Store = StoreMode.No)]
            public string UnstoredExact { get; set; } = "a";
        }
    }
}
