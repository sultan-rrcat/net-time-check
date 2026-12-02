using System;

namespace NetTimeCheck
{
    public enum HostStatus
    {
        Pending,
        Scanning,
        Ok,
        Drift,
        PingOnly,
        AccessDenied,
        Unreachable,
        Error
    }

    public enum DeviceKind
    {
        Unknown,
        Windows,
        Other
    }

    /// <summary>
    /// One row of the scan: everything the grid shows about a single host.
    /// Nullable members mean "not measured yet"; a live result always fills the
    /// fields its status depends on.
    /// </summary>
    public class HostResult
    {
        public HostResult(string ip)
        {
            Ip = ip;
            Hostname = string.Empty;
            Message = string.Empty;
            Status = HostStatus.Pending;
            Device = DeviceKind.Unknown;
        }

        public string Ip { get; set; }
        public string Hostname { get; set; }
        public bool Pingable { get; set; }
        public int? RttMs { get; set; }
        public DeviceKind Device { get; set; }
        public DateTime? RemoteUtc { get; set; }
        public DateTime? RemoteLocal { get; set; }
        public int? TzOffsetMinutes { get; set; }
        public double? DriftSeconds { get; set; }
        public HostStatus Status { get; set; }
        public string Message { get; set; }
        public DateTime? CheckedAt { get; set; }
    }
}
