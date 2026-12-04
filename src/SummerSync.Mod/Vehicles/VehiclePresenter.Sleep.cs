using SummerSync.Core.Objects;
using UnityEngine;

namespace SummerSync.Unity.Vehicles
{
    /// <summary>
    /// What the optimizer asks of the vehicles: whether one stands so that nothing would notice it sleeping. The presenter
    /// wakes a sleeping vehicle itself before it does anything to it (starting to follow it, taking it back, giving a copy
    /// its own physics, bringing it), so this only has to say when sleeping may begin and go on.
    /// </summary>
    internal sealed partial class VehiclePresenter
    {
        // A body slower than this, in metres a second and radians a second, stands.
        private const float SleepStill = 0.05f;

        /// <summary>
        /// Whether that vehicle may be asleep now: nobody in it, at its wheel, holding or towing it, its engine off, no
        /// change of machine going on, and standing still. <paramref name="simulatedHere"/>: this game runs its physics
        /// (always so without a session); otherwise it is a copy that follows another game's.
        /// </summary>
        public bool MaySleep(Transform root, out bool simulatedHere)
        {
            simulatedHere = true;
            if (root == null || (player != null && player.IsChildOf(root)))
            {
                return false;
            }

            Tracked vehicle = null;
            for (int i = 0; i < tracked.Count; i++)
            {
                if (tracked[i].Root == root)
                {
                    vehicle = tracked[i];
                    break;
                }
            }

            Rigidbody body = root.GetComponent<Rigidbody>();
            if (manager.Vehicles == null || vehicle == null || vehicle.Shared == null)
            {
                // No session, or a vehicle the session does not share: the game's alone, and only its player counts.
                return manager.Vehicles == null && body != null && Stands(body) && !Running(root);
            }

            SharedBody shared = vehicle.Shared;
            if (!shared.HasId || shared.Held || shared.Hung || shared.HandOffWaiting || shared.PendingClaim || vehicle == driven || vehicle == ridden || vehicle == seatedIn
                || vehicle == stayedIn || vehicle.EngineRunning || vehicle.UnbucklePending || vehicle.InContact || handedOver.Contains(vehicle) || Aboard(shared.Id) > 0
                || Running(root))
            {
                return false;
            }

            if (shared.Role == BodyRole.Simulate)
            {
                // Asleep its body is held, which is not moving: only the engine and the rest above can wake it.
                // And only once the others were told it stands (the rest it was last reported at): a copy of it elsewhere
                // waits for that word before it may sleep too.
                return !vehicle.Following && vehicle.RestTold && body != null && (body.isKinematic || Stands(body));
            }

            simulatedHere = false;
            return shared.Role == BodyRole.Follow && vehicle.Following && vehicle.Placed && shared.AtRest && vehicle.AtRest;
        }

        /// <summary>What keeps that vehicle awake, in a few words, for the developers' console; empty when it may sleep.</summary>
        public string WhyAwake(Transform root)
        {
            bool simulated;
            if (MaySleep(root, out simulated))
            {
                return string.Empty;
            }

            Tracked vehicle = tracked.Find(t => t.Root == root);
            if (vehicle == null || vehicle.Shared == null)
            {
                return manager.Vehicles == null ? "moving, running or with the player in it" : "not shared in this session";
            }

            SharedBody shared = vehicle.Shared;
            return (shared.HasId ? string.Empty : "no number yet ") + (shared.Held ? "held " : string.Empty) + (shared.Hung ? "hung " : string.Empty)
                + (shared.HandOffWaiting ? "hand-off waiting " : string.Empty) + (shared.PendingClaim ? "claim pending " : string.Empty)
                + (vehicle == driven || vehicle == ridden || vehicle == seatedIn || vehicle == stayedIn ? "player in it " : string.Empty)
                + (vehicle.EngineRunning ? "engine running " : string.Empty) + (vehicle.UnbucklePending ? "belt pending " : string.Empty)
                + (vehicle.InContact ? "in contact " : string.Empty) + (handedOver.Contains(vehicle) ? "handed over, watched " : string.Empty)
                + (shared.HasId && Aboard(shared.Id) > 0 ? "someone aboard " : string.Empty) + (Running(root) ? "drivetrain turning " : string.Empty)
                + "role " + shared.Role + (vehicle.Following ? " following" : string.Empty) + (vehicle.Placed ? " placed" : " not placed")
                + (shared.AtRest ? " at rest there" : " not at rest there") + (vehicle.AtRest ? " at rest here" : " not at rest here");
        }

        private sealed partial class Tracked
        {
            /// <summary>While this game simulates it: whether its last report to the session said it stands.</summary>
            public bool RestTold { get; set; }
        }

        private static bool Stands(Rigidbody body)
        {
            return body.isKinematic || (body.velocity.sqrMagnitude < SleepStill * SleepStill && body.angularVelocity.sqrMagnitude < SleepStill * SleepStill);
        }

        // Whether its engine turns, as the car physics has it: a session's word of the engine is not there without one.
        private static bool Running(Transform root)
        {
            Drivetrain drivetrain = root.GetComponent<Drivetrain>();
            return drivetrain != null && drivetrain.enabled && drivetrain.rpm > 50f;
        }
    }
}
