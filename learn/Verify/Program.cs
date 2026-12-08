using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using NetTimeCheck;

namespace NetTimeCheck.Verify
{
    /// <summary>
    /// Scratch harness for the checks in docs/TEST_PLAN.md that need no live /24.
    /// Not shipped, not built by build.cmd. Exit code 0 = all checks passed.
    /// </summary>
    internal static class Program
    {
        private const string DeadIp = "192.0.2.1";       // TEST-NET-1, never routable
        private const int DeadPingBudgetMs = 6000;      // 2 attempts x 1500 ms + slack
        private const int ProbeBudgetMs = 3000;

        private static readonly DateTime NtpEpoch =
            new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private static int _checks;
        private static int _failures;

        private static void Main()
        {
            Console.WriteLine("NetTimeCheck verification");
            Console.WriteLine("-------------------------");

            CheckSubnetAddresses();
            CheckSubnetValidation();
            CheckDriftMath();
            CheckHostResultDefaults();
            CheckLoggerPath();
            CheckHostNameStore();
            CheckPingLoopback();
            CheckPingDeadHost();
            CheckTcpClosedPort();
            CheckNtpPackets();
            CheckNtpParsing();
            CheckNtpLoopback();
            CheckRemoteTodLoopback();
            CheckScannerLoopback();
            CheckScannerStop();
            CheckRepeatedScans();

            Console.WriteLine("-------------------------");
            Console.WriteLine(
                string.Format("{0} checks, {1} failed", _checks, _failures));
            Environment.ExitCode = _failures == 0 ? 0 : 1;
        }

        private static void CheckSubnetAddresses()
        {
            string[] addresses = SubnetInput.BuildAddresses("200.200.200");

            Check("U-01 count is 254", addresses.Length == 254);
            Check("U-01 first is .1", addresses[0] == "200.200.200.1");
            Check("U-01 last is .254", addresses[253] == "200.200.200.254");
        }

        private static void CheckSubnetValidation()
        {
            Check("U-02 accepts bare prefix", SubnetInput.TryParse("200.200.200", out string prefix1)
                && prefix1 == "200.200.200");
            Check("U-02 accepts a.b.c.0 form", SubnetInput.TryParse("200.200.200.0", out string prefix2)
                && prefix2 == "200.200.200");
            Check("U-02 rejects octet 300", !SubnetInput.TryParse("300.1.1", out _));
            Check("U-02 rejects text", !SubnetInput.TryParse("abc", out _));
            Check("U-02 rejects empty", !SubnetInput.TryParse(string.Empty, out _));
            Check("U-02 rejects whitespace", !SubnetInput.TryParse("   ", out _));
            Check("U-02 rejects five octets", !SubnetInput.TryParse("1.2.3.4.5", out _));
            Check("U-02 rejects CIDR", !SubnetInput.TryParse("1.2.3.4/24", out _));
            Check("U-02 rejects host form", !SubnetInput.TryParse("1.2.3.4", out _));
            Check("U-02 rejects two octets", !SubnetInput.TryParse("1.2", out _));
            Check("U-02 rejects signed octet", !SubnetInput.TryParse("+1.2.3", out _));

            bool threw = false;
            try
            {
                SubnetInput.BuildAddresses("nonsense");
            }
            catch (ArgumentException)
            {
                threw = true;
            }

            Check("U-01 build rejects bad prefix", threw);
        }

        private static void CheckDriftMath()
        {
            // Remote clock 10 s ahead; the call took 200 ms, so the sample was
            // taken 100 ms after T1. Local at sample = 12:00:00.100.
            DateTime t1 = new DateTime(2026, 1, 1, 12, 0, 0, 0);
            DateTime t4 = t1.AddMilliseconds(200);
            DateTime remote = t1.AddMilliseconds(100).AddSeconds(10);

            CheckClose("U-05 drift is +10 s", DriftMath.Compute(t1, t4, remote), 10.0, 0.0001);

            Check("threshold ignores at-limit drift",
                !DriftMath.IsAboveThreshold(5.0, 5.0));
            Check("threshold catches positive drift",
                DriftMath.IsAboveThreshold(5.1, 5.0));
            Check("threshold catches negative drift",
                DriftMath.IsAboveThreshold(-5.1, 5.0));
        }

        private static void CheckHostResultDefaults()
        {
            HostResult result = new HostResult("10.0.0.1");

            Check("new row is Pending", result.Status == HostStatus.Pending);
            Check("new row has no RTT", !result.RttMs.HasValue);
            Check("new row is Unknown device", result.Device == DeviceKind.Unknown);
        }

        private static void CheckLoggerPath()
        {
            string path = Logger.CurrentLogPath;
            string appData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            string exeFolder = AppDomain.CurrentDomain.BaseDirectory;

            Check("SEC-04 log lives under LocalApplicationData",
                path.StartsWith(appData, StringComparison.OrdinalIgnoreCase));
            Check("SEC-04 log is not next to the exe",
                !path.StartsWith(exeFolder, StringComparison.OrdinalIgnoreCase));
            Check("SEC-04 log file is dated",
                Path.GetFileName(path).StartsWith("log-", StringComparison.Ordinal));

            Console.WriteLine("     log path: " + path);
        }

        private static void CheckHostNameStore()
        {
            Check("U-09 normalizes IPv4",
                HostNameStore.TryNormalizeIpv4("200.200.200.007", out string ip1)
                && ip1 == "200.200.200.7");
            Check("U-09 rejects octet 256",
                !HostNameStore.TryNormalizeIpv4("200.200.200.256", out _));
            Check("U-09 rejects three octets",
                !HostNameStore.TryNormalizeIpv4("200.200.200", out _));

            Dictionary<string, string> parsed = HostNameStore.Parse(new[]
            {
                "# comment",
                string.Empty,
                "200.200.200.10=core-switch",
                " 200.200.200.2 = edge router ",
                "not a mapping",
                "200.200.200.3=",
                "300.1.1.1=nope",
                "200.200.200.10=core-switch-2"
            });

            Check("U-09 parses valid mappings", parsed.Count == 2);
            Check("U-09 trims the hostname",
                parsed.TryGetValue("200.200.200.2", out string edge) && edge == "edge router");
            Check("U-09 last duplicate wins",
                parsed.TryGetValue("200.200.200.10", out string core) && core == "core-switch-2");

            List<string> lines = HostNameStore.BuildLines(parsed);
            Check("U-09 output starts with a comment", lines[0].StartsWith("#", StringComparison.Ordinal));
            Check("U-09 output is sorted numerically",
                lines.Count == 3
                && lines[1] == "200.200.200.2=edge router"
                && lines[2] == "200.200.200.10=core-switch-2");

            string path = HostNameStore.FilePath;
            string appData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            string exeFolder = AppDomain.CurrentDomain.BaseDirectory;

            Check("U-10 hostname file lives under LocalApplicationData",
                path.StartsWith(appData, StringComparison.OrdinalIgnoreCase));
            Check("U-10 hostname file is not next to the exe",
                !path.StartsWith(exeFolder, StringComparison.OrdinalIgnoreCase));
            Check("U-10 hostname file is named hostnames.txt",
                Path.GetFileName(path) == "hostnames.txt");

            Console.WriteLine("     hostname path: " + path);
        }

        private static void CheckPingLoopback()
        {
            Stopwatch watch = Stopwatch.StartNew();
            bool up = PingProbe.TryPing("127.0.0.1", out int rtt);
            watch.Stop();

            Check("ping loopback succeeds", up);
            Check("ping loopback reports RTT", up && rtt >= 0);
            Console.WriteLine(
                string.Format("     ping 127.0.0.1: up={0}, rtt={1} ms, {2} ms total",
                    up, rtt, watch.ElapsedMilliseconds));
        }

        private static void CheckPingDeadHost()
        {
            Stopwatch watch = Stopwatch.StartNew();
            bool up = PingProbe.TryPing(DeadIp, out int rtt);
            watch.Stop();

            Check("ping dead host does not report success", !up);
            Check("ping dead host respects timeout budget",
                watch.ElapsedMilliseconds < DeadPingBudgetMs);
            Console.WriteLine(
                string.Format("     ping {0}: up={1}, rtt={2}, {3} ms total",
                    DeadIp, up, rtt, watch.ElapsedMilliseconds));
        }

        private static void CheckTcpClosedPort()
        {
            Stopwatch watch = Stopwatch.StartNew();
            bool open = TcpProbe.IsOpen("127.0.0.1", 1);   // port 1 is never listening
            watch.Stop();

            Check("tcp closed port reports closed", !open);
            Check("tcp closed port returns quickly",
                watch.ElapsedMilliseconds < ProbeBudgetMs);

            watch.Restart();
            bool smb = TcpProbe.IsOpen("127.0.0.1", TcpProbe.SmbPort);
            watch.Stop();

            Check("tcp 445 answers within budget",
                watch.ElapsedMilliseconds < ProbeBudgetMs);
            Console.WriteLine(
                string.Format("     tcp 127.0.0.1:445 open={0}, {1} ms total",
                    smb, watch.ElapsedMilliseconds));
        }

        private static void CheckNtpPackets()
        {
            byte[] request = NtpClient.BuildRequest();

            Check("U-03 request is 48 bytes", request.Length == 48);
            Check("U-03 request starts with 0x1B", request[0] == 0x1B);

            bool restZero = true;
            for (int i = 1; i < request.Length; i++)
            {
                if (request[i] != 0)
                {
                    restZero = false;
                    break;
                }
            }

            Check("U-03 request body is zeroed", restZero);
        }

        private static void CheckNtpParsing()
        {
            DateTime expected = new DateTime(2024, 1, 2, 3, 4, 5, 500, DateTimeKind.Utc);
            byte[] reply = BuildNtpResponse(expected);

            bool parsed = NtpClient.TryParse(reply, out DateTime actual, out string error);
            Check("U-04 parses a known reply", parsed);
            Check("U-04 timestamp within 1 ms",
                parsed && Math.Abs((actual - expected).TotalMilliseconds) <= 1.0);
            if (!parsed)
            {
                Console.WriteLine("     parse error: " + error);
            }

            Check("U-04 rejects a short packet",
                !NtpClient.TryParse(new byte[20], out _, out _));

            byte[] clientMode = BuildNtpResponse(expected);
            clientMode[0] = 0x1B;                          // mode 3, not a server
            Check("U-04 rejects a client-mode reply",
                !NtpClient.TryParse(clientMode, out _, out _));

            byte[] kissOfDeath = BuildNtpResponse(expected);
            kissOfDeath[1] = 0;                            // stratum 0
            Check("U-04 reports kiss-o'-death as refusal",
                !NtpClient.TryParse(kissOfDeath, out _, out string refusal)
                && refusal == "NTP refused");

            byte[] unsynchronised = BuildNtpResponse(expected);
            unsynchronised[1] = 16;
            Check("U-04 rejects an unsynchronised server",
                !NtpClient.TryParse(unsynchronised, out _, out _));
        }

        private static void CheckNtpLoopback()
        {
            Stopwatch watch = Stopwatch.StartNew();
            bool ok = NtpClient.TryQuery("127.0.0.1", out DateTime utc, out string error);
            watch.Stop();

            // A stock operator PC has no NTP server, so "no answer" is the normal
            // result here; the check is that it fails fast and never throws.
            Check("NTP loopback answers within budget",
                watch.ElapsedMilliseconds < 3000);
            Check("NTP loopback result is sensible",
                ok ? Math.Abs((utc - DateTime.UtcNow).TotalSeconds) < 5.0 : error.Length > 0);

            Console.WriteLine(
                string.Format("     ntp 127.0.0.1: ok={0}, {1} ms, {2}",
                    ok, watch.ElapsedMilliseconds, ok ? utc.ToString("o") : error));
        }

        private static void CheckRemoteTodLoopback()
        {
            // This also settles the tod_timezone sign question documented in
            // docs/ARCHITECTURE.md: the returned offset must match TimeZoneInfo.
            int code = RemoteTod.Get("127.0.0.1", out DateTime utc, out int offsetMinutes);
            Console.WriteLine(
                string.Format("     NetRemoteTOD 127.0.0.1: code={0}, utc={1:o}, tzOffset={2} min",
                    code, utc, offsetMinutes));

            Check("RemoteTOD loopback succeeds", code == 0);
            if (code != 0)
            {
                Console.WriteLine("     reason: " + RemoteTod.DescribeError(code));
                return;
            }

            CheckClose("RemoteTOD UTC is close to now",
                (utc - DateTime.UtcNow).TotalSeconds, 0.0, 5.0);

            double expected = TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalMinutes;
            CheckClose("RemoteTOD timezone sign matches TimeZoneInfo",
                offsetMinutes, expected, 1.0);
        }

        private static void CheckScannerLoopback()
        {
            HostResult captured = null;
            bool finished = false;
            Scanner scanner = new Scanner(
                new[] { "127.0.0.1" },
                5,
                result => captured = result,
                () => finished = true);

            Stopwatch watch = Stopwatch.StartNew();
            scanner.Start();
            while (!finished && watch.ElapsedMilliseconds < 15000)
            {
                Thread.Sleep(20);
            }

            Check("scanner finishes a single host", finished);
            Check("scanner returns a result", captured != null);
            if (captured == null)
            {
                return;
            }

            Check("loopback is pingable", captured.Pingable);
            Check("loopback gets a final status",
                captured.Status == HostStatus.Ok || captured.Status == HostStatus.Drift);
            Check("loopback gets a checked timestamp", captured.CheckedAt.HasValue);

            Console.WriteLine(string.Format(
                "     scanner 127.0.0.1: status={0}, device={1}, drift={2}, message={3}",
                captured.Status,
                captured.Device,
                captured.DriftSeconds.HasValue
                    ? captured.DriftSeconds.Value.ToString("0.00")
                    : "n/a",
                captured.Message));
        }

        private static void CheckScannerStop()
        {
            string[] addresses = new string[254];
            for (int i = 0; i < addresses.Length; i++)
            {
                addresses[i] = "198.51.100." + (i + 1);   // TEST-NET-2
            }

            int results = 0;
            bool finished = false;
            Scanner scanner = new Scanner(
                addresses,
                5,
                result => { Interlocked.Increment(ref results); },
                () => finished = true);

            scanner.Start();
            Thread.Sleep(150);          // let the first wave start

            Stopwatch watch = Stopwatch.StartNew();
            scanner.Stop();
            while (!finished && watch.ElapsedMilliseconds < 10000)
            {
                Thread.Sleep(20);
            }

            watch.Stop();

            Check("stop finishes the scan", finished);
            Check("stop returns within 3 s", watch.ElapsedMilliseconds < 3000);

            Console.WriteLine(string.Format(
                "     stop: {0} ms, {1} results delivered",
                watch.ElapsedMilliseconds,
                results));
        }

        private static void CheckRepeatedScans()
        {
            Process process = Process.GetCurrentProcess();

            // Warm up sockets, ICMP and the RPC binding once: their first-time
            // handles are not a leak.
            bool warmup = RunLoopbackScan();
            Settle(process);
            int handlesBefore = process.HandleCount;
            int threadsBefore = process.Threads.Count;

            int firstBatch = RunLoopbackScans(50);
            Settle(process);
            int handlesMid = process.HandleCount;

            int secondBatch = RunLoopbackScans(50);
            Settle(process);
            int handlesAfter = process.HandleCount;
            int threadsAfter = process.Threads.Count;

            Check("N-03 warmup scan succeeds", warmup);
            Check("N-03 first 50 loopback scans complete", firstBatch == 50);
            Check("N-03 second 50 loopback scans complete", secondBatch == 50);

            // The first couple of hundred scans grow the thread pool and the RPC
            // cache by a bounded amount (measured separately: +22 handles total,
            // then flat from scan 200 to 400). A real leak keeps growing, so this
            // guards against one handle or more per scan without chasing noise.
            Check("N-03 handle count reaches steady state", handlesAfter - handlesMid <= 30);
            Check("N-03 total handle growth stays bounded", handlesAfter - handlesBefore <= 60);
            Check("N-03 thread growth stays small", threadsAfter - threadsBefore < 10);

            Console.WriteLine(string.Format(
                "     100 scans: handles {0} -> {1} -> {2}, threads {3} -> {4}",
                handlesBefore,
                handlesMid,
                handlesAfter,
                threadsBefore,
                threadsAfter));
        }

        /// <summary>Runs n scans; returns how many ended OK/DRIFT.</summary>
        private static int RunLoopbackScans(int count)
        {
            int completed = 0;
            for (int i = 0; i < count; i++)
            {
                if (RunLoopbackScan())
                {
                    completed++;
                }
            }

            return completed;
        }

        /// <summary>One complete scan of loopback; true when it ends OK/DRIFT.</summary>
        private static bool RunLoopbackScan()
        {
            HostResult captured = null;
            using (ManualResetEventSlim done = new ManualResetEventSlim(false))
            {
                Scanner scanner = new Scanner(
                    new[] { "127.0.0.1" },
                    5,
                    result => captured = result,
                    () => done.Set());
                scanner.Start();

                return done.Wait(15000)
                    && captured != null
                    && (captured.Status == HostStatus.Ok || captured.Status == HostStatus.Drift);
            }
        }

        /// <summary>Runs finalizers so finalizer-held handles are not counted as a leak.</summary>
        private static void Settle(Process process)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            // Pool threads exiting after the last scan still hold their own
            // handle until the runtime releases it; a short pause makes the
            // sample reflect the steady state rather than the wind-down.
            Thread.Sleep(100);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            process.Refresh();
        }

        private static byte[] BuildNtpResponse(DateTime utc)
        {
            double totalSeconds = (utc - NtpEpoch).TotalSeconds;
            uint wholeSeconds = (uint)Math.Floor(totalSeconds);
            uint fraction = (uint)Math.Round((totalSeconds - wholeSeconds) * 4294967296.0);

            byte[] packet = new byte[48];
            packet[0] = 0x1C;   // LI=0, VN=3, Mode=4 (server)
            packet[1] = 2;      // stratum 2, synchronised
            WriteBigEndian(packet, 40, wholeSeconds);
            WriteBigEndian(packet, 44, fraction);
            return packet;
        }

        private static void WriteBigEndian(byte[] packet, int offset, uint value)
        {
            packet[offset] = (byte)(value >> 24);
            packet[offset + 1] = (byte)(value >> 16);
            packet[offset + 2] = (byte)(value >> 8);
            packet[offset + 3] = (byte)value;
        }

        private static void Check(string name, bool condition)
        {
            _checks++;
            if (condition)
            {
                Console.WriteLine("PASS  " + name);
                return;
            }

            _failures++;
            Console.WriteLine("FAIL  " + name);
        }

        private static void CheckClose(string name, double actual, double expected, double tolerance)
        {
            bool ok = Math.Abs(actual - expected) <= tolerance;
            _checks++;
            if (ok)
            {
                Console.WriteLine(
                    string.Format("PASS  {0} ({1:0.0000})", name, actual));
                return;
            }

            _failures++;
            Console.WriteLine(
                string.Format("FAIL  {0}: expected {1:0.0000} +/- {2:0.0000}, got {3:0.0000}",
                    name, expected, tolerance, actual));
        }
    }
}
