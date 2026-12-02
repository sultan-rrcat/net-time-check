using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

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
        private const int HostnameTimeoutMs = 1000;

        private readonly string[] _addresses;
        private readonly int _thresholdSeconds;
        private readonly bool _resolveHostnames;
        private readonly Action<HostResult> _onResult;
        private readonly Action _onFinished;
        private readonly SemaphoreSlim _gate =
            new SemaphoreSlim(DefaultConcurrency, DefaultConcurrency);

        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();

        private int _remaining;
        private int _started;
        private int _finished;

        public Scanner(
            string[] addresses,
            int thresholdSeconds,
            bool resolveHostnames,
            Action<HostResult> onResult,
            Action onFinished)
        {
            _addresses = addresses;
            _thresholdSeconds = thresholdSeconds;
            _resolveHostnames = resolveHostnames;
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

            if (token.IsCancellationRequested)
            {
                return null;
            }

            bool pingable = PingProbe.TryPing(ip, out int rtt);
            result.Pingable = pingable;
            if (pingable)
            {
                result.RttMs = rtt;
            }

            if (token.IsCancellationRequested)
            {
                return null;
            }

            bool smbOpen = TcpProbe.IsOpen(ip, TcpProbe.SmbPort);
            result.Device = smbOpen ? DeviceKind.Windows : DeviceKind.Other;

            if (smbOpen)
            {
                QueryTod(result);
            }
            else
            {
                QueryNtp(result);
            }

            // No SMB and no time source means we know nothing about the device.
            if (!result.Pingable && !result.RemoteUtc.HasValue)
            {
                result.Device = DeviceKind.Unknown;
            }

            if (_resolveHostnames && (result.Pingable || result.RemoteUtc.HasValue))
            {
                result.Hostname = TryResolveHostname(ip);
            }

            result.CheckedAt = DateTime.Now;
            return result;
        }

        private void QueryTod(HostResult result)
        {
            DateTime t1 = DateTime.UtcNow;
            int code = RemoteTod.Get(result.Ip, out DateTime remoteUtc, out int tzOffsetMinutes);
            DateTime t4 = DateTime.UtcNow;

            if (code != 0)
            {
                result.Status = code == RemoteTod.ErrorAccessDenied
                    ? HostStatus.AccessDenied
                    : HostStatus.Error;
                result.Message = RemoteTod.DescribeError(code);
                return;
            }

            result.RemoteUtc = remoteUtc;
            result.TzOffsetMinutes = tzOffsetMinutes;
            result.RemoteLocal = remoteUtc.AddMinutes(tzOffsetMinutes);
            ApplyDrift(result, t1, t4);
            result.Message = result.Pingable ? "SMB" : "SMB, ICMP blocked";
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
            result.Message = "NTP";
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

        /// <summary>Reverse DNS with a hard timeout; empty on any failure.</summary>
        private static string TryResolveHostname(string ip)
        {
            try
            {
                Task<string> lookup = Task.Factory.StartNew(() => Dns.GetHostEntry(ip).HostName);
                lookup.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);

                if (!lookup.Wait(HostnameTimeoutMs))
                {
                    return string.Empty;
                }

                return lookup.Result ?? string.Empty;
            }
            catch (AggregateException)
            {
                return string.Empty;
            }
        }

        private void Complete()
        {
            if (Interlocked.Exchange(ref _finished, 1) != 0)
            {
                return;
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
