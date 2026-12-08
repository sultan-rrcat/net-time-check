using System;
using System.Threading;

namespace NetTimeCheck
{
    /// <summary>
    /// One scan of a set of addresses. A new Scanner is created per scan so a
    /// stopped scan can never block the next one: its workers wind down on their
    /// own while a fresh instance starts.
    /// </summary>
    public sealed class Scanner
    {
        private const int DefaultConcurrency = 64;

        // Message column labels: show which probe produced the time.
        private const string TodMessage = "NetRemoteTOD / SMB (445)";
        private const string TodNoIcmpMessage = "NetRemoteTOD / SMB (445), ICMP blocked";
        private const string NtpMessage = "NTP / UDP (123)";

        private readonly string[] _addresses;
        private readonly int _thresholdSeconds;
        private readonly bool _deepIdentify;
        private readonly Action<HostResult> _onResult;
        private readonly Action _onFinished;
        private readonly SemaphoreSlim _gate =
            new SemaphoreSlim(DefaultConcurrency, DefaultConcurrency);

        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();

        private int _remaining;
        private int _started;
        private int _finished;
        private int _accessDenied;

        public Scanner(
            string[] addresses,
            int thresholdSeconds,
            Action<HostResult> onResult,
            Action onFinished,
            bool deepIdentify = false)
        {
            _addresses = addresses;
            _thresholdSeconds = thresholdSeconds;
            _deepIdentify = deepIdentify;
            _onResult = onResult;
            _onFinished = onFinished;
            _remaining = addresses.Length;
        }

        public void Start()
        {
            if (Interlocked.Exchange(ref _started, 1) != 0)
            {
                return;
            }

            if (_addresses.Length == 0)
            {
                Complete();
                return;
            }

            foreach (string ip in _addresses)
            {
                ThreadPool.QueueUserWorkItem(state => Work((string)state), ip);
            }
        }

        /// <summary>Cancels pending work; in-flight calls finish under their own timeouts.</summary>
        public void Stop()
        {
            try
            {
                _cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Scan already finished; nothing to stop.
            }
        }

        private void Work(string ip)
        {
            bool acquired = false;
            try
            {
                _gate.Wait(_cancellation.Token);
                acquired = true;

                HostResult result = Probe(ip, _cancellation.Token);
                if (result != null && !_cancellation.IsCancellationRequested)
                {
                    _onResult(result);
                }
            }
            catch (OperationCanceledException)
            {
                // Stopped while waiting for a slot, or between pipeline steps.
            }
            catch (Exception ex)
            {
                // Top-level guard required by the threading rules: one host must
                // never take down the scan. Report it as that row's error.
                ReportFailure(ip, ex);
            }
            finally
            {
                if (acquired)
                {
                    _gate.Release();
                }

                if (Interlocked.Decrement(ref _remaining) == 0)
                {
                    Complete();
                }
            }
        }

        private void ReportFailure(string ip, Exception ex)
        {
            Logger.Error("Unexpected failure for " + ip, ex);

            if (_cancellation.IsCancellationRequested)
            {
                return;
            }

            HostResult result = new HostResult(ip)
            {
                Status = HostStatus.Error,
                Message = ex.Message,
                CheckedAt = DateTime.Now
            };
            _onResult(result);
        }

        /// <summary>The per-host pipeline; null means the scan was cancelled.</summary>
        private HostResult Probe(string ip, CancellationToken token)
        {
            HostResult result = new HostResult(ip);
            HostFingerprint fingerprint = result.Fingerprint;
            fingerprint.DeepIdentify = _deepIdentify;

            if (token.IsCancellationRequested)
            {
                return null;
            }

            bool pingable = PingProbe.TryPing(ip, token, out int rtt, out int ttl);
            result.Pingable = pingable;
            fingerprint.Pingable = pingable;
            if (pingable)
            {
                result.RttMs = rtt;
                if (ttl > 0)
                {
                    fingerprint.Ttl = ttl;
                }
            }

            if (token.IsCancellationRequested)
            {
                return null;
            }

            bool smbOpen = TcpProbe.IsOpen(ip, TcpProbe.SmbPort, token);
            fingerprint.SmbOpen = smbOpen;
            result.Device = smbOpen ? DeviceKind.Windows : DeviceKind.Other;

            if (token.IsCancellationRequested)
            {
                return null;
            }

            if (smbOpen)
            {
                QueryTod(result, token);
            }
            else
            {
                QueryNtp(result);
            }

            fingerprint.GotTime = result.RemoteUtc.HasValue;
            fingerprint.TimeViaSmb = smbOpen && result.RemoteUtc.HasValue;

            // No SMB and no time source means we know nothing about the device.
            if (!result.Pingable && !result.RemoteUtc.HasValue)
            {
                result.Device = DeviceKind.Unknown;
            }

            // Deep identify only pays for hosts that answered something; a dead
            // host skips every extra probe.
            if (_deepIdentify && (pingable || smbOpen || result.RemoteUtc.HasValue))
            {
                CollectDeepEvidence(result, token);
                if (token.IsCancellationRequested)
                {
                    return null;
                }
            }

            result.Classification = SystemClassifier.Classify(fingerprint);
            result.CheckedAt = DateTime.Now;
            return result;
        }

        /// <summary>
        /// Optional evidence probes. Every call has its own hard timeout and
        /// observes the scan token, so one silent host cannot stall the scan.
        /// </summary>
        private static void CollectDeepEvidence(HostResult result, CancellationToken token)
        {
            HostFingerprint fingerprint = result.Fingerprint;

            if (ArpProbe.TryGetMac(result.Ip, token, out string mac))
            {
                fingerprint.MacAddress = mac;
                OuiVendorTable.Lookup(mac, out string vendor, out VendorCategory category);
                fingerprint.MacVendor = vendor;
                fingerprint.VendorCategory = category;
            }

            if (token.IsCancellationRequested)
            {
                return;
            }

            foreach (int port in PortScanProbe.Scan(result.Ip, token))
            {
                fingerprint.OpenPorts.Add(port);
            }

            fingerprint.OpenPorts.Sort();

            if (token.IsCancellationRequested)
            {
                return;
            }

            if (NetBiosProbe.TryQuery(
                result.Ip,
                token,
                out string netBiosName,
                out string netBiosDomain,
                out bool netBiosDc,
                out bool netBiosFileServer))
            {
                fingerprint.NetBiosName = netBiosName;
                fingerprint.NetBiosDomain = netBiosDomain;
                fingerprint.NetBiosDomainController = netBiosDc;
                fingerprint.NetBiosFileServer = netBiosFileServer;
            }

            if (token.IsCancellationRequested)
            {
                return;
            }

            if (fingerprint.SmbOpen
                && SmbServerInfo.TryGet(
                    result.Ip,
                    token,
                    out string smbName,
                    out int major,
                    out int minor,
                    out bool smbDc,
                    out bool printServer,
                    out bool timeSource))
            {
                fingerprint.SmbName = smbName;
                fingerprint.SmbVersionMajor = major;
                fingerprint.SmbVersionMinor = minor;
                fingerprint.SmbDomainController = smbDc;
                fingerprint.SmbPrintServer = printServer;
                fingerprint.SmbTimeSource = timeSource;
            }
        }

        private void QueryTod(HostResult result, CancellationToken token)
        {
            DateTime t1 = DateTime.UtcNow;
            int code = RemoteTod.Get(result.Ip, token, out DateTime remoteUtc, out int tzOffsetMinutes);
            DateTime t4 = DateTime.UtcNow;

            if (code != 0)
            {
                result.Status = code == RemoteTod.ErrorAccessDenied
                    ? HostStatus.AccessDenied
                    : HostStatus.Error;
                result.Message = RemoteTod.DescribeError(code);

                // One line per host would mean up to 254 file writes on a subnet
                // where SMB answers but time queries are denied; the scan summary
                // reports the total instead.
                if (result.Status == HostStatus.AccessDenied)
                {
                    Interlocked.Increment(ref _accessDenied);
                }

                return;
            }

            result.RemoteUtc = remoteUtc;
            result.TzOffsetMinutes = tzOffsetMinutes;
            result.RemoteLocal = remoteUtc.AddMinutes(tzOffsetMinutes);
            ApplyDrift(result, t1, t4);
            result.Message = result.Pingable ? TodMessage : TodNoIcmpMessage;
        }

        private void QueryNtp(HostResult result)
        {
            DateTime t1 = DateTime.UtcNow;
            bool answered = NtpClient.TryQuery(result.Ip, out DateTime remoteUtc, out string error);
            DateTime t4 = DateTime.UtcNow;

            if (!answered)
            {
                result.Status = result.Pingable ? HostStatus.PingOnly : HostStatus.Unreachable;
                result.Message = result.Pingable ? "No time source" : "No reply";
                return;
            }

            // NTP carries no timezone, so RemoteLocal stays empty; the UTC column
            // is the only honest local-agnostic value we can show.
            result.RemoteUtc = remoteUtc;
            ApplyDrift(result, t1, t4);
            result.Message = NtpMessage;
        }

        private void ApplyDrift(HostResult result, DateTime t1, DateTime t4)
        {
            if (!result.RemoteUtc.HasValue)
            {
                return;
            }

            double drift = DriftMath.Compute(t1, t4, result.RemoteUtc.Value);
            result.DriftSeconds = drift;
            result.Status = DriftMath.IsAboveThreshold(drift, _thresholdSeconds)
                ? HostStatus.Drift
                : HostStatus.Ok;
        }

        private void Complete()
        {
            if (Interlocked.Exchange(ref _finished, 1) != 0)
            {
                return;
            }

            int denied = Interlocked.CompareExchange(ref _accessDenied, 0, 0);
            if (denied > 0 && !_cancellation.IsCancellationRequested)
            {
                Logger.Warn(string.Format(
                    "Scan of {0} hosts: {1} access denied by NetRemoteTOD",
                    _addresses.Length,
                    denied));
            }

            _gate.Dispose();
            _cancellation.Dispose();

            Action finished = _onFinished;
            if (finished != null)
            {
                finished();
            }
        }
    }
}
