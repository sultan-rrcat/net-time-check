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
            CheckTtlBuckets();
            CheckOuiVendorTable();
            CheckNetBiosPackets();
            CheckNetBiosParsing();
            CheckClassifier();
            CheckHostDetailsModel();
            CheckArpSubnet();
            CheckPingLoopback();
            CheckPingDeadHost();
            CheckTcpClosedPort();
            CheckPortScanLoopback();
            CheckNetBiosLoopback();
            CheckSmbServerInfoLoopback();
            CheckArpLoopback();
            CheckNtpPackets();
            CheckNtpParsing();
            CheckNtpLoopback();
            CheckRemoteTodLoopback();
            CheckScannerLoopback();
            CheckScannerIdentifyLoopback();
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
            Check("SEC-04 log file is the single append-only log",
                Path.GetFileName(path) == "NetTimeCheckLogs.log");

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

            Dictionary<string, HostNameEntry> parsed = HostNameStore.Parse(
                "{ \"hosts\": ["
                + " { \"ip\": \"200.200.200.10\", \"hostname\": \"core-switch\", \"control_room\": false },"
                + " { \"ip\": \"200.200.200.2\", \"hostname\": \" edge router \", \"control_room\": \"Yes\" },"
                + " { \"ip\": \"200.200.200.3\", \"hostname\": \"\", \"control_room\": true },"
                + " { \"ip\": \"300.1.1.1\", \"hostname\": \"nope\", \"control_room\": false },"
                + " { \"ip\": \"200.200.200.4\", \"hostname\": \"\" }"
                + " ] }");

            Check("U-09 parses valid hosts", parsed.Count == 3);
            Check("U-09 trims the hostname",
                parsed.TryGetValue("200.200.200.2", out HostNameEntry edge)
                && edge.Name == "edge router");
            Check("U-09 Yes counts as a control-room mark",
                parsed.TryGetValue("200.200.200.2", out HostNameEntry marked)
                && marked.ControlRoom);
            Check("U-09 an empty name may stay marked",
                parsed.TryGetValue("200.200.200.3", out HostNameEntry markedOnly)
                && markedOnly.ControlRoom
                && markedOnly.Name.Length == 0);
            Check("U-09 an empty unmarked host is skipped",
                !parsed.ContainsKey("200.200.200.4"));
            Check("U-09 an invalid IP is skipped", !parsed.ContainsKey("300.1.1.1"));

            string written = HostNameStore.BuildJson(parsed);
            Dictionary<string, HostNameEntry> roundTrip = HostNameStore.Parse(written);

            Check("U-09 output is valid JSON that parses back",
                roundTrip.Count == parsed.Count);
            Check("U-09 output is sorted numerically",
                written.IndexOf("\"200.200.200.2\"", StringComparison.Ordinal)
                   < written.IndexOf("\"200.200.200.10\"", StringComparison.Ordinal));
            Check("U-09 round trip keeps names and marks",
                roundTrip.TryGetValue("200.200.200.10", out HostNameEntry core)
                && core.Name == "core-switch"
                && !core.ControlRoom);

            Dictionary<string, HostNameEntry> tricky = new Dictionary<string, HostNameEntry>();
            tricky["200.200.200.5"] = new HostNameEntry("a\"b\\c", true);
            Dictionary<string, HostNameEntry> trickyRoundTrip =
                HostNameStore.Parse(HostNameStore.BuildJson(tricky));
            Check("U-09 quotes and backslashes survive a round trip",
                trickyRoundTrip.TryGetValue("200.200.200.5", out HostNameEntry quoted)
                && quoted.Name == "a\"b\\c"
                && quoted.ControlRoom);

            Check("U-09 malformed JSON is rejected",
                !HostNameStore.TryParse("{ \"hosts\": [", out _));
            Check("U-09 wrong JSON shape is rejected",
                !HostNameStore.TryParse("{ \"hosts\": {} }", out _));

            Dictionary<string, HostNameEntry> legacy = HostNameStore.ParseLegacy(new[]
            {
                "# comment",
                string.Empty,
                "200.200.200.10=core-switch",
                "200.200.200.3=",
                "300.1.1.1=nope"
            });
            Check("U-09 legacy text format still reads",
                legacy.Count == 1
                && legacy["200.200.200.10"].Name == "core-switch"
                && !legacy["200.200.200.10"].ControlRoom);

            string path = HostNameStore.FilePath;
            string appData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            string exeFolder = AppDomain.CurrentDomain.BaseDirectory;

            Check("U-10 hostname file lives under LocalApplicationData",
                path.StartsWith(appData, StringComparison.OrdinalIgnoreCase));
            Check("U-10 hostname file is not next to the exe",
                !path.StartsWith(exeFolder, StringComparison.OrdinalIgnoreCase));
            Check("U-10 hostname file is named hostnames.json",
                Path.GetFileName(path) == "hostnames.json");

            Console.WriteLine("     hostname path: " + path);
        }

        private static void CheckTtlBuckets()
        {
            Check("U-11 TTL 64 stays 64", SystemClassifier.TtlClass(64) == 64);
            Check("U-11 TTL 63 buckets to 64", SystemClassifier.TtlClass(63) == 64);
            Check("U-11 TTL 128 stays 128", SystemClassifier.TtlClass(128) == 128);
            Check("U-11 TTL 127 buckets to 128", SystemClassifier.TtlClass(127) == 128);
            Check("U-11 TTL 255 stays 255", SystemClassifier.TtlClass(255) == 255);
            Check("U-11 TTL 129 buckets to 255", SystemClassifier.TtlClass(129) == 255);
            Check("U-11 missing TTL is 0", SystemClassifier.TtlClass(null) == 0);
        }

        private static void CheckOuiVendorTable()
        {
            Check("U-12 VMware OUI is a VM",
                OuiVendorTable.Lookup(
                    "00:0C:29:AA:BB:CC", out string vm, out VendorCategory vmCategory)
                && vm == "VMware"
                && vmCategory == VendorCategory.VirtualMachine);
            Check("U-12 Synology OUI is storage",
                OuiVendorTable.Lookup(
                    "00:11:32:AA:BB:CC", out string nas, out VendorCategory nasCategory)
                && nas == "Synology"
                && nasCategory == VendorCategory.Storage);
            Check("U-12 Cisco OUI is network",
                OuiVendorTable.Lookup(
                    "00:1B:0C:AA:BB:CC", out string cisco, out VendorCategory ciscoCategory)
                && cisco == "Cisco"
                && ciscoCategory == VendorCategory.Network);
            Check("U-12 Epson OUI is a printer",
                OuiVendorTable.Lookup(
                    "00:00:48:AA:BB:CC", out string epson, out VendorCategory epsonCategory)
                && epson == "Epson"
                && epsonCategory == VendorCategory.Printer);
            Check("U-12 unknown OUI is not vendored",
                !OuiVendorTable.Lookup("02:00:00:00:00:01", out _, out _));
            Check("U-12 MAC separators are ignored",
                OuiVendorTable.Normalize("00-0c-29-aa-bb-cc") == "000C29");
            Check("U-12 malformed MAC is rejected",
                OuiVendorTable.Normalize("00:0C:2Z:AA") == string.Empty);
        }

        private static void CheckNetBiosPackets()
        {
            byte[] query = NetBiosProbe.BuildRequest();

            Check("U-13 NBSTAT query is 50 bytes", query.Length == 50);
            Check("U-13 NBSTAT name length is 0x20", query[12] == 0x20);
            Check("U-13 NBSTAT name is the wildcard",
                query[13] == (byte)'C' && query[14] == (byte)'K');
            Check("U-13 NBSTAT type is 0x21",
                query[46] == 0x00 && query[47] == 0x21);
        }

        private static void CheckNetBiosParsing()
        {
            byte[] reply = BuildNetBiosReply();

            bool parsed = NetBiosProbe.TryParse(
                reply,
                out string name,
                out string domain,
                out bool domainController,
                out bool fileServer);

            Check("U-14 parses a node status reply", parsed);
            Check("U-14 finds the computer name", name == "NAS01");
            Check("U-14 finds the workgroup/domain", domain == "WORKGROUP");
            Check("U-14 detects a domain controller", domainController);
            Check("U-14 detects a file server", fileServer);
            Check("U-14 rejects a short packet",
                !NetBiosProbe.TryParse(new byte[10], out _, out _, out _, out _));
            Check("U-14 rejects zero answers",
                !NetBiosProbe.TryParse(new byte[50], out _, out _, out _, out _));
        }

        private static void CheckClassifier()
        {
            HostFingerprint windows = new HostFingerprint
            {
                Pingable = true,
                Ttl = 128,
                SmbOpen = true,
                GotTime = true,
                TimeViaSmb = true
            };
            windows.OpenPorts.Add(139);
            windows.OpenPorts.Add(3389);

            SystemClassification win = SystemClassifier.Classify(windows);
            Check("U-15 Windows signals give Windows", win.Label == "Windows");
            Check("U-15 Windows confidence is high", win.Confidence == Confidence.High);
            Check("U-15 evidence names the OS signals",
                win.Evidence.Contains("TTL 128"));

            windows.SmbDomainController = true;
            SystemClassification dc = SystemClassifier.Classify(windows);
            Check("U-15 DC flag gives Windows Server (DC)",
                dc.Label == "Windows Server (DC)");

            HostFingerprint linux = new HostFingerprint { Pingable = true, Ttl = 64 };
            linux.OpenPorts.Add(22);
            linux.OpenPorts.Add(80);
            SystemClassification linuxResult = SystemClassifier.Classify(linux);
            Check("U-15 SSH + TTL 64 gives Linux/Unix",
                linuxResult.Label == "Linux/Unix");

            HostFingerprint printer = new HostFingerprint
            {
                Pingable = true,
                Ttl = 64,
                MacVendor = "Epson",
                VendorCategory = VendorCategory.Printer
            };
            printer.OpenPorts.Add(9100);
            SystemClassification printerResult = SystemClassifier.Classify(printer);
            Check("U-15 printer OUI gives Printer (Epson)",
                printerResult.Label == "Printer (Epson)");

            HostFingerprint network = new HostFingerprint
            {
                Pingable = true,
                Ttl = 255,
                MacVendor = "Cisco",
                VendorCategory = VendorCategory.Network
            };
            network.OpenPorts.Add(23);
            network.OpenPorts.Add(80);
            SystemClassification networkResult = SystemClassifier.Classify(network);
            Check("U-15 network OUI gives Network device (Cisco)",
                networkResult.Label == "Network device (Cisco)");

            HostFingerprint nas = new HostFingerprint
            {
                Pingable = true,
                Ttl = 64,
                SmbOpen = true,
                MacVendor = "Synology",
                VendorCategory = VendorCategory.Storage
            };
            SystemClassification nasResult = SystemClassifier.Classify(nas);
            Check("U-15 storage OUI gives NAS (Synology)",
                nasResult.Label == "NAS (Synology)");

            HostFingerprint vm = new HostFingerprint
            {
                Pingable = true,
                Ttl = 128,
                SmbOpen = true,
                MacVendor = "VMware",
                VendorCategory = VendorCategory.VirtualMachine
            };
            SystemClassification vmResult = SystemClassifier.Classify(vm);
            Check("U-15 VM + Windows signals gives Windows (VM)",
                vmResult.Label == "Windows (VM)");

            HostFingerprint smbOnly = new HostFingerprint
            {
                Pingable = true,
                Ttl = 64,
                SmbOpen = true
            };
            SystemClassification smbResult = SystemClassifier.Classify(smbOnly);
            Check("U-15 SMB without OS signals gives SMB device",
                smbResult.Label == "SMB device");

            HostFingerprint empty = new HostFingerprint();
            Check("U-15 no evidence gives Unknown",
                SystemClassifier.Classify(empty).Label == "Unknown");
        }

        private static void CheckHostDetailsModel()
        {
            Check("U-21 PENDING rows have no details window",
                !HostDetailsModel.IsMeasured(HostStatus.Pending));
            Check("U-21 SCANNING rows have no details window",
                !HostDetailsModel.IsMeasured(HostStatus.Scanning));
            Check("U-21 measured rows open the details window",
                HostDetailsModel.IsMeasured(HostStatus.Ok));

            HostResult host = new HostResult("200.200.200.14")
            {
                Status = HostStatus.Drift,
                Pingable = true,
                RttMs = 12,
                RemoteLocal = new DateTime(2026, 12, 14, 12, 34, 56),
                RemoteUtc = new DateTime(2026, 12, 14, 5, 34, 56),
                DriftSeconds = 12.5,
                Message = "NetRemoteTOD / SMB (445)",
                CheckedAt = new DateTime(2026, 12, 14, 12, 35, 2)
            };
            host.Fingerprint.Ttl = 128;
            host.Fingerprint.OpenPorts.Add(139);
            host.Fingerprint.OpenPorts.Add(445);
            host.Fingerprint.MacAddress = "AA-BB-CC-DD-EE-01";
            host.Fingerprint.MacVendor = "Intel";
            host.Fingerprint.NetBiosName = "PC-01";
            host.Fingerprint.NetBiosDomain = "PLANT";
            host.Fingerprint.SmbName = "PC-01";
            host.Fingerprint.SmbVersionMajor = 6;
            host.Fingerprint.SmbVersionMinor = 1;
            host.Classification = SystemClassifier.Classify(host.Fingerprint);

            List<HostDetailsModel.Section> sections =
                HostDetailsModel.Build(host, new HostNameEntry("CR-1", true));

            Check("U-21 always four sections", sections.Count == 4);
            Check("U-21 section titles",
                sections[0].Title == "Identity"
                && sections[1].Title == "Reachability"
                && sections[2].Title == "Time"
                && sections[3].Title == "Identification");
            Check("U-21 identity values",
                DetailsValue(sections, "IP") == "200.200.200.14"
                && DetailsValue(sections, "Hostname") == "CR-1"
                && DetailsValue(sections, "Control-room PC") == "yes"
                && DetailsValue(sections, "Status") == "DRIFT");
            Check("U-21 reachability values",
                DetailsValue(sections, "Ping") == "Online (12 ms)"
                && DetailsValue(sections, "TTL") == "128"
                && DetailsValue(sections, "Last status/sync check") == "2026-12-14 12:35:02");
            Check("U-21 time values",
                DetailsValue(sections, "Remote time (local)") == "2026-12-14 12:34:56"
                && DetailsValue(sections, "Remote time (UTC)") == "2026-12-14 05:34:56"
                && DetailsValue(sections, "Drift") == "+12.5 s"
                && DetailsValue(sections, "Time source") == "NetRemoteTOD / SMB (445)");
            Check("U-21 identification values",
                DetailsValue(sections, "MAC") == "AA-BB-CC-DD-EE-01 (Intel)"
                && DetailsValue(sections, "Open ports") == "139, 445"
                && DetailsValue(sections, "NetBIOS") == "PC-01 / PLANT"
                && DetailsValue(sections, "SMB") == "PC-01 / OS 6.1");

            HostResult bare = new HostResult("200.200.200.20") { Status = HostStatus.Unreachable };
            List<HostDetailsModel.Section> bareSections = HostDetailsModel.Build(bare, null);
            Check("U-21 unmeasured fields show a dash",
                DetailsValue(bareSections, "Hostname") == "(not set)"
                && DetailsValue(bareSections, "Remote time (UTC)") == "-"
                && DetailsValue(bareSections, "Drift") == "-"
                && DetailsValue(bareSections, "Open ports") == "-"
                && DetailsValue(bareSections, "SMB") == "-");
            Check("U-21 absent fingerprint does not throw",
                HostDetailsModel.Build(new HostResult("200.200.200.21") { Fingerprint = null }, null).Count == 4);

            string clipboard = HostDetailsModel.ToPlainText(sections);
            Check("U-21 clipboard text keeps sections and values",
                clipboard.Contains("Time")
                && clipboard.Contains("Time source: NetRemoteTOD / SMB (445)")
                && clipboard.Contains("IP: 200.200.200.14"));
            Check("U-21 window title names the host",
                HostDetailsModel.WindowTitle(host) == "Host details - 200.200.200.14");
        }

        private static string DetailsValue(List<HostDetailsModel.Section> sections, string label)
        {
            foreach (HostDetailsModel.Section section in sections)
            {
                foreach (HostDetailsModel.Field field in section.Fields)
                {
                    if (field.Label == label)
                    {
                        return field.Value;
                    }
                }
            }

            return null;
        }

        private static void CheckArpSubnet()
        {
            Check("U-16 same /24 is on-link",
                ArpProbe.IsInSameSubnet(
                    "200.200.200.10", "200.200.200.1", "255.255.255.0"));
            Check("U-16 other /24 is off-link",
                !ArpProbe.IsInSameSubnet(
                    "200.200.201.10", "200.200.200.1", "255.255.255.0"));
            Check("U-16 invalid mask is off-link",
                !ArpProbe.IsInSameSubnet(
                    "200.200.200.10", "200.200.200.1", "not-a-mask"));
            Check("U-16 loopback is on-link",
                ArpProbe.IsInSameSubnet("127.0.0.1", "127.0.0.1", "255.0.0.0"));
        }

        private static void CheckPingLoopback()
        {
            Stopwatch watch = Stopwatch.StartNew();
            bool up = PingProbe.TryPing("127.0.0.1", out int rtt, out int ttl);
            watch.Stop();

            Check("ping loopback succeeds", up);
            Check("ping loopback reports RTT", up && rtt >= 0);
            Check("ping loopback reports a TTL", up && ttl > 0);
            Console.WriteLine(
                string.Format("     ping 127.0.0.1: up={0}, rtt={1} ms, ttl={2}, {3} ms total",
                    up, rtt, ttl, watch.ElapsedMilliseconds));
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

        private static void CheckPortScanLoopback()
        {
            Stopwatch watch = Stopwatch.StartNew();
            List<int> open = PortScanProbe.Scan(
                "127.0.0.1", new[] { 1, 2, 3 }, 500, CancellationToken.None);
            watch.Stop();

            Check("U-17 port scan honours its budget",
                watch.ElapsedMilliseconds < ProbeBudgetMs);
            Check("U-17 closed ports are not open", open.Count == 0);
            Console.WriteLine(
                string.Format("     port scan 127.0.0.1: {0} open, {1} ms total",
                    open.Count, watch.ElapsedMilliseconds));
        }

        private static void CheckNetBiosLoopback()
        {
            Stopwatch watch = Stopwatch.StartNew();
            bool answered = NetBiosProbe.TryQuery(
                "127.0.0.1",
                CancellationToken.None,
                out string name,
                out string domain,
                out bool domainController,
                out bool fileServer);
            watch.Stop();

            Check("U-18 NBSTAT loopback fails fast", watch.ElapsedMilliseconds < 2000);
            Console.WriteLine(
                string.Format("     NBSTAT 127.0.0.1: answered={0}, name='{1}', domain='{2}', dc={3}, file={4}, {5} ms",
                    answered, name, domain, domainController, fileServer, watch.ElapsedMilliseconds));
        }

        private static void CheckSmbServerInfoLoopback()
        {
            Stopwatch watch = Stopwatch.StartNew();
            bool ok = SmbServerInfo.TryGet(
                "127.0.0.1",
                CancellationToken.None,
                out string name,
                out int major,
                out int minor,
                out bool domainController,
                out bool printServer,
                out bool timeSource);
            watch.Stop();

            Check("U-19 SMB server info returns within budget",
                watch.ElapsedMilliseconds < ProbeBudgetMs);
            Console.WriteLine(
                string.Format("     NetServerGetInfo 127.0.0.1: ok={0}, name='{1}', os={2}.{3}, dc={4}, print={5}, time={6}, {7} ms",
                    ok, name, major, minor, domainController, printServer, timeSource,
                    watch.ElapsedMilliseconds));
        }

        private static void CheckArpLoopback()
        {
            Stopwatch watch = Stopwatch.StartNew();
            bool ok = ArpProbe.TryGetMac("127.0.0.1", CancellationToken.None, out string mac);
            watch.Stop();

            Check("U-20 ARP loopback returns within budget",
                watch.ElapsedMilliseconds < ProbeBudgetMs);
            Console.WriteLine(
                string.Format("     SendARP 127.0.0.1: ok={0}, mac='{1}', {2} ms total",
                    ok, mac, watch.ElapsedMilliseconds));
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

        private static void CheckScannerIdentifyLoopback()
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

            watch.Stop();

            Check("identification scan finishes", finished);
            Check("identification scan returns a result", captured != null);
            if (captured == null)
            {
                return;
            }

            Check("identification records the ping TTL", captured.Fingerprint.Ttl.HasValue);
            Check("identification records a classification",
                captured.Classification != null
                && captured.Classification.Label.Length > 0);
            Check("identification stays within budget", watch.ElapsedMilliseconds < 15000);

            Console.WriteLine(string.Format(
                "     identify 127.0.0.1: type={0} ({1}), ttl={2}, ports={3}, {4} ms",
                captured.Classification.Label,
                captured.Classification.Confidence,
                captured.Fingerprint.Ttl.HasValue
                    ? captured.Fingerprint.Ttl.Value.ToString()
                    : "n/a",
                captured.Fingerprint.OpenPorts.Count,
                watch.ElapsedMilliseconds));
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

            // The first batch of scans warms up the thread pool, the RPC cache
            // and the identification probes (sockets, SendARP, NetServerGetInfo),
            // which now always run for responsive hosts. Measured: +61 handles
            // over the first 50 scans, then flat. A real leak keeps growing, so
            // this guards against one handle or more per scan without chasing
            // the one-time warmup.
            Check("N-03 handle count reaches steady state", handlesAfter - handlesMid <= 30);
            Check("N-03 total handle growth stays bounded", handlesAfter - handlesBefore <= 90);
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

        private static byte[] BuildNetBiosReply()
        {
            List<byte> packet = new List<byte>();
            packet.AddRange(new byte[12]);
            packet[5] = 1;   // QDCOUNT
            packet[7] = 1;   // ANCOUNT

            // Question: wildcard "*" as a node-status name.
            packet.Add(0x20);
            for (int i = 0; i < 16; i++)
            {
                byte value = i == 0 ? (byte)'*' : (byte)0;
                packet.Add((byte)('A' + (value >> 4)));
                packet.Add((byte)('A' + (value & 0x0F)));
            }

            packet.Add(0x00);
            packet.Add(0x00);
            packet.Add(0x21);   // NBSTAT
            packet.Add(0x00);
            packet.Add(0x01);   // class IN

            // Answer name is a pointer to the question name at offset 12.
            packet.Add(0xC0);
            packet.Add(0x0C);
            packet.Add(0x00);
            packet.Add(0x21);
            packet.Add(0x00);
            packet.Add(0x01);
            packet.AddRange(new byte[4]);   // TTL
            packet.Add(0x00);
            packet.Add(0x49);               // RDLENGTH = 1 + 4 * 18
            packet.Add(4);                  // entries

            AddNetBiosEntry(packet, "NAS01", 0x00, false);
            AddNetBiosEntry(packet, "WORKGROUP", 0x00, true);
            AddNetBiosEntry(packet, "WORKGROUP", 0x1C, true);
            AddNetBiosEntry(packet, "NAS01", 0x20, false);
            return packet.ToArray();
        }

        private static void AddNetBiosEntry(
            List<byte> packet,
            string name,
            int suffix,
            bool group)
        {
            for (int i = 0; i < 15; i++)
            {
                packet.Add(i < name.Length ? (byte)name[i] : (byte)0);
            }

            packet.Add((byte)suffix);
            packet.Add(group ? (byte)0x80 : (byte)0x00);
            packet.Add(0x00);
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
