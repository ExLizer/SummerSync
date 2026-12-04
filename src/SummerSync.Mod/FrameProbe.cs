using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Harmony;
using SummerSync.Core.Json;
using SummerSync.Core.Logging;
using UnityEngine;

namespace SummerSync.Unity
{
    /// <summary>
    /// Measures where a frame's time goes, for some seconds, on request (the developers' "ss optimize measure" and
    /// "ss optimize ablate"): the frames themselves (per second, and the mean, median and 95th percentile of their
    /// length), and what can be told apart in Unity 5.0 without its profiler:
    ///
    /// - this mod's own work, by callback (Update, FixedUpdate, after the physics, LateUpdate, OnGUI, the overlay) and by
    ///   part (the names <see cref="FrameMeter.Mark"/> is given);
    /// - PlayMaker's state machines and the game's car scripts, timed around their own callbacks with a Harmony prefix and
    ///   postfix that are there only while a window asks for them, and how many times each ran;
    /// - physics steps in a frame, and the time from the end of this mod's FixedUpdate to the moment after the physics
    ///   (the engine's simulation, with whichever scripts Unity happens to run after this mod's in the step);
    /// - what the whole game asked of the memory, and how often the collector ran;
    /// - at the end of each window: active state machines, rigid bodies (awake, kinematic), renderers (visible) and active
    ///   objects.
    ///
    /// What stays in one lump: rendering (culling, batching, the graphics card), the engine's animation and audio, and
    /// every script that is not PlayMaker's, a car's or this mod's.
    ///
    /// A measurement is a list of windows. Each may do something first (switch a group of objects off, switch it back
    /// on), waits for the game to settle, and then counts frames. The frame rate is left free meanwhile (no vertical
    /// sync, no target), and put back after. Short spans are timed with the stopwatch's raw ticks: a span that comes out
    /// negative or absurd (the stopwatch of the game's Mono can jump) ends the measurement instead of being counted.
    /// </summary>
    internal static class FrameProbe
    {
        /// <summary>This mod's callbacks, each timed while a window counts.</summary>
        internal enum Phase
        {
            Update,
            FixedUpdate,
            AfterPhysics,
            LateUpdate,
            Gui,
            Overlay,
            Count,
        }

        /// <summary>One stretch of counted frames, and what to do before it.</summary>
        internal sealed class Window
        {
            public Window(string name, double seconds, bool hooks, double settle, Func<string> before)
            {
                Name = name;
                Seconds = seconds;
                Hooks = hooks;
                Settle = settle;
                Before = before;
            }

            public readonly string Name;
            public readonly double Seconds;

            /// <summary>Whether PlayMaker's and the cars' callbacks are timed in it (that costs time itself).</summary>
            public readonly bool Hooks;

            /// <summary>Seconds between what is done first and the first counted frame.</summary>
            public readonly double Settle;

            /// <summary>Done before settling; what it answers is written with the window. May be null.</summary>
            public readonly Func<string> Before;

            public readonly List<float> Frames = new List<float>(4096);
            public readonly long[] PhaseTicks = new long[(int)Phase.Count];
            public readonly Dictionary<string, long> Marks = new Dictionary<string, long>();
            public readonly long[] HookTicks = new long[MaxHooks];
            public readonly int[] HookCalls = new int[MaxHooks];
            public string Note;
            public long Ticks;
            public int Steps;
            public long StepGapTicks;
            public long Garbage;
            public int Collections;
            public int Machines;
            public int Bodies;
            public int BodiesAwake;
            public int BodiesKinematic;
            public int Renderers;
            public int RenderersVisible;
            public int Objects;
        }

        private const int MaxHooks = 16;
        private const string HarmonyId = "summersync.probe";

        // The callbacks timed while a window asks for it: PlayMaker's, then the game's car scripts. A type or a method
        // this build of the game does not have is left out and said. PlayMaker 1.6 has no OnGUI on each state machine:
        // what machines draw goes through PlayMakerGUI and PlayMakerOnGUI.
        private static readonly string[][] HookTargets =
        {
            new[] { "PlayMaker", "PlayMakerFSM", "Update" },
            new[] { "PlayMaker", "PlayMakerFSM", "LateUpdate" },
            new[] { "PlayMaker", "PlayMakerFixedUpdate", "FixedUpdate" },
            new[] { "PlayMaker", "PlayMakerOnGUI", "OnGUI" },
            new[] { "PlayMaker", "PlayMakerGUI", "OnGUI" },
            new[] { "Assembly-CSharp", "Wheel", "FixedUpdate" },
            new[] { "Assembly-CSharp", "Wheel", "Update" },
            new[] { "Assembly-CSharp", "CarDynamics", "FixedUpdate" },
            new[] { "Assembly-CSharp", "Drivetrain", "FixedUpdate" },
            new[] { "Assembly-CSharp", "CarController", "Update" },
            new[] { "Assembly-CSharp", "CarController", "FixedUpdate" },
            new[] { "Assembly-CSharp", "AxisCarController", "Update" },
            new[] { "Assembly-CSharp", "AxisCarController", "FixedUpdate" },
            new[] { "Assembly-CSharp", "SoundController", "Update" },
        };

        private static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;

        private static readonly MethodBase[] hooked = new MethodBase[MaxHooks];
        private static HarmonyInstance harmony;
        private static string hooksMissing;
        private static bool hooksOn;

        private static Logger log;
        private static List<Window> plan;
        private static Window window;
        private static int index;
        private static string label;
        private static string kind;
        private static string about;
        private static bool counting;
        private static float settledAt;
        private static long frameAt;
        private static long windowAt;
        private static long phaseAt;
        private static long markAt;
        private static long fixedEndAt;
        private static long memoryAt;
        private static int collectionsAt;
        private static int vSyncBefore;
        private static int targetBefore;
        private static string failure;

        /// <summary>Whether a measurement is going on (settling or counting).</summary>
        public static bool Active
        {
            get { return plan != null; }
        }

        /// <summary>
        /// Starts a measurement: its windows one after the other. <paramref name="what"/> says what is measured ("measure",
        /// "ablate"), <paramref name="context"/> anything to write with it (a group's name, where the players are).
        /// </summary>
        public static string Start(Logger logger, string what, string name, string context, List<Window> windows)
        {
            if (plan != null)
            {
                return "A measurement is going on ('" + label + "'): wait for it to end.";
            }

            if (windows == null || windows.Count == 0)
            {
                return "Nothing to measure.";
            }

            log = logger;
            kind = what;
            label = name ?? string.Empty;
            about = context ?? string.Empty;
            plan = windows;
            index = -1;
            window = null;
            counting = false;
            failure = null;
            vSyncBefore = QualitySettings.vSyncCount;
            targetBefore = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            double seconds = 0.0;
            for (int i = 0; i < windows.Count; i++)
            {
                seconds += windows[i].Seconds + windows[i].Settle;
            }

            Next();
            return "Measuring '" + label + "' for about " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s in " + windows.Count
                + " window(s), with the frame rate left free; the result goes to the log ('Optimize:').";
        }

        /// <summary>Ends a measurement early (the main menu loads, the driver goes): the frame rate is put back, nothing is written.</summary>
        public static void Abort(string why)
        {
            if (plan == null)
            {
                return;
            }

            Unhook();
            QualitySettings.vSyncCount = vSyncBefore;
            Application.targetFrameRate = targetBefore;
            if (log != null)
            {
                log.Warning(LogCategory.General, "Optimize: the measurement '" + label + "' was dropped: " + why + ".");
            }

            plan = null;
            window = null;
            counting = false;
        }

        /// <summary>At the very start of the mod's Update: one frame ended and another begins.</summary>
        public static void FrameStart()
        {
            if (plan == null)
            {
                return;
            }

            long now = Stopwatch.GetTimestamp();
            if (!counting)
            {
                if (Time.realtimeSinceStartup >= settledAt)
                {
                    Begin(now);
                }

                return;
            }

            long frame = now - frameAt;
            frameAt = now;
            if (frame < 0 || frame > 60L * Stopwatch.Frequency)
            {
                failure = "the stopwatch jumped (" + frame + " ticks in a frame)";
                Finish();
                return;
            }

            window.Frames.Add((float)(frame * TicksToMs));
            long memory = GC.GetTotalMemory(false);
            if (memory > memoryAt)
            {
                window.Garbage += memory - memoryAt;
            }

            memoryAt = memory;
            if ((now - windowAt) >= (long)(window.Seconds * Stopwatch.Frequency))
            {
                window.Ticks = now - windowAt;
                window.Collections = GC.CollectionCount(0) - collectionsAt;
                counting = false;
                Unhook();
                Count(window);
                Next();
            }
        }

        /// <summary>A callback of this mod starts.</summary>
        public static void Enter()
        {
            if (counting)
            {
                phaseAt = Stopwatch.GetTimestamp();
                markAt = phaseAt;
            }
        }

        /// <summary>A callback of this mod ends: its time goes to that phase.</summary>
        public static void Leave(Phase phase)
        {
            if (counting)
            {
                long now = Stopwatch.GetTimestamp();
                long took = now - phaseAt;
                if (took > 0)
                {
                    window.PhaseTicks[(int)phase] += took;
                }

                if (phase == Phase.FixedUpdate)
                {
                    window.Steps++;
                    fixedEndAt = now;
                }
            }
        }

        /// <summary>The physics has just moved everything in a step: the time since this mod's FixedUpdate ended is the step's.</summary>
        public static void AfterPhysics()
        {
            if (counting && fixedEndAt != 0)
            {
                long gap = Stopwatch.GetTimestamp() - fixedEndAt;
                if (gap > 0)
                {
                    window.StepGapTicks += gap;
                }

                fixedEndAt = 0;
            }
        }

        /// <summary>The time since the mark before (or the callback's start) goes to that name: a fixed text.</summary>
        public static void Mark(string name)
        {
            if (!counting)
            {
                return;
            }

            long now = Stopwatch.GetTimestamp();
            long took = now - markAt;
            markAt = now;
            if (took > 0)
            {
                long had;
                window.Marks.TryGetValue(name, out had);
                window.Marks[name] = had + took;
            }
        }

        // The next window: what it does first, and the wait for the game to settle. After the last, the result.
        private static void Next()
        {
            index++;
            if (index >= plan.Count)
            {
                Finish();
                return;
            }

            window = plan[index];
            if (window.Before != null)
            {
                try
                {
                    window.Note = window.Before();
                }
                catch (Exception exception)
                {
                    failure = "what window '" + window.Name + "' does first failed: " + exception.Message;
                    Finish();
                    return;
                }
            }

            settledAt = Time.realtimeSinceStartup + (float)window.Settle;
        }

        private static void Begin(long now)
        {
            if (window.Hooks)
            {
                Hook();
            }

            counting = true;
            fixedEndAt = 0;
            memoryAt = GC.GetTotalMemory(false);
            collectionsAt = GC.CollectionCount(0);
            frameAt = Stopwatch.GetTimestamp();
            windowAt = frameAt;
            phaseAt = frameAt;
            markAt = frameAt;
        }

        // What there is of each kind, once the window's frames are counted: looking takes a moment itself.
        private static void Count(Window into)
        {
            try
            {
                into.Machines = PlayMakerFSM.FsmList.Count;
                Rigidbody[] bodies = UnityEngine.Object.FindObjectsOfType<Rigidbody>();
                into.Bodies = bodies.Length;
                for (int i = 0; i < bodies.Length; i++)
                {
                    if (bodies[i].isKinematic)
                    {
                        into.BodiesKinematic++;
                    }
                    else if (!bodies[i].IsSleeping())
                    {
                        into.BodiesAwake++;
                    }
                }

                Renderer[] renderers = UnityEngine.Object.FindObjectsOfType<Renderer>();
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i].enabled)
                    {
                        into.Renderers++;
                        if (renderers[i].isVisible)
                        {
                            into.RenderersVisible++;
                        }
                    }
                }

                into.Objects = UnityEngine.Object.FindObjectsOfType<Transform>().Length;
            }
            catch (Exception exception)
            {
                into.Note = (into.Note == null ? string.Empty : into.Note + " ") + "(Counting the objects failed: " + exception.Message + ")";
            }
        }

        private static void Finish()
        {
            Unhook();
            QualitySettings.vSyncCount = vSyncBefore;
            Application.targetFrameRate = targetBefore;
            List<Window> done = plan;
            plan = null;
            window = null;
            counting = false;
            if (log == null)
            {
                return;
            }

            try
            {
                if (failure != null)
                {
                    log.Warning(LogCategory.General, "Optimize: the measurement '" + label + "' did not end: " + failure + ".");
                }

                for (int i = 0; i < done.Count; i++)
                {
                    if (done[i].Frames.Count > 0)
                    {
                        log.Info(LogCategory.General, Describe(done[i]));
                    }
                }

                log.Info(LogCategory.General, "Optimize: data " + Json(done));
            }
            catch (Exception exception)
            {
                log.Warning(LogCategory.General, "Optimize: writing the measurement '" + label + "' failed: " + exception.Message);
            }
        }

        // ---- The result in words and as data ----

        private static string Describe(Window w)
        {
            float[] sorted = w.Frames.ToArray();
            Array.Sort(sorted);
            int frames = sorted.Length;
            double seconds = w.Ticks / (double)Stopwatch.Frequency;
            var text = new StringBuilder(900);
            text.Append("Optimize: ").Append(kind).Append(" '").Append(label).Append("', window '").Append(w.Name).Append("'")
                .Append(w.Note == null ? string.Empty : " (" + w.Note + ")").Append(": ").Append(frames).Append(" frames in ").Append(F1(seconds)).Append(" s, ")
                .Append(F1(frames / Math.Max(0.001, seconds))).Append(" per second; a frame took ").Append(F2(Mean(sorted))).Append(" ms (median ")
                .Append(F2(At(sorted, 0.5))).Append(", 95th percentile ").Append(F2(At(sorted, 0.95))).Append(", longest ").Append(F1(sorted[frames - 1])).Append("). ");
            double mod = 0.0;
            for (int i = 0; i < (int)Phase.Count; i++)
            {
                mod += w.PhaseTicks[i];
            }

            text.Append("Per frame: this mod ").Append(F2(mod * TicksToMs / frames)).Append(" ms (");
            for (int i = 0; i < (int)Phase.Count; i++)
            {
                text.Append(i > 0 ? ", " : string.Empty).Append(((Phase)i).ToString()).Append(' ').Append(F2(w.PhaseTicks[i] * TicksToMs / frames));
            }

            text.Append(')');
            if (w.Hooks)
            {
                double machines = 0.0;
                double cars = 0.0;
                for (int i = 0; i < HookTargets.Length; i++)
                {
                    if (HookTargets[i][0] == "PlayMaker")
                    {
                        machines += w.HookTicks[i];
                    }
                    else
                    {
                        cars += w.HookTicks[i];
                    }
                }

                text.Append("; PlayMaker ").Append(F2(machines * TicksToMs / frames)).Append(" ms and the car scripts ").Append(F2(cars * TicksToMs / frames)).Append(" ms (");
                bool first = true;
                for (int i = 0; i < HookTargets.Length; i++)
                {
                    if (w.HookCalls[i] > 0)
                    {
                        text.Append(first ? string.Empty : ", ").Append(HookTargets[i][1]).Append('.').Append(HookTargets[i][2]).Append(' ')
                            .Append(F2(w.HookTicks[i] * TicksToMs / frames)).Append(" in ").Append(F1(w.HookCalls[i] / (double)frames)).Append(" calls");
                        first = false;
                    }
                }

                text.Append(')').Append(string.IsNullOrEmpty(hooksMissing) ? string.Empty : "; not found to time: " + hooksMissing);
            }
            else
            {
                text.Append("; PlayMaker and the car scripts not timed in this window");
            }

            text.Append("; ").Append(F2(w.Steps / (double)frames)).Append(" physics steps, ").Append(F2(w.StepGapTicks * TicksToMs / frames))
                .Append(" ms from this mod's FixedUpdate to after the physics; the game asked for ").Append(F1(w.Garbage / 1024.0 / Math.Max(0.001, seconds)))
                .Append(" kB of memory a second and the collector ran ").Append(w.Collections).Append(" time(s). At its end: ").Append(w.Machines)
                .Append(" state machines active, ").Append(w.Bodies).Append(" rigid bodies (").Append(w.BodiesAwake).Append(" awake, ").Append(w.BodiesKinematic)
                .Append(" kinematic), ").Append(w.Renderers).Append(" renderers on (").Append(w.RenderersVisible).Append(" visible), ").Append(w.Objects).Append(" active objects.");
            return text.ToString();
        }

        private static string Json(List<Window> windows)
        {
            var output = new StringWriter(CultureInfo.InvariantCulture);
            var json = new JsonWriter(output);
            json.BeginObject().Property("kind", kind).Property("label", label).Property("about", about).Property("scene", Application.loadedLevelName)
                .Property("screen", Screen.width + "x" + Screen.height).Property("quality", QualitySettings.names[QualitySettings.GetQualityLevel()])
                .Property("vsyncWas", vSyncBefore).Property("targetWas", targetBefore).Property("failure", failure ?? string.Empty);
            json.Name("windows").BeginArray();
            for (int n = 0; n < windows.Count; n++)
            {
                Window w = windows[n];
                float[] sorted = w.Frames.ToArray();
                Array.Sort(sorted);
                int frames = Math.Max(1, sorted.Length);
                double seconds = Math.Max(0.001, w.Ticks / (double)Stopwatch.Frequency);
                json.BeginObject().Property("name", w.Name).Property("note", w.Note ?? string.Empty).Property("hooks", w.Hooks).Property("frames", sorted.Length)
                    .Property("seconds", Round(seconds)).Property("fps", Round(sorted.Length / seconds)).Property("meanMs", Round(Mean(sorted)))
                    .Property("p50Ms", Round(At(sorted, 0.5))).Property("p95Ms", Round(At(sorted, 0.95))).Property("p99Ms", Round(At(sorted, 0.99)))
                    .Property("maxMs", Round(sorted.Length == 0 ? 0.0 : sorted[sorted.Length - 1]));
                json.Name("modMs").BeginObject();
                double mod = 0.0;
                for (int i = 0; i < (int)Phase.Count; i++)
                {
                    mod += w.PhaseTicks[i];
                    json.Property(((Phase)i).ToString(), Round(w.PhaseTicks[i] * TicksToMs / frames));
                }

                json.Property("total", Round(mod * TicksToMs / frames)).EndObject();
                json.Name("partsMs").BeginObject();
                foreach (KeyValuePair<string, long> pair in w.Marks)
                {
                    double ms = pair.Value * TicksToMs / frames;
                    if (ms >= 0.003)
                    {
                        json.Property(pair.Key, Round(ms));
                    }
                }

                json.EndObject();
                json.Name("hooked").BeginObject();
                if (w.Hooks)
                {
                    for (int i = 0; i < HookTargets.Length; i++)
                    {
                        if (w.HookCalls[i] > 0)
                        {
                            json.Name(HookTargets[i][1] + "." + HookTargets[i][2]).BeginObject().Property("ms", Round(w.HookTicks[i] * TicksToMs / frames))
                                .Property("calls", Round(w.HookCalls[i] / (double)frames)).EndObject();
                        }
                    }
                }

                json.EndObject();
                json.Property("stepsPerFrame", Round(w.Steps / (double)frames)).Property("stepGapMs", Round(w.StepGapTicks * TicksToMs / frames))
                    .Property("garbageKBs", Round(w.Garbage / 1024.0 / seconds)).Property("collections", w.Collections).Property("machines", w.Machines)
                    .Property("bodies", w.Bodies).Property("bodiesAwake", w.BodiesAwake).Property("bodiesKinematic", w.BodiesKinematic)
                    .Property("renderers", w.Renderers).Property("renderersVisible", w.RenderersVisible).Property("objects", w.Objects).EndObject();
            }

            json.EndArray().EndObject();
            return output.ToString();
        }

        private static double Mean(float[] sorted)
        {
            double sum = 0.0;
            for (int i = 0; i < sorted.Length; i++)
            {
                sum += sorted[i];
            }

            return sorted.Length == 0 ? 0.0 : sum / sorted.Length;
        }

        private static double At(float[] sorted, double part)
        {
            return sorted.Length == 0 ? 0.0 : sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * part))];
        }

        private static double Round(double value)
        {
            return Math.Round(value, 3);
        }

        private static string F1(double value)
        {
            return value.ToString("0.0", CultureInfo.InvariantCulture);
        }

        private static string F2(double value)
        {
            return value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        // ---- Timing the game's own callbacks ----

        private static void Hook()
        {
            if (hooksOn)
            {
                return;
            }

            try
            {
                if (harmony == null)
                {
                    harmony = HarmonyInstance.Create(HarmonyId);
                }

                var missing = new StringBuilder();
                var before = new HarmonyMethod(typeof(FrameProbe).GetMethod("Before", BindingFlags.NonPublic | BindingFlags.Static));
                for (int i = 0; i < HookTargets.Length; i++)
                {
                    MethodBase method = Find(HookTargets[i][0], HookTargets[i][1], HookTargets[i][2]);
                    if (method == null)
                    {
                        // A callback the class leaves to its base is no loss; anything of PlayMaker's would be.
                        if (HookTargets[i][0] == "PlayMaker")
                        {
                            missing.Append(missing.Length > 0 ? ", " : string.Empty).Append(HookTargets[i][1]).Append('.').Append(HookTargets[i][2]);
                        }

                        continue;
                    }

                    harmony.Patch(method, before, new HarmonyMethod(typeof(FrameProbe).GetMethod("After" + i, BindingFlags.NonPublic | BindingFlags.Static)), null);
                    hooked[i] = method;
                }

                hooksMissing = missing.ToString();
                hooksOn = true;
            }
            catch (Exception exception)
            {
                hooksMissing = "everything (" + exception.Message + ")";
                Unhook();
            }
        }

        private static void Unhook()
        {
            for (int i = 0; i < hooked.Length; i++)
            {
                if (hooked[i] == null)
                {
                    continue;
                }

                try
                {
                    harmony.Unpatch(hooked[i], HarmonyPatchType.All, HarmonyId);
                }
                catch (Exception exception)
                {
                    if (log != null)
                    {
                        log.Warning(LogCategory.General, "Optimize: the timing of " + hooked[i].DeclaringType.Name + "." + hooked[i].Name + " could not be taken off: " + exception.Message);
                    }
                }

                hooked[i] = null;
            }

            hooksOn = false;
        }

        private static MethodBase Find(string assembly, string type, string method)
        {
            Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i].GetName().Name != assembly)
                {
                    continue;
                }

                Type found = loaded[i].GetType(type, false);
                return found == null ? null : found.GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            }

            return null;
        }

        // Harmony calls these around each timed callback: the prefix hands its time to the postfix.
        private static void Before(out long __state)
        {
            __state = Stopwatch.GetTimestamp();
        }

        private static void Took(int slot, long since)
        {
            Window into = window;
            if (!counting || into == null)
            {
                return;
            }

            long took = Stopwatch.GetTimestamp() - since;
            if (took > 0)
            {
                into.HookTicks[slot] += took;
            }

            into.HookCalls[slot]++;
        }

        private static void After0(long __state)
        {
            Took(0, __state);
        }

        private static void After1(long __state)
        {
            Took(1, __state);
        }

        private static void After2(long __state)
        {
            Took(2, __state);
        }

        private static void After3(long __state)
        {
            Took(3, __state);
        }

        private static void After4(long __state)
        {
            Took(4, __state);
        }

        private static void After5(long __state)
        {
            Took(5, __state);
        }

        private static void After6(long __state)
        {
            Took(6, __state);
        }

        private static void After7(long __state)
        {
            Took(7, __state);
        }

        private static void After8(long __state)
        {
            Took(8, __state);
        }

        private static void After9(long __state)
        {
            Took(9, __state);
        }

        private static void After10(long __state)
        {
            Took(10, __state);
        }

        private static void After11(long __state)
        {
            Took(11, __state);
        }

        private static void After12(long __state)
        {
            Took(12, __state);
        }

        private static void After13(long __state)
        {
            Took(13, __state);
        }

        private static void After14(long __state)
        {
            Took(14, __state);
        }

        private static void After15(long __state)
        {
            Took(15, __state);
        }
    }
}
