using System;
using System.Collections.Generic;
using System.Linq;
using Lucene.Net.Analysis;
using Lucene.Net.Linq.Mapping;
using Lucene.Net.Linq.Search;
using Lucene.Net.Linq.Util;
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
            AllowLeadingWildcard = true;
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

        /// <summary>
        /// Whether a name that is no property's can be that of a field in the index.
        /// </summary>
        internal bool AcceptIndexedFieldNames { get; set; }

        /// <summary>
        /// Combines terms with no operator between them as the default search property is configured to.
        /// </summary>
        internal void UseOperatorOfDefaultProperty()
        {
            if (FindMapping(Field) is ITextSearchMapping text) DefaultOperator = text.DefaultParserOperator;
        }

        protected override Query GetFieldQuery(string field, string queryText, bool quoted)
        {
            var mapping = AcceptIndexedFieldNames ? FindMapping(field) : GetMapping(field);

            if (mapping == null) return base.GetFieldQuery(OverrideField(field), queryText, quoted);

            try
            {
                var isConverted = IsConvertedValue(mapping);
                var codedQueryText = isConverted ? ConvertIfText(mapping, queryText) : mapping.ConvertToQueryExpression(queryText);

                // The text is a value by now, its escapes undone, so it is analyzed and not parsed again.
                // Quoted, it is a phrase, whatever the operator between terms. A slop
                // ("a b"~2) is set by the caller, on the phrase returned here.
                if (mapping is ITextSearchMapping text && (text.IsSearchableText || isConverted || (quoted && !text.IsNumeric)))
                {
                    return CreateTextQuery(mapping.FieldName, text, codedQueryText, quoted);
                }

                return mapping.CreateQuery(codedQueryText);
            }
            catch (Exception ex)
            {
                throw new ParseException(ex.Message, ex);
            }
        }

        /// <summary>
        /// Whether the property is neither a string nor numeric, and a converter makes the text in the index
        /// of its value, as with a date, an enum or a Uri.
        /// </summary>
        private static bool IsConvertedValue(IFieldMappingInfo mapping)
        {
            return mapping is ITextSearchMapping text && text.IsConverted && !text.IsNumeric && !text.IsSearchableText;
        }

        /// <summary>
        /// The text in the index for that of a query string. Many converters, like that of a date, only take
        /// a value of the property's type: for those, the query string holds the text in the index.
        /// </summary>
        private static string ConvertIfText(IFieldMappingInfo mapping, string text)
        {
            if (text == null) return null;

            try
            {
                return mapping.ConvertToQueryExpression(text) ?? text;
            }
            catch (Exception)
            {
                // A converter can refuse text with any exception: a cast, a format, an argument.
                return text;
            }
        }

        private Query CreateTextQuery(string fieldName, ITextSearchMapping mapping, string text, bool quoted)
        {
            // Analysis can make several words of one term (wi-fi): the field's own operator is between them.
            var defaultOperator = DefaultOperator;
            DefaultOperator = mapping.DefaultParserOperator;

            try
            {
                return NewFieldQuery(mapping.Analyzer ?? Analyzer, fieldName, text, quoted);
            }
            finally
            {
                DefaultOperator = defaultOperator;
            }
        }

        protected override Query GetRangeQuery(string field, string part1, string part2, bool startInclusive, bool endInclusive)
        {
            var mapping = AcceptIndexedFieldNames ? FindMapping(field) : GetMapping(field);
            var isConverted = IsConvertedValue(mapping);

            if (isConverted)
            {
                part1 = ConvertIfText(mapping, part1);
                part2 = ConvertIfText(mapping, part2);
            }

            // A bound that analysis leaves nothing of, like the stop word in [a TO m], is compared as it is.
            if (mapping == null || mapping is ITextSearchMapping text && (text.IsSearchableText || isConverted)
                && (IsAnalyzedAway(mapping.FieldName, text, part1) || IsAnalyzedAway(mapping.FieldName, text, part2)))
            {
                return WithSettingsOf(mapping, () => base.GetRangeQuery(mapping?.FieldName ?? OverrideField(field), part1, part2, startInclusive, endInclusive));
            }

            if (isConverted)
            {
                return TermRangeQuery.NewStringRange(mapping.FieldName, AnalyzeBound(mapping, part1), AnalyzeBound(mapping, part2), startInclusive, endInclusive);
            }

            var lowerRangeType = startInclusive ? RangeType.Inclusive : RangeType.Exclusive;
            var upperRangeType = endInclusive ? RangeType.Inclusive : RangeType.Exclusive;
            try
            {
                return mapping.CreateRangeQuery(part1, part2, lowerRangeType, upperRangeType);
            }
            catch (Exception ex)
            {
                throw new ParseException(ex.Message, ex);
            }
        }

        /// <summary>The bound in the case of the terms in the index, or <c>null</c> for an open end.</summary>
        private string AnalyzeBound(IFieldMappingInfo mapping, string bound)
        {
            return bound == null ? null : (((ITextSearchMapping) mapping).Analyzer ?? Analyzer).Analyze(mapping.FieldName, bound);
        }

        private static bool IsAnalyzedAway(string fieldName, ITextSearchMapping mapping, string text)
        {
            return !string.IsNullOrEmpty(text) && mapping.Analyzer != null && !mapping.Analyzer.GetTerms(fieldName, text).Any();
        }

        protected override Query GetFieldQuery(string field, string queryText, int slop)
        {
            return base.GetFieldQuery(OverrideField(field), queryText, slop);
        }

        protected override Query GetWildcardQuery(string field, string termStr)
        {
            var mapping = FindMapping(field);
            return WithSettingsOf(mapping, () => base.GetWildcardQuery(mapping?.FieldName ?? OverrideField(field), termStr));
        }

        protected override Query GetPrefixQuery(string field, string termStr)
        {
            var mapping = FindMapping(field);
            return WithSettingsOf(mapping, () => base.GetPrefixQuery(mapping?.FieldName ?? OverrideField(field), termStr));
        }

        protected override Query GetFuzzyQuery(string field, string termStr, float minSimilarity)
        {
            var mapping = FindMapping(field);
            return WithSettingsOf(mapping, () => base.GetFuzzyQuery(mapping?.FieldName ?? OverrideField(field), termStr, minSimilarity));
        }

        protected override Query GetRegexpQuery(string field, string termStr)
        {
            var mapping = FindMapping(field);
            return WithSettingsOf(mapping, () => base.GetRegexpQuery(mapping?.FieldName ?? OverrideField(field), termStr));
        }

        /// <summary>
        /// Terms that are not analyzed keep their case on a case-sensitive field.
        /// </summary>
        private Query WithSettingsOf(IFieldMappingInfo mapping, Func<Query> create)
        {
            var lowercase = LowercaseExpandedTerms;
            LowercaseExpandedTerms = lowercase && !(mapping is ITextSearchMapping text && text.CaseSensitive);

            try
            {
                return create();
            }
            finally
            {
                LowercaseExpandedTerms = lowercase;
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
            return FindMapping(field) ?? throw new ParseException("Unrecognized field: '" + OverrideField(field) + "'");
        }

        /// <summary>
        /// <c>null</c> for a name nothing maps, as in <c>*:*</c>.
        /// </summary>
        private IFieldMappingInfo FindMapping(string field)
        {
            field = OverrideField(field);
            if (field == null) return null;

            var mapping = FindProperty(field);

            return mapping != null || !AcceptIndexedFieldNames || mappingInfo == null
                ? mapping
                : mappingInfo.AllProperties.Select(FindProperty).FirstOrDefault(m => m?.FieldName == field);
        }

        private IFieldMappingInfo FindProperty(string name)
        {
            try
            {
                return mappingInfo?.GetMappingInfo(name);
            }
            catch (KeyNotFoundException)
            {
                return null;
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
