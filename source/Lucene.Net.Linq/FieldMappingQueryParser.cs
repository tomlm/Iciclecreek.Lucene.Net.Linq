using System;
using System.Collections.Generic;
using Lucene.Net.Analysis;
using Lucene.Net.Linq.Mapping;
using Lucene.Net.Linq.Search;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Version = Lucene.Net.Util.LuceneVersion;

namespace Lucene.Net.Linq
{
    /// <summary>
    /// Non-generic query parser that resolves field names via <see cref="IFieldMappingInfoProvider"/>.
    /// Use this when you have field mapping info but no CLR type (e.g. dynamic/schema-defined documents).
    /// </summary>
    public class FieldMappingQueryParser : QueryParser
    {
        private readonly Version matchVersion;
        private readonly IFieldMappingInfoProvider mappingInfo;
        private readonly string initialDefaultField;

        public FieldMappingQueryParser(Version matchVersion, string defaultSearchField, Analyzer analyzer, IFieldMappingInfoProvider mappingInfo)
            : base(matchVersion, defaultSearchField, analyzer)
        {
            this.initialDefaultField = defaultSearchField;
            this.DefaultSearchProperty = defaultSearchField;
            this.matchVersion = matchVersion;
            this.mappingInfo = mappingInfo;
        }

        /// <summary>
        /// Default property for queries that don't specify which field to search.
        /// For an example query like <c>Lucene OR NuGet</c>, if this property is
        /// set to <c>SearchText</c>, it will produce a query like
        /// <c>SearchText:Lucene OR SearchText:NuGet</c>.
        /// </summary>
        public string DefaultSearchProperty { get; set; }

        public Version MatchVersion => matchVersion;

        public IFieldMappingInfoProvider MappingInfo => mappingInfo;

        public override string Field => DefaultSearchProperty;

        protected override Query GetFieldQuery(string field, string queryText, bool quoted)
        {
            var mapping = GetMapping(field);

            try
            {
                var codedQueryText = mapping.ConvertToQueryExpression(queryText);
                // Quoted, it is a phrase, whatever the operator between terms. A slop
                // ("a b"~2) is set by the caller, on the phrase returned here.
                var phrase = quoted ? (mapping as IEqualityQueryMapping)?.CreateEqualityQuery(codedQueryText) : null;
                return phrase ?? mapping.CreateQuery(codedQueryText);
            }
            catch (Exception ex)
            {
                throw new ParseException(ex.Message, ex);
            }
        }

        protected override Query GetRangeQuery(string field, string part1, string part2, bool startInclusive, bool endInclusive)
        {
            var lowerRangeType = startInclusive ? RangeType.Inclusive : RangeType.Exclusive;
            var upperRangeType = endInclusive ? RangeType.Inclusive : RangeType.Exclusive;
            var mapping = GetMapping(field);
            try
            {
                return mapping.CreateRangeQuery(part1, part2, lowerRangeType, upperRangeType);
            }
            catch (Exception ex)
            {
                throw new ParseException(ex.Message, ex);
            }
        }

        protected override Query GetFieldQuery(string field, string queryText, int slop)
        {
            return base.GetFieldQuery(OverrideField(field), queryText, slop);
        }

        protected override Query GetWildcardQuery(string field, string termStr)
        {
            return base.GetWildcardQuery(IndexedFieldName(field), termStr);
        }

        protected override Query GetPrefixQuery(string field, string termStr)
        {
            return base.GetPrefixQuery(IndexedFieldName(field), termStr);
        }

        protected override Query GetFuzzyQuery(string field, string termStr, float minSimilarity)
        {
            return base.GetFuzzyQuery(IndexedFieldName(field), termStr, minSimilarity);
        }

        /// <summary>
        /// The name in the index of the property a term names. A name nothing maps (as in <c>*:*</c>) is kept.
        /// </summary>
        private string IndexedFieldName(string field)
        {
            field = OverrideField(field);

            try
            {
                return mappingInfo.GetMappingInfo(field)?.FieldName ?? field;
            }
            catch (KeyNotFoundException)
            {
                return field;
            }
        }

        private string OverrideField(string field)
        {
            if (field == initialDefaultField)
            {
                field = DefaultSearchProperty;
            }
            return field;
        }

        protected virtual IFieldMappingInfo GetMapping(string field)
        {
            field = OverrideField(field);

            try
            {
                return mappingInfo.GetMappingInfo(field);
            }
            catch (KeyNotFoundException)
            {
                throw new ParseException("Unrecognized field: '" + field + "'");
            }
        }
    }

    /// <summary>
    /// Generic query parser that resolves field names via an <see cref="IDocumentMapper{T}"/>.
    /// Delegates to the non-generic <see cref="FieldMappingQueryParser"/> for all query logic.
    /// </summary>
    public class FieldMappingQueryParser<T> : FieldMappingQueryParser
    {
        private static readonly string DefaultField = typeof(FieldMappingQueryParser<T>).FullName + ".DEFAULT_FIELD";
        private readonly IDocumentMapper<T> mapper;

        public FieldMappingQueryParser(Version matchVersion, IDocumentMapper<T> mapper)
            : base(matchVersion, DefaultField, mapper.Analyzer, mapper)
        {
            this.mapper = mapper;
        }

        public FieldMappingQueryParser(Version matchVersion, string defaultSearchField, IDocumentMapper<T> mapper)
            : base(matchVersion, defaultSearchField, mapper.Analyzer, mapper)
        {
            this.mapper = mapper;
        }

        public IDocumentMapper<T> DocumentMapper => mapper;
    }
}
