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
            return TryPing(ip, CancellationToken.None, out rttMs, out int _);
        }

        public static bool TryPing(string ip, CancellationToken token, out int rttMs)
        {
            return TryPing(ip, token, out rttMs, out int _);
        }

        public static bool TryPing(string ip, out int rttMs, out int ttl)
        {
            return TryPing(ip, CancellationToken.None, out rttMs, out ttl);
        }

        /// <summary>
        /// Stops between attempts when cancelled, so a Stop costs at most one
        /// in-flight timeout (1500 ms) instead of two. The TTL is the one from
        /// the fastest reply; it is free evidence of the initial TTL (128 =
        /// Windows, 64 = Linux/Unix or network gear, 255 = network gear).
        /// </summary>
        public static bool TryPing(string ip, CancellationToken token, out int rttMs, out int ttl)
        {
            rttMs = 0;
            ttl = 0;
            int bestMs = int.MaxValue;
            int bestTtl = 0;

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
                            if (reply.Options != null)
                            {
                                bestTtl = reply.Options.Ttl;
                            }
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
            ttl = bestTtl;
            return true;
        }
    }
}
