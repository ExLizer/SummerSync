using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HutongGames.PlayMaker;
using SummerSync.Core.Logging;
using SummerSync.Core.Objects;
using UnityEngine;

namespace SummerSync.Unity.Objects
{
    /// <summary>
    /// What happens to a shared object besides moving. The game keeps it in the variables of the thing's state
    /// machine "Use" and in its name (dump of 2026-10-12, docs/GAME_NOTES.md): a juice can drunk empty has
    /// "ContainsJuice" false and is renamed "empty plastic can(itemx)" a few seconds later; a beer case counts the
    /// bottles taken out in "DestroyedBottles" and destroys one of its children for each. A can of fuel or of any
    /// other fluid keeps how much it holds in the numbers called "Fluid…" of the machine "Data" of its child
    /// "FluidTrigger" (or "TwoStrokeTrigger" and the like), and is renamed after it ("gasoline 40%(itemx)"). Whichever game changes them (a can can be
    /// drunk off a table, without being picked up) tells the whole, numbers and truth values and name; the others
    /// write them into their copy, and take out as many bottles as were taken.
    /// </summary>
    internal sealed partial class ObjectPresenter
    {
        // About four times a second each, at sixty frames a second; and not told more than once a second.
        private const int ItemLookEvery = 15;
        private const double ItemTellInterval = 1.0;

        // News of a thing not paired here yet is kept this long: a world that joins pairs some things only once it has made
        // what the host's game made since the save.
        private const double ItemNewsKeep = 45.0;

        private const string BottlesVariable = "DestroyedBottles";
        private const string ContentsMachine = "Data";

        // The child that holds a can's fluid. The other cans keep it the same way under their own name (dump of 2026-10-15),
        // and copy it into the "Fluid" of their "Use" as they pour: with only that copy told, each game wrote its own back
        // over the other's once a second, and a two-stroke can poured into a moped was full again in the other game.
        private static readonly string[] ContentsChildren =
        {
            "FluidTrigger", "TwoStrokeTrigger", "MotorOilTrigger", "CoolantTrigger", "BrakeFluidTrigger",
        };
        private const string ContentsPrefix = "FluidTrigger:";
        private const string FluidPrefix = "Fluid";

        // A bottle's "Use" (in the game on 2026-11-29: brake fluid, motor oil, coolant, two-stroke): "Load 3" goes to "State 4"
        // with "Fluid" under 0.02, and "State 4" empties it.
        private const string EmptyCheckState = "Load 3";
        private const string EmptiedState = "State 4";
        private const float EmptyBelow = 0.02f;
        private const string EmptyEvent = "SUMMERSYNC EMPTIED";

        // Numbers the game changes by itself, on every machine, all the time: not news. Told as news, each game tells its
        // own every second and writes the other's over it, and with them what a player changed: the kilju bucket brews in
        // every game (its "Use" counts "Time", adds "Vinegar" with the lid off and works out the rest from them each loop;
        // dump of 2026-10-15), and a lit lantern counts "Burning" up to a "Burntime" each game rolls, with "Pos" its height
        // (lit or not is news: ObjectPresenter.Lantern).
        // The bucket's lid went back off in a game that had it on (log of 2026-11-08: "LidOn" from the other game's last
        // brewing news). Of the coffee cup, "Pos" is its coffee over 3.75, worked out as it is filled, and "CoffeeInPan" a
        // copy of the pan's water, taken each frame of a pour.
        //
        // A car battery, the same (decoded level of 2026-10-18, "battery0 :: Use"): once a second its "Use" takes
        // "DischargeRate" off "Charge", and under 109 also wears it out ("ChargeMax" down, "DischargeRate" up), with nothing to
        // stop "Charge" below nothing; the charger adds to "Charge" every frame. All of it runs in every game, near the
        // battery or not (measured on 2026-11-09 with a player at the shop), and no player changes those numbers by hand.
        // Told, a worn battery had both games telling each other its three numbers every few seconds (294 times in a session
        // of 72 minutes).
        //
        // Of the strawberry box, "Berry" is the berry this game's player has picked and not yet dropped in it (the bush's
        // trigger sets it and waits for the box to clear it): each player's own.
        private static readonly string[] Unshared =
        {
            "Condition", "Distance", "FridgeDistance", "SpoilingRate", "SpoilingRateFridge", "DestroyProgress",
            "Time", "Vinegar", "Alcohol", "Sweetness", "SugarWaterRatio", "Math0", "Math1", "Math2",
            "Burning", "Burntime", "Pos", "CoffeeInPan",
            "Charge", "ChargeMax", "DischargeRate",
            "Berry",
        };

        // Of those, what a world that joins takes from the host once, as it is there (food's spoiling, how far the bucket
        // has brewed, how a battery is: its "DischargeRate" is saved and never loaded, so a game that has just loaded has the
        // prefab's).
        private static readonly string[] Joining = { "Condition", "Time", "Vinegar", "Alcohol", "Charge", "ChargeMax", "DischargeRate" };

        private readonly List<ItemNews> itemNews = new List<ItemNews>();
        private readonly List<ItemValue> itemValues = new List<ItemValue>();
        private readonly StringBuilder itemText = new StringBuilder();
        private ItemReplication items;

        private void AttachItems(ItemReplication next)
        {
            if (next == items)
            {
                return;
            }

            if (items != null)
            {
                items.StateWanted -= OnItemStateWanted;
            }

            items = next;
            itemNews.Clear();
            if (items != null)
            {
                items.StateWanted += OnItemStateWanted;
            }
        }

        private void OnItemStateWanted(ushort id, string name, IList<ItemValue> values)
        {
            itemNews.Add(new ItemNews { Id = id, Name = name, Values = new List<ItemValue>(values), Since = frameNow });
        }

        // What the others' games did to things, done to the copies here.
        private void ApplyItemNews()
        {
            for (int n = itemNews.Count - 1; n >= 0; n--)
            {
                ItemNews news = itemNews[n];
                Tracked item = FindTracked(news.Id);
                if (item == null)
                {
                    if (frameNow - news.Since > ItemNewsKeep)
                    {
                        itemNews.RemoveAt(n);
                    }

                    continue;
                }

                itemNews.RemoveAt(n);

                // Unity's null check is also true for a destroyed object.
                if (item.Transform == null || item.Body == null)
                {
                    continue;
                }

                ApplyItem(item, news);
            }
        }

        private Tracked FindTracked(ushort id)
        {
            for (int i = 0; i < tracked.Count; i++)
            {
                if (tracked[i].Shared.HasId && tracked[i].Shared.Id == id)
                {
                    return tracked[i];
                }
            }

            return null;
        }

        private void ApplyItem(Tracked item, ItemNews news)
        {
            GameObject thing = item.Transform.gameObject;
            PlayMakerFSM use = UseOf(item);
            string before = ReadItem(item, null);
            FsmInt bottles = use == null ? null : use.FsmVariables.FindFsmInt(BottlesVariable);
            int bottlesBefore = bottles == null ? 0 : bottles.Value;
            string nameBefore = thing.name;
            PlayMakerFSM contents = ContentsOf(item);
            if (contents != null)
            {
                for (int i = 0; i < news.Values.Count; i++)
                {
                    ItemValue value = news.Values[i];
                    if (value.Kind == ItemWire.KindFloat && value.Name.StartsWith(ContentsPrefix, System.StringComparison.Ordinal))
                    {
                        FsmFloat variable = contents.FsmVariables.FindFsmFloat(value.Name.Substring(ContentsPrefix.Length));
                        if (variable != null)
                        {
                            variable.Value = value.Number;
                        }
                    }
                }
            }

            ApplyPan(item, news.Values);
            if (use != null)
            {
                FsmVariables variables = use.FsmVariables;
                for (int i = 0; i < news.Values.Count; i++)
                {
                    ItemValue value = news.Values[i];
                    if (value.Name.StartsWith(ContentsPrefix, System.StringComparison.Ordinal) || value.Name.StartsWith(PanPrefix, System.StringComparison.Ordinal)
                        || value.Name.StartsWith(LanternPrefix, System.StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (value.Kind == ItemWire.KindBool)
                    {
                        FsmBool variable = variables.FindFsmBool(value.Name);
                        if (variable != null)
                        {
                            variable.Value = value.Whole != 0;
                        }
                    }
                    else if (value.Kind == ItemWire.KindInt)
                    {
                        FsmInt variable = variables.FindFsmInt(value.Name);
                        if (variable != null)
                        {
                            variable.Value = value.Whole;
                        }
                    }
                    else
                    {
                        FsmFloat variable = variables.FindFsmFloat(value.Name);
                        if (variable != null)
                        {
                            variable.Value = value.Number;
                        }
                    }
                }
            }

            ApplyLantern(item, use, news.Values);
            ShowCup(item, use);
            ShowBerries(item, use);
            bool emptied = contents != null && EmptyLikeTheOther(item, use, news.Values);
            if (!string.IsNullOrEmpty(news.Name) && thing.name != news.Name)
            {
                thing.name = news.Name;
            }

            // A beer case: the bottles taken out in the other game come out of this one too.
            int taken = bottles == null ? 0 : bottles.Value - bottlesBefore;
            Transform holder = thing.transform;
            for (int i = 0; i < taken && holder.childCount - i > 0; i++)
            {
                Object.Destroy(holder.GetChild(holder.childCount - 1 - i).gameObject);
            }

            item.Signature = ReadItem(item, null);
            item.Print = ItemPrint(item, true);
            if (item.Signature == before)
            {
                // What this game had already: its own news coming back, or the same done here too.
                return;
            }

            log.Info(
                LogCategory.Authority,
                "'" + nameBefore + "' changed in another game" + (nameBefore != thing.name ? ", now '" + thing.name + "'" : string.Empty)
                + (taken > 0 ? ", " + taken + " bottle(s) taken out" : string.Empty) + (emptied ? ", emptied here the game's way" : string.Empty)
                + ": " + Describe(news.Values) + ".");
        }

        // A bottle (brake fluid, motor oil, coolant, two-stroke) emptied in the other game: there its "Use" saw it empty and went to
        // "State 4", which renames it "empty(itemx)" and destroys the child that held the fluid, so its news says no fluid at all.
        // Its copy here kept that child, and what it held, for good: the checksums told it again every 20 s, and there was nothing
        // here to write it to (a session of 2026-11-29). Here the same state of the game does the same, through the check that
        // leads to it ("Load 3": under 0.02, "State 4"), once the other game's "Fluid" is written.
        private bool EmptyLikeTheOther(Tracked item, PlayMakerFSM use, IList<ItemValue> values)
        {
            if (use == null || !World.DoorSync.HasState(use, EmptyCheckState) || !World.DoorSync.HasState(use, EmptiedState))
            {
                return false;
            }

            bool fluidSaid = false;
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i].Name.StartsWith(ContentsPrefix, System.StringComparison.Ordinal))
                {
                    return false;
                }

                if (values[i].Name == FluidPrefix && values[i].Kind == ItemWire.KindFloat)
                {
                    if (values[i].Number >= EmptyBelow)
                    {
                        return false;
                    }

                    fluidSaid = true;
                }
            }

            if (!fluidSaid)
            {
                return false;
            }

            if (!World.DoorSync.HasGlobalTransition(use, EmptyEvent))
            {
                MSCLoader.PlayMakerExtensions.AddGlobalTransition(use, EmptyEvent, EmptyCheckState);
            }

            use.SendEvent(EmptyEvent);
            if (use.ActiveStateName != EmptiedState)
            {
                return false;
            }

            // Destroyed at the end of the frame: from now on this copy holds no fluid, as the other.
            item.Contents = null;
            item.ContentsSearched = true;
            return true;
        }

        // What this machine's game did to the things it simulates, told.
        private void WatchItems()
        {
            if (items == null)
            {
                return;
            }

            for (int i = 0; i < tracked.Count; i++)
            {
                Tracked item = tracked[i];
                if ((frame + item.Stagger) % ItemLookEvery != 0 || !item.Shared.HasId || item.Body == null || item.Transform == null)
                {
                    continue;
                }

                // Its print first, which makes nothing: the text and the values only when it changed. Its name (Unity makes a
                // new text each time it is read) once a second.
                item.Looks++;
                long print = ItemPrint(item, item.Signature == null || item.Looks % NameLookEvery == 0);
                if (print == 0 || (item.Signature != null && print == item.Print))
                {
                    continue;
                }

                string now = ReadItem(item, itemValues);
                if (now == null)
                {
                    continue;
                }

                if (item.Signature == null || now == item.Signature)
                {
                    // The first look: what it has now is where it starts from. Or a print that changed with no change to
                    // tell (a number that rounds the same).
                    item.Signature = now;
                    item.Print = print;
                    continue;
                }

                if (frameNow - item.LastTold < ItemTellInterval)
                {
                    // Told a moment ago: looked at again later (its print is kept as it was, so it is seen as changed).
                    continue;
                }

                if (items.TellState(item.Shared.Id, item.Transform.gameObject.name, itemValues))
                {
                    item.LastTold = frameNow;
                    log.Info(LogCategory.Authority, "'" + item.Transform.gameObject.name + "' changed in this game; the others are told: " + Describe(itemValues) + ".");
                }

                item.Signature = now;
                item.Print = print;
            }
        }

        // A number that changes when what ReadItem reads changes, worked out without making anything: ReadItem makes a text
        // and values, and ran for every shared thing four times a second (measured on 2026-11-14: the loose objects asked
        // the memory for 10 MB a minute, and the game's collector stops everything for about 160 ms each time it runs).
        // Zero for a thing with nothing to read. The name's own number is read again only when asked.
        private long ItemPrint(Tracked item, bool readName)
        {
            PlayMakerFSM use = UseOf(item);
            PlayMakerFSM contents = ContentsOf(item);
            PlayMakerFSM pan = PanOf(item);
            if (use == null && contents == null && pan == null)
            {
                return 0;
            }

            if (readName)
            {
                item.NamePrint = Mix(PrintStart, item.Transform.gameObject.name);
            }

            long print = item.NamePrint;
            if (contents != null)
            {
                FsmFloat[] fluids = contents.FsmVariables.FloatVariables;
                for (int i = 0; fluids != null && i < fluids.Length; i++)
                {
                    if (fluids[i].Name != null && fluids[i].Name.StartsWith(FluidPrefix, System.StringComparison.Ordinal))
                    {
                        print = Mix(print, Hundredths(fluids[i].Value));
                    }
                }
            }

            if (pan != null)
            {
                print = PanPrint(pan, print);
            }

            if (use == null)
            {
                return print == 0 ? 1 : print;
            }

            if (IsLantern(item))
            {
                print = Mix(print, Lit(use) ? 3 : 4);
            }

            FsmVariables variables = use.FsmVariables;
            FsmBool[] bools = variables.BoolVariables;
            for (int i = 0; bools != null && i < bools.Length; i++)
            {
                if (IsShared(bools[i].Name))
                {
                    print = Mix(print, bools[i].Value ? 1 : 2);
                }
            }

            FsmInt[] ints = variables.IntVariables;
            for (int i = 0; ints != null && i < ints.Length; i++)
            {
                if (IsShared(ints[i].Name))
                {
                    print = Mix(print, ints[i].Value);
                }
            }

            FsmFloat[] floats = variables.FloatVariables;
            for (int i = 0; floats != null && i < floats.Length; i++)
            {
                if (IsShared(floats[i].Name))
                {
                    print = Mix(print, Hundredths(floats[i].Value));
                }
            }

            return print == 0 ? 1 : print;
        }

        private const long PrintStart = unchecked((long)14695981039346656037UL);
        private const long PrintPrime = 1099511628211L;
        private const int NameLookEvery = 4;

        private static long Mix(long print, long value)
        {
            return unchecked((print ^ value) * PrintPrime);
        }

        private static long Mix(long print, string text)
        {
            for (int i = 0; text != null && i < text.Length; i++)
            {
                print = Mix(print, text[i]);
            }

            return print;
        }

        // A float as the text has it: to two decimals.
        private static long Hundredths(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? long.MinValue : (long)System.Math.Round(value * 100.0, System.MidpointRounding.AwayFromZero);
        }

        // The thing's name and the values of its "Use", of a can's fluid and of the coffee pan, as text to compare, and as
        // values if a list is given. Null if it has none of them. Whole: also what only a world that joins takes (Joining).
        private string ReadItem(Tracked item, List<ItemValue> values)
        {
            return ReadItem(item, values, false);
        }

        private string ReadItem(Tracked item, List<ItemValue> values, bool whole)
        {
            PlayMakerFSM use = UseOf(item);
            PlayMakerFSM contents = ContentsOf(item);
            PlayMakerFSM pan = PanOf(item);
            if (use == null && contents == null && pan == null)
            {
                return null;
            }

            if (values != null)
            {
                values.Clear();
            }

            itemText.Length = 0;
            itemText.Append(item.Transform.gameObject.name);
            if (contents != null)
            {
                FsmFloat[] fluids = contents.FsmVariables.FloatVariables;
                for (int i = 0; fluids != null && i < fluids.Length; i++)
                {
                    if (fluids[i].Name != null && fluids[i].Name.StartsWith(FluidPrefix, System.StringComparison.Ordinal))
                    {
                        itemText.Append('|').Append(ContentsPrefix).Append(fluids[i].Name).Append('=').Append(fluids[i].Value.ToString("0.00", CultureInfo.InvariantCulture));
                        if (values != null)
                        {
                            values.Add(ItemValue.Float(ContentsPrefix + fluids[i].Name, fluids[i].Value));
                        }
                    }
                }
            }

            if (pan != null)
            {
                ReadPan(pan, values, whole);
            }

            if (use == null)
            {
                return itemText.ToString();
            }

            if (IsLantern(item))
            {
                ReadLantern(use, values);
            }

            FsmVariables variables = use.FsmVariables;
            FsmBool[] bools = variables.BoolVariables;
            for (int i = 0; bools != null && i < bools.Length; i++)
            {
                if (IsShared(bools[i].Name))
                {
                    itemText.Append('|').Append(bools[i].Name).Append(bools[i].Value ? "=1" : "=0");
                    if (values != null)
                    {
                        values.Add(ItemValue.Bool(bools[i].Name, bools[i].Value));
                    }
                }
            }

            FsmInt[] ints = variables.IntVariables;
            for (int i = 0; ints != null && i < ints.Length; i++)
            {
                if (IsShared(ints[i].Name))
                {
                    itemText.Append('|').Append(ints[i].Name).Append('=').Append(ints[i].Value.ToString(CultureInfo.InvariantCulture));
                    if (values != null)
                    {
                        values.Add(ItemValue.Int(ints[i].Name, ints[i].Value));
                    }
                }
            }

            FsmFloat[] floats = variables.FloatVariables;
            for (int i = 0; floats != null && i < floats.Length; i++)
            {
                if (IsShared(floats[i].Name) || (whole && System.Array.IndexOf(Joining, floats[i].Name) >= 0))
                {
                    itemText.Append('|').Append(floats[i].Name).Append('=').Append(floats[i].Value.ToString("0.00", CultureInfo.InvariantCulture));
                    if (values != null)
                    {
                        values.Add(ItemValue.Float(floats[i].Name, floats[i].Value));
                    }
                }
            }

            return itemText.ToString();
        }

        private static bool IsShared(string name)
        {
            return !string.IsNullOrEmpty(name) && System.Array.IndexOf(Unshared, name) < 0;
        }

        private const string FuseHolderName = "fuse holder(Clone)";
        private const string RemoteName = "tv remote control(itemx)";

        private PlayMakerFSM UseOf(Tracked item)
        {
            if (!item.UseSearched)
            {
                item.UseSearched = true;

                // A fuse holder's fuse and screw are the house's electricity's (ElectricitySync), shown the game's way. The
                // television's remote keeps only whether the teletext is on, which is the television's (TelevisionSync): its
                // machine starts over with it off each time the television goes on, in every game.
                if (item.Transform.name == FuseHolderName || item.Transform.name == RemoteName)
                {
                    return null;
                }

                PlayMakerFSM[] machines = item.Transform.GetComponents<PlayMakerFSM>();
                for (int i = 0; i < machines.Length; i++)
                {
                    if (machines[i].FsmName == UseMachine)
                    {
                        item.Use = machines[i];
                        break;
                    }
                }
            }

            // Unity's null check is also true for a destroyed component: thrown away, its "Use" may go.
            return item.Use == null ? null : item.Use;
        }

        private PlayMakerFSM ContentsOf(Tracked item)
        {
            if (!item.ContentsSearched)
            {
                item.ContentsSearched = true;
                for (int c = 0; c < ContentsChildren.Length && item.Contents == null; c++)
                {
                    Transform child = item.Transform.Find(ContentsChildren[c]);
                    PlayMakerFSM[] machines = child == null ? new PlayMakerFSM[0] : child.GetComponents<PlayMakerFSM>();
                    for (int i = 0; i < machines.Length; i++)
                    {
                        if (machines[i].FsmName == ContentsMachine)
                        {
                            item.Contents = machines[i];
                            break;
                        }
                    }
                }
            }

            // Unity's null check is also true for a destroyed component.
            return item.Contents == null ? null : item.Contents;
        }

        private static string Describe(IList<ItemValue> values)
        {
            var text = new StringBuilder();
            for (int i = 0; i < values.Count && i < 8; i++)
            {
                ItemValue value = values[i];
                text.Append(i == 0 ? string.Empty : ", ").Append(value.Name).Append('=')
                    .Append(value.Kind == ItemWire.KindFloat ? value.Number.ToString("0.##", CultureInfo.InvariantCulture) : value.Whole.ToString(CultureInfo.InvariantCulture));
            }

            if (values.Count > 8)
            {
                text.Append(", …");
            }

            return text.ToString();
        }

        private sealed class ItemNews
        {
            public ushort Id;
            public string Name;
            public List<ItemValue> Values;
            public double Since;
        }
    }
}
