using Lucene.Net.Analysis;
using Lucene.Net.Index;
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

        /// <summary>Whether values are indexed as numbers, not as terms of text.</summary>
        bool IsNumeric { get; }

        /// <summary>Whether values are indexed as they are, whatever the analyzer.</summary>
        bool IsVerbatim { get; }

        /// <summary>Whether values can be read back from a document found.</summary>
        bool IsStored { get; }

        /// <summary>Whether the property is a collection, with a field for each value.</summary>
        bool IsCollection { get; }

        /// <summary>Whether a converter stands between the property's value and the text of the field.</summary>
        bool IsConverted { get; }

        /// <summary>The value the property gets from a stored field.</summary>
        string ReadValue(IIndexableField field);

        Analyzer Analyzer { get; }

        bool CaseSensitive { get; }

        Operator DefaultParserOperator { get; }
    }
}
