using UnityEditor;
using UnityEngine;
using WTA.Core;

namespace WTA.Ships.Editor
{
    /// <summary>
    /// Adds a Validate button to the ShipPairPath inspector. It plays the whole path out offline,
    /// with the raid starting a little after tick zero (so the wait is sampled too), every 0.1 s
    /// until the hauler is cruising and the raider has been parallel for a while, and checks two
    /// things at every sample:
    /// the hull boxes never come closer than the minimum gap, and no hull corner of either ship
    /// feels more fictitious acceleration than the limit.
    /// It needs the two ShipRoots in the open scene for their hull boxes. Editor only; works in
    /// and out of Play mode.
    /// Replaces the PoC's path gizmos with an explicit pass/fail.
    /// </summary>
    [CustomEditor(typeof(ShipPairPath))]
    public class ShipPairPathEditor : UnityEditor.Editor
    {
        /// <summary>
        /// Seconds between samples.
        /// </summary>
        private const double SampleStep = 0.1d;

        /// <summary>
        /// Seconds of path sampled before the raid starts, and after both the cruise ramp and the
        /// approach end.
        /// </summary>
        private const double PaddingSeconds = 10d;

        /// <summary>
        /// Seconds per tick used offline. ASSUMPTION: matches the TimeManager's 30 ticks per
        /// second, which lives in the menu scene and isn't loaded here.
        /// </summary>
        private const double OfflineTickDelta = 1d / 30d;

        /// <summary>
        /// Result of the last validation, shown under the button.
        /// </summary>
        private string _report;

        /// <summary>
        /// Whether the last validation passed.
        /// </summary>
        private bool _passed;

        /// <summary>
        /// Draws the normal inspector, the button and the last report.
        /// </summary>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            if (GUILayout.Button("Validate path"))
                Validate((ShipPairPath)target);
            if (!string.IsNullOrEmpty(_report))
                EditorGUILayout.HelpBox(_report, _passed ? MessageType.Info : MessageType.Error);
        }

        /// <summary>
        /// Samples the path and writes the report: the worst gap and worst acceleration found, and
        /// where each happened.
        /// </summary>
        private void Validate(ShipPairPath path)
        {
            ShipPathConfig config = path.Config;
            if (config == null)
            {
                SetReport(false, "No ShipPathConfig assigned.");
                return;
            }
            if (!TryFindShips(path, out ShipRoot hauler, out ShipRoot raider))
            {
                SetReport(false, "Needs one Hauler and one Raider ShipRoot in the open scene using this path.");
                return;
            }

            double raidStart = PaddingSeconds;
            double end = raidStart + Mathf.Max(config.ApproachSeconds, config.CruiseRampSeconds) + PaddingSeconds;
            OfflinePose haulerPose = new(path, ShipRole.Hauler, raidStart);
            OfflinePose raiderPose = new(path, ShipRole.Raider, raidStart);

            float worstGap = float.PositiveInfinity;
            double worstGapTime = 0d;
            float worstAcceleration = 0f;
            double worstAccelerationTime = 0d;
            for (double seconds = 0d; seconds <= end; seconds += SampleStep)
            {
                double tick = seconds / OfflineTickDelta;
                float gap = HullGap(haulerPose, hauler.HullBounds, raiderPose, raider.HullBounds, tick);
                if (gap < worstGap)
                {
                    worstGap = gap;
                    worstGapTime = seconds;
                }
                float acceleration = Mathf.Max(
                    MaxCornerAcceleration(haulerPose, hauler.HullBounds, tick),
                    MaxCornerAcceleration(raiderPose, raider.HullBounds, tick));
                if (acceleration > worstAcceleration)
                {
                    worstAcceleration = acceleration;
                    worstAccelerationTime = seconds;
                }
            }

            bool gapOk = worstGap >= config.MinHullGap;
            bool accelerationOk = worstAcceleration <= config.MaxFictitiousAcceleration;
            SetReport(gapOk && accelerationOk,
                $"{(gapOk ? "OK" : "FAIL")}  closest hull gap {worstGap:F2} m at {worstGapTime:F1} s (min {config.MinHullGap} m)\n" +
                $"{(accelerationOk ? "OK" : "FAIL")}  peak fictitious accel {worstAcceleration:F3} m/s² at {worstAccelerationTime:F1} s (max {config.MaxFictitiousAcceleration} m/s²)\n" +
                $"Raid starts at {raidStart:F0} s: cruise ramp to {raidStart + config.CruiseRampSeconds:F0} s, approach to {raidStart + config.ApproachSeconds:F0} s, sampled every {SampleStep} s.");
        }

        /// <summary>
        /// Stores the report and logs it.
        /// </summary>
        private void SetReport(bool passed, string report)
        {
            _passed = passed;
            _report = report;
            if (passed)
                Debug.Log($"[ShipPairPath] {report}");
            else
                Debug.LogError($"[ShipPairPath] {report}");
        }

        /// <summary>
        /// Finds the Hauler and Raider ShipRoots in the loaded scenes that use this path.
        /// </summary>
        private static bool TryFindShips(ShipPairPath path, out ShipRoot hauler, out ShipRoot raider)
        {
            hauler = null;
            raider = null;
            foreach (ShipRoot ship in FindObjectsByType<ShipRoot>())
            {
                if (ship.Path != path)
                    continue;
                if (ship.Role == ShipRole.Hauler)
                    hauler = ship;
                else
                    raider = ship;
            }
            return hauler != null && raider != null;
        }

        /// <summary>
        /// Gap between the two hull boxes at a tick, measured in the hauler's space. The raider's
        /// box is replaced by the axis-aligned box around it there, which is exact while the ships
        /// are aligned and errs on the small side when they aren't.
        /// </summary>
        private static float HullGap(IShipPose haulerPose, Bounds haulerHull, IShipPose raiderPose, Bounds raiderHull, double tick)
        {
            haulerPose.GetPose(tick, out Vector3 haulerPosition, out Quaternion haulerRotation);
            raiderPose.GetPose(tick, out Vector3 raiderPosition, out Quaternion raiderRotation);
            Quaternion toHauler = Quaternion.Inverse(haulerRotation);
            Bounds raiderInHauler = new(toHauler * (raiderPosition + raiderRotation * raiderHull.center - haulerPosition), Vector3.zero);
            foreach (Vector3 corner in Corners(raiderHull))
                raiderInHauler.Encapsulate(toHauler * (raiderPosition + raiderRotation * corner - haulerPosition));
            Vector3 separation = Vector3.Max(Vector3.zero, Vector3.Max(haulerHull.min - raiderInHauler.max, raiderInHauler.min - haulerHull.max));
            return separation.magnitude;
        }

        /// <summary>
        /// The largest fictitious acceleration at any of a hull box's eight corners, for something
        /// at rest on the ship.
        /// </summary>
        private static float MaxCornerAcceleration(IShipPose pose, Bounds hull, double tick)
        {
            pose.GetPose(tick, out Vector3 position, out Quaternion rotation);
            float worst = 0f;
            foreach (Vector3 corner in Corners(hull))
            {
                Vector3 world = position + rotation * corner;
                Vector3 acceleration = ShipKinematics.FictitiousAcceleration(pose, tick, world, Vector3.zero, OfflineTickDelta);
                worst = Mathf.Max(worst, acceleration.magnitude);
            }
            return worst;
        }

        /// <summary>
        /// The eight corners of a box.
        /// </summary>
        private static Vector3[] Corners(Bounds box)
        {
            Vector3 min = box.min;
            Vector3 max = box.max;
            return new[]
            {
                new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z),
                new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z),
                new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z),
                new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z),
            };
        }

        /// <summary>
        /// A ship's pose by tick without a session: the offline tick length and a fixed raid
        /// start, so the validator can run in Edit mode.
        /// </summary>
        private sealed class OfflinePose : IShipPose
        {
            /// <summary>
            /// The path being validated.
            /// </summary>
            private readonly ShipPairPath _path;

            /// <summary>
            /// Which ship this pose is.
            /// </summary>
            private readonly ShipRole _role;

            /// <summary>
            /// When the raid starts in this run, in seconds.
            /// </summary>
            private readonly double _raidStartSeconds;

            /// <summary>
            /// Binds the pose to its path, ship and raid start.
            /// </summary>
            public OfflinePose(ShipPairPath path, ShipRole role, double raidStartSeconds)
            {
                _path = path;
                _role = role;
                _raidStartSeconds = raidStartSeconds;
            }

            /// <inheritdoc/>
            public bool IsReady => true;

            /// <inheritdoc/>
            public void GetPose(double tick, out Vector3 position, out Quaternion rotation)
            {
                double seconds = tick * OfflineTickDelta;
                if (_role == ShipRole.Hauler)
                    _path.GetHaulerPose(seconds, _raidStartSeconds, out position, out rotation);
                else
                    _path.GetRaiderPose(seconds, _raidStartSeconds, out position, out rotation);
            }
        }
    }
}
