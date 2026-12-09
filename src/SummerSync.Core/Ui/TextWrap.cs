using System;
using System.Collections.Generic;

namespace SummerSync.Core.Ui
{
    /// <summary>One line of a wrapped text: where it starts in the text, how many characters it has and how wide it draws.</summary>
    public struct TextLine
    {
        /// <summary>The line from this character of the text (the spaces that broke it off are left out).</summary>
        public int Start;

        /// <summary>How many characters of the text it has (0: an empty line, as between two line breaks).</summary>
        public int Length;

        /// <summary>How wide it draws, by the advances it was measured with.</summary>
        public float Width;

        /// <summary>A line of so many characters from that one.</summary>
        public TextLine(int start, int length, float width)
        {
            Start = start;
            Length = length;
            Width = width;
        }
    }

    /// <summary>
    /// How the mod's screens measure, fit and wrap their words, apart from the fonts that draw them: each letter is as wide as
    /// its advance (what the font says it moves the pen), which the caller gives; nothing here knows Unity. The kit lays out
    /// with these, so what is tested here is what the screens do.
    /// </summary>
    public static class TextWrap
    {
        /// <summary>How much smaller a line too long for its box may draw, as a part of its size, before it runs over.</summary>
        public const float FitLeast = 0.62f;

        /// <summary>How wide those characters of a text draw: the sum of their advances (a line break counts nothing).</summary>
        public static float Width(string text, int start, int length, Func<char, float> advance)
        {
            if (string.IsNullOrEmpty(text) || advance == null || length <= 0)
            {
                return 0f;
            }

            int end = Math.Min(text.Length, start + length);
            float width = 0f;
            for (int i = Math.Max(0, start); i < end; i++)
            {
                char c = text[i];
                if (c != '\n' && c != '\r')
                {
                    width += advance(c);
                }
            }

            return width;
        }

        /// <summary>How wide a whole text draws on one line.</summary>
        public static float Width(string text, Func<char, float> advance)
        {
            return text == null ? 0f : Width(text, 0, text.Length, advance);
        }

        /// <summary>
        /// The size a line of that width draws at in a box of that width: its own size if it fits; smaller, as much as it needs
        /// and down to <paramref name="least"/> of its size, if not (from there it runs over its box). A box under a pixel
        /// wide is no box: the size stays.
        /// </summary>
        public static int Fit(int px, float textWidth, float boxWidth, float least = FitLeast)
        {
            if (px <= 0 || textWidth <= boxWidth || boxWidth <= 1f || textWidth <= 0f)
            {
                return px;
            }

            int smallest = (int)Math.Round(px * least);
            int fit = (int)Math.Floor(px * boxWidth / textWidth);
            return Math.Min(px, Math.Max(smallest, Math.Max(1, fit)));
        }

        /// <summary>
        /// The text broken into lines no wider than <paramref name="width"/>, at the spaces between words (a word wider than a
        /// line alone is broken between its letters), and at every line break; the lines go into <paramref name="into"/>
        /// (emptied first) and their count is returned. A width of 0 or less breaks only at the line breaks. An empty text is
        /// one empty line.
        /// </summary>
        public static int Wrap(string text, float width, Func<char, float> advance, List<TextLine> into)
        {
            if (into == null)
            {
                throw new ArgumentNullException("into");
            }

            into.Clear();
            if (string.IsNullOrEmpty(text) || advance == null)
            {
                into.Add(new TextLine(0, 0, 0f));
                return 1;
            }

            int start = 0;
            while (start <= text.Length)
            {
                int end = text.IndexOf('\n', start);
                if (end < 0)
                {
                    end = text.Length;
                }

                // A line break as "\r\n": the \r is not part of the line.
                int stop = end > start && text[end - 1] == '\r' ? end - 1 : end;
                WrapParagraph(text, start, stop, width, advance, into);
                if (end >= text.Length)
                {
                    break;
                }

                start = end + 1;
            }

            return into.Count;
        }

        // One paragraph (no line breaks in it), from start to stop, into lines.
        private static void WrapParagraph(string text, int start, int stop, float width, Func<char, float> advance, List<TextLine> into)
        {
            int first = SkipSpaces(text, start, stop);
            if (first >= stop)
            {
                into.Add(new TextLine(start, 0, 0f));
                return;
            }

            if (width <= 0f)
            {
                int last = TrimEnd(text, first, stop);
                into.Add(new TextLine(first, last - first, Width(text, first, last - first, advance)));
                return;
            }

            int lineStart = -1;
            int lineEnd = 0;
            float lineWidth = 0f;
            int at = first;
            while (at < stop)
            {
                int wordStart = SkipSpaces(text, at, stop);
                if (wordStart >= stop)
                {
                    break;
                }

                int wordEnd = wordStart;
                while (wordEnd < stop && !IsSpace(text[wordEnd]))
                {
                    wordEnd++;
                }

                if (lineStart >= 0)
                {
                    // The word, with the spaces before it, on this line if it fits.
                    float more = Width(text, lineEnd, wordEnd - lineEnd, advance);
                    if (lineWidth + more <= width)
                    {
                        lineWidth += more;
                        lineEnd = wordEnd;
                        at = wordEnd;
                        continue;
                    }

                    into.Add(new TextLine(lineStart, lineEnd - lineStart, lineWidth));
                    lineStart = -1;
                }

                float wordWidth = Width(text, wordStart, wordEnd - wordStart, advance);
                if (wordWidth <= width)
                {
                    lineStart = wordStart;
                    lineEnd = wordEnd;
                    lineWidth = wordWidth;
                    at = wordEnd;
                    continue;
                }

                // A word wider than a line: as many letters as fit on each line (one at least), the rest starts the next.
                int piece = wordStart;
                while (piece < wordEnd)
                {
                    int take = piece;
                    float taken = 0f;
                    while (take < wordEnd)
                    {
                        float letter = advance(text[take]);
                        if (take > piece && taken + letter > width)
                        {
                            break;
                        }

                        taken += letter;
                        take++;
                    }

                    if (take >= wordEnd)
                    {
                        lineStart = piece;
                        lineEnd = take;
                        lineWidth = taken;
                        break;
                    }

                    into.Add(new TextLine(piece, take - piece, taken));
                    piece = take;
                }

                at = wordEnd;
            }

            if (lineStart >= 0)
            {
                into.Add(new TextLine(lineStart, lineEnd - lineStart, lineWidth));
            }
        }

        private static bool IsSpace(char c)
        {
            return c == ' ' || c == '\t' || c == '\r';
        }

        private static int SkipSpaces(string text, int at, int stop)
        {
            while (at < stop && IsSpace(text[at]))
            {
                at++;
            }

            return at;
        }

        private static int TrimEnd(string text, int start, int stop)
        {
            while (stop > start && IsSpace(text[stop - 1]))
            {
                stop--;
            }

            return stop;
        }
    }
}
