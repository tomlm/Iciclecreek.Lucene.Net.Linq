[![Build and Test](https://github.com/tomlm/Iciclecreek.Lucene.Net.Linq/actions/workflows/BuildAndRunTests.yml/badge.svg)](https://github.com/tomlm/Iciclecreek.Lucene.Net.Linq/actions/workflows/BuildAndRunTests.yml)
[![NuGet](https://img.shields.io/nuget/v/Iciclecreek.Lucene.Net.Linq.svg)](https://www.nuget.org/packages/Iciclecreek.Lucene.Net.Linq)

## LINQ to Lucene
Iciclecreek.Lucene.Net.Linq is a .NET library that enables LINQ queries to run natively on a Lucene.Net index.

> This is a fork of the excellent library [Lucene.Net.Linq](http://github.com/chriseldredge/Lucene.Net.Linq) which has been fully Modernized for Lucene.Net 4.x and .NET 8+

## Installation

To install the [Iciclecreek.Lucene.Net.Linq package](http://nuget.org/packages/Iciclecreek.Lucene.Net.Linq),
run the following command in the [Package Manager Console](http://docs.nuget.org/docs/start-here/using-the-package-manager-console)

    PM> Install-Package Iciclecreek.Lucene.Net.Linq

## Port

This branch ports the Lucene.Net.Linq library from the original `Lucene.Net.Linq 3.0.3` /
`net40` baseline onto `Lucene.Net 4.8.0-beta00017` and SDK-style projects
multi-targeting `netstandard2.0;net8.0;net10.0`. Highlights:

- **Lucene.Net 4.8.0-beta00017** for the index, query, analysis, and
  query-parser packages.
- **Remotion.Linq 2.2.0** for the LINQ provider plumbing.
- **Microsoft.Extensions.Logging.Abstractions** replaces `Common.Logging`.
  Wire your logger via `Lucene.Net.Linq.Util.Logging.LoggerFactory =
  myFactory;` (defaults to `NullLoggerFactory`).
- **Tests** moved from RhinoMocks/NUnit 2 to **NSubstitute / NUnit 4**.

### New 4.x features

- **Vector similarity search** via `.Similar()` with automatic embedding at index and query time
- **Multi-targeting**: the library builds for `netstandard2.0`, `net8.0`,
  and `net10.0`; 
- **Polymorphic select** - searching for a base type always properly instantiated object types of the original type.
- **JOIN** LINQ join support utilizes search index to query across document types;
  joins whose result uses one side run inside Lucene (`Lucene.Net.Join`)
- **Facet counting** via `.Facets(...)`. Value counts (including on
  collection properties) and numeric/date range counts, collected in the
  same search pass as the results. See [Facets](#facets).
- **DocValues opt-in** (`[Field(DocValues = true)]` /
  `[NumericField(DocValues = true)]`). Writes a parallel column-store
  field at index time so sorting, grouping and faceting read from a
  packed forward index instead of uninverting the inverted index via
  `FieldCache`. Defaults to `false` on both attributes — opt in per
  field where sort/group performance matters. Silently ignored on
  collection (`IEnumerable<T>`) properties because Lucene.Net 4.8
  beta lacks `SortedNumericDocValuesField`.

### Features
* **Vector similarity search** via `.Similar()` with automatic embedding at index and query time
* **Default search property** (`[Field(Default = true)]`) — one property serves as the target for both free-text `Query()` and vector `Similar()` when no field is specified
* **Inline Lucene query syntax** via `.Query()` — embed wildcards, boolean operators, phrase queries and more directly in LINQ expressions
* **Text search without query syntax** via `.AllMatch()`, `.AnyMatch()`, `.PhraseMatch()`, `.PhrasePrefixMatch()` and `.FuzzyMatch()`, and exact string equality via `.ExactMatch()` — see [Query helpers](#query-helpers)
* **One-liner free-text search** via `provider.AsQueryable<T>("query string")`
* Automatically converts PONOs to Documents and back
* Add, delete and update documents in atomic transaction
* Unit of Work pattern automatically tracks and flushes updated documents
* Update/replace documents with \[Field(Key=true)\] to prevent duplicates
* Term queries
* Prefix queries
* Range queries and numeric range queries
* Complex boolean queries
* **LINQ joins** across document types, run inside Lucene as query-time joins when the result uses one side, otherwise joined in memory with semi-join pushdown via `TermsFilter`
* **`collection.Contains(field)`** — the LINQ "IN" pattern translates to an efficient `TermsFilter`
* Native pagination using Skip and Take
* **Facet counts** via `.Facets(...)`: per-value counts and numeric/date range buckets for any query
* Support storing and querying NumericField
* Polymorphic type hierarchies: store subtypes, query by base type, get back real types
* Automatically convert complex types for storing, querying and sorting
* Custom boost functions using IQueryable<T>.Boost() extension method
* Sort by standard string, NumericField or any type that implements IComparable
* Sort by item.Score() extension method to sort by relevance
* Specify custom format for DateTime stored as strings
* Register cache-warming queries to be executed when IndexSearcher is being reloaded
* Retrieve per-document term vectors (terms and frequencies) via `TermFreqVectorDocumentMapper<T>` for fields indexed with `TermVector = TermVectorMode.Yes`

## Examples

1. Using [fluent syntax](source/Lucene.Net.Linq.Tests/Samples/FluentConfiguration.cs) to configure mappings
1. Using [attributes](source/Lucene.Net.Linq.Tests/Samples/AttributeConfiguration.cs) to configure mappings
1. Specifying [document keys](source/Lucene.Net.Linq.Tests/Samples/DocumentKeys.cs)

## Mapping objects <=> documents

Iciclecreek.Lucene.Net.Linq maps plain CLR objects (POCOs) onto Lucene
`Document`s. You can describe the mapping in two ways: with attributes
on the type, or with a fluent code-first builder. Both produce the
same internal `IFieldMapper<T>` graph and are fully interchangeable.

### Attribute mapping

The simplest case: decorate properties with `[Field]` or
`[NumericField]`. Properties without an attribute are still mapped
with sensible defaults (analyzed, stored, OR query operator).

```csharp
[DocumentKey(FieldName = "Type", Value = "Article")]
public class Article
{
    [Field(Key = true)]
    public string Id { get; set; }

    [Field(IndexMode.Analyzed, DocValues = true)]
    public string Title { get; set; }

    [Field(IndexMode.NotAnalyzed)]
    public string Slug { get; set; }

    [NumericField]
    public int WordCount { get; set; }

    [NumericField(DocValues = true)]
    public DateTime PublishedAt { get; set; }

    [Field("body_text", Analyzer = typeof(EnglishAnalyzer))]
    public string Body { get; set; }

    public IList<string> Tags { get; set; }   // multi-valued, default mapping

    [QueryScore]
    public float Score { get; set; }          // populated at read time

    [IgnoreField]
    public string TransientUiState { get; set; }
}
```

#### `[Field]` options

| Option | Default | Notes |
| --- | --- | --- |
| `Field` (ctor) | property name | Backing Lucene field name. |
| `IndexMode` (ctor) | `Analyzed` | `Analyzed`, `NotAnalyzed`, `NotAnalyzedNoNorms`, `NoIndex`. |
| `Store` | `Yes` | Whether the original value is kept verbatim for read-back. |
| `Key = true` | `false` | Participates in the document primary key (used for replace/delete). Multiple properties can be marked. |
| `Default = true` | `false` | Marks this property as the default search property. Used by `.Query()`, `.Similar()`, and `AsQueryable<T>(string)` when no field is specified. Only one property per type should be marked. When not set, defaults to the first key or first indexed property. |
| `Boost` | `1.0f` | Index-time boost. |
| `Converter` | derived | Custom `TypeConverter` for non-string values. |
| `Format` | `yyyy-MM-ddTHH:mm:ss` for `DateTime` | Format string used by the default value-type converter. Ignored if `Converter` is set. |
| `CaseSensitive` | depends on converter | Disables `LowercaseExpandedTerms` in the query parser; also routes the field through `KeywordAnalyzer` instead of `CaseInsensitiveKeywordAnalyzer` when no explicit analyzer is set. |
| `DefaultParserOperator` | `OR` | `OR` or `AND` for parsed-string queries on this field. |
| `Analyzer` | `null` | Per-field analyzer type; must have a default ctor or one accepting `LuceneVersion`. Overridden by an analyzer passed to `LuceneDataProvider`. |
| `TermVector` | `No` | `No`, `Yes`, `WithPositions`, `WithOffsets`, `WithPositionsOffsets`. |
| `NativeSort` | `false` | When `true`, sort uses byte-wise string comparison instead of `IComparable.CompareTo`. Only meaningful when the converter's string output is alphanumerically sortable. |
| `DocValues` | `false` | Write a parallel `SortedDocValuesField` column. Opt in for fast sort/group/facet on hot fields. |
| `Facet` | `false` | Make the property's values countable with `.Facets(...)`. Works on collections. Numeric and date properties also support range counts. See [Facets](#facets). |

#### `[NumericField]` options

Trie-encoded numeric field. Use this for `int`, `long`, `float`,
`double`, `enum` (via underlying integral type), `DateTime` /
`DateTimeOffset` (via the built-in ticks converter), `bool` (via a
custom converter), or any other type your `TypeConverter` can map onto
one of the four primitive numeric types.

| Option | Default | Notes |
| --- | --- | --- |
| `Field` (ctor) | property name | Backing Lucene field name. |
| `Store` | `Yes` | |
| `Key` | `false` | |
| `Boost` | `1.0f` | **Silently dropped** — Lucene 4.8 numeric fields don't index norms. |
| `Converter` | built-in for `DateTime`/`DateTimeOffset` | `TypeConverter` mapping the property type to one of `int`/`long`/`float`/`double`. |
| `PrecisionStep` | `NumericUtils.PRECISION_STEP_DEFAULT` | Trie granularity. Smaller = faster range queries, larger index. |
| `DocValues` | `false` | Writes a parallel `NumericDocValuesField` / `SingleDocValuesField` / `DoubleDocValuesField` column. Opt in for fast sort. |
| `Facet` | `false` | Value and range counts with `.Facets(...)`. Range values go to a hidden `{Field}$range` doc-values column; the `DocValues` column is separate and not implied. See [Facets](#facets). |

#### Other attributes

- **`[IgnoreField]`** — exclude a public property from mapping entirely.
- **`[QueryScore]`** — populate a `float` property with the document's
  relevance score on read. No options.
- **`[DocumentKey(FieldName, Value)]`** *(class-level, repeatable)* —
  pins a constant field/value on every document of the class. Useful
  for adding fixed metadata fields. 

### Fluent (code-first) mapping

When you can't or don't want to put attributes on the type — DTOs from
another assembly, generated code, schemas built at runtime — use
`ClassMap<T>`:

```csharp
public class ArticleMap : ClassMap<Article>
{
    public ArticleMap() : base(LuceneVersion.LUCENE_48)
    {
        Key(a => a.Id);
        Property(a => a.Title).AnalyzedWith(new StandardAnalyzer(LuceneVersion.LUCENE_48));
        Property(a => a.Slug).NotAnalyzed();
        NumericField(a => a.WordCount);
        NumericField(a => a.PublishedAt).WithPrecisionStep(8);
        Property(a => a.Body).WithFieldName("body_text");
    }
}

var provider = new LuceneDataProvider(directory, LuceneVersion.LUCENE_48);
provider.RegisterCacheWarmingCallback<Article>(...);
using var session = provider.OpenSession(new ArticleMap());
```

The fluent and attribute paths are equivalent — you can mix them in a
single project, but not on the same type. The fluent API exposes one
method per option in the tables above.

### Custom converters

Anything Lucene can store is ultimately a string (text fields) or a
trie-coded primitive (numeric fields). For everything else, supply a
`TypeConverter`:

```csharp
public class VersionConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext c, Type t) => t == typeof(string);
    public override bool CanConvertTo(ITypeDescriptorContext c, Type t)   => t == typeof(string);
    public override object ConvertFrom(ITypeDescriptorContext c, CultureInfo i, object v) => Version.Parse((string)v);
    public override object ConvertTo(ITypeDescriptorContext c, CultureInfo i, object v, Type t) => v?.ToString();
}

public class Package
{
    [Field(Converter = typeof(VersionConverter))]
    public Version Version { get; set; }
}
```

For `[NumericField]`, the converter must be able to convert the
property type to one of `long`, `int`, `double`, or `float`. The
built-in `DateTimeToTicksConverter` and `DateTimeOffsetToTicksConverter`
are wired up automatically when you mark a `DateTime` /
`DateTimeOffset` property as `[NumericField]`.

### Multi-valued fields

Any property whose type implements `IEnumerable<T>` is treated as a
multi-valued field automatically. The element type drives the
underlying mapper, so `IList<string>` works with `[Field]` and
`IList<int>` with `[NumericField]`. Note that `DocValues=true` is
silently downgraded for collections in this Lucene.Net 4.8 beta —
`SortedNumericDocValuesField` isn't available, and
`SortedSetDocValuesField` doesn't fit single-value LINQ ordering.

### Document keys

**`[Field(Key = true)]`** on one or more properties marks a *primary
key* — a unique identifier within a document type. Adding a document
whose key collides with an existing one replaces the old document
in a single atomic transaction.

### Polymorphic type hierarchies

The library automatically supports inheritance hierarchies.
This means if you have `class Dog : Animal` and `class Cat : Animal`:

```csharp
// Store mixed subtypes through a base-type session
using (var session = provider.OpenSession<Animal>())
{
    session.Add(new Dog   { Id = "1", Name = "Rex",      Breed = "Shepherd" });
    session.Add(new Cat   { Id = "2", Name = "Whiskers", Indoor = true });
    session.Add(new GuideDog { Id = "3", Name = "Buddy", Breed = "Lab", Handler = "John" });
    session.Commit();
}

// Query by base type — returns all three, each as its real type
var animals = provider.AsQueryable<Animal>().ToList();
// animals[0] is Dog, animals[1] is Cat, animals[2] is GuideDog

// Query by middle type — returns Dog + GuideDog, not Cat
var dogs = provider.AsQueryable<Dog>().ToList();

// Query by leaf type — returns only GuideDog
var guides = provider.AsQueryable<GuideDog>().ToList();
```

Key behaviors:

- **Subtype-specific fields are fully indexed and hydrated.** A `Dog`
  stored via `OpenSession<Animal>()` retains its `Breed` property. When
  read back, `Breed` is populated even when querying as `Animal`.
- **Dirty tracking works across the hierarchy.** If you query a `Dog`
  through `ISession<Animal>` and change `Dog.Breed`, the session
  detects the modification and flushes it on commit.
- **Same key = same entity.** If a `Dog` and a `Cat` share the same
  `[Field(Key = true)]` value, the last write wins — they are treated
  as the same document.
- **Subtypes must have a parameterless constructor.** The library uses
  `Activator.CreateInstance` to instantiate the actual runtime type
  when reading polymorphic documents.

## Query semantics

Once you have a session, `provider.AsQueryable<T>()` returns an
`IQueryable<T>` that translates standard LINQ operators into Lucene
queries. Most of LINQ-to-objects works; the parts that don't, throw
at translation time with a clear message.

### Supported operators

| LINQ | Lucene equivalent |
| --- | --- |
| `Where(d => d.Field == value)` | `TermQuery`; on a tokenized field, any of the words of the value (all of them with `DefaultParserOperator = Operator.AND`). For the whole value use [`ExactMatch`](#query-helpers) |
| `Where(d => d.Field != value)` | Boolean `MUST_NOT` |
| `Where(d => d.Field.StartsWith("foo"))` | `PrefixQuery` |
| `Where(d => d.Field.EndsWith("foo"))` | `WildcardQuery` (`*foo`) |
| `Where(d => d.Field.Contains("foo"))` | `WildcardQuery` (`*foo*`) |
| `Where(d => d.Numeric > 5)` etc. | `NumericRangeQuery` |
| `Where(d => d.Field == null)` | Negated existence query |
| `&&`, `\|\|`, `!` | Boolean `MUST` / `SHOULD` / `MUST_NOT` |
| `OrderBy`, `OrderByDescending`, `ThenBy`, `ThenByDescending` | Multi-field `Sort` |
| `Skip(n).Take(m)` | `IndexSearcher.Search(query, n + m)` window |
| `First` / `FirstOrDefault` / `Single` / `SingleOrDefault` | `Take(1)` |
| `Any()` / `Any(predicate)` | `TotalHits > 0` |
| `Count()` / `LongCount()` | `TotalHits` |
| `Min` / `Max` | `Sort` ascending/descending + `Take(1)` |
| `Select(d => new { ... })` | Document projection (read only the fields you reference) |

### Query helpers

These methods go inside a `Where`, for what C# operators cannot say. The
last column is what each finds among four titles, on a field with a
tokenizing analyzer (`StandardAnalyzer`):
**A** `Big Dog`, **B** `my big dog`, **C** `dog big`, **D** `big red dog`.

| Helper | Finds | Example | Result |
| --- | --- | --- | --- |
| `ExactMatch(value)` | The whole value, as C# compares strings | `d.Title.ExactMatch("Big Dog")` | A |
| `AllMatch(text)` | Every word, in any order | `d.Title.AllMatch("big dog")` | A B C D |
| `AnyMatch(text)` | At least one of the words | `d.Title.AnyMatch("red my")` | B D |
| `PhraseMatch(text)` | The words together and in order | `d.Title.PhraseMatch("big dog")` | A B |
| `PhraseMatch(text, slop)` | The same, with up to `slop` moves of a word | `d.Title.PhraseMatch("big dog", 1)` | A B D |
| `PhrasePrefixMatch(text)` | A phrase whose last word is unfinished | `d.Title.PhrasePrefixMatch("big do")` | A B |
| `FuzzyMatch(text)` | Every word, each within 2 edits | `d.Title.FuzzyMatch("biig dogg")` | A B C D |
| `FuzzyMatch(text, maxEdits)` | The same, with 0 to 2 edits | `d.Title.FuzzyMatch("rad dog", 1)` | D |
| `Query(query)` | A query string in [Lucene syntax](#parsed-string-queries) | `d.Title.Query("re* OR my")` | B D |
| `Similar(text)`, `Similar(vector)` | The nearest in meaning, on a [vector field](#vector-similarity-search) | `d.Title.Similar("a puppy")` | by similarity |
| `==`, for comparison | Any of the words, like `AnyMatch` (all of them with `DefaultParserOperator = Operator.AND`) | `d.Title == "red my"` | B D |

- **On the document:** all but `ExactMatch` can be called on the document
  itself, `d.AllMatch("big dog")`, for its default search property.
- **On collections:** the `*Match` methods, `ExactMatch` and `Query` work on
  a collection of strings, `d.Tags.ExactMatch("C#")`.
- **Together:** they combine with other conditions by `&&`, `||` and `!`,
  except that `Similar` cannot be negated.
- **Before `Take` and `Skip`:** apart from `ExactMatch`, they only run in
  Lucene, so a `Where` that uses them has to come before `Take` or `Skip`,
  or it throws `NotSupportedException`. For the matches among the first
  rows, join those rows with the matches, on a unique key. The order of the
  first rows is kept:

  ```csharp
  var found = from first in docs.OrderBy(d => d.Title).Take(10)
              join match in docs.Where(d => d.Title.AllMatch("dog")) on first.Id equals match.Id
              select first;
  ```

[Exact strings](#exact-strings), [Searching text](#searching-text) and
[Parsed string queries](#parsed-string-queries) have the details.

### Exact strings

`==` searches the field for a text, by the field's analyzer: it ignores
case on a default field, and on a tokenized field it finds any of the
words, anywhere in the value. `ExactMatch` is string equality on any field:

```csharp
// "Big Dog" only; not "big dog", "my big dog" or "Big Dog!"
var found = articles.Where(a => a.Title.ExactMatch("Big Dog")).ToList();

// One of the values is exactly this
var tagged = articles.Where(a => a.Tags.ExactMatch("C#")).ToList();
```

- On a field indexed as written (`NotAnalyzed`, or `CaseSensitive`
  without an analyzer) it is a `TermQuery`. For a property that is mostly
  compared exactly, this is the fastest mapping.
- On any other field the index finds the documents that hold every word
  of the value, and the stored value of each is read and compared. This
  happens inside the search, so `Count`, `Skip`, `Take`, `OrderBy`, joins,
  facets and `!` see the exact matches only. The field has to be stored,
  or it throws `NotSupportedException`.
- When the index has no word of the value (it is empty, or only stop
  words), or the property has a converter, the stored value of every
  document is compared, and a warning is logged. That is slow on a large
  index.
- A null property does not match. A null value throws
  `ArgumentNullException`; use `== null` for that.

### Searching text

The `*Match` methods search for plain text. Use them for what a user
typed: nothing in the text is query syntax, so nothing has to be escaped.

```csharp
var found = provider.AsQueryable<Article>()
    .Where(a => a.Title.AllMatch("big dog") && !a.Tags.AnyMatch("archived draft"))
    .ToList();
```

- They work on a string property, on a collection of strings, and on the
  document itself (`a.AllMatch("big dog")`), which searches the default
  search property.
- The text is analyzed as the field is, so case, stemming and stop words
  follow the field's configuration. A default or `NotAnalyzed` field is
  indexed as one term and is matched as a whole: `AllMatch("dog")` does
  not find `big dog` there. Give the field a tokenizing analyzer such as
  `StandardAnalyzer` to search for words.
- Text that analysis leaves nothing of (only stop words) matches nothing.
  Null or empty text throws `ArgumentException`.
- They combine with `&&`, `||`, `!` and `Boost`:
  `a.Title.AllMatch("dog").Boost(2f) || a.Body.AllMatch("dog")`.
- The values of a collection are searched as one text, so `AllMatch` can
  find its words in different values, and a phrase can run from one value
  into the next.
- `FuzzyMatch` compares the indexed terms, and a word needs more
  characters than the edits it is allowed. It finds every word within the
  edits, and ranks closer ones first; words beyond the 1024 closest are
  found, but not ranked. `PhrasePrefixMatch` looks up every indexed word
  with the prefix, so a one-letter prefix is slow on a large index.

### Collection Contains ("IN" queries)

The LINQ `collection.Contains(field)` pattern translates to an efficient
`TermsFilter` -- a single-pass filter that matches documents whose field
value appears in the collection. This is the Lucene equivalent of SQL's
`IN` operator.

```csharp
var allowedCategories = new[] { "tech", "science", "health" };

var articles = provider.AsQueryable<Article>()
    .Where(a => allowedCategories.Contains(a.Category))
    .ToList();
```

This produces `ConstantScoreQuery(TermsFilter([Category:tech, Category:science, Category:health]))` -- much more efficient than chaining
`||` equality checks, especially for large collections. Works with
arrays, lists, and any `IEnumerable<T>`, including captured variables.

You can combine it with other predicates:

```csharp
var results = provider.AsQueryable<Article>()
    .Where(a => allowedCategories.Contains(a.Category) && a.WordCount > 500)
    .ToList();
```

An empty collection matches nothing (returns zero results).

### Joins

LINQ `join` syntax works across document types. A join whose result
uses only one of its two sides runs inside Lucene as a query-time join
(`Lucene.Net.Join`); other joins load both sides and are joined in
memory. Both give the same rows, with normal LINQ semantics: `Skip`,
`Take`, `First`, `Count` and `Any` apply to the joined rows.

```csharp
var articles = provider.AsQueryable<Article>();
var authors  = provider.AsQueryable<Author>();

// Single join
var results = (
    from article in articles
    join author in authors on article.AuthorId equals author.Username
    select new { article.Title, author.DisplayName }
).ToList();
```

Multiple joins chain naturally:

```csharp
var categories = provider.AsQueryable<Category>();

var results = (
    from article in articles
    join author in authors on article.AuthorId equals author.Username
    join category in categories on article.CategoryId equals category.Id
    select new { article.Title, author.DisplayName, category.Label }
).ToList();
```

Where clauses on the outer side are pushed into Lucene before the join:

```csharp
var results = (
    from article in articles.Where(a => a.Title.Contains("lucene"))
    join author in authors on article.AuthorId equals author.Username
    select new { article.Title, author.DisplayName }
).ToList();
```

Method syntax also works:

```csharp
var results = provider.AsQueryable<Article>()
    .Join(
        provider.AsQueryable<Author>(),
        article => article.AuthorId,
        author => author.Username,
        (article, author) => new { article.Title, author.DisplayName })
    .ToList();
```

The inner side can have its own filter:

```csharp
var results = (
    from article in articles
    join author in authors.Where(a => a.Country == "DE") on article.AuthorId equals author.Username
    select article
).Take(20).ToList();
```

**Keys follow the field's configuration.** Keys are compared as the
terms they are indexed as, the same way a `Where` on the field matches.
A default-mapped string key (`[Field]`) is lowercased, so `"Alice"`
joins `"alice"`; a `CaseSensitive` or `NotAnalyzed` key joins exactly.
When only one of the two keys is indexed exactly, the values are
compared and the join is case-sensitive: `"Bob"` joins `"Bob"` and
not `"bob"`.

#### Joins that run inside Lucene

When the select, ordering and paging mention only one side, the other
side is never loaded. It becomes a filter built with
`JoinUtil.CreateJoinQuery`, and sorting, `Skip`/`Take`, `Count` and
`Any` run in the index:

```csharp
// Only articles are returned; authors only decide which ones.
from article in articles
join author in authors on article.AuthorId equals author.Username
orderby article.Published descending
select article                      // .Take(20), .Count(), .Any() …

// Only the inner side is returned; the query runs on it.
from author in authors.Where(a => a.Country == "DE")
join article in articles on author.Username equals article.AuthorId
select article
```

In a chained join, each join is decided on its own: joins whose inner
side the result doesn't use become filters, and the rest are joined in
memory.

A join runs inside Lucene only when all of these hold; otherwise it is
joined in memory and the reason is logged at debug level
(`Join pushdown skipped: …`):

- **Keys:** both keys are a plain mapped string property (`a.AuthorId`),
  not composite or computed, and not numeric, converted or a collection.
- **One term per document:** each key field is `NotAnalyzed`, or uses the
  default keyword analyzers. A field whose analyzer can produce several
  terms doesn't qualify, nor does a lowercased key with
  `DocValues = true` (the column keeps the original casing).
- **Same form:** both key fields are case-sensitive, or both are not.
- **Unique key on the unused side:** the unused side's key is that type's
  only `Key` property, so no row would repeat. A lone `Any()` doesn't
  need this. If duplicates were added with `KeyConstraint.None`, a row
  appears once instead of once per duplicate.
- **Same provider:** both sides come from the same `LuceneDataProvider`.
- **Plain unused side:** the unused side is only filtered: no
  `Take`/`Skip`, no projection, no joins of its own. An `OrderBy` on it
  is ignored, since it can't affect the rows.
- **Outer source not paged:** the outer source has no `Skip`/`Take` of
  its own ahead of the join (`articles.Take(10).Join(...)`), because
  that paging has to happen before the join.
- **No vector clause on the unused side:** the side that becomes a
  filter has no `.Similar(...)`: "the nearest documents" is not a set a
  filter can stand for. The returned side may use `.Similar(...)`; the
  join then narrows the documents before the nearest are chosen.
- **Unordered sides when the inner side is returned:** neither the outer
  side nor the inner sequence is ordered ahead of the join, and the
  query doesn't order by score. In a LINQ join the rows follow the
  outer side's order, which a query on the inner side can't reproduce.
- **Inner join:** group joins and outer joins (`into` … `DefaultIfEmpty`)
  are not supported by either path.

The first join on a key field reads that field's terms into Lucene's
`FieldCache` (per segment, kept until the searcher reloads). A
case-sensitive key with `DocValues = true` skips that cost.

Both paths return the same rows, in the same order where the query
orders them. A `where` on one side runs in that side's Lucene query on
either path, and an `orderby` sorts strings the way Lucene sorts the
field (ordinal, by the indexed term) on either path. Two things are
left open:

- When a query pages without an `OrderBy`, which rows it gets is
  unspecified and can differ between the paths.
- Rows that tie on every `orderby` key can come in a different order,
  so add a unique key to the `orderby` when paging depends on it.

Set `provider.Settings.EnableJoinPushdown = false` to always join in
memory.

#### Joins in memory

A join whose result uses both sides has to build its rows in memory,
because a Lucene join returns documents from one side only. When the
keys qualify (the first three conditions above and the same provider),
the outer side is first narrowed with the same kind of join filter, so
only outer documents that have a matching inner document are loaded. A
filter on the inner side therefore cuts the outer load too:

```csharp
// Only articles by German authors are loaded, then paired with their authors.
from article in articles
join author in authors.Where(a => a.Country == "DE") on article.AuthorId equals author.Username
select new { article.Title, author.DisplayName }
```

Narrowing needs no unique key. It is skipped when the inner sequence
has its own `Take`/`Skip`, the outer source is paged ahead of the join,
or the inner sequence has a `.Similar(...)` clause. It pays off when
the inner side rules out much of the outer side; when nearly every
outer document joins, it adds a small cost and removes nothing.

The join itself then runs as follows:

1. The outer query executes as a normal Lucene search.
2. Distinct join key values are extracted from the outer results.
3. A `TermsFilter` is built from those keys and pushed into the inner
   query -- only inner documents matching an outer key are fetched.
4. Both materialized sides are joined in memory via `Enumerable.Join`,
   and paging and scalar operators are applied to the joined rows.

This is efficient when the outer result set is selective (few distinct
keys), but loads both sides for broad queries that can't be narrowed.

A `where` written after the join that reads one joined source
(`where author.Country == "DE"`) is added to that source's own Lucene
query. It means what a `Where` on that field means anywhere else (it
follows the field's analyzer and case handling) and has to be something
Lucene can translate, and less of that side is loaded.

A `where` that compares two sources (`where article.Nick == author.Nick`)
can't run in a single Lucene query. It is applied to the joined rows and
compares values the way C# does (see [LINQ semantics](#linq-semantics)).
Such a query uses both sides, so it is joined in memory whatever the
setting and gives the same rows. The same applies to a `where` on a
joined source that is a local collection, has a projection, or has its
own `Take`/`Skip`.

An `orderby` that refers to a joined source is applied to the joined
rows. Strings are ordered as Lucene sorts that field: by ordinal, on the
indexed term (so a default, lowercased field sorts case-insensitively),
or on the value as written when the field has `DocValues`.

### Parsed string queries

For cases where you need raw Lucene query syntax — wildcards,
fuzzy search, boosting, range, fielded queries — there are three
approaches, from simplest to most flexible:

**One-liner** — `AsQueryable<T>(string)` parses the query against the
type's `DefaultSearchProperty` and returns a filtered `IQueryable<T>`:

```csharp
var results = provider.AsQueryable<Article>("kitten* OR dog*").ToList();
```

**Inline in LINQ** — `.Query()` embeds Lucene syntax directly in a
LINQ expression, composable with other predicates:

```csharp
// Against the default search property
var results = provider.AsQueryable<Article>()
    .Where(a => a.Query("kitten* OR dog*") && a.WordCount > 500)
    .ToList();

// Naming the properties
var results = provider.AsQueryable<Article>()
    .Where(a => a.Query("Title:lucene AND WordCount:[500 TO *]"))
    .ToList();

// Against a specific property
var results = provider.AsQueryable<Article>()
    .Where(a => a.Title.Query("lucene~0.8") && a.Category == "tech")
    .ToList();
```

**Pre-built Query object** — for full control, use `Where(Query)`:

```csharp
var parser = provider.CreateQueryParser<Article>();
var query = parser.Parse("Title:foo* AND WordCount:[500 TO 2000]");
var results = provider.AsQueryable<Article>().Where(query).ToList();
```

All three read a string the same way:

- Fields are named by property, as written in C# (`Title`, not `title` or
  the name of the field in the index). Inside `.Query()` the name of a
  field in the index works too.
- A term without a name is looked for in the default search property, or
  in the property `.Query()` is called on. That property's
  `DefaultParserOperator` is what stands between terms with no operator.
- A date, enum or `Uri` property is searched for the text it is indexed as,
  which for a `DateTime` is `yyyy-MM-ddTHH:mm:ss` in UTC unless it has a
  `Format`: `Created:[2019 TO 2020-12-31]`, `Status:Draft`. (Not in a
  `[NumericField]`, which is indexed as a number.) If the property has a
  custom converter that accepts text, the converter is applied first.
- A leading wildcard (`*foo`) is allowed, and wildcard, prefix and fuzzy
  terms keep their case on a case-sensitive field.
- The string has to be valid syntax, or it throws `ParseException`. For
  text a user typed, use [`AllMatch` and its siblings](#searching-text).

### Score and boost

```csharp
// The best matches come first without any OrderBy.
var top = documents
    .Where(d => d.Body.Query("lucene"))
    .Take(10);

// To combine relevance with another key, use OrderBy, not OrderByDescending.
var topThenNewest = documents
    .Where(d => d.Body.Query("lucene"))
    .OrderBy(d => d.Score())
    .ThenByDescending(d => d.Published)
    .Take(10);

// Per-query boost. Boost expressions can use document fields.
var boosted = documents
    .Where(d => d.Body.Query("lucene"))
    .Boost(d => d.WordCount / 100.0f);
```

**The direction is the reverse of what LINQ suggests:** `OrderBy(d =>
d.Score())` puts the highest score first, and `OrderByDescending(d =>
d.Score())` the lowest. Sorting by a `[QueryScore]` property in a query
does the same.

`Score()` is an extension on the document type, available inside
queries even when the POCO has no `[QueryScore]` property; mark a
property `[QueryScore]` to also have the score materialized onto each
returned object.

### Pagination

`Skip(n).Take(m)` translates to a Lucene window read. Lucene scores
the entire result set up to `n + m` and returns the requested slice,
so very large `Skip` values are slower than a key-set / cursor
approach — prefer cursoring on a sortable key field for deep paging.

### LINQ semantics

Queries give the results LINQ defines. Where Lucene can't produce them
in one search, the library runs what it can in Lucene and applies the
rest to the rows it loaded:

- **Ordering:** a later `OrderBy` is the primary sort and an earlier one
  only breaks ties, as in LINQ. Use `ThenBy` (or `orderby a, b`) for
  secondary keys.
- **Clauses after paging:** in `query.Take(10).Where(...)` or
  `query.Skip(5).OrderBy(...)`, the page is read from Lucene first and
  the `Where` or `OrderBy` is applied to it, along with whatever is
  written after that (`query.Take(10).Where(...).Take(3).Select(...)`).
  The same holds when the paged source is a join. A `Select` or more
  paging directly after a page still runs in Lucene.
- **Operators Lucene doesn't implement:** `Sum`, `Average`, `Distinct`,
  `Contains(item)`, `All`, `Aggregate`, `DefaultIfEmpty` and `Cast` run
  on the rows of the query up to that point, and so do `Min` and `Max`
  (with or without a selector) when they follow a `Skip` or `Take`.
  Anything written after them is applied to their result
  (`query.Select(...).Distinct().OrderBy(...)`). These load every row
  they need, so filter first.
- **Counting and paging:** `Count()` honours an earlier `Take`,
  `Last()` after a `Skip` past the end finds no row, and neither does
  `First()` after paging that leaves none (`Take(2).Skip(3)`).

A clause applied to loaded rows compares values the way C# does:

- A `Where` on a string there is exact and case-sensitive, where the
  same `Where` run by Lucene follows the field's analyzer.
- `ids.Contains(d.Id)` and `d.Tags.Any(...)` work there when the
  collection is in memory. A sub-query over another Lucene query
  throws `NotSupportedException`.
- An `OrderBy` there orders strings by ordinal, as Lucene does, not by
  the current culture as LINQ to Objects does. When the key is a mapped
  property of the documents, it is ordered as Lucene sorts that field
  (by the indexed term, so a lowercased field sorts case-insensitively).

### Sorting and DocValues

`OrderBy` / `OrderByDescending` translate into Lucene `SortField`s.
The selection rules:

- `[NumericField]` properties → typed numeric `SortField` (correct
  numeric ordering).
- `[Field]` reference-type properties with a `TypeConverter`
  implementing `IComparable` / `IComparable<T>` → custom comparator
  that calls `CompareTo`, reading bytes from `FieldCache.GetTerms`.
- Plain `[Field]` strings → `SortFieldType.STRING`.
- Anything with `DocValues = true` → typed `SortField` reading from
  the column store, much faster on first touch.

For hot sort fields, opt into DocValues:

```csharp
[Field(DocValues = true)]
public string Title { get; set; }

[NumericField(DocValues = true)]
public DateTime PublishedAt { get; set; }
```

Without DocValues, the first sort on a field per segment uninverts
the inverted index via `FieldCache` — correct, but pays an O(n) cost
on first touch and holds the result in memory. With DocValues, the
sort reads directly from a packed column.

## Facets

`.Facets(...)` counts how many matching documents carry each value of
one or more properties, and how they fall into ranges, in the same
search pass that produces the results. It uses Lucene's sorted-set
doc-values facets (no taxonomy index).

Mark the properties to count:

```csharp
public class Passage
{
    [Field(IndexMode.NotAnalyzed, Facet = true)]
    public string Pile { get; set; }

    [Field(IndexMode.NotAnalyzed, Facet = true)]
    public string[] Topics { get; set; }          // collections work

    [Field(Facet = true)]
    public DateTime Date { get; set; }            // value and range counts

    [NumericField(Facet = true)]
    public int Pages { get; set; }
}

// fluent equivalent
map.Property(p => p.Topics).NotAnalyzed().Facet();
map.Property(p => p.Pages).AsNumericField().Facet();
```

Then ask for counts on any query:

```csharp
var page = provider.AsQueryable<Passage>()
    .Where(p => p.Pile == "news")
    .Facets(out var facets, f => f
        .Count(p => p.Topics)                   // every value, by count descending
        .Count(p => p.Pile, top: 10)            // at most 10 values
        .Ranges(p => p.Date, FacetRange.Monthly(start, end))
        .Ranges(p => p.Pages, new[]
        {
            new FacetRange("short", null, 100),  // null = unbounded
            new FacetRange("long", 100, null),
        }))
    .Take(20)
    .ToList();

foreach (var v in facets.For(p => p.Topics))
    Console.WriteLine($"{v.Label}: {v.Count}");
```

How it behaves:

- **Counts cover every matching document**, regardless of `Skip`/`Take`.
  `Take(0)` and `Count()` also fill them.
- **Counts are filled when the query executes.** Reading `facets`
  before then throws, and re-running the query replaces them. Call
  `.Facets(...)` before any `Select`.
- **Value counts** are ordered by count descending, then by value. A
  label is not analyzed, so `"Berlin"` and `"berlin"` are separate
  values. Null and empty values are skipped.
  - **`[Field]` properties:** the label is the value as indexed (the
    converter's string output).
  - **`[NumericField]` properties:** the label is the value in
    invariant-culture form. Dates are converted to UTC first, so one
    instant is one label: `yyyy-MM-ddTHH:mm:ss` for `DateTime`, the
    round-trip `"o"` format for `DateTimeOffset`.
- **Range counts** are returned in the order the ranges were given.
  Ranges are half-open (`[min, max)`) by default. A document is counted
  in every range that contains its value. `FacetRange.Daily`, `Monthly`
  and `Yearly` build date buckets.
- **Where range values come from:** a hidden numeric doc-values column
  named `{Field}$range`. The property's own field is unchanged, so
  existing queries, sorting and `Format` behave as before.
  - **Numeric fields:** `[NumericField(Facet = true)]` stores the number
    it indexes, as a `long` or a `double`. For dates that is the ticks
    the built-in converter produces: UTC ticks for `DateTime`,
    `DateTimeOffset.Ticks` for `DateTimeOffset`. `Facet` does not turn
    on `DocValues`; set both to get the sort column as well.
  - **Other numeric and date properties:** dates are stored as UTC
    ticks.
  - **Collections:** value counts only. Lucene 4.8 has no multi-valued
    numeric doc-values, so range counts don't work on them.
- **Vector queries:** facets count the same resolved query as the
  results. For a pure `.Similar(...)` query the matching set is the K
  nearest neighbours among the documents the search filter leaves,
  where K is the `Take` value plus any `Skip` (10 without a `Take` or
  with `Take(0)`).
  With other predicates, the predicates decide the matching set.
- **Existing indexes:** documents written before `Facet` was set have
  neither facet values nor the `{Field}$range` column. They are still
  returned by queries, but they aren't counted, by value or by range,
  until they are re-indexed.
- **Reader state:** the facet ordinal map is built on the first facet
  query after each searcher (re)load and cached for that searcher.
- **Custom field mappers:** a mapper added with `AddField` takes part
  if it implements `IFacetFieldMapper<T>`. `ReflectionFieldMapper<T>`
  does this; its constructor overload takes a `facet` argument.

## Sessions, transactions, and the data provider

```csharp
var directory = FSDirectory.Open(new DirectoryInfo("./index"));
var provider  = new LuceneDataProvider(directory, LuceneVersion.LUCENE_48);

using (var session = provider.OpenSession<Article>())
{
    session.Add(new Article { Id = "1", Title = "Hello" });

    var hits = session.Query()
        .Where(a => a.Title == "hello")
        .ToList();

    foreach (var doc in hits) doc.Title = doc.Title.ToUpperInvariant();

    session.Commit();    // single atomic flush; rollback on exception
}
```

Key points:

- A session implements the **unit of work** pattern. It tracks every
  document you add, every document you read (so dirty-checking can
  detect mutations), and every key you delete. `Commit()` flushes
  them in a single atomic transaction; `Dispose()` without `Commit()`
  rolls them back.
- `Add` on a document whose `[Field(Key = true)]` matches an existing
  key **replaces** the existing document, in the same transaction.
- `Delete(key)` and `DeleteAll()` are also queued and flushed at
  commit time.
- `provider.AsQueryable<T>()` opens a read-only view that doesn't need
  a session — convenient for read-only OData / API endpoints.

### Cache-warming callbacks

Lucene reopens its `IndexSearcher` periodically as the index changes.
You can register queries to run on the new searcher *before* it
becomes visible, so the first user query doesn't pay the warm-up
cost:

```csharp
provider.RegisterCacheWarmingCallback<Article>(queryable =>
{
    queryable.OrderByDescending(a => a.PublishedAt).Take(50).ToList();
});
```

### Logging

Wire up a logger factory once, at startup:

```csharp
Lucene.Net.Linq.Util.Logging.LoggerFactory = LoggerFactory.Create(b =>
    b.AddConsole().SetMinimumLevel(LogLevel.Debug));
```

The library logs query translation steps, cache reload events, and
session commit summaries. Defaults to `NullLoggerFactory` if you
don't set one.

## Vector Similarity Search

The library supports vector similarity search. String properties can
opt in via `[VectorField]` or the fluent `.AsVectorField()` API. Embeddings
are automatically computed at index time and ranked by similarity at
query time using `.Similar()`.

### Configuring an embedding generator

Vector search requires an `IEmbeddingGenerator<string, Embedding<float>>`
(from `Microsoft.Extensions.AI`). Any implementation works --
OpenAI, Azure OpenAI, Ollama, or a local model. For local / offline
scenarios, [ElBruno.LocalEmbeddings](https://nuget.org/packages/ElBruno.LocalEmbeddings)
is a good choice -- under 20 MB and works great offline:

```csharp
using ElBruno.LocalEmbeddings;
using ElBruno.LocalEmbeddings.Options;

var generator = new LocalEmbeddingGenerator(new LocalEmbeddingsOptions
{
    ModelName = "SmartComponents/bge-micro-v2",
    PreferQuantized = true
});

var provider = new LuceneDataProvider(directory, LuceneVersion.LUCENE_48);
provider.Settings.EmbeddingGenerator = generator;
```

### Attribute mapping

Add `[VectorField]` alongside `[Field]` on any string property:

```csharp
public class Article
{
    [Field(Key = true)]
    public string Id { get; set; }

    [Field, VectorField]
    public string Title { get; set; }

    [Field]
    public string Category { get; set; }
}
```

A common pattern is a **compound property** that combines multiple text
fields into one search surface, marked as both the default search property
and a vector field:

```csharp
public class Article
{
    [Field(Key = true)]
    public string Id { get; set; }

    [Field]
    public string Title { get; set; }

    [Field]
    public string Body { get; set; }

    [Field(Default = true), VectorField]
    public string Content => $"{Title} {Body}";
}
```

This makes `Content` the target for both `article.Query("lucene*")` (free-text)
and `article.Similar("machine learning")` (vector similarity).

### Fluent mapping

```csharp
public class ArticleMap : ClassMap<Article>
{
    public ArticleMap() : base(LuceneVersion.LUCENE_48)
    {
        Key(a => a.Id);
        Property(a => a.Title).AsVectorField();
        DefaultProperty(a => a.Title);
    }
}
```

### Querying with `.Similar()`

**Property-level** -- search against a specific field's embeddings:

```csharp
var results = provider.AsQueryable<Article>()
    .Where(a => a.Title.Similar("a cute cat napping"))
    .Take(5)
    .ToList();
```

**Object-level** -- search against the default search property
(set via `[Field(Default = true)]` or `classMap.DefaultProperty()`):

```csharp
var results = provider.AsQueryable<Article>()
    .Where(a => a.Similar("machine learning breakthroughs"))
    .Take(5)
    .ToList();
```

**Hybrid** -- `.Similar()` composes naturally with other predicates. Filters
are applied first, then matching documents are ranked by similarity:

```csharp
// Only animals, ranked by similarity
var results = provider.AsQueryable<Article>()
    .Where(a => a.Title.Similar("furry animals") && a.Category == "animals")
    .Take(3)
    .ToList();
```

### Filters run before vectors

Comparing vectors is the expensive part of a query, so every other
condition narrows the documents first:

- **Other conditions select, `Similar` ranks.** It makes no difference
  whether the conditions share a `Where` with `Similar`, come in an
  earlier or later `Where`, or are a Lucene `Query`. Only the documents
  they select are compared with the query vector. Nothing is cut off:
  without a `Take` every selected document comes back, most similar
  first.
- **`Similar` alone returns the K nearest.** K is the `Take` (plus any
  `Skip`), or 10. The document type and any join that runs inside
  Lucene are applied before the K are chosen, so the K are always
  documents the query can return.
  - On .NET 10 the search goes to the vector library
    (`Iciclecreek.Lucene.Net.Vector`). It keeps the vectors in memory
    per index segment, compares small segments one by one, and builds
    an approximate (HNSW) graph for larger ones in the background, so
    a query after a write does not wait for a rebuild.
  - When the document type or a join leaves only a small share of the
    index, those documents are read from the index and compared one by
    one instead. The result is exact.
  - `Settings.VectorExactSearchLimit` (default 0) raises the point
    below which documents are always compared one by one from the
    index, which keeps small result sets out of the library's memory.
  - Other runtimes always compare one by one.
- **Several `Similar` calls** in one query score the selected documents
  by each and add the scores.
- **`a || x.Similar(q)`** matches the documents of `a` plus the K
  nearest.
- **`!x.Similar(q)`** throws `NotSupportedException`.



## Integration with OData

Lucene.Net.Linq supports both [WCF Data Services](http://msdn.microsoft.com/en-us/library/cc668792.aspx)
and [WebApi OData](http://www.asp.net/web-api/overview/odata-support-in-aspnet-web-api). These libraries
by default support a feature known as Null Propagation that adds null safety to LINQ Expressions to
avoid NullReferenceException from being thrown when operating on a property that may be null.

A simple expression like:

```c#
from doc in Documents where doc.Name.StartsWith("Sample") select doc;
```

Is translated into:

```c#
from doc in Documents where (doc != null && doc.Name != null
    && doc.Name.StartsWith("Sample")) select doc;
```

Null Propagation is designed to work with [LINQ To Objects](http://msdn.microsoft.com/en-ca/library/bb397919.aspx)
but is not required for LINQ providers such as Lucene.Net.Linq. Lucene.Net.Linq does its best to remove
these null-safety checks when translating a LINQ expression tree into a Lucene Query, but for best
performance it is recommended to simply turn the feature off, as in this example:

```c#
public class PackagesODataController : ODataController
{
    [EnableQuery(HandleNullPropagation = HandleNullPropagationOption.False)]
    public IQueryable<Package> Get()
    {
        return provider.AsQueryable<Package>();
    }
}
```

## Upcoming features / ideas / bugs / known issues

See Issues on the GitHub project page.

### Unsupported Characters in Indexed Properties

Some characters, even when using a KeywordAnalyzer or equivalent, will
not be handled correctly by Lucene.Net.Linq, such as `\`, `:`, `?` and `*`
because these characters have special meaning to Lucene's query parser.

This means if you want to index a DOS style path such as `c:\dos` and
later retrieve documents using the same term, it will not work properly.

These characters are perfectly fine for fields that will be analyzed
by a tokenizer that would remove them, but exact matching on the entire
value is not possible.

If exact matching is required, these characters should be replaced
with suitable substitutes that are not reserved by Lucene.

#### 3.x => 4.x Changes

A handful of subsystems shifted because the underlying Lucene API was
removed or substantially reworked between 3.0.3 and 4.8:

- **Document-level boost** was removed in Lucene 4.8 (only field-level
  boost remains). The old `[DocumentBoost]` attribute and the document
  boost read/write hooks have been deleted. Equivalent functionality
  must be expressed as field-level boost or as a custom scoring query.
- **Numeric-field boost** is dropped — Lucene 4.8 numeric fields don't
  index norms, so per-field boost on `Int32Field`/`Int64Field`/etc. has
  no effect. The `Boost` property on `[NumericField]` is accepted for
  source compatibility but silently ignored at index time.
- **Converter-based custom sort** is back, on a new code path. Properties
  whose type implements `IComparable` / `IComparable<T>` and has a
  `TypeConverter` (e.g. `System.Version`) sort correctly via
  `GenericConvertableFieldComparatorSource` /
  `NonGenericConvertableFieldComparatorSource`, which read field bytes
  through `FieldCache.GetTerms`. Value-type properties (`int`, `bool`,
  `DateTime`, nullables) cannot use this path because Lucene 4.8's
  `FieldComparer<T>` constrains `T : class` — mark them `[NumericField]`
  for true numeric ordering, otherwise they fall back to string sort.
- **`MergePolicyBuilder`** is now a `Func<MergePolicy>` returning the
  policy to install. Lucene 4.8 requires the merge policy to be set on
  `IndexWriterConfig` *before* the writer is constructed, so the old
  delegate signature that received the live `IndexWriter` no longer
  fits.

## Upgrading from Lucene.Net.Linq 3.x

`Iciclecreek.Lucene.Net.Linq` 4.x is source-compatible for the most common usage
shape — annotated POCOs, `LuceneDataProvider`, `OpenSession`, LINQ
queries — but the underlying Lucene 3 → 4.8 jump forces a few changes.

**Index files are not compatible.** Lucene 4.x cannot read 3.x segments
at all. Plan to reindex from your source of truth, or run a one-time
upgrade through Lucene's `IndexUpgrader` 3 → 4 path before swapping
libraries. Run reindexing in a separate utility against an empty
directory; do not point the new library at an old index.

**Step-by-step:**

1. Replace the package reference:

   ```xml
   <PackageReference Include="Iciclecreek.Lucene.Net.Linq" Version="4.8.0-beta00017" />
   ```

   The package id changed from `Lucene.Net.Linq` to `Iciclecreek.Lucene.Net.Linq`
   to disambiguate this fork from the dormant original.

2. Retarget. The library is `netstandard2.0;net8.0;net10.0`. .NET Framework 4.6.1+
   consumers are supported via netstandard2.0; net40–net46 consumers are
   not.

3. Update your `LuceneVersion` constants. Replace
   `Lucene.Net.Util.Version.LUCENE_30` with
   `Lucene.Net.Util.LuceneVersion.LUCENE_48` everywhere. The type was
   renamed in Lucene.Net 4.8.

4. Fix any direct `Lucene.Net.*` usage. The bulk of the porting effort
   is in the underlying Lucene 3 → 4.8 namespace and API churn, not in
   this library:

   - `Lucene.Net.QueryParsers` → `Lucene.Net.QueryParsers.Classic`

   - `Lucene.Net.Analysis.Standard.StandardAnalyzer` now lives in
     `Lucene.Net.Analysis.Standard`; many tokenizers moved into
     `Lucene.Net.Analysis.Core`.

   - `Field` constructors now take a `FieldType` instead of separate
     `Store`/`Index`/`TermVector` enums. The library still accepts
     `StoreMode` / `IndexMode` / `TermVectorMode` on `[Field]`; only
     direct `new Field(...)` callers need to change.

   - `IndexWriter` now requires an `IndexWriterConfig`:

     ```csharp
     var config = new IndexWriterConfig(LuceneVersion.LUCENE_48, analyzer);
     var writer = new IndexWriter(directory, config);
     ```

   - `IndexReader.Open` → `DirectoryReader.Open`. Most session code
     doesn't touch this directly.

5. Remove `[DocumentBoost]` attributes and any code that sets
   `Document.Boost`. Document-level boost is gone in Lucene 4.8. If
   you depended on it, fold the boost into a field boost on a
   discriminator field, or apply it via a `CustomScoreQuery`.

6. Drop any boost set on `[NumericField]`. It's silently ignored
   because numeric fields don't index norms in 4.8.

7. If you wrote a `MergePolicyBuilder`, change its signature from
   the old delegate to `Func<MergePolicy>` and return the policy
   instance directly. The library installs it on the
   `IndexWriterConfig` before constructing the writer.

8. If you sort by a value-type property without `[NumericField]`
   (e.g. a plain `int` or `DateTime`), be aware that 4.8 will sort
   it lexicographically by string form. Add `[NumericField]` for
   true numeric ordering, or accept the string sort if it happens
   to match (e.g. ISO-8601 `DateTime` strings).

9. Replace `Common.Logging` wiring with
   `Microsoft.Extensions.Logging`:

   ```csharp
   Lucene.Net.Linq.Util.Logging.LoggerFactory = myLoggerFactory;
   ```

   Defaults to `NullLoggerFactory` if you don't set one.

10. (Optional) Opt into DocValues on hot sort fields by adding
    `DocValues = true` to `[Field]` / `[NumericField]` attributes
    on properties you `OrderBy` heavily.
