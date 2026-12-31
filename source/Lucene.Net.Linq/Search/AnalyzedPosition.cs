using System.Collections.Generic;
using System.IO;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.TokenAttributes;

namespace Lucene.Net.Linq.Search
{
    /// <summary>
    /// The terms analysis puts at one position of a text: one, or several alternatives (synonyms).
    /// </summary>
    internal sealed class AnalyzedPosition
    {
        private readonly List<string> terms = new List<string>();

        private AnalyzedPosition(int position)
        {
            Position = position;
        }

        public int Position { get; }

        public IReadOnlyList<string> Terms => terms;

        public static IReadOnlyList<AnalyzedPosition> Analyze(Analyzer analyzer, string fieldName, string text)
        {
            var positions = new List<AnalyzedPosition>();

            using (var stream = analyzer.GetTokenStream(fieldName, new StringReader(text)))
            {
                var term = stream.AddAttribute<ICharTermAttribute>();
                var increment = stream.AddAttribute<IPositionIncrementAttribute>();
                var position = -1;

                stream.Reset();

                while (stream.IncrementToken())
                {
                    position += increment.PositionIncrement;

                    // An increment of 0 is another form of the word before it.
                    if (positions.Count == 0 || positions[positions.Count - 1].Position != position)
                    {
                        positions.Add(new AnalyzedPosition(position));
                    }

                    positions[positions.Count - 1].terms.Add(term.ToString());
                }

                stream.End();
            }

            return positions;
        }
    }
}
