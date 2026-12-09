using System.Collections.Generic;
using System.Text;

namespace SummerSync.Core.Ui
{
    /// <summary>What goes over (or under) a capital that the game's capitals font has no letter for.</summary>
    public enum CapsMark : byte
    {
        None = 0,

        /// <summary>Á É Í Ó Ú Ý.</summary>
        Acute = 1,

        /// <summary>À È Ì Ò Ù.</summary>
        Grave = 2,

        /// <summary>Â Ê Î Ô Û.</summary>
        Circumflex = 3,

        /// <summary>Ñ Ã Õ.</summary>
        Tilde = 4,

        /// <summary>Ä Ë Ï Ö Ü Ÿ.</summary>
        Diaeresis = 5,

        /// <summary>Å.</summary>
        Ring = 6,

        /// <summary>Ç, under the letter.</summary>
        Cedilla = 7,

        /// <summary>¿: the question mark at that place, upside down.</summary>
        InvertedQuestion = 8,

        /// <summary>¡: the exclamation mark at that place, upside down.</summary>
        InvertedExclamation = 9,
    }

    /// <summary>A mark at one letter of a folded text (<see cref="CapsText.Fold"/>).</summary>
    public struct CapsMarkAt
    {
        public CapsMarkAt(int index, CapsMark mark)
        {
            Index = index;
            Mark = mark;
        }

        /// <summary>The letter of the folded text it goes with.</summary>
        public int Index { get; }

        public CapsMark Mark { get; }
    }

    /// <summary>
    /// Text for the game's capitals font (the one of "ENTER DRIVING MODE", the top left and the menu), which has the capitals,
    /// figures and signs of plain ASCII and nothing else: the text in capitals, each accented letter as its plain letter with
    /// what goes over it said apart, so that the accent can be drawn over it ("POLICÍA" is "POLICIA" and an acute over the
    /// I), ¿ and ¡ as ? and ! to be drawn upside down, and the rest as near as ASCII goes ("Straße" is "STRASSE").
    /// </summary>
    public static class CapsText
    {
        /// <summary>
        /// The text in plain ASCII capitals. With <paramref name="marks"/> (emptied first), what goes over each letter is
        /// added to it and ¿ and ¡ stay as ? and !; without, the accents are left out and ¿ and ¡ too (for text that wraps,
        /// whose letters are not placed one by one).
        /// </summary>
        public static string Fold(string text, List<CapsMarkAt> marks)
        {
            if (marks != null)
            {
                marks.Clear();
            }

            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            StringBuilder folded = null;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= 'a' && c <= 'z')
                {
                    c = (char)(c - 32);
                }

                if (c < 128)
                {
                    if (folded != null)
                    {
                        folded.Append(c);
                    }
                    else if (c != text[i])
                    {
                        folded = Start(text, i).Append(c);
                    }

                    continue;
                }

                if (folded == null)
                {
                    folded = Start(text, i);
                }

                CapsMark mark;
                string plain = Plain(char.ToUpperInvariant(c), out mark);
                if (mark == CapsMark.InvertedQuestion || mark == CapsMark.InvertedExclamation)
                {
                    if (marks == null)
                    {
                        continue;
                    }
                }

                if (mark != CapsMark.None && marks != null)
                {
                    marks.Add(new CapsMarkAt(folded.Length, mark));
                }

                folded.Append(plain);
            }

            return folded == null ? text : folded.ToString();
        }

        /// <summary>Whether a text has letters the capitals font has not (it needs folding before it is drawn).</summary>
        public static bool NeedsFolding(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= 128 || (c >= 'a' && c <= 'z'))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The plain capitals one character is drawn as, without what goes over it ("A" for á, "SS" for ß, "?" for ¿, which is
        /// drawn upside down): to measure a text in the capitals font letter by letter. Allocates nothing.
        /// </summary>
        public static string Letters(char c)
        {
            if (c >= 'a' && c <= 'z')
            {
                c = (char)(c - 32);
            }

            if (c < 128)
            {
                return Ascii[c];
            }

            CapsMark mark;
            return Plain(char.ToUpperInvariant(c), out mark);
        }

        private static readonly string[] Ascii = MakeAscii();

        private static string[] MakeAscii()
        {
            var letters = new string[128];
            for (int i = 0; i < letters.Length; i++)
            {
                letters[i] = ((char)i).ToString();
            }

            return letters;
        }

        private static StringBuilder Start(string text, int upTo)
        {
            return new StringBuilder(text.Length + 4).Append(text, 0, upTo);
        }

        // One letter beyond ASCII, already in capitals, as plain ASCII and what goes over it.
        private static string Plain(char c, out CapsMark mark)
        {
            mark = CapsMark.None;
            switch (c)
            {
                case 'À': mark = CapsMark.Grave; return "A";
                case 'Á': mark = CapsMark.Acute; return "A";
                case 'Â': mark = CapsMark.Circumflex; return "A";
                case 'Ã': mark = CapsMark.Tilde; return "A";
                case 'Ä': mark = CapsMark.Diaeresis; return "A";
                case 'Å': mark = CapsMark.Ring; return "A";
                case 'Æ': return "AE";
                case 'Ç': mark = CapsMark.Cedilla; return "C";
                case 'È': mark = CapsMark.Grave; return "E";
                case 'É': mark = CapsMark.Acute; return "E";
                case 'Ê': mark = CapsMark.Circumflex; return "E";
                case 'Ë': mark = CapsMark.Diaeresis; return "E";
                case 'Ì': mark = CapsMark.Grave; return "I";
                case 'Í': mark = CapsMark.Acute; return "I";
                case 'Î': mark = CapsMark.Circumflex; return "I";
                case 'Ï': mark = CapsMark.Diaeresis; return "I";
                case 'Ð': return "D";
                case 'Ñ': mark = CapsMark.Tilde; return "N";
                case 'Ò': mark = CapsMark.Grave; return "O";
                case 'Ó': mark = CapsMark.Acute; return "O";
                case 'Ô': mark = CapsMark.Circumflex; return "O";
                case 'Õ': mark = CapsMark.Tilde; return "O";
                case 'Ö': mark = CapsMark.Diaeresis; return "O";
                case 'Ø': return "O";
                case 'Ù': mark = CapsMark.Grave; return "U";
                case 'Ú': mark = CapsMark.Acute; return "U";
                case 'Û': mark = CapsMark.Circumflex; return "U";
                case 'Ü': mark = CapsMark.Diaeresis; return "U";
                case 'Ý': mark = CapsMark.Acute; return "Y";
                case 'Ÿ': mark = CapsMark.Diaeresis; return "Y";
                case 'Þ': return "TH";
                case 'ß': return "SS";
                case 'Œ': return "OE";
                case 'Š': return "S";
                case 'Ž': return "Z";
                case 'Č': return "C";
                case 'Ł': return "L";
                case '¿': mark = CapsMark.InvertedQuestion; return "?";
                case '¡': mark = CapsMark.InvertedExclamation; return "!";
                case ' ': return " ";
                case '«':
                case '»':
                case '“':
                case '”':
                case '„': return "\"";
                case '‘':
                case '’':
                case '‚':
                case '´': return "'";
                case '–':
                case '—':
                case '−': return "-";
                case '…': return "...";
                case '·':
                case '•': return "-";
                case '×': return "X";
                case '€': return "EUR";
                default: return "?";
            }
        }
    }
}
