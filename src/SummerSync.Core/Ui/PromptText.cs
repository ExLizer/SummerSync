using System.Collections.Generic;

namespace SummerSync.Core.Ui
{
    /// <summary>What a piece of a key line is (<see cref="PromptText.Parse"/>).</summary>
    public enum PromptRunKind : byte
    {
        /// <summary>Words.</summary>
        Text = 0,

        /// <summary>A key, drawn as a key cap: the "F" of "[F]".</summary>
        Key = 1,

        /// <summary>The wider space between two choices ("[F] Pay     [Backspace] No").</summary>
        Gap = 2,

        /// <summary>A new line.</summary>
        Break = 3,
    }

    /// <summary>A piece of a key line.</summary>
    public struct PromptRun
    {
        public PromptRun(PromptRunKind kind, string text)
        {
            Kind = kind;
            Text = text;
        }

        public PromptRunKind Kind { get; }

        /// <summary>The words or the key's name; empty for a gap or a new line.</summary>
        public string Text { get; }
    }

    /// <summary>
    /// The lines of the use key as the mod writes them ("[F] Lab kit: set it up   hold F: to the inventory") in pieces to
    /// draw in the game's way: each key in brackets as a key cap, the words between them, a wider space where the text
    /// leaves three spaces or more, and its line breaks. A bracket that is not a short key name is words.
    /// </summary>
    public static class PromptText
    {
        /// <summary>The longest key name taken as a key ("Backspace", "Ctrl+F", "Wheel").</summary>
        public const int MaxKey = 12;

        /// <summary>The pieces of that line, into <paramref name="runs"/> (emptied first).</summary>
        public static void Parse(string text, List<PromptRun> runs)
        {
            runs.Clear();
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            int start = 0;
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '\n')
                {
                    Words(text, start, i, runs);
                    runs.Add(new PromptRun(PromptRunKind.Break, string.Empty));
                    i++;
                    start = i;
                    continue;
                }

                if (c == '[')
                {
                    int close = text.IndexOf(']', i + 1);
                    int length = close - i - 1;
                    if (close > i && length > 0 && length <= MaxKey && text.IndexOf('\n', i, close - i) < 0 && text[i + 1] != ' ' && text[close - 1] != ' ')
                    {
                        Words(text, start, i, runs);
                        runs.Add(new PromptRun(PromptRunKind.Key, text.Substring(i + 1, length)));
                        i = close + 1;
                        start = i;
                        continue;
                    }
                }

                if (c == ' ' && i + 2 < text.Length && text[i + 1] == ' ' && text[i + 2] == ' ')
                {
                    Words(text, start, i, runs);
                    while (i < text.Length && text[i] == ' ')
                    {
                        i++;
                    }

                    if (runs.Count > 0 && runs[runs.Count - 1].Kind != PromptRunKind.Break && i < text.Length && text[i] != '\n')
                    {
                        runs.Add(new PromptRun(PromptRunKind.Gap, string.Empty));
                    }

                    start = i;
                    continue;
                }

                i++;
            }

            Words(text, start, text.Length, runs);
        }

        // The words between two other pieces, without the spaces around them.
        private static void Words(string text, int from, int to, List<PromptRun> runs)
        {
            while (from < to && text[from] == ' ')
            {
                from++;
            }

            while (to > from && text[to - 1] == ' ')
            {
                to--;
            }

            if (to > from)
            {
                runs.Add(new PromptRun(PromptRunKind.Text, text.Substring(from, to - from)));
            }
        }
    }
}
