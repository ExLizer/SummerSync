using System;

namespace SummerSync.Core.Outfits
{
    /// <summary>The places on the head where a player can wear something.</summary>
    public enum OutfitSlot
    {
        Head = 0,
        Face = 1,
    }

    /// <summary>
    /// What a player wears over the person they look like: for the head and for the face, <see cref="Own"/> (what that person
    /// wears in the game), <see cref="Bare"/> (nothing) or a piece of <see cref="OutfitCatalog"/> (its index plus
    /// <see cref="FirstPiece"/>). This is what travels, as the values of the count "wear/(player)".
    /// </summary>
    public struct Outfit
    {
        public const int Own = 0;
        public const int Bare = 1;
        public const int FirstPiece = 2;

        public int Head;
        public int Face;

        public Outfit(int head, int face)
        {
            Head = Clean(head, OutfitSlot.Head);
            Face = Clean(face, OutfitSlot.Face);
        }

        public int this[OutfitSlot slot]
        {
            get { return slot == OutfitSlot.Head ? Head : Face; }
        }

        /// <summary>The same outfit with another choice for one slot.</summary>
        public Outfit With(OutfitSlot slot, int choice)
        {
            return slot == OutfitSlot.Head ? new Outfit(choice, Face) : new Outfit(Head, choice);
        }

        public int[] ToValues()
        {
            return new[] { Head, Face };
        }

        /// <summary>An outfit from what another player said: anything unknown, or a piece in the wrong slot, is <see cref="Own"/>.</summary>
        public static Outfit FromValues(int[] values)
        {
            if (values == null || values.Length < 2)
            {
                return new Outfit(Own, Own);
            }

            return new Outfit(values[0], values[1]);
        }

        public bool Equals(Outfit other)
        {
            return Head == other.Head && Face == other.Face;
        }

        public override string ToString()
        {
            return "head " + OutfitCatalog.Key(Head) + ", face " + OutfitCatalog.Key(Face);
        }

        private static int Clean(int choice, OutfitSlot slot)
        {
            if (choice == Own || choice == Bare)
            {
                return choice;
            }

            AccessoryPiece piece = OutfitCatalog.Piece(choice);
            return piece != null && piece.Slot == slot ? choice : Own;
        }
    }

    /// <summary>
    /// A thing one of the game's people wears on the head, that any player can wear. <see cref="Look"/> is the person who wears
    /// it (an index of the mod's looks) and <see cref="Paths"/> where it is below their head bone; with no look, the paths are
    /// from the top of the scene to the piece, tried in order.
    /// </summary>
    public sealed class AccessoryPiece
    {
        public AccessoryPiece(string key, OutfitSlot slot, string english, string spanish, int look, params string[] paths)
        {
            Key = key;
            Slot = slot;
            English = english;
            Spanish = spanish;
            Look = look;
            Paths = paths;
        }

        /// <summary>Its name in files and the console: never changed.</summary>
        public string Key { get; private set; }

        public OutfitSlot Slot { get; private set; }

        public string English { get; private set; }

        public string Spanish { get; private set; }

        /// <summary>The look that wears it, or -1 for a person of the world who is not one of the looks.</summary>
        public int Look { get; private set; }

        public string[] Paths { get; private set; }
    }

    /// <summary>What one of the looks wears on the head in the game, below the head bone: hidden when the player wears something else there.</summary>
    public sealed class NativePiece
    {
        public NativePiece(int look, OutfitSlot slot, string path)
        {
            Look = look;
            Slot = slot;
            Path = path;
        }

        public int Look { get; private set; }

        public OutfitSlot Slot { get; private set; }

        public string Path { get; private set; }
    }

    /// <summary>The pieces players can wear (docs/GAME_NOTES.md, "La ropa de las personas"). Their place in the list is what travels: only add at the end.</summary>
    public static class OutfitCatalog
    {
        private const int Uncle = 7;
        private const int Farmer = 8;
        private const int Fighter = 10;
        private const int Latanen = 11;
        private const int Grandma = 12;

        public static readonly AccessoryPiece[] Pieces =
        {
            new AccessoryPiece("uncle_cap", OutfitSlot.Head, "Uncle's cap", "Gorra del tío", Uncle, "GifuHat"),
            new AccessoryPiece("farmer_cap", OutfitSlot.Head, "Farmer's cap", "Gorra del granjero", Farmer, "Accessories 1/mesh"),
            new AccessoryPiece("fighter_hat", OutfitSlot.Head, "Fighter's hat", "Sombrero del peleador", Fighter, "Shades/hat"),
            new AccessoryPiece("bus_cap", OutfitSlot.Head, "Bus driver's cap", "Gorra del colectivero", Latanen, "accessories 1/hat_busdriver"),
            new AccessoryPiece("granny_hat", OutfitSlot.Head, "Grandma's hat", "Sombrero de la abuela", Grandma, "hat_granny"),
            new AccessoryPiece(
                "teimo_hat",
                OutfitSlot.Head,
                "Teimo's hat",
                "Gorro de Teimo",
                -1,
                "STORE/TeimoInShop/Pivot/Teimo/skeleton/pelvis/spine_middle/spine_upper/HeadPivot/head/teimo_hat",
                "STORE/TeimoInBike/Bicycle/Functions/Teimo/skeleton/pelvis/spine_middle/spine_upper/HeadPivot/head/Accessories/teimo_hat"),
            new AccessoryPiece(
                "police_cap",
                OutfitSlot.Head,
                "Police cap",
                "Gorra de policía",
                -1,
                "COPS/CopTeimo1/Pivot/Char/skeleton/pelvis/spine_middle/spine_upper/head/Cap/cop_hat",
                "COPS/CopHome3/Pivot/Char/skeleton/pelvis/spine_middle/spine_upper/HeadPivot/head/Cap/cop_hat",
                "COPS/CopHome4/Pivot/Char/skeleton/pelvis/spine_middle/spine_upper/head/Cap/cop_hat"),
            new AccessoryPiece(
                "peaked_cap",
                OutfitSlot.Head,
                "Peaked cap",
                "Gorra con visera",
                -1,
                "STORE/LOD/ActivateBar/DrunksBar/Drunk1/skeleton/pelvis/spine_middle/spine_upper/HeadPivot/head/Cap 1/hat_cap",
                "NPC_CARS/Amikset/KYLAJANI/Driver/Driver/skeleton/pelvis/spine_middle/spine_upper/HeadPivot/head/Cap/hat_cap",
                "TRAFFIC/Police/Checkpoints/Cops/CopAlc1/Pivot/Char/skeleton/pelvis/spine_middle/spine_upper/head/Cap/hat_cap"),
            new AccessoryPiece(
                "fishing_hat",
                OutfitSlot.Head,
                "Fishing hat",
                "Gorro de pescador",
                -1,
                "TRAFFIC/Lake/AIboat1/LOD/Driver/skeleton/pelvis/spine_middle/spine_upper/HeadPivot/head/Cap 2/hat_fish",
                "NPC_CARS/BUS/LOD/Passengers/Markku/Pivot/skeleton/pelvis/spine_middle/spine_upper/HeadPivot/head/Cap 2/hat_fish"),
            new AccessoryPiece(
                "cowboy_hat",
                OutfitSlot.Head,
                "Cowboy hat",
                "Sombrero de vaquero",
                -1,
                "DANCEHALL/Functions/BAND/Singer/Pivot/Char/skeleton/pelvis/spine_middle/spine_upper/HeadPivot/head/cowboy_hat"),
            new AccessoryPiece("glasses", OutfitSlot.Face, "Glasses", "Anteojos", Uncle, "eye_glasses_regular"),
            new AccessoryPiece("dark_glasses", OutfitSlot.Face, "Dark glasses", "Anteojos oscuros", Farmer, "Accessories 1/eye_glasses_dark"),
            new AccessoryPiece("fighter_shades", OutfitSlot.Face, "Fighter's shades", "Anteojos de sol del peleador", Fighter, "Shades/glasses"),
            new AccessoryPiece(
                "aviators",
                OutfitSlot.Face,
                "Aviator glasses",
                "Anteojos de aviador",
                -1,
                "DRAGRACE/LOD/DRAGSTRIP/Sender/Pivot/Char/skeleton/pelvis/spine_middle/spine_upper/HeadPivot/head/Shades 1/eye_glasses_pilot",
                "RALLY/PartsSalesman/Functions/Man/skeleton/pelvis/RotationPivot/spine_middle/spine_upper/head/Shades 1/eye_glasses_pilot"),
            new AccessoryPiece(
                "police_glasses",
                OutfitSlot.Face,
                "Police glasses",
                "Anteojos de policía",
                -1,
                "TRAFFIC/Police/Checkpoints/Cops/CopAlc1/Pivot/Char/skeleton/pelvis/spine_middle/spine_upper/head/Shades/eye_glasses_cop",
                "TRAFFIC/Police/Checkpoints/Cops/CopAlc2/Pivot/Char/skeleton/pelvis/spine_middle/spine_upper/head/Shades/eye_glasses_cop"),
        };

        public static readonly NativePiece[] Native =
        {
            new NativePiece(Uncle, OutfitSlot.Head, "GifuHat"),
            new NativePiece(Uncle, OutfitSlot.Face, "eye_glasses_regular"),
            new NativePiece(Farmer, OutfitSlot.Head, "Accessories 1/mesh"),
            new NativePiece(Farmer, OutfitSlot.Face, "Accessories 1/eye_glasses_dark"),
            new NativePiece(Fighter, OutfitSlot.Head, "Shades/hat"),
            new NativePiece(Fighter, OutfitSlot.Face, "Shades/glasses"),
            new NativePiece(Latanen, OutfitSlot.Head, "accessories 1/hat_busdriver"),
            new NativePiece(Latanen, OutfitSlot.Face, "accessories 1/eye_glasses_regular"),
            new NativePiece(Grandma, OutfitSlot.Head, "hat_granny"),
        };

        /// <summary>The piece a choice names (a slot's value from <see cref="Outfit.FirstPiece"/> up), or null.</summary>
        public static AccessoryPiece Piece(int choice)
        {
            int index = choice - Outfit.FirstPiece;
            return index >= 0 && index < Pieces.Length ? Pieces[index] : null;
        }

        /// <summary>A choice's name for files and the console: "own", "none" or the piece's key.</summary>
        public static string Key(int choice)
        {
            if (choice == Outfit.Bare)
            {
                return "none";
            }

            AccessoryPiece piece = Piece(choice);
            return piece == null ? "own" : piece.Key;
        }

        /// <summary>A choice from its key or its number in the slot's list from 1 ("own", "none" and "0" too); -1 if there is none such.</summary>
        public static int Parse(string text, OutfitSlot slot)
        {
            if (string.IsNullOrEmpty(text))
            {
                return -1;
            }

            text = text.Trim();
            if (string.Equals(text, "own", StringComparison.OrdinalIgnoreCase))
            {
                return Outfit.Own;
            }

            if (string.Equals(text, "none", StringComparison.OrdinalIgnoreCase) || text == "0")
            {
                return Outfit.Bare;
            }

            int number;
            if (int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out number))
            {
                int[] choices = Choices(slot);
                return number >= 1 && number <= choices.Length - 2 ? choices[number + 1] : -1;
            }

            for (int i = 0; i < Pieces.Length; i++)
            {
                if (Pieces[i].Slot == slot && string.Equals(Pieces[i].Key, text, StringComparison.OrdinalIgnoreCase))
                {
                    return i + Outfit.FirstPiece;
                }
            }

            return -1;
        }

        /// <summary>Every choice for a slot, in the order the window lists them: the person's own, nothing, then the pieces.</summary>
        public static int[] Choices(OutfitSlot slot)
        {
            int count = 2;
            for (int i = 0; i < Pieces.Length; i++)
            {
                count += Pieces[i].Slot == slot ? 1 : 0;
            }

            var choices = new int[count];
            choices[0] = Outfit.Own;
            choices[1] = Outfit.Bare;
            int at = 2;
            for (int i = 0; i < Pieces.Length; i++)
            {
                if (Pieces[i].Slot == slot)
                {
                    choices[at++] = i + Outfit.FirstPiece;
                }
            }

            return choices;
        }

        /// <summary>A choice's name for the player.</summary>
        public static string Name(int choice, bool spanish)
        {
            if (choice == Outfit.Bare)
            {
                return spanish ? "Nada" : "Nothing";
            }

            AccessoryPiece piece = Piece(choice);
            if (piece == null)
            {
                return spanish ? "Lo de la persona" : "The person's own";
            }

            return spanish ? piece.Spanish : piece.English;
        }
    }
}
