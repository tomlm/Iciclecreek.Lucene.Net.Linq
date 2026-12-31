using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Lucene.Net.Search;
using Remotion.Linq;

namespace Lucene.Net.Linq
{
    /// <summary>
    /// Contains custom extensions to LINQ for integrating with Lucene.Net.
    /// </summary>
    public static class LuceneMethods
    {
        private const string UnreachableCode = "Unreachable code. This method should have been translated within a LINQ expression and not directly invoked.";

        ///<summary>
        /// Expression to be used in a LINQ where clauses to search
        /// for documents where any field matches a given pattern.
        ///</summary>
        public static string AnyField<T>(this T mappedDocument)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Applies a boost to a property in a where clause.
        /// </summary>
        public static T Boost<T>(this T property, float boostAmount)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Applies a custom boost function to customize query scoring. When multiple boost functions
        /// are added by calling this method more than once, the return values from each function are
        /// multiplied to yield a final result. Warning: this method will cause each document that
        /// matches the query to be converted to an instance of <typeparamref name="T"/> in order
        /// for the score to be computed, significantly degrading performance.
        /// </summary>
        public static IQueryable<T> Boost<T>(this IQueryable<T> source, Func<T, float> boostFunction)
        {
            Expression<Func<T, float>> func = t => boostFunction(t);
            return source.BoostInternal(func);
        }

        /// <summary>
        /// Applies a custom boost function to customize query scoring. When multiple boost functions
        /// are added by calling this method more than once, the return values from each function are
        /// multiplied to yield a final result.
        /// </summary>
        internal static IQueryable<T> BoostInternal<T>(this IQueryable<T> source, Expression<Func<T, float>> boostFunction)
        {
            return source.Provider.CreateQuery<T>(
                Expression.Call(((MethodInfo) MethodBase.GetCurrentMethod()).MakeGenericMethod(typeof (T)),
                                source.Expression, boostFunction));
        }

        /// <summary>
        /// Enables fuzzy matching on the preceeding query clause so that similar but not identical
        /// terms are matched.
        /// </summary>
        public static bool Fuzzy(this bool predicate, float similarity)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Registers a callback to be invoked when the query is executed to provide access to
        /// metadata including total hits and execution time.
        /// </summary>
        public static IQueryable<T> CaptureStatistics<T>(this IQueryable<T> source, Action<LuceneQueryStatistics> callback)
        {
            return source.Provider.CreateQuery<T>(
                Expression.Call(((MethodInfo)MethodBase.GetCurrentMethod()).MakeGenericMethod(typeof(T)),
                                source.Expression, Expression.Constant(callback)));
        }

        /// <summary>
        /// Counts matching documents per facet value or range, in the same search
        /// pass that produces the results.
        /// </summary>
        /// <example>
        /// <code>
        /// var page = provider.AsQueryable&lt;Passage&gt;()
        ///     .Where(p => p.Text.Contains("berlin"))
        ///     .Facets(out var facets, f => f
        ///         .Count(p => p.Topics)
        ///         .Ranges(p => p.Date, FacetRange.Monthly(start, end)))
        ///     .Take(20)
        ///     .ToList();
        ///
        /// IReadOnlyList&lt;FacetValue&gt; topics = facets.For(p => p.Topics);
        /// </code>
        /// </example>
        /// <remarks>
        /// <para>
        /// Counts cover every document matching the query, regardless of
        /// <c>Skip</c>/<c>Take</c>, and are filled when the query executes
        /// (before the first result is returned). Re-executing the query
        /// replaces them.
        /// </para>
        /// <para>
        /// Call this before any <c>Select</c>: selectors refer to the document type.
        /// Properties must be mapped with <c>Facet = true</c> (attribute) or
        /// <c>.Facet()</c> (fluent).
        /// </para>
        /// <para>
        /// For a pure vector query the matching set is the K nearest neighbours,
        /// where K is the <c>Take</c> value (10 when there is no <c>Take</c> or
        /// with <c>Take(0)</c>), so counts cover only those documents. With other
        /// predicates, those predicates decide the matching set.
        /// </para>
        /// </remarks>
        /// <param name="source">The query.</param>
        /// <param name="facets">Receives the counts when the query executes.</param>
        /// <param name="configure">Chooses the properties to count, e.g. <c>f => f.Count(p => p.Tags)</c>.</param>
        public static IQueryable<T> Facets<T>(this IQueryable<T> source, out FacetResults<T> facets, Action<FacetRequest<T>> configure)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (configure == null) throw new ArgumentNullException(nameof(configure));

            var request = new FacetRequest<T>();
            configure(request);

            if (request.Specs.Count == 0)
            {
                throw new ArgumentException("The facet request does not count anything.", nameof(configure));
            }

            facets = new FacetResults<T>();

            return source.ApplyFacets(new FacetQuery(request.Specs.ToList(), facets));
        }

        /// <summary>
        /// Marker method placed in the expression tree by <see cref="Facets{T}"/>
        /// (which has an <c>out</c> parameter and so cannot appear in it itself).
        /// </summary>
        internal static IQueryable<T> ApplyFacets<T>(this IQueryable<T> source, FacetQuery facetQuery)
        {
            return source.Provider.CreateQuery<T>(
                Expression.Call(((MethodInfo)MethodBase.GetCurrentMethod()).MakeGenericMethod(typeof(T)),
                                source.Expression, Expression.Constant(facetQuery)));
        }

        internal static IQueryable<T> TrackRetrievedDocuments<T>(this IQueryable<T> source, IRetrievedDocumentTracker<T> tracker)
        {
            return source.Provider.CreateQuery<T>(
                Expression.Call(((MethodInfo)MethodBase.GetCurrentMethod()).MakeGenericMethod(typeof(T)),
                                source.Expression, Expression.Constant(tracker)));
        }

        /// <summary>
        /// Applies the provided Query. Enables queries to be constructed from outside of
        /// LINQ to be executed as part of a LINQ query.
        /// </summary>
        /// <returns></returns>
        public static IQueryable<T> Where<T>(this IQueryable<T> source, Query query)
        {
            return source.Where(i => Matches(query, i));
        }

        /// <summary>
        /// Expression to be used in a LINQ orderby clause to sort results by score.
        /// Note: since score is a decimal based weight, ordering by score normally
        /// results in additional orderby clauses having no effect.
        /// </summary>
        public static Expression Score<T>(this T mappedDocument)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Instructs the query parser that a given query pattern
        /// in a LINQ where clause should not have special characters
        /// (such as <c>*</c>) escaped.
        /// 
        /// Disabling escaping allows prefix, wildcard, phrase and range queries
        /// to be parsed from the <paramref name="queryPattern"/> instead of
        /// treating it as a verbatim search term.
        /// 
        /// </summary>
        /// <example>
        /// The following two samples will produce the same <c cref="Query">Query</c>:
        ///     <c>
        ///         var query = "Foo*";
        /// 
        ///         var results = from doc in documents
        ///         where doc.Title == query.AllowSpecialCharacters()
        ///         select doc;
        ///     </c>
        ///     <c>
        ///         var query = "Foo";
        /// 
        ///         var results = from doc in documents
        ///         where doc.Title.StartsWith(query)
        ///         select doc;
        ///     </c>
        /// </example>
        /// <param name="queryPattern"></param>
        /// <returns></returns>
        public static T AllowSpecialCharacters<T>(this T queryPattern)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Executes a Lucene query string against the
        /// <see cref="Mapping.IFieldMappingInfoProvider.DefaultSearchProperty"/>.
        /// Supports full Lucene query syntax including wildcards, boolean
        /// operators, phrase queries and field-specific terms.
        /// </summary>
        /// <param name="obj">The mapped document (targets the default search property).</param>
        /// <param name="queryText">A Lucene query string (e.g. <c>"kitten* OR dog*"</c>).</param>
        public static bool Query<T>(this T obj, string queryText)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Executes a Lucene query string against a specific string property.
        /// Supports full Lucene query syntax including wildcards, boolean
        /// operators, phrase queries and ranges.
        /// </summary>
        /// <param name="property">The string property to query.</param>
        /// <param name="queryText">A Lucene query string (e.g. <c>"kitten*"</c>).</param>
        public static bool Query(this string property, string queryText)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Performs vector similarity search on a string property that has been
        /// configured with <see cref="Mapping.VectorFieldAttribute"/> or via the
        /// fluent <c>AsVectorField()</c> API. The <paramref name="queryText"/> is
        /// embedded at query time and a KNN search is executed against the vector
        /// index. Use <c>.Take(n)</c> on the query to limit results.
        /// </summary>
        /// <param name="property">The string property to search (must have a vector field configured).</param>
        /// <param name="queryText">The text to embed and search for similar documents.</param>
        public static bool Similar(this string property, string queryText)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Performs vector similarity search against the default content field.
        /// The <paramref name="queryText"/> is embedded at query time and a KNN
        /// search is executed against the content vector index.
        /// </summary>
        /// <param name="obj">The mapped document (used to target the content field).</param>
        /// <param name="queryText">The text to embed and search for similar documents.</param>
        public static bool Similar<T>(this T obj, string queryText)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Performs vector similarity search on a string property that has been configured as a
        /// vector field, with a vector already computed: "more like this one" from a stored
        /// vector. Nothing is embedded, so no <c>EmbeddingGenerator</c> is needed. The vector must
        /// come from the same model as the indexed vectors.
        /// </summary>
        /// <param name="property">The string property to search (must have a vector field configured).</param>
        /// <param name="vector">The vector to search near.</param>
        public static bool Similar(this string property, float[] vector)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Performs vector similarity search against the default content field, with a vector
        /// already computed. Nothing is embedded.
        /// </summary>
        /// <param name="obj">The mapped document (used to target the content field).</param>
        /// <param name="vector">The vector to search near.</param>
        public static bool Similar<T>(this T obj, float[] vector)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Filters by a condition that Lucene runs on its own: every comparison follows the field's
        /// analyzer, and nothing is compared in C#. Where the condition could only be applied to rows
        /// already loaded, such as after <c>Take</c> or <c>Skip</c>, it throws <see cref="NotSupportedException"/>.
        /// </summary>
        public static IQueryable<T> Search<T>(this IQueryable<T> source, Expression<Func<T, bool>> predicate)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));

            return source.Provider.CreateQuery<T>(
                Expression.Call(((MethodInfo)MethodBase.GetCurrentMethod()).MakeGenericMethod(typeof(T)),
                                source.Expression, Expression.Quote(predicate)));
        }

        /// <summary>
        /// Filters by a query string in Lucene syntax, such as <c>"Title:fox AND Category:animals"</c>, read as
        /// <see cref="LuceneDataProvider.AsQueryable{T}(string)"/> reads it: the name before a colon is a property's,
        /// and words without one are looked for in the default search property. After <c>Take</c> or <c>Skip</c> it
        /// throws <see cref="NotSupportedException"/>.
        /// </summary>
        /// <remarks>
        /// The string has to be valid syntax, or this throws <see cref="Lucene.Net.QueryParsers.Classic.ParseException"/>.
        /// For text a user typed, use <see cref="AllMatch(string, string)"/> or its siblings, which take any text.
        /// </remarks>
        public static IQueryable<T> Search<T>(this IQueryable<T> source, string query)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (string.IsNullOrEmpty(query)) throw new ArgumentException("Search() requires a non-null, non-empty query.", nameof(query));

            if (!(source.Provider is QueryProviderBase provider && provider.Executor is IQueryStringParser parser))
            {
                throw new NotSupportedException("Search() with a query string needs a Lucene query, from LuceneDataProvider.AsQueryable or ISession.Query.");
            }

            var parsed = parser.ParseQuery(query);
            return source.Search(i => Matches(parsed, i));
        }

        /// <summary>
        /// Matches when the field holds every word of <paramref name="text"/>, in any order.
        /// </summary>
        /// <remarks>
        /// The text is analyzed as the field is, so case, stemming and stop words follow the field's
        /// configuration. A field indexed as one term (the default, or <c>NotAnalyzed</c>) is matched as a
        /// whole. Text that analysis leaves nothing of matches nothing; null or empty text throws.
        /// </remarks>
        /// <param name="property">The string property to search.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool AllMatch(this string property, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds every word of <paramref name="text"/>, in any order.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The collection property to search; its values are searched as one text.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool AllMatch(this IEnumerable<string> property, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds every word of <paramref name="text"/>, in any order.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="obj">The mapped document (searches the default search property).</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool AllMatch<T>(this T obj, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds at least one word of <paramref name="text"/>.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The string property to search.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool AnyMatch(this string property, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds at least one word of <paramref name="text"/>.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The collection property to search; its values are searched as one text.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool AnyMatch(this IEnumerable<string> property, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds at least one word of <paramref name="text"/>.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="obj">The mapped document (searches the default search property).</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool AnyMatch<T>(this T obj, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds the words of <paramref name="text"/> together and in order.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The string property to search.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool PhraseMatch(this string property, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds the words of <paramref name="text"/> together and in order.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The string property to search.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        /// <param name="slop">How many positions the words may be moved in total; 0 for the exact phrase.</param>
        public static bool PhraseMatch(this string property, string text, int slop)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds the words of <paramref name="text"/> together and in order.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The collection property to search; its values are searched as one text.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool PhraseMatch(this IEnumerable<string> property, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds the words of <paramref name="text"/> together and in order.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The collection property to search; its values are searched as one text.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        /// <param name="slop">How many positions the words may be moved in total; 0 for the exact phrase.</param>
        public static bool PhraseMatch(this IEnumerable<string> property, string text, int slop)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds the words of <paramref name="text"/> together and in order.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="obj">The mapped document (searches the default search property).</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool PhraseMatch<T>(this T obj, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds the words of <paramref name="text"/> together and in order.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="obj">The mapped document (searches the default search property).</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        /// <param name="slop">How many positions the words may be moved in total; 0 for the exact phrase.</param>
        public static bool PhraseMatch<T>(this T obj, string text, int slop)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds the words of <paramref name="text"/> together and in order,
        /// where the last one may be only the start of a word: <c>"quick bro"</c> finds <c>quick brown fox</c>.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The string property to search.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool PhrasePrefixMatch(this string property, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds the words of <paramref name="text"/> together and in order,
        /// where the last one may be only the start of a word: <c>"quick bro"</c> finds <c>quick brown fox</c>.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The collection property to search; its values are searched as one text.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool PhrasePrefixMatch(this IEnumerable<string> property, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds the words of <paramref name="text"/> together and in order,
        /// where the last one may be only the start of a word: <c>"quick bro"</c> finds <c>quick brown fox</c>.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="obj">The mapped document (searches the default search property).</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool PhrasePrefixMatch<T>(this T obj, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds every word of <paramref name="text"/>, in any order, each allowing for
        /// typing errors: up to 2 edits (a character added, removed, replaced, or two swapped) unless given.
        /// A word needs more characters than the edits it is allowed.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The string property to search.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool FuzzyMatch(this string property, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds every word of <paramref name="text"/>, in any order, each allowing for
        /// typing errors: up to 2 edits (a character added, removed, replaced, or two swapped) unless given.
        /// A word needs more characters than the edits it is allowed.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The string property to search.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        /// <param name="maxEdits">The edits allowed in each word: 0, 1 or 2.</param>
        public static bool FuzzyMatch(this string property, string text, int maxEdits)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds every word of <paramref name="text"/>, in any order, each allowing for
        /// typing errors: up to 2 edits (a character added, removed, replaced, or two swapped) unless given.
        /// A word needs more characters than the edits it is allowed.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The collection property to search; its values are searched as one text.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool FuzzyMatch(this IEnumerable<string> property, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds every word of <paramref name="text"/>, in any order, each allowing for
        /// typing errors: up to 2 edits (a character added, removed, replaced, or two swapped) unless given.
        /// A word needs more characters than the edits it is allowed.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The collection property to search; its values are searched as one text.</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        /// <param name="maxEdits">The edits allowed in each word: 0, 1 or 2.</param>
        public static bool FuzzyMatch(this IEnumerable<string> property, string text, int maxEdits)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds every word of <paramref name="text"/>, in any order, each allowing for
        /// typing errors: up to 2 edits (a character added, removed, replaced, or two swapped) unless given.
        /// A word needs more characters than the edits it is allowed.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="obj">The mapped document (searches the default search property).</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        public static bool FuzzyMatch<T>(this T obj, string text)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the field holds every word of <paramref name="text"/>, in any order, each allowing for
        /// typing errors: up to 2 edits (a character added, removed, replaced, or two swapped) unless given.
        /// A word needs more characters than the edits it is allowed.
        /// </summary>
        /// <remarks><inheritdoc cref="AllMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="obj">The mapped document (searches the default search property).</param>
        /// <param name="text">Plain text. Nothing in it is query syntax, so nothing needs escaping.</param>
        /// <param name="maxEdits">The edits allowed in each word: 0, 1 or 2.</param>
        public static bool FuzzyMatch<T>(this T obj, string text, int maxEdits)
        {
            throw new InvalidOperationException(UnreachableCode);
        }

        /// <summary>
        /// Matches when the property is exactly <paramref name="value"/>: the whole string, every character,
        /// compared by ordinal, whatever the field's analyzer. Where <c>==</c> searches the field for a text,
        /// this is string equality.
        /// </summary>
        /// <remarks>
        /// On a field indexed as written (<c>NotAnalyzed</c>, or <c>CaseSensitive</c> without an analyzer) the index
        /// answers alone. On any other field the index finds the documents that hold every word of the value and
        /// the stored value of each is read and compared, so the field has to be stored. A value without any word
        /// (empty, or only stop words) means comparing every document.
        /// </remarks>
        /// <param name="property">The string property to compare. When it is null, it does not match.</param>
        /// <param name="value">The value to compare with, not null. For null, use <c>== null</c>.</param>
        public static bool ExactMatch(this string property, string value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));

            return string.Equals(property, value, StringComparison.Ordinal);
        }

        /// <summary>
        /// Matches when one of the collection's values is exactly <paramref name="value"/>.
        /// </summary>
        /// <remarks><inheritdoc cref="ExactMatch(string, string)" path="/remarks/node()"/></remarks>
        /// <param name="property">The collection property to look in. When it is null, it does not match.</param>
        /// <param name="value">The value to look for, not null.</param>
        public static bool ExactMatch(this IEnumerable<string> property, string value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));

            return property != null && property.Any(item => string.Equals(item, value, StringComparison.Ordinal));
        }

        internal static bool Matches<T>(Query query, T item)
        {
            throw new InvalidOperationException(UnreachableCode);
        }
    }
}
