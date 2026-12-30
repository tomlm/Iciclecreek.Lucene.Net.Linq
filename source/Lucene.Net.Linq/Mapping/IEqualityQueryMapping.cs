using Lucene.Net.Search;

namespace Lucene.Net.Linq.Mapping
{
    /// <summary>
    /// A field that can be asked for a text as it stands, not as query syntax.
    /// </summary>
    internal interface IEqualityQueryMapping
    {
        /// <summary>
        /// The query for a field holding <paramref name="text"/>: a phrase where
        /// analysis makes several terms of it, one that matches nothing where it
        /// makes none (only stop words). <c>null</c> when <paramref name="text"/> is
        /// one term, which <see cref="IFieldMappingInfo.CreateQuery"/> already asks for.
        /// </summary>
        Query CreateEqualityQuery(string text);
    }
}
