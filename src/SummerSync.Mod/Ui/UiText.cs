using SummerSync.Core.Ui;
using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>
    /// A text the kit draws, kept with how it was laid out for the face it is drawn in: what a window shows every frame is
    /// laid out once (folded to capitals, measured, its accents placed) and drawn with no work and nothing allocated until it
    /// changes. A window keeps one for each text it shows; one that changes (a count) is <see cref="Set"/> each frame, which
    /// does nothing while the words are the same.
    /// </summary>
    internal sealed class UiText
    {
        public UiText()
        {
            Text = string.Empty;
        }

        public UiText(string text)
            : this()
        {
            Set(text);
        }

        /// <summary>The words, as given.</summary>
        public string Text { get; private set; }

        // The last frame it was asked for through the kit's cache of plain strings.
        internal int Used;

        // How it was laid out: for which fonts (UiFonts.Version) and face, in which slot (the game's font, or the stand-in).
        internal int LaidVersion = -1;
        internal UiFace LaidFace;
        internal int Slot;

        // On a line: its pieces (one, or more around an upside-down sign) and where each starts, and the whole width and
        // height, in the font's own pixels.
        internal GUIContent[] Runs;
        internal float[] RunX;
        internal float Width;
        internal float Height;

        // What goes over the capitals (accents) and the upside-down signs, placed in the font's own pixels.
        internal Mark[] Marks;

        // Wrapped: its lines (each a text of its own, or this one when it is one line), how far apart and how tall all of them
        // are, for the last width and size asked.
        internal UiText[] WrapLines;
        internal float WrapRow;
        internal float WrapWidth = -1f;
        internal int WrapPx = -1;
        internal float WrapHeight;

        // As a key line: its pieces, laid out once per text.
        internal Piece[] Pieces;

        /// <summary>The words from now on; true if they changed (the next draw lays them out again).</summary>
        public bool Set(string text)
        {
            text = text ?? string.Empty;
            if (ReferenceEquals(text, Text) || string.Equals(text, Text))
            {
                return false;
            }

            Text = text;
            LaidVersion = -1;
            Pieces = null;
            return true;
        }

        public override string ToString()
        {
            return Text;
        }

        /// <summary>A sign drawn apart from the line: an accent over a capital, or ¿ and ¡.</summary>
        internal struct Mark
        {
            public CapsMark Kind;
            public GUIContent Glyph;

            // Where it is drawn, from the line's top left, in the font's own pixels, and at what size of the font's.
            public float X;
            public float Y;
            public float Size;

            // Upside down, around this point of the glyph (its middle), in the font's own pixels.
            public bool Turned;
            public float PivotX;
            public float PivotY;
        }

        /// <summary>A piece of a key line: words or a key.</summary>
        internal struct Piece
        {
            public PromptRunKind Kind;
            public UiText Text;
        }
    }
}
