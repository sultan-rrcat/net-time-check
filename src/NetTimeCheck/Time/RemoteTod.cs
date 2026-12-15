using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace NetTimeCheck
{
    /// <summary>
    /// Read-only remote time via NetRemoteTOD, the API behind "net time \\HOST".
    /// The call can block far longer than a scan can afford, so it runs on a
    /// throwaway background thread that we abandon after five seconds.
    /// </summary>
    public static class RemoteTod
    {
        public const int ErrorTimeout = -1;
        public const int ErrorException = -2;
        public const int ErrorAccessDenied = 5;

        private const int TimeoutMs = 5000;
        private const int CancelPollMs = 100;
        private const int ErrorSuccess = 0;
        private const int ErrorNetworkPathNotFound = 53;
        private const int ErrorRpcUnavailable = 1722;

        private static readonly DateTime UnixEpoch =
            new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetRemoteTOD(string uncServerName, out IntPtr bufferPtr);

        [DllImport("netapi32.dll")]
        private static extern int NetApiBufferFree(IntPtr buffer);

        // Layout and meaning from the Win32 TIME_OF_DAY_INFO structure.
        [StructLayout(LayoutKind.Sequential)]
        private struct TimeOfDayInfo
        {
            public uint TodElapsedSeconds;  // seconds since 1970-01-01 UTC: the value we use

            // Despite the name this is NOT the sub-second remainder. Measured on
            // Windows 10/11 it tracks system uptime (~26 h on a 26 h old VM), so
            // adding it to the timestamp is a large error. Never read it.
            public uint TodMilliseconds;

            // The wall-clock fields are documented as remote local time, but the
            // hosts tested returned UTC here. Local time is derived from UTC plus
            // the offset instead, so these are never read either.
            public uint TodHours;
            public uint TodMinutes;
            public uint TodSeconds;
            public uint TodHundredths;

            public int TodTimezone;         // minutes west of GMT (east is negative)

            public uint TodInterval;
            public uint TodDay;
            public uint TodMonth;
            public uint TodYear;
            public uint TodWeekday;
        }

        /// <summary>
        /// Returns 0 on success, a Win32 error code from NetRemoteTOD, or one of
        /// <see cref="ErrorTimeout"/> / <see cref="ErrorException"/>. The timezone
        /// offset is stored as minutes EAST of UTC so it matches TimeZoneInfo.
        /// </summary>
        public static int Get(string ip, out DateTime utc, out int tzOffsetMinutes)
        {
            return Get(ip, CancellationToken.None, out utc, out tzOffsetMinutes);
        }

        /// <summary>
        /// Same as <see cref="Get(string, out DateTime, out int)"/>, but stops
        /// waiting when the token is cancelled. The RPC call cannot be aborted, so
        /// the worker is left to finish on its own and free its buffer.
        /// </summary>
        public static int Get(
            string ip,
            CancellationToken token,
            out DateTime utc,
            out int tzOffsetMinutes)
        {
            utc = default(DateTime);
            tzOffsetMinutes = 0;

            if (token.IsCancellationRequested)
            {
                return ErrorTimeout;
            }

            int status = ErrorException;
            DateTime utcResult = default(DateTime);
            int offsetResult = 0;
            Exception failure = null;
            IntPtr buffer = IntPtr.Zero;

            // Shared fields, read only after Join() has provided the memory barrier.
            Thread worker = new Thread(() =>
            {
                try
                {
                    status = NetRemoteTOD(@"\\" + ip, out buffer);
                    if (status != ErrorSuccess)
                    {
                        return;
                    }

                    TimeOfDayInfo tod = (TimeOfDayInfo)Marshal.PtrToStructure(
                        buffer, typeof(TimeOfDayInfo));

                    utcResult = UnixEpoch.AddSeconds(tod.TodElapsedSeconds);

                    // tod_timezone counts minutes WEST as positive; negate so the
                    // app stores what DateTime/timezone displays expect.
                    offsetResult = -tod.TodTimezone;
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    if (buffer != IntPtr.Zero)
                    {
                        NetApiBufferFree(buffer);
                    }
                }
            });

            worker.IsBackground = true;
            worker.Start();

            // Poll instead of one long Join so Stop costs at most one interval.
            // A successful Join also provides the memory barrier for the fields.
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(TimeoutMs);
            bool finished = false;
            while (!finished && DateTime.UtcNow < deadline)
            {
                finished = worker.Join(CancelPollMs);
                if (!finished && token.IsCancellationRequested)
                {
                    break;
                }
            }

            if (!finished)
            {
                // Do not Thread.Abort: the abandoned worker finishes (or not) on its
                // own and still frees the buffer if the OS call ever returns.
                return ErrorTimeout;
            }

            if (failure != null)
            {
                return ErrorException;
            }

            utc = utcResult;
            tzOffsetMinutes = offsetResult;
            return status;
        }

        /// <summary>Grid text for a return code; never contains a raw -1/-2.</summary>
        public static string DescribeError(int code)
        {
            switch (code)
            {
                case ErrorSuccess:
                    return string.Empty;
                case ErrorAccessDenied:
                    return "Access denied (5)";
                case ErrorNetworkPathNotFound:
                    return "Network path not found (53)";
                case ErrorRpcUnavailable:
                    return "RPC server unavailable (1722)";
                case ErrorTimeout:
                    return "Timed out after 5 s";
                case ErrorException:
                    return "Unexpected error";
                default:
                    return "Error " + code;
            }
        }
    }
}
