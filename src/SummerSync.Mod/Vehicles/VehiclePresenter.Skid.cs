using System.Globalization;
using SummerSync.Core.Logging;
using SummerSync.Core.Vehicles;
using UnityEngine;

namespace SummerSync.Unity.Vehicles
{
    /// <summary>
    /// The tyres of a vehicle another machine runs do not squeal here for how this machine shows it.
    ///
    /// What is assumed about the game (its "Wheel" and "SoundController" scripts, read with ILSpy, and the game with two
    /// copies on 2026-12-04): each wheel works out in every step of physics how fast its tyre slides over the road
    /// ("slipVelo": the turn of the wheel against the speed of the body at the wheel), and the vehicle's sound script
    /// makes that the volume of a looped squeal per wheel, up to its "skidVolume". On a copy the body is kinematic and
    /// moved by this mod, the speed it reads at each wheel is how far the copy was moved in the step, and its wheels are
    /// turned by that speed a frame later: moved evenly, the slide is about a metre a second and nothing is heard; in a
    /// step unlike the one before (the copy put somewhere by its transform, which gives the body no speed at all, or
    /// catching up after a hitch of either game or of the network), the difference counts as sliding, up to the whole
    /// speed of the vehicle. A player riding with a friend heard the tyres at every such step (a report of 2026-11-30,
    /// with 14 of them in ten seconds in its log; measured with two copies: 14.9 m/s of slide at 12 m/s, and 7 m/s
    /// while catching up).
    ///
    /// So for a few steps after one unlike the one before, the squeal of a copy is silent ("skidVolume" at zero, the
    /// game's own value back after). A slide of the vehicle's own (a drift, seen here as the copy moving sideways
    /// evenly) still sounds. What the wheels of each copy slid is written down, to tell the two apart in the next report.
    /// </summary>
    internal sealed partial class VehiclePresenter
    {
        /// <summary>Test aid ("ss skid off"): the squeal is left as the game makes it, to hear and measure the difference.</summary>
        internal static bool QuietSkids = true;

        // How long the windows of the measurement are, and how many are written down in a session.
        private const float SkidWindow = 10f;
        private const int SkidsLogged = 20;

        private int skidsSaid;

        private sealed partial class Tracked
        {
            private SoundController sound;
            private bool soundLooked;
            private float skidVolumeBefore;
            private bool skidQuiet;
            private SkidWatch skids = new SkidWatch();
            private float skidWindowEnds;

            /// <summary>
            /// In every step of physics of a vehicle that is followed, after it was moved: its squeal silent for a few steps
            /// after one unlike the one before, and what its wheels slid noted. Returns a line for the log when a window of
            /// the measurement ends with something to say, or null.
            /// </summary>
            public string NoteSkid()
            {
                if (!soundLooked)
                {
                    soundLooked = true;
                    sound = Root.GetComponent<SoundController>();
                    skidWindowEnds = Time.time + SkidWindow;
                }

                float slip = 0f;
                for (int i = 0; i < wheels.Length; i++)
                {
                    // Unity's null check is also true for a destroyed object.
                    if (wheels[i] != null && wheels[i].enabled)
                    {
                        slip = Mathf.Max(slip, Mathf.Abs(wheels[i].slipVelo));
                    }
                }

                bool quiet = skids.Step(SkidWatch.IsUneven(JoltedNow, lastStepChange, Time.fixedDeltaTime), slip) && QuietSkids;

                // Unity's null check is also true for a destroyed object.
                if (sound != null && quiet != skidQuiet)
                {
                    if (quiet)
                    {
                        skidVolumeBefore = sound.skidVolume;
                        sound.skidVolume = 0f;
                    }
                    else
                    {
                        sound.skidVolume = skidVolumeBefore;
                    }

                    skidQuiet = quiet;
                }

                if (Time.time < skidWindowEnds)
                {
                    return null;
                }

                skidWindowEnds = Time.time + SkidWindow;
                SkidReport report = skids.Close();
                if (!report.Worth)
                {
                    return null;
                }

                return "Tyres: '" + Root.name + "', which another machine runs, in the last " + SkidWindow.ToString("0", CultureInfo.InvariantCulture) + " s: " + report.Describe()
                    + (sound == null ? "; it has no sound of its own here" : QuietSkids ? string.Empty : "; its squeal was left as the game makes it (test aid)") + ".";
            }

            /// <summary>The squeal as the game has it: the vehicle is no longer followed, or has its own physics here.</summary>
            public void LoudSkid()
            {
                skids.Forget();

                // Unity's null check is also true for a destroyed object.
                if (skidQuiet && sound != null)
                {
                    sound.skidVolume = skidVolumeBefore;
                }

                skidQuiet = false;
            }
        }

        // In FixedUpdate, after a followed vehicle was moved.
        private void NoteSkid(Tracked vehicle)
        {
            string line = vehicle.NoteSkid();
            if (line != null && skidsSaid < SkidsLogged)
            {
                skidsSaid++;
                log.Info(LogCategory.Vehicle, line + (skidsSaid == SkidsLogged ? " (No more of these lines this session.)" : string.Empty));
            }
        }
    }
}
