using System;
using System.Collections;
using SummerSync.Core.Logging;
using SummerSync.Core.Outfits;
using SummerSync.Core.Players;
using SummerSync.Core.World;
using SummerSync.Unity.Menu;
using SummerSync.Unity.Objects;
using SummerSync.Unity.Players;
using SummerSync.Unity.Reports;
using SummerSync.Unity.Vehicles;
using SummerSync.Unity.World;
using UnityEngine;

namespace SummerSync.Unity
{
    /// <summary>
    /// The mod's own GameObject. It runs the network every frame in every scene, independently of when
    /// MSCLoader chooses to call the mod, and it notices the moments when the session has to end cleanly:
    /// the game going back to the main menu, and the game closing.
    ///
    /// MSCLoader destroys it, like every other GameObject, when the main menu loads again; the next mod
    /// instance creates a new one.
    /// </summary>
    internal sealed class RuntimeDriver : MonoBehaviour
    {
        private const string ObjectName = "SummerSync";
        private const string MainMenuLevel = "MainMenu";

        private const int MaxConsecutiveFailures = 3;

        private static RuntimeDriver current;

        private int consecutiveFailures;
        private bool leftMainMenu;
        private PlayerPresenter players;
        private ObjectPresenter objects;
        private PerPlayerThings perPlayer;
        private FrameMeter frameMeter;
        private bool perPlayerFailed;
        private VehiclePresenter vehicles;
        private DoorSync doors;
        private WorldSync world;
        private bool worldFailed;
        private RadioSync radio;
        private bool radioFailed;
        private MoneySync money;
        private bool moneyFailed;
        private NeedsWatch needs;
        private bool needsFailed;
        private SpawnSync spawns;
        private JoinSync joining;
        private bool joiningFailed;
        private bool spawnsFailed;
        private StoreSync store;
        private bool storeFailed;
        private ThrowSync throws;
        private bool throwsFailed;
        private SwingSync swings;
        private bool swingsFailed;
        private FireSync fires;
        private bool firesFailed;
        private SaunaSync saunas;
        private bool saunasFailed;
        private FuelSync fuel;
        private bool fuelFailed;
        private LotterySync lottery;
        private bool lotteryFailed;
        private PubSync pub;
        private bool pubFailed;
        private WindowSync windows;
        private WellSync wells;
        private bool wellsFailed;
        private bool windowsFailed;
        private FishTrapSync fishTrap;
        private bool fishTrapFailed;
        private PresentSync present;
        private bool presentFailed;
        private WoodSync wood;
        private bool woodFailed;
        private StoveSync stove;
        private bool stoveFailed;
        private CarFireSync carFire;
        private bool carFireFailed;
        private PokerSync poker;
        private bool pokerFailed;
        private TrafficSync traffic;
        private bool trafficFailed;
        private PeopleSync people;
        private bool peopleFailed;
        private BodySync bodies;
        private bool bodiesFailed;
        private NpcSync npcs;
        private bool npcsFailed;
        private BusSync bus;
        private bool busFailed;
        private PoliceSync police;
        private bool policeFailed;
        private WantedSync wantedSync;
        private KnockoutSync knockout;
        private bool knockoutFailed;
        private FighterSync fighters;
        private bool fightersFailed;
        private bool wantedFailed;
        private OrderSync orders;
        private bool ordersFailed;
        private JobSync jobs;
        private bool jobsFailed;
        private SaveSync saves;
        private bool savesFailed;
        private CdPlayback cdPlayer;
        private bool cdPlayerFailed;
        private PhoneSync phone;
        private bool phoneFailed;
        private SleepSync sleep;
        private bool sleepFailed;
        private PartSync carParts;
        private bool carPartsFailed;
        private ToolSync tools;
        private bool toolsFailed;
        private MountSync mountsSync;
        private bool mountsFailed;
        private FireworksSync fireworks;
        private CabinSmoke cabinSmoke;
        private bool cabinSmokeFailed;
        private bool fireworksFailed;
        private ElectricitySync electricity;
        private bool electricityFailed;
        private MailboxSync mailboxes;
        private bool mailboxesFailed;
        private BerrySync berries;
        private bool berriesFailed;
        private TelevisionSync television;
        private bool televisionFailed;
        private SpeechSync speech;
        private TorchSync torches;
        private bool torchesFailed;
        private bool speechFailed;
        private Optimizer optimizer;
        private bool optimizerFailed;

        // The session whose checksums have this world's sections (Fase 8).
        private ChecksumReplication checksFor;
        private GuestSync guests;
        private DeathSync deaths;
        private DentSync dents;
        private HikerSync hikers;
        private bool hikersFailed;
        private HydraulicSync hydraulics;
        private bool hydraulicsFailed;
        private RopeSync ropes;
        private bool ropesFailed;
        private PokerHeistSync heist;
        private bool heistFailed;
        private bool guestsFailed;
        private bool deathsFailed;
        private bool dentsFailed;
        private LookSync looks;
        private OutfitSync outfits;
        private LookCapture lookCapture;
        private MenuLobby lobby;
        private bool lobbyFailed;
        private bool updaterFailed;
        private CharacterPicker picker;
        private bool pickerFailed;
        private ChatBox chat;
        private bool chatFailed;
        private bool modNoticesFailed;
        private ReportWindow report;
        private bool reportFailed;
        private bool pickerOffered;
        private MenuColumn column;
        private WorldWindow worldWindow;
        private bool worldsFailed;
        private WorldPhoto photo;
        private bool photoFailed;
        private bool vehiclesFailed;
        private bool playersFailed;
        private bool objectsFailed;
        private bool doorsFailed;

        /// <summary>Creates the driver unless a live one already exists.</summary>
        public static void Ensure()
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current != null)
            {
                return;
            }

            var host = new GameObject(ObjectName);
            DontDestroyOnLoad(host);
            current = host.AddComponent<RuntimeDriver>();
        }

        /// <summary>The "ss bring" console command. See <see cref="VehiclePresenter.Summon"/>.</summary>
        public static string Summon(string nick)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.vehicles == null)
            {
                return "The mod is not running yet.";
            }

            try
            {
                return current.vehicles.Summon(current.players.LocalPlayer, nick);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Vehicle, "Bringing the " + nick + " failed. " + exception);
                return "Bringing the " + nick + " failed: " + exception.Message;
            }
        }

        /// <summary>The "ss time" console command. See <see cref="WorldSync.TestHour"/>.</summary>
        public static string TestHour(int hour)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.world == null || current.worldFailed)
            {
                return "The mod is not running yet.";
            }

            try
            {
                return current.world.TestHour(hour);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Fsm, "Moving the time failed. " + exception);
                return "Moving the time failed: " + exception.Message;
            }
        }

        /// <summary>The "ss muffle" console command. See <see cref="RadioSync.SetMuffle"/>.</summary>
        public static string Muffle(string value)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.radio == null || current.radioFailed)
            {
                return "The mod is not running yet.";
            }

            return current.radio.SetMuffle(value);
        }

        /// <summary>The "ss tp" console command. See <see cref="Players.Travel.To"/>.</summary>
        public static string Travel(string place)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.players == null)
            {
                return "The mod is not running yet.";
            }

            try
            {
                return Players.Travel.To(place, current.players.LocalPlayer, current.vehiclesFailed ? null : current.vehicles, ModRuntime.Log);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Player, "Taking the player there failed. " + exception);
                return "Taking you there failed: " + exception.Message;
            }
        }

        /// <summary>The "ss wood" console command. See <see cref="Firewood.Spawn"/>.</summary>
        public static string SpawnFirewood(string count)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.players == null)
            {
                return "The mod is not running yet.";
            }

            try
            {
                return Firewood.Spawn(count, current.players.LocalPlayer, ModRuntime.Log);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Player, "Making firewood failed. " + exception);
                return "Making firewood failed: " + exception.Message;
            }
        }

        /// <summary>The "ss worlds" console command: the saved worlds of the main menu's "LOAD SAVE" and "HOST".</summary>
        public static string Worlds(string[] args)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.worldWindow == null)
            {
                return "The mod is not running yet.";
            }

            if (current.worldsFailed)
            {
                return "The saved worlds' windows failed; they are off until the main menu loads again (the log says why).";
            }

            try
            {
                return current.worldWindow.Command(args);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.General, "'ss worlds' failed. " + exception);
                return "'ss worlds' failed: " + exception.Message;
            }
        }

        /// <summary>The "ss look" console command: opens the character window, or sets a look by number or name.</summary>
        public static string Look(string which)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.looks == null)
            {
                return "The mod is not running yet.";
            }

            if (string.IsNullOrEmpty(which))
            {
                return current.picker.Open(current.players.LocalPlayer) ? "Character window open." : "There is no game world yet.";
            }

            int number;
            if (int.TryParse(which, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out number) && number >= 1 && number <= Characters.All.Length)
            {
                current.looks.Choose(number - 1);
                return "You look like " + Characters.All[number - 1].Name + ".";
            }

            if (string.Equals(which, "capsule", StringComparison.OrdinalIgnoreCase) || string.Equals(which, "capsula", StringComparison.OrdinalIgnoreCase))
            {
                current.looks.Choose(-1);
                return "You look like a capsule.";
            }

            for (int i = 0; i < Characters.All.Length; i++)
            {
                if (Characters.All[i].Name.IndexOf(which, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    current.looks.Choose(i);
                    return "You look like " + Characters.All[i].Name + ".";
                }
            }

            return "No character called '" + which + "'. 'ss look' opens the window.";
        }

        /// <summary>"ss outfit": what the local player wears on the head and the face. See <see cref="OutfitSync"/>.</summary>
        public static string Outfit(string[] args)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.outfits == null)
            {
                return "The mod is not running yet.";
            }

            try
            {
                return current.OutfitCommand(args);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Player, "'ss outfit' failed. " + exception);
                return "'ss outfit' failed: " + exception.Message;
            }
        }

        /// <summary>"ss shirt": the local player's drawn shirt. See <see cref="ShirtPainter"/>.</summary>
        public static string Shirt(string[] args)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.outfits == null)
            {
                return "The mod is not running yet.";
            }

            try
            {
                return current.ShirtCommand(args);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Player, "'ss shirt' failed. " + exception);
                return "'ss shirt' failed: " + exception.Message;
            }
        }

        private string OutfitCommand(string[] args)
        {
            if (args.Length == 0)
            {
                return outfits.Describe();
            }

            string verb = args[0].ToLowerInvariant();
            if (verb == "list")
            {
                var text = new System.Text.StringBuilder();
                LookCache cache = LookStore.Current;
                for (int slot = 0; slot < 2; slot++)
                {
                    var kind = (Core.Outfits.OutfitSlot)slot;
                    text.Append(slot == 0 ? "Head:" : " Face:");
                    int[] choices = Core.Outfits.OutfitCatalog.Choices(kind);
                    for (int i = 0; i < choices.Length; i++)
                    {
                        int choice = choices[i];
                        bool kept = choice < Core.Outfits.Outfit.FirstPiece || (cache != null && cache.FindAccessory(choice - Core.Outfits.Outfit.FirstPiece) != null);
                        text.Append(i < 2 ? " " : " " + (i - 1) + "=").Append(Core.Outfits.OutfitCatalog.Key(choice)).Append(kept ? string.Empty : " (not kept yet)").Append(i + 1 < choices.Length ? "," : ".");
                    }
                }

                return text.ToString();
            }

            if (verb == "open")
            {
                return picker.OpenClothes(players.LocalPlayer, false) ? "Clothes page open." : "There is no game world or main menu yet.";
            }

            if (verb == "close")
            {
                picker.Close(false);
                return "The character window is closed, nothing chosen.";
            }

            if ((verb == "head" || verb == "face" || verb == "cabeza" || verb == "cara") && args.Length >= 2)
            {
                Core.Outfits.OutfitSlot slot = verb == "head" || verb == "cabeza" ? Core.Outfits.OutfitSlot.Head : Core.Outfits.OutfitSlot.Face;
                int choice = Core.Outfits.OutfitCatalog.Parse(args[1], slot);
                if (choice < 0)
                {
                    return "Nothing called '" + args[1] + "' for the " + (slot == Core.Outfits.OutfitSlot.Head ? "head" : "face") + ". 'ss outfit list' lists them.";
                }

                outfits.Choose(outfits.Mine.With(slot, choice));
                LookCache cache = LookStore.Current;
                bool kept = choice < Core.Outfits.Outfit.FirstPiece || (cache != null && cache.FindAccessory(choice - Core.Outfits.Outfit.FirstPiece) != null);
                return "You wear " + outfits.Mine + (kept ? "." : ". That piece is not kept on this machine yet: it shows here once a world with it was entered; the others see it if they have it.");
            }

            return "Usage";
        }

        private string ShirtCommand(string[] args)
        {
            if (args.Length == 0)
            {
                return outfits.Describe();
            }

            string verb = args[0].ToLowerInvariant();
            ShirtPainter painter = picker.Painter;
            switch (verb)
            {
                case "draw":
                case "open":
                    return picker.OpenClothes(players.LocalPlayer, true) ? "The shirt window is open." : "There is no game world or main menu yet.";
                case "close":
                    painter.Close();
                    return "The shirt window is closed; what was not saved is gone.";
                case "dump":
                    return Edition.Developer ? DumpShirt() : "Usage";
                case "on":
                case "off":
                    if (outfits.MyShirt == null && verb == "on")
                    {
                        return "There is no drawn shirt yet: 'ss shirt draw' or 'ss shirt demo'.";
                    }

                    outfits.Wear(verb == "on");
                    return outfits.Describe();
                case "hide":
                    if (args.Length < 2 || (args[1] != "on" && args[1] != "off"))
                    {
                        return "Usage";
                    }

                    ModRuntime.HideOthersShirts = args[1] == "on";
                    outfits.HideOthers = ModRuntime.HideOthersShirts;
                    return outfits.Describe();
                case "save":
                    if (!painter.IsOpen)
                    {
                        return "Outside the window every change is kept at once. " + outfits.Describe();
                    }

                    painter.Save();
                    return outfits.Describe();
            }

            // The rest draw: on the window's drawing while it is open (kept with its Save), or on a copy kept at once.
            bool window = painter.IsOpen;
            ShirtCanvas canvas = window ? painter.Canvas : (outfits.MyShirt != null ? outfits.MyShirt.Clone() : new ShirtCanvas());
            string done = Draw(canvas, verb, args);
            if (done == null)
            {
                return "Usage";
            }

            if (!window)
            {
                outfits.SetShirt(canvas, true);
            }

            return done + (window ? " (on the window's drawing, not saved yet)." : " Kept and worn.");
        }

        // A test aid: the shirt texture of the character window's person, as read back and as worn, to PNG files.
        private string DumpShirt()
        {
            Wardrobe shown = picker.Wardrobe;
            ShirtMap map = shown.ShirtMap;
            if (!picker.IsOpen || map == null || shown.ShirtOriginal == null || ModRuntime.SettingsFolder == null)
            {
                return "Open the clothes page with a drawn shirt worn first ('ss outfit open').";
            }

            string written = string.Empty;
            Color32[][] both = { shown.ShirtOriginal, shown.ShirtComposed };
            string[] names = { "shirt-original.png", "shirt-worn.png" };
            for (int i = 0; i < both.Length; i++)
            {
                if (both[i] == null)
                {
                    continue;
                }

                var texture = new Texture2D(map.TextureWidth, map.TextureHeight, TextureFormat.RGBA32, false);
                try
                {
                    texture.SetPixels32(both[i]);
                    texture.Apply();
                    string path = System.IO.Path.Combine(ModRuntime.SettingsFolder, names[i]);
                    System.IO.File.WriteAllBytes(path, texture.EncodeToPNG());
                    written += " " + path;
                }
                finally
                {
                    Destroy(texture);
                }
            }

            return "Written:" + written;
        }

        private static string Draw(ShirtCanvas canvas, string verb, string[] args)
        {
            int size = canvas.Size;
            switch (verb)
            {
                case "undo":
                    return canvas.Undo() ? "Undone." : "Nothing to undo.";
                case "redo":
                    return canvas.Redo() ? "Redone." : "Nothing to redo.";
                case "clear":
                    string which = args.Length > 1 ? args[1].ToLowerInvariant() : "all";
                    if (which == "all")
                    {
                        canvas.ClearAll();
                        return "Both sides cleared.";
                    }

                    int cleared = SideOf(which);
                    if (cleared < 0)
                    {
                        return null;
                    }

                    canvas.Clear(cleared);
                    return "The " + which + " cleared.";
                case "demo":
                    // Front: a dark blue shirt, a red stripe across the chest's top, a yellow disc in the middle. Back: green with a white 7.
                    canvas.ClearAll();
                    canvas.Fill(ShirtCanvas.Front, 0, 0, ShirtCanvas.Rgba(25, 40, 120, 255));
                    canvas.BeginStroke(ShirtCanvas.Front);
                    canvas.Stroke(ShirtCanvas.Front, 0f, size * 0.2f, size, size * 0.2f, size * 0.05f, ShirtCanvas.Rgba(220, 30, 30, 255));
                    canvas.Dab(ShirtCanvas.Front, size * 0.5f, size * 0.5f, size * 0.18f, ShirtCanvas.Rgba(255, 220, 0, 255));
                    canvas.Fill(ShirtCanvas.Back, 0, 0, ShirtCanvas.Rgba(30, 140, 50, 255));
                    canvas.BeginStroke(ShirtCanvas.Back);
                    canvas.Stroke(ShirtCanvas.Back, size * 0.3f, size * 0.25f, size * 0.7f, size * 0.25f, size * 0.05f, ShirtCanvas.Rgba(255, 255, 255, 255));
                    canvas.Stroke(ShirtCanvas.Back, size * 0.7f, size * 0.25f, size * 0.42f, size * 0.8f, size * 0.05f, ShirtCanvas.Rgba(255, 255, 255, 255));
                    return "A test drawing on both sides.";
                case "import":
                    if (args.Length < 2)
                    {
                        return null;
                    }

                    int importSide = args.Length > 2 ? SideOf(args[2].ToLowerInvariant()) : ShirtCanvas.Front;
                    if (importSide < 0)
                    {
                        return null;
                    }

                    string path = args[1];
                    if (!System.IO.Path.IsPathRooted(path) && current.outfits.ImportFolder != null)
                    {
                        path = System.IO.Path.Combine(current.outfits.ImportFolder, path);
                    }

                    return ShirtPainter.ImportInto(canvas, path, importSide, ModRuntime.Log);
            }

            int side = args.Length > 1 ? SideOf(args[1].ToLowerInvariant()) : -1;
            float[] n = Numbers(args, 2, verb == "line" ? 5 : verb == "dab" ? 3 : verb == "fill" ? 2 : 0);
            uint color;
            if (side < 0 || n == null || !ColorOf(args[args.Length - 1], out color))
            {
                return null;
            }

            switch (verb)
            {
                case "dab":
                    canvas.BeginStroke(side);
                    canvas.Dab(side, n[0], n[1], n[2] * 0.5f, color);
                    return "A dab drawn.";
                case "line":
                    canvas.BeginStroke(side);
                    canvas.Stroke(side, n[0], n[1], n[2], n[3], n[4] * 0.5f, color);
                    return "A line drawn.";
                case "fill":
                    return canvas.Fill(side, (int)n[0], (int)n[1], color) + " pixel(s) filled.";
                default:
                    return null;
            }
        }

        private static int SideOf(string word)
        {
            return word == "front" || word == "f" || word == "adelante" ? ShirtCanvas.Front : word == "back" || word == "b" || word == "atras" || word == "atrás" ? ShirtCanvas.Back : -1;
        }

        // That many numbers from that place of the arguments, followed by one more argument (the colour); null otherwise.
        private static float[] Numbers(string[] args, int from, int count)
        {
            if (count == 0 || args.Length != from + count + 1)
            {
                return null;
            }

            var numbers = new float[count];
            for (int i = 0; i < count; i++)
            {
                if (!float.TryParse(args[from + i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out numbers[i]))
                {
                    return null;
                }
            }

            return numbers;
        }

        private static bool ColorOf(string word, out uint color)
        {
            color = 0;
            word = word.Trim().ToLowerInvariant();
            switch (word)
            {
                case "clear":
                case "none":
                case "transparent":
                    return true;
                case "black": color = ShirtCanvas.Rgba(0, 0, 0, 255); return true;
                case "white": color = ShirtCanvas.Rgba(255, 255, 255, 255); return true;
                case "red": color = ShirtCanvas.Rgba(220, 30, 30, 255); return true;
                case "green": color = ShirtCanvas.Rgba(40, 170, 50, 255); return true;
                case "blue": color = ShirtCanvas.Rgba(30, 70, 210, 255); return true;
                case "yellow": color = ShirtCanvas.Rgba(255, 220, 0, 255); return true;
                case "orange": color = ShirtCanvas.Rgba(255, 130, 20, 255); return true;
                case "purple": color = ShirtCanvas.Rgba(110, 40, 160, 255); return true;
                case "pink": color = ShirtCanvas.Rgba(255, 170, 200, 255); return true;
                case "gray":
                case "grey": color = ShirtCanvas.Rgba(128, 128, 128, 255); return true;
            }

            word = word.TrimStart('#');
            uint value;
            if (word.Length != 6 || !uint.TryParse(word, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out value))
            {
                return false;
            }

            color = ShirtCanvas.Rgba((byte)(value >> 16), (byte)(value >> 8), (byte)value, 255);
            return true;
        }

        /// <summary>The "ss weather" console command. See <see cref="WorldSync.TestWeather"/>.</summary>
        public static string TestWeather(string kind)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.world == null || current.worldFailed)
            {
                return "The mod is not running yet.";
            }

            try
            {
                return current.world.TestWeather(kind, current.players.LocalPlayer);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Fsm, "Changing the weather failed. " + exception);
                return "Changing the weather failed: " + exception.Message;
            }
        }

        /// <summary>"ss doors" (a test aid): the shared list of doors and switches, written to a file. See <see cref="DoorSync.WriteList"/>.</summary>
        public static string DoorsReport()
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.doors == null || ModRuntime.SettingsFolder == null)
            {
                return "The mod is not running yet.";
            }

            try
            {
                return current.doors.WriteList(System.IO.Path.Combine(ModRuntime.SettingsFolder, "switches.txt"));
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Fsm, "Writing the doors failed. " + exception);
                return "Writing the doors failed: " + exception.Message;
            }
        }

        /// <summary>"ss seat [n|off|belt]": the passenger seats of the vehicle at hand; sitting in one, getting up, the belt (test aid).</summary>
        public static string Seat(string what)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.vehicles == null || current.vehiclesFailed)
            {
                return "The mod is not running yet, or sharing the vehicles failed (the log says why).";
            }

            try
            {
                return current.vehicles.SeatCommand(what);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Vehicle, "The seat command failed. " + exception);
                return "The seat command failed: " + exception.Message;
            }
        }

        /// <summary>
        /// "ss cruise m/s [s] [coast]": a test aid that drives the vehicle at hand at an even speed, where this game simulates it;
        /// with "coast" it rolls on afterwards instead of stopping.
        /// </summary>
        public static string Cruise(string speed, string seconds, string coast)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.vehicles == null || current.vehiclesFailed)
            {
                return "The mod is not running yet, or sharing the vehicles failed (the log says why).";
            }

            try
            {
                return current.vehicles.CruiseTest(speed, seconds, coast);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Vehicle, "The cruise test aid failed. " + exception);
                return "The cruise test aid failed: " + exception.Message;
            }
        }

        /// <summary>"ss fighter [punch [name] [part]]": how the men who pick a fight are shared; with punch, a test aid that punches one.</summary>
        public static string Fighter(string what, string name, string part)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.fighters == null || current.fightersFailed)
            {
                return "The mod is not running yet, or sharing the fighters failed (the log says why).";
            }

            try
            {
                return what == "punch" ? current.fighters.TestPunch(name, part) : current.fighters.Describe();
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Fsm, "The fighter command failed. " + exception);
                return "The fighter command failed: " + exception.Message;
            }
        }

        /// <summary>"ss bodies [take &lt;name&gt;]": how the bodies are shared; with take, a test aid: this game takes that body as a hand would.</summary>
        public static string Bodies(string what, string name)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.bodies == null || current.bodiesFailed)
            {
                return "The mod is not running yet, or sharing the bodies failed (the log says why).";
            }

            try
            {
                return what == "take" ? current.bodies.TestTake(name ?? string.Empty) : current.bodies.Describe();
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Fsm, "The bodies command failed. " + exception);
                return "The bodies command failed: " + exception.Message;
            }
        }

        /// <summary>"ss save": a test aid that saves the world where it is (a guest asks the host), as the toilets do in a session.</summary>
        public static string SaveWorld()
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.saves == null || current.savesFailed)
            {
                return "The mod is not running yet, or saving without leaving failed (the log says why).";
            }

            try
            {
                return current.saves.SaveFromConsole();
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Fsm, "The save test aid failed. " + exception);
                return "The save test aid failed: " + exception.Message;
            }
        }

        /// <summary>
        /// "ss drive throttle steering [s]": a test aid that works the controls of the vehicle the player drives, where this
        /// game simulates it, as if from the keys.
        /// </summary>
        public static string Drive(string throttle, string steer, string seconds)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.vehicles == null || current.vehiclesFailed)
            {
                return "The mod is not running yet, or sharing the vehicles failed (the log says why).";
            }

            try
            {
                return current.vehicles.DriveTest(throttle, steer, seconds);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Vehicle, "The drive test aid failed. " + exception);
                return "The drive test aid failed: " + exception.Message;
            }
        }

        /// <summary>The "ss dents" console command: what the dents and crash sounds have done in this world.</summary>
        public static string Dents()
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.dents == null)
            {
                return "The mod is not running yet.";
            }

            return current.dentsFailed ? "Sharing the dents is off (the log says why)." : current.dents.Describe();
        }

        /// <summary>The "ss smoke" console command: how much smoke there is in each cabin, and who breathes it out there.</summary>
        public static string Smoke()
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.cabinSmoke == null)
            {
                return "The mod is not running yet.";
            }

            return current.cabinSmokeFailed ? "The smoke in the cabins is off (the log says why)." : current.cabinSmoke.Describe();
        }

        /// <summary>"ss crash [m/s]": a test aid that changes in one go how fast the vehicle at hand goes, where this game simulates it.</summary>
        public static string Crash(string what)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.vehicles == null || current.vehiclesFailed)
            {
                return "The mod is not running yet, or sharing the vehicles failed (the log says why).";
            }

            try
            {
                return current.vehicles.CrashTest(what);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Vehicle, "The crash test aid failed. " + exception);
                return "The crash test aid failed: " + exception.Message;
            }
        }

        /// <summary>"ss satsuma [build]": the Satsuma's assembly here and in the session; "build" puts it together here (test aid).</summary>
        public static string SatsumaReport(string what)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.carParts == null)
            {
                return "The mod is not running yet.";
            }

            if (current.carPartsFailed)
            {
                return "Sharing the Satsuma's assembly failed in this session; the log says why.";
            }

            try
            {
                return current.carParts.Report(what);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Vehicle, "Describing the Satsuma's assembly failed. " + exception);
                return "Describing the Satsuma's assembly failed: " + exception.Message;
            }
        }

        // Each session's checksums get this world's sections, the same on every machine (Fase 8).
        private void AddChecks(Transform localPlayer)
        {
            ChecksumReplication checks = localPlayer == null ? null : ModRuntime.Network.Manager.Checks;
            if (checks == checksFor)
            {
                return;
            }

            checksFor = checks;
            if (checks == null)
            {
                return;
            }

            try
            {
                // The same session's again when the player's body was switched off and came back (the game does that, and
                // so do other mods): the sections it had then are these, and adding one twice is refused.
                checks.Clear();
                checks.Add(objects.PlacesCheck);
                checks.Add(vehicles.ParkedCheck);
                checks.Add(objects.ContentsCheck);
                checks.Add(doors.Check);
                checks.Add(spawns.MakersCheck);
                checks.Add(electricity.Check);
                checks.Add(mailboxes.Check);
                checks.Add(new TallyCheckSection(ModRuntime.Network.Manager.Tallies));
                checks.Add(bodies.Check);
                checks.Add(heist.Check);
                ModRuntime.Log.Info(LogCategory.Net, "Checksums: 10 sections of this world are checked against the host's every " + ChecksumReplication.IntervalSeconds + " s.");
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Net, "The checksums' sections could not be added; nothing is checked in this session. " + exception);
            }
        }

        /// <summary>The "ss chat" console command. See <see cref="ChatBox.Command"/>.</summary>
        public static string Chat(string text)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.chat == null)
            {
                return "The mod is not running yet.";
            }

            if (current.chatFailed)
            {
                return "The chat failed and is off until the main menu loads again (see the log).";
            }

            try
            {
                return current.chat.Command(text);
            }
            catch (Exception exception)
            {
                current.ChatFailed(exception);
                return "The chat failed: " + exception.Message;
            }
        }

        /// <summary>The "ss report" console command and the chat's "/report". See <see cref="ReportWindow.Command"/>.</summary>
        public static string Report(string text)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.report == null)
            {
                return "The mod is not running yet.";
            }

            if (current.reportFailed)
            {
                return "The bug report's window failed and is off until the main menu loads again (see the log).";
            }

            try
            {
                return current.report.Command(text, current.playersFailed ? null : current.players.LocalPlayer);
            }
            catch (Exception exception)
            {
                current.ReportFailed(exception);
                return "The bug report's window failed: " + exception.Message;
            }
        }

        /// <summary>The "ss optimize" console command. See <see cref="Optimizer.Command"/>.</summary>
        public static string Optimize(string[] args)
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.optimizer == null)
            {
                return "The mod is not running yet.";
            }

            if (current.optimizerFailed)
            {
                return "The optimizer failed and is off until the main menu loads again (see the log).";
            }

            try
            {
                return current.optimizer.Command(args, current.playersFailed || HostWorld.InMenu ? null : current.players.LocalPlayer, current.playersFailed ? null : current.players);
            }
            catch (Exception exception)
            {
                current.DisableOptimizer(exception);
                return "The optimizer failed: " + exception.Message;
            }
        }

        // The optimizer stands or falls by itself: whatever it had switched off comes back on.
        private void DisableOptimizer(Exception exception)
        {
            optimizerFailed = true;
            ModRuntime.Log.Error(LogCategory.General, "The optimizer failed; it is off until the main menu loads again, with everything it had switched off back on. " + exception);
            try
            {
                optimizer.Release();
            }
            catch (Exception)
            {
                // Whatever broke may break the clean-up too.
            }
        }

        /// <summary>The "ss car" console command. See <see cref="VehiclePresenter.Report"/>.</summary>
        public static string CarReport()
        {
            // Unity's null check is also true for an object that has been destroyed.
            if (current == null || current.vehicles == null)
            {
                return "The mod is not running yet.";
            }

            try
            {
                return current.vehicles.Report(current.players.LocalPlayer);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Error(LogCategory.Vehicle, "Describing the vehicle failed. " + exception);
                return "Describing the vehicle failed: " + exception.Message;
            }
        }

        private void Awake()
        {
            // Only names are drawn in OnGUI, with explicit rectangles: no need for Unity's layout pass.
            useGUILayout = false;
            vehicles = new VehiclePresenter(ModRuntime.Log, ModRuntime.Network.Manager);
            players = new PlayerPresenter(ModRuntime.Log, ModRuntime.Network.Manager, transform, vehicles);
            looks = new LookSync(ModRuntime.Log, ModRuntime.Network.Manager, ModRuntime.SettingsFolder);
            outfits = new OutfitSync(ModRuntime.Log, ModRuntime.Network.Manager, ModRuntime.SettingsFolder);
            outfits.HideOthers = ModRuntime.HideOthersShirts;
            picker = new CharacterPicker(ModRuntime.Log, looks, outfits);
            chat = new ChatBox(ModRuntime.Log, ModRuntime.Network.Manager);
            ChatBox.ReportCommand = text => Report(text);
            players.Looks = looks;
            players.Outfits = outfits;
            lookCapture = new LookCapture(ModRuntime.Log, ModRuntime.Network.Manager);
            lobby = new MenuLobby(ModRuntime.Log, ModRuntime.Network.Manager, looks);
            lobby.Outfits = outfits;
            column = new MenuColumn(ModRuntime.Log);
            worldWindow = new WorldWindow(ModRuntime.Log, ModRuntime.Network);
            photo = new WorldPhoto(ModRuntime.Log);
            MenuClicks.Forget();
            objects = new ObjectPresenter(ModRuntime.Log, ModRuntime.Network.Manager, vehicles);
            perPlayer = new PerPlayerThings(ModRuntime.Log, ModRuntime.Network.Manager);
            objects.HelmetHeads = players.TryHelmetPlace;
            doors = new DoorSync(ModRuntime.Log, ModRuntime.Network.Manager, vehicles);
            world = new WorldSync(ModRuntime.Log, ModRuntime.Network.Manager);
            radio = new RadioSync(ModRuntime.Log, ModRuntime.Network.Manager, ModRuntime.SettingsFolder, vehicles, doors);
            money = new MoneySync(ModRuntime.Log, ModRuntime.Network.Manager);
            needs = new NeedsWatch(ModRuntime.Log, ModRuntime.Network.Manager);
            spawns = new SpawnSync(ModRuntime.Log, ModRuntime.Network.Manager, objects);
            joining = new JoinSync(ModRuntime.Log, ModRuntime.Network.Manager, objects, spawns);
            store = new StoreSync(ModRuntime.Log, ModRuntime.Network.Manager);
            throws = new ThrowSync(ModRuntime.Log, ModRuntime.Network.Manager, objects);
            swings = new SwingSync(ModRuntime.Log, ModRuntime.Network.Manager);
            fires = new FireSync(ModRuntime.Log, ModRuntime.Network.Manager);
            saunas = new SaunaSync(ModRuntime.Log, ModRuntime.Network.Manager);
            fuel = new FuelSync(ModRuntime.Log, ModRuntime.Network.Manager, vehicles);
            lottery = new LotterySync(ModRuntime.Log, ModRuntime.Network.Manager);
            pub = new PubSync(ModRuntime.Log, ModRuntime.Network.Manager, objects);
            windows = new WindowSync(ModRuntime.Log, ModRuntime.Network.Manager);
            wells = new WellSync(ModRuntime.Log, ModRuntime.Network.Manager);
            fishTrap = new FishTrapSync(ModRuntime.Log, ModRuntime.Network.Manager);
            present = new PresentSync(ModRuntime.Log, ModRuntime.Network.Manager, objects);
            wood = new WoodSync(ModRuntime.Log, ModRuntime.Network.Manager, objects);
            stove = new StoveSync(ModRuntime.Log, ModRuntime.Network.Manager);
            carFire = new CarFireSync(ModRuntime.Log, ModRuntime.Network.Manager);
            poker = new PokerSync(ModRuntime.Log, ModRuntime.Network.Manager);
            traffic = new TrafficSync(ModRuntime.Log, ModRuntime.Network.Manager);
            people = new PeopleSync(ModRuntime.Log, ModRuntime.Network.Manager);
            bodies = new BodySync(ModRuntime.Log, ModRuntime.Network.Manager, vehicles);
            npcs = new NpcSync(ModRuntime.Log, ModRuntime.Network.Manager);
            players.Npcs = npcs;
            bus = new BusSync(ModRuntime.Log, ModRuntime.Network.Manager, npcs);
            police = new PoliceSync(ModRuntime.Log, ModRuntime.Network.Manager);
            wantedSync = new WantedSync(ModRuntime.Log, ModRuntime.Network.Manager, vehicles);
            knockout = new KnockoutSync(ModRuntime.Log, ModRuntime.Network.Manager);
            fighters = new FighterSync(ModRuntime.Log, ModRuntime.Network.Manager, vehicles);
            orders = new OrderSync(ModRuntime.Log, ModRuntime.Network.Manager, objects);
            jobs = new JobSync(ModRuntime.Log, ModRuntime.Network.Manager, objects, vehicles);
            saves = new SaveSync(ModRuntime.Log, ModRuntime.Network.Manager);
            cdPlayer = new CdPlayback(ModRuntime.Log, ModRuntime.Network.Manager, vehicles);
            phone = new PhoneSync(ModRuntime.Log, ModRuntime.Network.Manager);
            sleep = new SleepSync(ModRuntime.Log, ModRuntime.Network.Manager);
            carParts = new PartSync(ModRuntime.Log, ModRuntime.Network.Manager, objects, vehicles);
            tools = new ToolSync(ModRuntime.Log, ModRuntime.Network.Manager);
            mountsSync = new MountSync(ModRuntime.Log, ModRuntime.Network.Manager, objects);
            fireworks = new FireworksSync(ModRuntime.Log, ModRuntime.Network.Manager, objects);
            cabinSmoke = new CabinSmoke(ModRuntime.Log, ModRuntime.Network.Manager, vehicles, players);
            electricity = new ElectricitySync(ModRuntime.Log, ModRuntime.Network.Manager);
            mailboxes = new MailboxSync(ModRuntime.Log, ModRuntime.Network.Manager);
            berries = new BerrySync(ModRuntime.Log, ModRuntime.Network.Manager);
            television = new TelevisionSync(ModRuntime.Log, ModRuntime.Network.Manager);
            speech = new SpeechSync(ModRuntime.Log, ModRuntime.Network.Manager, players);
            torches = new TorchSync(ModRuntime.Log, ModRuntime.Network.Manager, players);
            guests = new GuestSync(ModRuntime.Log, ModRuntime.Network.Manager);
            deaths = new DeathSync(ModRuntime.Log, ModRuntime.Network.Manager, vehicles, players);
            dents = new DentSync(ModRuntime.Log, ModRuntime.Network.Manager, vehicles);
            hikers = new HikerSync(ModRuntime.Log, ModRuntime.Network.Manager, vehicles);
            hydraulics = new HydraulicSync(ModRuntime.Log, ModRuntime.Network.Manager, vehicles);
            ropes = new RopeSync(ModRuntime.Log, ModRuntime.Network.Manager, vehicles, objects);
            heist = new PokerHeistSync(ModRuntime.Log, ModRuntime.Network.Manager, ropes, objects);
            dentsFailed = !DentSync.Working;
            frameMeter = new FrameMeter(ModRuntime.Log);
            optimizer = new Optimizer(ModRuntime.Log, ModRuntime.Network.Manager) { Vehicles = vehicles };
            report = new ReportWindow(ModRuntime.Log, ModRuntime.Network.Manager, local => SessionSnapshot.Write(ModRuntime.Network.Manager, vehicles, objects, optimizerFailed ? null : optimizer, local));
            players.OnLevelLoaded(Application.loadedLevelName);
            HostWorld.OnLevelLoaded(Application.loadedLevelName);
            StartCoroutine(AfterEveryPhysicsStep());
        }

        // Unity resumes this once the physics has moved everything in a step: the moment a vehicle has moved
        // and its passenger has not yet.
        private IEnumerator AfterEveryPhysicsStep()
        {
            var afterPhysics = new WaitForFixedUpdate();
            for (;;)
            {
                yield return afterPhysics;
                FrameProbe.AfterPhysics();
                if (vehiclesFailed || playersFailed)
                {
                    continue;
                }

                FrameProbe.Enter();
                frameMeter.Start(ModRuntime.Network.Now);
                try
                {
                    vehicles.AfterPhysics();
                }
                catch (Exception exception)
                {
                    DisableVehicles(exception);
                }

                frameMeter.Add(FrameMeter.Part.Physics, ModRuntime.Network.Now);
                FrameProbe.Leave(FrameProbe.Phase.AfterPhysics);
            }
        }

        // The frame before, if it took long, is written down with what the mod spent in it; this one starts to be timed.
        private void MeterFrame()
        {
            double now = ModRuntime.Network.Now;
            try
            {
                Transform local = playersFailed ? null : players.LocalPlayer;
                Vector3 driven;
                float speed = 0f;
                if (!vehiclesFailed)
                {
                    vehicles.TryGetDriven(out driven, out speed);
                }

                frameMeter.CheckLastFrame(now, local, ModRuntime.Network.Manager.Session != null, speed);
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Warning(LogCategory.General, "Timing the frames failed: " + exception.Message);
            }

            frameMeter.Start(now);
        }

        private void Update()
        {
            FrameProbe.FrameStart();
            FrameProbe.Enter();
            UpdateParts();
            FrameProbe.Leave(FrameProbe.Phase.Update);
        }

        private void UpdateParts()
        {
            MeterFrame();
            if (!pickerFailed && Input.GetKeyDown(CharacterPicker.Key))
            {
                try
                {
                    if (picker.IsOpen)
                    {
                        picker.Close(false);
                    }
                    else
                    {
                        if (!worldsFailed && worldWindow.IsOpen)
                        {
                            worldWindow.Close();
                        }

                        picker.Open(players.LocalPlayer);
                    }
                }
                catch (Exception exception)
                {
                    PickerFailed(exception);
                }
            }

            try
            {
                ModRuntime.Network.Update();
                consecutiveFailures = 0;
            }
            catch (Exception exception)
            {
                // A bug must not throw on every frame: drop the session, and if that does not cure it, stop trying.
                consecutiveFailures++;
                ModRuntime.Log.Error(LogCategory.Net, "The network update failed; closing the session. " + exception);
                ModRuntime.Network.AbortSession();
                if (consecutiveFailures >= MaxConsecutiveFailures)
                {
                    ModRuntime.Log.Error(LogCategory.Net, "The network is switched off until the main menu loads again.");
                    enabled = false;
                }
            }

            // After the network: the lines that just came in show this frame.
            bool windowOpen = (!pickerFailed && picker.IsOpen) || (!worldsFailed && (worldWindow.IsOpen || worldWindow.Creating));
            if (!chatFailed)
            {
                try
                {
                    chat.Update(windowOpen || (!reportFailed && report.IsOpen));
                }
                catch (Exception exception)
                {
                    ChatFailed(exception);
                }
            }
            if (!modNoticesFailed)
            {
                try
                {
                    Net.ModNotices.Update(ModRuntime.Network.Manager, ModRuntime.Log, !playersFailed && players.LocalPlayer != null && !HostWorld.InMenu);
                }
                catch (Exception exception)
                {
                    modNoticesFailed = true;
                    ModRuntime.Log.Error(LogCategory.Net, "Comparing the players' mods failed; it is off until the main menu loads again. " + exception);
                }
            }

            FrameMeter.Mark("chat.Update");

            if (!reportFailed)
            {
                try
                {
                    Transform local = playersFailed ? null : players.LocalPlayer;
                    report.Update(ModRuntime.Network.Now, local, local != null && !HostWorld.InMenu, windowOpen || (!chatFailed && chat.IsOpen));
                }
                catch (Exception exception)
                {
                    ReportFailed(exception);
                }
            }
            FrameMeter.Mark("report.Update");

            MusicImport.Update(HostWorld.InMenu, ModRuntime.ImportMusic, ModRuntime.Network.Now, ModRuntime.Log);
            CdSync.Update(ModRuntime.Network.Manager, ModRuntime.Log, ModRuntime.Network.Now, ModRuntime.SettingsFolder);
            ArtSync.Update(ModRuntime.Network.Manager, ModRuntime.Log, ModRuntime.Network.Now, ModRuntime.SettingsFolder);
            if (!updaterFailed)
            {
                try
                {
                    ModUpdater.Update(ModRuntime.Network.Now, HostWorld.InMenu);
                }
                catch (Exception exception)
                {
                    updaterFailed = true;
                    ModRuntime.Log.Error(LogCategory.General, "The main menu's offer to update failed; it is off until the main menu loads again. " + exception);
                }
            }

            // After the network: what the session says about the host's world is the freshest it can be.
            if (!HostWorld.Failed)
            {
                try
                {
                    HostWorld.Update(ModRuntime.Network.Manager, ModRuntime.Log, ModRuntime.Network.Now);
                }
                catch (Exception exception)
                {
                    HostWorld.Disable(exception);
                }
            }

            UpdateMenuWorlds();
            frameMeter.Add(FrameMeter.Part.Update, ModRuntime.Network.Now);
        }

        // The main menu's "LOAD SAVE" and "HOST", their windows, and the menu's buttons held while a window is open.
        private void UpdateMenuWorlds()
        {
            bool inMenu = HostWorld.InMenu;
            if (!worldsFailed)
            {
                try
                {
                    Core.Net.NetworkManager manager = ModRuntime.Network.Manager;
                    bool guest = HostWorld.PlaysHostWorld || manager.Mode == Core.Net.NetworkMode.Client;
                    int clicked;
                    column.Update(inMenu, guest, manager.Mode == Core.Net.NetworkMode.Host, out clicked);
                    if (clicked == MenuColumn.LeaveLobby)
                    {
                        worldWindow.LeaveLobby();
                    }
                    else if (clicked == MenuColumn.Report)
                    {
                        if (!reportFailed && !worldWindow.IsOpen && !(!pickerFailed && picker.IsOpen))
                        {
                            report.Open(null, null);
                        }
                    }
                    else if (clicked == MenuColumn.Character)
                    {
                        if (!pickerFailed && !worldWindow.IsOpen && !worldWindow.Creating && !(!reportFailed && report.IsOpen))
                        {
                            picker.Open(null);
                        }
                    }
                    else if (clicked != 0 && !guest)
                    {
                        if (!pickerFailed && picker.IsOpen)
                        {
                            picker.Close(false);
                        }

                        switch (clicked)
                        {
                            case MenuColumn.LoadSave:
                                worldWindow.OpenLoad();
                                break;
                            case MenuColumn.Host:
                            case MenuColumn.LobbySettings:
                                worldWindow.OpenHost();
                                break;
                            case MenuColumn.Invite:
                                worldWindow.Invite();
                                break;
                            case MenuColumn.CloseLobby:
                                worldWindow.CloseLobby();
                                break;
                        }
                    }

                    if (inMenu && World.DeathSync.ReturnAfterDeath && !worldWindow.IsOpen)
                    {
                        World.DeathSync.ReturnAfterDeath = false;
                        worldWindow.ReturnAfterDeath();
                    }

                    worldWindow.Update(ModRuntime.Network.Now, inMenu);
                }
                catch (Exception exception)
                {
                    WorldsFailed(exception);
                }
            }

            if (inMenu)
            {
                MenuClicks.Hold((!worldsFailed && worldWindow.IsOpen) || (!pickerFailed && picker.IsOpen) || (!reportFailed && report.IsOpen), ModRuntime.Log);
            }
        }

        private void WorldsFailed(Exception exception)
        {
            worldsFailed = true;
            ModRuntime.Log.Error(LogCategory.General, "The main menu's saved worlds failed; 'LOAD SAVE' and 'HOST' do nothing until the main menu loads again. " + exception);
            try
            {
                worldWindow.Close();
                MenuClicks.Release();
            }
            catch (Exception)
            {
                // Whatever broke may break the clean-up too.
            }
        }

        // The vehicles someone else drives are moved with the physics, so that what hangs from them by a joint
        // is carried along.
        private void FixedUpdate()
        {
            FrameProbe.Enter();
            if (!vehiclesFailed && !playersFailed)
            {
                frameMeter.Start(ModRuntime.Network.Now);
                FixedUpdateParts();
                frameMeter.Add(FrameMeter.Part.Physics, ModRuntime.Network.Now);
            }

            FrameProbe.Leave(FrameProbe.Phase.FixedUpdate);
        }

        private void FixedUpdateParts()
        {
            try
            {
                vehicles.FixedUpdate();
            }
            catch (Exception exception)
            {
                DisableVehicles(exception);
            }
            FrameMeter.Mark("vehicles.FixedUpdate");

            if (!trafficFailed)
            {
                try
                {
                    traffic.FixedUpdate();
                }
                catch (Exception exception)
                {
                    DisableTraffic(exception);
                }
            }
            FrameMeter.Mark("traffic.FixedUpdate");

            if (!npcsFailed)
            {
                try
                {
                    npcs.FixedUpdate();
                }
                catch (Exception exception)
                {
                    DisableNpcs(exception);
                }
            }
            FrameMeter.Mark("npcs.FixedUpdate");
        }

        private void DisableNpcs(Exception exception)
        {
            npcsFailed = true;
            ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the NPCs (train, boats, moose…) failed; each game moves its own until the main menu loads again. " + exception);
            try
            {
                npcs.Release();
            }
            catch (Exception)
            {
                // Whatever broke may break the clean-up too.
            }
        }

        private void DisableTraffic(Exception exception)
        {
            trafficFailed = true;
            ModRuntime.Log.Error(LogCategory.Vehicle, "Sharing the traffic failed; each game drives its own until the main menu loads again. " + exception);
            try
            {
                traffic.Release();
            }
            catch (Exception)
            {
                // Whatever broke may break the clean-up too.
            }
        }

        // After the game's own updates, so that the local player is read where this frame left them and the
        // others are placed right before the camera renders.
        private void LateUpdate()
        {
            FrameProbe.Enter();
            LateUpdateAll();
            FrameProbe.Leave(FrameProbe.Phase.LateUpdate);
        }

        private void LateUpdateAll()
        {
            frameMeter.Start(ModRuntime.Network.Now);
            LateUpdateParts();

            // After everything that shares the world: the optimizer looks at where the players were just placed.
            if (!optimizerFailed)
            {
                try
                {
                    optimizer.LateUpdate(ModRuntime.Network.Now, playersFailed || HostWorld.InMenu ? null : players.LocalPlayer, playersFailed ? null : players);
                }
                catch (Exception exception)
                {
                    DisableOptimizer(exception);
                }
            }

            FrameMeter.Mark("optimizer.LateUpdate");
            if (!reportFailed)
            {
                try
                {
                    report.LateUpdate();
                }
                catch (Exception exception)
                {
                    ReportFailed(exception);
                }
            }

            frameMeter.Add(FrameMeter.Part.Rest, ModRuntime.Network.Now);
            frameMeter.EndFrame();
        }

        private void LateUpdateParts()
        {
            if (playersFailed)
            {
                return;
            }

            // The vehicles first: a player who rides one is read and placed relative to it.
            if (!vehiclesFailed)
            {
                try
                {
                    vehicles.LateUpdate(ModRuntime.Network.Now, players.LocalPlayer);
                }
                catch (Exception exception)
                {
                    DisableVehicles(exception);
                }
            }
            FrameMeter.Mark("vehicles.LateUpdate");

            frameMeter.Add(FrameMeter.Part.Vehicles, ModRuntime.Network.Now);
            try
            {
                players.LateUpdate(ModRuntime.Network.Now);
            }
            catch (Exception exception)
            {
                DisablePlayers(exception);
                return;
            }
            FrameMeter.Mark("players.LateUpdate");

            frameMeter.Add(FrameMeter.Part.Players, ModRuntime.Network.Now);

            // Each of these stands or falls by itself: a door that cannot be found must not stop a crate from
            // being carried, nor either of them the players from seeing each other.
            Transform localPlayer = players.LocalPlayer;

            // What the games made first: what is made here for another player is then found in the same frame.
            if (!spawnsFailed && !objectsFailed)
            {
                try
                {
                    spawns.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    spawnsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing what the games make failed; what is bought appears only for whoever bought it until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("spawns.LateUpdate");

            // The helmet and the toolboxes for each player: made before the loose objects look for what is new.
            if (!perPlayerFailed && !objectsFailed)
            {
                try
                {
                    if (perPlayer.LateUpdate(localPlayer))
                    {
                        objects.ScanSoon(ModRuntime.Network.Now);
                    }
                }
                catch (Exception exception)
                {
                    perPlayerFailed = true;
                    ModRuntime.Log.Error(LogCategory.Authority, "The helmet and the toolboxes for each player failed; there is one of each until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("perPlayer.LateUpdate");

            if (!objectsFailed)
            {
                try
                {
                    objects.ShowOwners = ModRuntime.ShowObjectOwners;
                    objects.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    objectsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Authority, "Sharing the loose objects failed; they are the game's alone until the main menu loads again. " + exception);
                    try
                    {
                        objects.ReleaseAll();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("objects.LateUpdate");

            frameMeter.Add(FrameMeter.Part.Objects, ModRuntime.Network.Now);

            // A world loaded from the host's save, brought to what the host's world has now: after the makers and the
            // loose objects, which it uses.
            if (!joiningFailed && !spawnsFailed && !objectsFailed)
            {
                try
                {
                    joining.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    joiningFailed = true;
                    ModRuntime.Log.Error(LogCategory.Authority, "Bringing this world to the host's after joining failed; what the host made or ate since its save may differ here. " + exception);
                }
            }
            FrameMeter.Mark("joining.LateUpdate");

            frameMeter.Add(FrameMeter.Part.Rest, ModRuntime.Network.Now);
            if (!doorsFailed)
            {
                try
                {
                    doors.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    doorsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the doors failed; they are the game's alone until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("doors.LateUpdate");

            frameMeter.Add(FrameMeter.Part.Doors, ModRuntime.Network.Now);

            if (!worldFailed)
            {
                try
                {
                    world.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    worldFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the time and the weather failed; they are the game's alone until the main menu loads again. " + exception);
                    try
                    {
                        world.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("world.LateUpdate");

            if (!radioFailed)
            {
                try
                {
                    radio.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    radioFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the radio station failed; it is the game's alone until the main menu loads again. " + exception);
                    try
                    {
                        radio.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("radio.LateUpdate");

            if (!throwsFailed && !objectsFailed)
            {
                try
                {
                    throws.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    throwsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Player, "Sharing what players throw away after a drink failed; each game shows only its own until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("throws.LateUpdate");

            if (!pickerFailed)
            {
                try
                {
                    looks.LateUpdate(localPlayer, HostWorld.InMenu);
                    outfits.HideOthers = ModRuntime.HideOthersShirts;
                    outfits.LateUpdate(HostWorld.InMenu, localPlayer != null);

                    // The first time in a world with others, the window opens by itself for whoever never chose; not before
                    // the people of that world are kept, or on the first world with the mod everyone shows dimmed and only
                    // the capsule can be picked.
                    bool together = localPlayer != null && ModRuntime.Network.Manager.Session != null && ModRuntime.Network.Manager.Session.State == Core.Net.SessionState.Connected;
                    if (together && !pickerOffered && !looks.HasChosen && (lookCapture.LooksTaken || lobbyFailed))
                    {
                        pickerOffered = true;
                        picker.Open(localPlayer);
                    }

                    picker.LateUpdate(localPlayer);
                }
                catch (Exception exception)
                {
                    PickerFailed(exception);
                }
            }
            FrameMeter.Mark("looks.LateUpdate");

            if (!lobbyFailed)
            {
                try
                {
                    lobby.LateUpdate(ModRuntime.Network.Now, HostWorld.InMenu);
                    lookCapture.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    lobbyFailed = true;
                    ModRuntime.Log.Error(LogCategory.Player, "The players in the main menu (or keeping their looks for it) failed; it is off until the main menu loads again. " + exception);
                    try
                    {
                        lobby.Clear();
                    }
                    catch (Exception)
                    {
                        // Going anyway.
                    }
                }
            }
            FrameMeter.Mark("lobby.LateUpdate");

            if (!firesFailed)
            {
                try
                {
                    fires.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    firesFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the fires failed; each game burns its own until the main menu loads again. " + exception);
                    try
                    {
                        fires.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("fires.LateUpdate");

            if (!saunasFailed)
            {
                try
                {
                    saunas.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    saunasFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the saunas failed; each game heats its own until the main menu loads again. " + exception);
                    try
                    {
                        saunas.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("saunas.LateUpdate");

            if (!swingsFailed)
            {
                try
                {
                    swings.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    swingsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the garage doors failed; they are each game's own until the main menu loads again. " + exception);
                    try
                    {
                        swings.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("swings.LateUpdate");

            if (!fuelFailed && !vehiclesFailed)
            {
                try
                {
                    fuel.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    fuelFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the fuel failed; tanks and pumps are each game's own until the main menu loads again. " + exception);
                    try
                    {
                        fuel.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("fuel.LateUpdate");

            if (!lotteryFailed)
            {
                try
                {
                    lottery.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    lotteryFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the lottery failed; each game draws its own until the main menu loads again. " + exception);
                    try
                    {
                        lottery.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("lottery.LateUpdate");

            if (!pubFailed && !objectsFailed)
            {
                try
                {
                    pub.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    pubFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the pub failed; each game's Teimo serves only its own player until the main menu loads again. " + exception);
                    try
                    {
                        pub.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("pub.LateUpdate");

            if (!windowsFailed)
            {
                try
                {
                    windows.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    windowsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the shop's windows failed; a window broken in one game stays whole in the others until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("windows.LateUpdate");

            if (!wellsFailed)
            {
                try
                {
                    wells.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    wellsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the wells' pumps failed; each game pumps its own until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("wells.LateUpdate");

            if (!fishTrapFailed)
            {
                try
                {
                    fishTrap.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    fishTrapFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the fish trap failed; each game catches its own fish until the main menu loads again. " + exception);
                    try
                    {
                        fishTrap.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("fishTrap.LateUpdate");

            if (!presentFailed && !objectsFailed)
            {
                try
                {
                    present.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    presentFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the holiday present failed; opened in one game, it stays shut in the others until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("present.LateUpdate");

            if (!woodFailed && !objectsFailed)
            {
                try
                {
                    wood.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    woodFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the wood carrier and the flatbed's pile failed; each game has its own until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("wood.LateUpdate");

            if (!stoveFailed)
            {
                try
                {
                    stove.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    stoveFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the kitchen stove's knobs failed; each game has its own until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("stove.LateUpdate");

            if (!carFireFailed)
            {
                try
                {
                    carFire.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    carFireFailed = true;
                    ModRuntime.Log.Error(LogCategory.Vehicle, "Sharing the Satsuma's short circuit and fire failed; each game has its own until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("carFire.LateUpdate");

            if (!trafficFailed)
            {
                try
                {
                    traffic.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    DisableTraffic(exception);
                }
            }
            FrameMeter.Mark("traffic.LateUpdate");

            // Before the people and the fighters: a body let go in this frame is said to be this game's before their death is.
            if (!bodiesFailed)
            {
                try
                {
                    bodies.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    bodiesFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the bodies of the people let go as rag dolls failed; each game moves its own until the main menu loads again. " + exception);
                    try
                    {
                        bodies.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("bodies.LateUpdate");

            if (!peopleFailed)
            {
                try
                {
                    people.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    peopleFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the people who walk the roads failed; each game moves its own until the main menu loads again. " + exception);
                    try
                    {
                        people.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("people.LateUpdate");

            if (!npcsFailed)
            {
                try
                {
                    npcs.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    DisableNpcs(exception);
                }
            }
            FrameMeter.Mark("npcs.LateUpdate");

            if (!jobsFailed)
            {
                try
                {
                    jobs.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    jobsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the jobs failed; each game runs its own until the main menu loads again. " + exception);
                    try
                    {
                        jobs.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("jobs.LateUpdate");

            if (!savesFailed)
            {
                try
                {
                    saves.LateUpdate(ModRuntime.Network.Now, localPlayer != null);
                }
                catch (Exception exception)
                {
                    savesFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Saving without leaving failed; the toilets save and quit to the menu until the main menu loads again. " + exception);
                    try
                    {
                        saves.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("saves.LateUpdate");

            if (!cdPlayerFailed)
            {
                try
                {
                    cdPlayer.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    cdPlayerFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the CD player failed; each game plays its own until the main menu loads again. " + exception);
                    try
                    {
                        cdPlayer.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("cdPlayer.LateUpdate");

            if (!policeFailed)
            {
                try
                {
                    police.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    policeFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the police's checkpoints failed; each game draws its own until the main menu loads again. " + exception);
                    try
                    {
                        police.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("police.LateUpdate");

            if (!ordersFailed)
            {
                try
                {
                    orders.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    ordersFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the mail orders and their boxes failed; each game has its own until the main menu loads again. " + exception);
                    try
                    {
                        orders.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("orders.LateUpdate");

            if (!wantedFailed)
            {
                try
                {
                    wantedSync.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    wantedFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "The police coming for the player who did the crime failed; each game's police come as the game decides until the main menu loads again. " + exception);
                    try
                    {
                        wantedSync.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("wantedSync.LateUpdate");

            if (!knockoutFailed)
            {
                try
                {
                    knockout.LateUpdate(localPlayer);
                }
                catch (Exception exception)
                {
                    knockoutFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Keeping the clock through a knockout failed; a knockout moves the time as the game does until the main menu loads again. " + exception);
                    try
                    {
                        knockout.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("knockout.LateUpdate");

            if (!fightersFailed)
            {
                try
                {
                    fighters.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    fightersFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the men who pick a fight failed; each game's are its own until the main menu loads again. " + exception);
                    try
                    {
                        fighters.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("fighters.LateUpdate");

            if (!busFailed && !npcsFailed)
            {
                try
                {
                    bus.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    busFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the bus's riders failed; each game's bus waits for its own player until the main menu loads again. " + exception);
                    try
                    {
                        bus.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("bus.LateUpdate");

            if (!phoneFailed)
            {
                try
                {
                    phone.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    phoneFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the phone failed; each game's rings on its own until the main menu loads again. " + exception);
                    try
                    {
                        phone.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("phone.LateUpdate");

            if (!sleepFailed)
            {
                try
                {
                    sleep.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    sleepFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sleeping with others failed; each game sleeps on its own until the main menu loads again. " + exception);
                    try
                    {
                        sleep.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("sleep.LateUpdate");

            if (!pokerFailed)
            {
                try
                {
                    poker.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    pokerFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the video poker failed; each game's is its own until the main menu loads again. " + exception);
                    try
                    {
                        poker.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("poker.LateUpdate");

            if (!carPartsFailed && !objectsFailed)
            {
                try
                {
                    carParts.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    carPartsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Vehicle, "Sharing the Satsuma's assembly failed; each game builds its own until the main menu loads again. " + exception);
                    try
                    {
                        carParts.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("carParts.LateUpdate");

            AddChecks(localPlayer);

            if (!photoFailed)
            {
                try
                {
                    photo.LateUpdate(localPlayer);
                }
                catch (Exception exception)
                {
                    photoFailed = true;
                    ModRuntime.Log.Error(LogCategory.General, "The photo of the Satsuma when saving failed; the menu's cards keep their last photo. " + exception);
                }
            }
            FrameMeter.Mark("photo.LateUpdate");

            if (!deathsFailed)
            {
                try
                {
                    deaths.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    deathsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Player, "Showing the others' deaths and coming back from one failed; until the main menu loads again a death is the game's alone. " + exception);
                }
            }
            FrameMeter.Mark("deaths.LateUpdate");

            if (!hikersFailed)
            {
                try
                {
                    hikers.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    hikersFailed = true;
                    ModRuntime.Log.Error(LogCategory.Player, "Sharing the hitchhikers' rides failed; until the main menu loads again each game has its own. " + exception);
                    try
                    {
                        hikers.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("hikers.LateUpdate");

            if (!hydraulicsFailed)
            {
                try
                {
                    hydraulics.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    hydraulicsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Vehicle, "Sharing the hydraulic levers failed; until the main menu loads again each game moves its own. " + exception);
                    try
                    {
                        hydraulics.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("hydraulics.LateUpdate");

            if (!ropesFailed)
            {
                try
                {
                    ropes.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    ropesFailed = true;
                    ModRuntime.Log.Error(LogCategory.Vehicle, "Sharing the towing ropes failed; until the main menu loads again each game has its own. " + exception);
                    try
                    {
                        ropes.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("ropes.LateUpdate");

            if (!heistFailed)
            {
                try
                {
                    heist.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    heistFailed = true;
                    ModRuntime.Log.Error(LogCategory.Vehicle, "Sharing the video poker torn out of the pub failed; until the main menu loads again each game has its own. " + exception);
                    try
                    {
                        heist.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("heist.LateUpdate");

            if (!dentsFailed)
            {
                try
                {
                    dents.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    dentsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Vehicle, "Sharing the dents failed; until the main menu loads again each game dents its own vehicles. " + exception);
                    try
                    {
                        dents.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("dents.LateUpdate");

            if (!guestsFailed)
            {
                try
                {
                    guests.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    guestsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Player, "Keeping the guests' needs and places with the host's save failed; a guest starts as the save's player until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("guests.LateUpdate");

            if (!speechFailed)
            {
                try
                {
                    speech.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    speechFailed = true;
                    ModRuntime.Log.Error(LogCategory.Player, "Sharing what the players say failed; nobody hears the others' swearing until the main menu loads again. " + exception);
                    try
                    {
                        speech.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("speech.LateUpdate");

            if (!torchesFailed)
            {
                try
                {
                    torches.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    torchesFailed = true;
                    ModRuntime.Log.Error(LogCategory.Player, "Showing the players' flashlights failed; they are not shown until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("torches.LateUpdate");

            if (!televisionFailed)
            {
                try
                {
                    television.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    televisionFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the television's film and teletext failed; each game has its own until the main menu loads again. " + exception);
                    try
                    {
                        television.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("television.LateUpdate");

            if (!mailboxesFailed)
            {
                try
                {
                    mailboxes.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    mailboxesFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the flyer job's mailboxes failed; each game has its own until the main menu loads again. " + exception);
                    try
                    {
                        mailboxes.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("mailboxes.LateUpdate");

            if (!berriesFailed)
            {
                try
                {
                    berries.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    berriesFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the strawberry field's bushes failed; each game has its own until the main menu loads again. " + exception);
                    try
                    {
                        berries.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("berries.LateUpdate");

            if (!electricityFailed)
            {
                try
                {
                    electricity.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    electricityFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the house's electricity failed; each game has its own until the main menu loads again. " + exception);
                    try
                    {
                        electricity.Release();
                    }
                    catch (Exception)
                    {
                        // Whatever broke may break the clean-up too.
                    }
                }
            }
            FrameMeter.Mark("electricity.LateUpdate");

            if (!mountsFailed && !objectsFailed)
            {
                try
                {
                    mountsSync.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    mountsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing what is mounted onto things (the bucket's lid, the diskettes, the battery charger) failed; each game has its own until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("mountsSync.LateUpdate");

            if (!fireworksFailed && !objectsFailed)
            {
                try
                {
                    fireworks.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    fireworksFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the lighting of the rockets failed; a rocket flies only in the game where it is lit until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("fireworks.LateUpdate");

            if (!cabinSmokeFailed)
            {
                try
                {
                    cabinSmoke.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    cabinSmokeFailed = true;
                    try
                    {
                        cabinSmoke.Release();
                    }
                    catch (Exception)
                    {
                        // Already failing: what it drew goes with the world.
                    }

                    ModRuntime.Log.Error(LogCategory.Vehicle, "The smoke in the cabins failed; there is none until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("cabinSmoke.LateUpdate");

            if (!toolsFailed)
            {
                try
                {
                    tools.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    toolsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the hoist's arm and the jack's lift failed; each game has its own until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("tools.LateUpdate");

            if (!storeFailed)
            {
                try
                {
                    store.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    storeFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the shop's shelves and till failed; they are each game's own until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("store.LateUpdate");

            if (!moneyFailed)
            {
                try
                {
                    money.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    moneyFailed = true;
                    ModRuntime.Log.Error(LogCategory.Fsm, "Sharing the money failed; each game has its own until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("money.LateUpdate");

            if (!needsFailed)
            {
                try
                {
                    needs.LateUpdate(ModRuntime.Network.Now, localPlayer);
                }
                catch (Exception exception)
                {
                    needsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Player, "Watching the needs failed; they are not looked at until the main menu loads again. " + exception);
                }
            }
            FrameMeter.Mark("needs.LateUpdate");
        }

        private void OnGUI()
        {
            FrameProbe.Enter();
            OnGuiAll();
            FrameProbe.Leave(FrameProbe.Phase.Gui);
        }

        private void OnGuiAll()
        {
            // The mod's windows draw with the UI kit (its skin, sizes and the game's fonts); what is drawn over the world as
            // before (names, the screen of a death, the objects' labels) keeps the skin it had.
            GUISkin plain = GUI.skin;
            DrawScreens(plain);
            Ui.Ui.Begin();
            if (!reportFailed)
            {
                try
                {
                    report.OnGUI(HostWorld.InMenu || Cursor.visible);
                }
                catch (Exception exception)
                {
                    ReportFailed(exception);
                }
            }

            // Last, over everything else of the mod's.
            if (!chatFailed)
            {
                try
                {
                    chat.OnGUI();
                }
                catch (Exception exception)
                {
                    ChatFailed(exception);
                }
            }
        }

        private void DrawScreens(GUISkin plain)
        {
            if (!HostWorld.Failed)
            {
                try
                {
                    Ui.Ui.Begin();
                    HostWorld.OnGUI();
                }
                catch (Exception exception)
                {
                    HostWorld.Disable(exception);
                }
                finally
                {
                    GUI.skin = plain;
                }
            }

            if (!deathsFailed && deaths != null)
            {
                try
                {
                    deaths.OnGUI();
                }
                catch (Exception exception)
                {
                    deathsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Player, "Drawing the screen of a death failed; until the main menu loads again a death is the game's alone. " + exception);
                }
            }

            if (playersFailed)
            {
                return;
            }

            try
            {
                players.OnGUI();
            }
            catch (Exception exception)
            {
                DisablePlayers(exception);
            }

            // The main menu's things, with the kit. The lobby's names first: the character window, drawn after, covers them.
            Ui.Ui.Begin();
            if (!lobbyFailed)
            {
                try
                {
                    lobby.OnGUI();
                }
                catch (Exception exception)
                {
                    lobbyFailed = true;
                    ModRuntime.Log.Error(LogCategory.Player, "Naming the players in the main menu failed; it is off until the main menu loads again. " + exception);
                }
            }

            if (!pickerFailed)
            {
                try
                {
                    picker.OnGUI();
                }
                catch (Exception exception)
                {
                    PickerFailed(exception);
                }
            }

            if (!worldsFailed)
            {
                try
                {
                    worldWindow.OnGUI(MenuColumn.InterfaceShown, !pickerFailed && picker.IsOpen);
                }
                catch (Exception exception)
                {
                    WorldsFailed(exception);
                }
            }

            if (!updaterFailed)
            {
                try
                {
                    Core.Net.NetSession session = ModRuntime.Network.Manager.Session;
                    // Not over a window of the mod's, or the game's licence.
                    bool covered = (!worldsFailed && (worldWindow.IsOpen || worldWindow.Creating)) || (!pickerFailed && picker.IsOpen) || (!reportFailed && report.IsOpen) || !MenuColumn.InterfaceShown;
                    ModUpdater.OnGUI(HostWorld.InMenu && !covered, session != null && session.State != Core.Net.SessionState.Idle);
                }
                catch (Exception exception)
                {
                    updaterFailed = true;
                    ModRuntime.Log.Error(LogCategory.General, "Drawing the main menu's offer to update failed. " + exception);
                }
            }

            GUI.skin = plain;
            if (!objectsFailed)
            {
                try
                {
                    objects.OnGUI();
                }
                catch (Exception exception)
                {
                    objectsFailed = true;
                    ModRuntime.Log.Error(LogCategory.Authority, "Labelling the objects failed. " + exception);
                }
            }
        }

        private void ReportFailed(Exception exception)
        {
            reportFailed = true;
            ModRuntime.Log.Error(LogCategory.General, "The bug report's window failed; it is off until the main menu loads again. " + exception);
            try
            {
                report.Dispose();
            }
            catch (Exception)
            {
                // Whatever broke may break the clean-up too.
            }
        }

        private void ChatFailed(Exception exception)
        {
            chatFailed = true;
            ChatInput.Holding = false;
            ModRuntime.Log.Error(LogCategory.Player, "The chat failed; it is off until the main menu loads again. " + exception);
            try
            {
                chat.Close();
            }
            catch (Exception)
            {
                // Whatever broke may break the clean-up too.
            }
        }

        private void PickerFailed(Exception exception)
        {
            pickerFailed = true;
            ModRuntime.Log.Error(LogCategory.Player, "The character window failed; it is off until the main menu loads again. " + exception);
            try
            {
                picker.Close(false);
            }
            catch (Exception)
            {
                // Whatever broke may break the clean-up too.
            }
        }

        // Drawing the other players must never take the session down with it, nor fill the log every frame.
        private void DisableVehicles(Exception exception)
        {
            vehiclesFailed = true;
            ModRuntime.Log.Error(LogCategory.Vehicle, "Sharing the vehicles failed; they are the game's alone until the main menu loads again. " + exception);
            try
            {
                vehicles.ReleaseAll();
            }
            catch (Exception)
            {
                // Whatever broke may break the clean-up too.
            }
        }

        private void DisablePlayers(Exception exception)
        {
            playersFailed = true;
            ModRuntime.Log.Error(LogCategory.Player, "Showing the other players failed; they stay hidden until the main menu loads again. " + exception);
            try
            {
                players.Clear();
            }
            catch (Exception)
            {
                // Whatever broke may break the clean-up too. The objects go when MSCLoader clears the scene.
            }

            // The vehicles and the loose objects need the local player, which this found: they go back to the game, and
            // what this machine moved to the host, rather than stay as they are (seen in a review on 2026-10-15).
            if (!vehiclesFailed)
            {
                DisableVehicles(exception);
            }

            if (!objectsFailed)
            {
                objectsFailed = true;
                try
                {
                    objects.ReleaseAll();
                }
                catch (Exception)
                {
                    // Whatever broke may break the clean-up too.
                }
            }
        }

        // When the main menu loads after a game, MSCLoader destroys every GameObject on its next update,
        // including the game's SteamManager, which shuts Steam down. This message arrives before that, while
        // Steam can still deliver a goodbye and leave the lobby.
        private void OnLevelWasLoaded(int level)
        {
            Ui.Ui.LevelLoaded();
            players.OnLevelLoaded(Application.loadedLevelName);
            HostWorld.OnLevelLoaded(Application.loadedLevelName);
            if (Application.loadedLevelName != MainMenuLevel)
            {
                leftMainMenu = true;
            }
            else if (leftMainMenu)
            {
                // Only a return counts: a driver created while the menu itself is loading must not react to it.
                ReleaseOptimizer();
                ModRuntime.Network.Shutdown("returning to the main menu");
            }
        }

        // The world is gone, or about to be: nothing stays switched off, and no measurement goes on.
        private void ReleaseOptimizer()
        {
            try
            {
                if (optimizer != null)
                {
                    optimizer.Release();
                }
            }
            catch (Exception exception)
            {
                ModRuntime.Log.Warning(LogCategory.General, "Letting go of the optimizer failed: " + exception.Message);
            }
        }

        private void OnApplicationQuit()
        {
            ModRuntime.Network.Shutdown("the game is closing");
        }

        private void OnDestroy()
        {
            ReleaseOptimizer();
            if (report != null)
            {
                report.Dispose();
            }

            // Normally a repeat of one of the two above, and then it does nothing.
            ModRuntime.Network.Shutdown("the mod's game object was destroyed");
        }
    }
}
