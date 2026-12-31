using Lucene.Net.QueryParsers.Classic;

namespace Lucene.Net.Linq.Mapping
{
    /// <summary>
    /// How a field is searched as text.
    /// </summary>
    internal interface ITextSearchMapping
    {
        /// <summary>Whether the property is a string, or a collection of strings, that is indexed.</summary>
        bool IsSearchableText { get; }

        /// <summary>Whether values are indexed as they are, whatever the analyzer.</summary>
        bool IsVerbatim { get; }

        bool CaseSensitive { get; }

        Operator DefaultParserOperator { get; }
    }
}
