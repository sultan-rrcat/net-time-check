using System;

namespace NetTimeCheck
{
    /// <summary>
    /// Clock drift arithmetic. Pure static functions: no sockets, no clock reads,
    /// so the numbers in docs/TEST_PLAN.md (U-05) can be checked by hand.
    /// All DateTime arguments are treated as UTC instants; DateTime.Kind is ignored.
    /// </summary>
    public static class DriftMath
    {
        /// <summary>
        /// Drift in seconds, + meaning the remote clock is ahead of this PC.
        /// The local time is corrected by half the measured round trip, because
        /// the remote timestamp was taken somewhere in the middle of the call.
        /// </summary>
        public static double Compute(DateTime localT1, DateTime localT4, DateTime remoteUtc)
        {
            double rttSeconds = (localT4 - localT1).TotalSeconds;
            DateTime localAtSample = localT4.AddSeconds(-rttSeconds / 2.0);
            return (remoteUtc - localAtSample).TotalSeconds;
        }

        /// <summary>True when the drift is larger than the threshold in either direction.</summary>
        public static bool IsAboveThreshold(double driftSeconds, double thresholdSeconds)
        {
            return Math.Abs(driftSeconds) > thresholdSeconds;
        }
    }
}
