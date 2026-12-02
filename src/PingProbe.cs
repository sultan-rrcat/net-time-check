using System.Net.NetworkInformation;
using System.Threading;

namespace NetTimeCheck
{
    /// <summary>
    /// ICMP echo probe. Two attempts, best RTT kept. Never throws: a failure is
    /// reported as "not reachable" so one dead host cannot disturb the scan.
    /// </summary>
    public static class PingProbe
    {
        private const int TimeoutMs = 1500;
        private const int Attempts = 2;

        public static bool TryPing(string ip, out int rttMs)
        {
            return TryPing(ip, CancellationToken.None, out rttMs);
        }

        /// <summary>
        /// Stops between attempts when cancelled, so a Stop costs at most one
        /// in-flight timeout (1500 ms) instead of two.
        /// </summary>
        public static bool TryPing(string ip, CancellationToken token, out int rttMs)
        {
            rttMs = 0;
            int bestMs = int.MaxValue;

            try
            {
                using (Ping ping = new Ping())
                {
                    for (int attempt = 0; attempt < Attempts && !token.IsCancellationRequested; attempt++)
                    {
                        PingReply reply = ping.Send(ip, TimeoutMs);
                        if (reply != null
                            && reply.Status == IPStatus.Success
                            && reply.RoundtripTime < bestMs)
                        {
                            bestMs = (int)reply.RoundtripTime;
                        }
                    }
                }
            }
            catch (PingException)
            {
                return false;
            }

            if (bestMs == int.MaxValue)
            {
                return false;
            }

            rttMs = bestMs;
            return true;
        }
    }
}
