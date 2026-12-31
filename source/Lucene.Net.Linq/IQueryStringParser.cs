using Lucene.Net.Search;

namespace Lucene.Net.Linq
{
    /// <summary>
    /// A query executor that can read a query string against the properties of its document type.
    /// </summary>
    internal interface IQueryStringParser
    {
        Query ParseQuery(string query);
    }
}
