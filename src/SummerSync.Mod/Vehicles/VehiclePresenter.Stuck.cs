using System.Text;
using SummerSync.Core.Logging;
using UnityEngine;

namespace SummerSync.Unity.Vehicles
{
    /// <summary>
    /// A measurement: a vehicle that the local player drives, whose physics runs here, and that does not move while its
    /// engine runs, a gear is in and the throttle is down. What holds it back is written down: the pedals and the hand brake
    /// as the game reads them, the gear and the clutch, what each wheel brakes and whether it stands on the ground, and what
    /// is jointed to its body.
    ///
    /// Why: a guest wrote that they could start the Satsuma and not drive it. In the host's log the car, run by the guest's
    /// game, stood still twice for 15 to 20 seconds with its engine running and the gears changing, and nothing in the log
    /// says what held it (docs/GAME_NOTES.md, the vehicles section of 2026-12-14).
    /// </summary>
    internal sealed partial class VehiclePresenter
    {
        private sealed partial class Tracked
        {
            // How long it has to stand with everything pressed to be written down, how often after that, and how many times
            // a session.
            private const float StuckAfter = 3f;
            private const float StuckLogEvery = 30f;
            private const int StuckLogged = 10;

            // Slower than this the vehicle does not move; a throttle below this is not "down", and an engine below this share
            // of its idle is not running.
            private const float StuckSpeed = 0.5f;
            private const float StuckThrottle = 0.3f;
            private const float StuckIdleShare = 0.5f;

            private float stuckSeconds;
            private float stuckQuiet;
            private int stuckSaid;

            // Once per frame of the driving watch.
            private void WatchStuck(float seconds)
            {
                stuckQuiet -= seconds;
                bool pressed = Body.velocity.magnitude < StuckSpeed && controller != null && drivetrain != null && drivetrain.enabled && drivetrain.gear != drivetrain.neutral
                    && drivetrain.rpm > drivetrain.minRPM * StuckIdleShare && Mathf.Max(controller.throttleInput, controller.throttle) > StuckThrottle;
                stuckSeconds = pressed ? stuckSeconds + seconds : 0f;
                if (stuckSeconds < StuckAfter || stuckQuiet > 0f || stuckSaid >= StuckLogged)
                {
                    return;
                }

                stuckSeconds = 0f;
                stuckQuiet = StuckLogEvery;
                stuckSaid++;
                var text = new StringBuilder(640);
                text.Append("Stuck: '").Append(Root.name).Append("' stays at ").Append(Format(Body.velocity.magnitude)).Append(" m/s for ")
                    .Append(Format(StuckAfter)).Append(" s with its engine at ").Append(Format(drivetrain.rpm)).Append(" rpm (idles at ")
                    .Append(Format(drivetrain.minRPM)).Append("), gear ").Append(drivetrain.gear).Append(" (neutral is ").Append(drivetrain.neutral)
                    .Append("), the throttle down, on this machine, which simulates it. Throttle ").Append(Format(controller.throttleInput)).Append(" (")
                    .Append(Format(controller.throttle)).Append(" applied), brake ").Append(Format(controller.brakeInput)).Append(" (")
                    .Append(Format(controller.brake)).Append(" applied), hand brake ").Append(Format(controller.handbrakeInput)).Append(", clutch pedal ")
                    .Append(Format(controller.clutchInput)).Append(", clutch ").Append(drivetrain.clutch == null ? "none" : Format(drivetrain.clutch.GetClutchPosition()))
                    .Append(", controller ").Append(controller.enabled ? "on" : "off").Append(". Wheels");
                for (int i = 0; i < wheels.Length; i++)
                {
                    Wheel wheel = wheels[i];
                    if (wheel != null)
                    {
                        text.Append(i == 0 ? " " : "; ").Append(wheel.name).Append(wheel.onGroundDown ? " on the ground" : " IN THE AIR").Append(", brake ")
                            .Append(Format(wheel.brake)).Append(", hand brake ").Append(Format(wheel.handbrake)).Append(", turning ")
                            .Append(Format(wheel.angularVelocity)).Append(" rad/s");
                    }
                }

                Joint[] joints = Root.GetComponents<Joint>();
                text.Append(". Joints on its body: ");
                if (joints.Length == 0)
                {
                    text.Append("none");
                }

                for (int i = 0; i < joints.Length; i++)
                {
                    text.Append(i == 0 ? string.Empty : ", ").Append(joints[i].GetType().Name).Append(" to ")
                        .Append(joints[i].connectedBody == null ? "the world" : "'" + joints[i].connectedBody.name + "'");
                }

                text.Append(". Its body: constraints ").Append(Body.constraints).Append(", drag ").Append(Format(Body.drag))
                    .Append(stuckSaid == StuckLogged ? " (no more of these lines for it)." : ".");
                log.Info(LogCategory.Vehicle, text.ToString());
            }
        }
    }
}
