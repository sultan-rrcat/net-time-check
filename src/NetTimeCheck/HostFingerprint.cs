using System.Collections.Generic;

namespace NetTimeCheck
{
    /// <summary>What the MAC vendor table says a device most likely is.</summary>
    public enum VendorCategory
    {
        Unknown,
        Computer,
        Network,
        Printer,
        Storage,
        VirtualMachine
    }

    /// <summary>
    /// Evidence collected about one host. The free signals (TTL, SMB, time
    /// source) are always filled; the other fields come from the extra
    /// identification probes that run for hosts that answered.
    /// This type is a plain data holder so the classifier stays pure and easy to
    /// check in learn/Verify.
    /// </summary>
    public class HostFingerprint
    {
        public bool Pingable { get; set; }
        public int? Ttl { get; set; }
        public bool SmbOpen { get; set; }
        public List<int> OpenPorts { get; } = new List<int>();
        public bool GotTime { get; set; }
        public bool TimeViaSmb { get; set; }

        public string NetBiosName { get; set; } = string.Empty;
        public string NetBiosDomain { get; set; } = string.Empty;
        public bool NetBiosDomainController { get; set; }
        public bool NetBiosFileServer { get; set; }

        public string SmbName { get; set; } = string.Empty;
        public int SmbVersionMajor { get; set; }
        public int SmbVersionMinor { get; set; }
        public bool SmbDomainController { get; set; }
        public bool SmbPrintServer { get; set; }
        public bool SmbTimeSource { get; set; }

        public string MacAddress { get; set; } = string.Empty;
        public string MacVendor { get; set; } = string.Empty;
        public VendorCategory VendorCategory { get; set; }
    }
}
