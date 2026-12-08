using System.Globalization;
using System.Text;

namespace NetTimeCheck
{
    /// <summary>
    /// Pure rule engine that turns fingerprint evidence into the approximate
    /// System Type shown to the operator. It is deliberately conservative: when
    /// the evidence is weak it returns a low-confidence label or "Unknown"
    /// instead of guessing "Windows" from SMB alone.
    ///
    /// No I/O, no sockets, no UI: learn/Verify can exercise every branch.
    /// </summary>
    public static class SystemClassifier
    {
        /// <summary>
        /// Buckets a reply TTL to the initial TTL it most likely started at.
        /// On a flat /24 the decrement is 0-1; a routed reply lowers confidence
        /// but the bucket still points at the right OS family.
        /// </summary>
        public static int TtlClass(int? ttl)
        {
            if (!ttl.HasValue || ttl.Value <= 0)
            {
                return 0;
            }

            if (ttl.Value <= 64)
            {
                return 64;
            }

            if (ttl.Value <= 128)
            {
                return 128;
            }

            return 255;
        }

        public static SystemClassification Classify(HostFingerprint fingerprint)
        {
            if (fingerprint == null)
            {
                return new SystemClassification("Unknown", Confidence.Low, "No evidence");
            }

            bool anyResponse = fingerprint.Pingable
                || fingerprint.SmbOpen
                || fingerprint.OpenPorts.Count > 0
                || fingerprint.GotTime;
            if (!anyResponse)
            {
                return new SystemClassification("Unknown", Confidence.Low, "No response");
            }

            int ttlClass = TtlClass(fingerprint.Ttl);
            bool windowsTtl = ttlClass == 128;
            bool unixTtl = ttlClass == 64;
            bool networkTtl = ttlClass == 255;

            bool ssh = HasPort(fingerprint, 22);
            bool telnet = HasPort(fingerprint, 23);
            bool web = HasPort(fingerprint, 80) || HasPort(fingerprint, 443);
            bool netbios = HasPort(fingerprint, 139);
            bool rdp = HasPort(fingerprint, 3389);
            bool jetdirect = HasPort(fingerprint, 9100);

            bool vm = fingerprint.VendorCategory == VendorCategory.VirtualMachine;
            bool printerVendor = fingerprint.VendorCategory == VendorCategory.Printer;
            bool storageVendor = fingerprint.VendorCategory == VendorCategory.Storage;
            bool networkVendor = fingerprint.VendorCategory == VendorCategory.Network;

            bool hasNetBios = HasText(fingerprint.NetBiosName);
            bool smbReportedWindows = fingerprint.SmbVersionMajor >= 6;
            bool domainController = fingerprint.SmbDomainController
                || fingerprint.NetBiosDomainController;

            // A printer or storage OUI is stronger evidence than an OS hint:
            // those devices often expose SMB and web ports too.
            if (printerVendor || (jetdirect && !windowsTtl && !rdp))
            {
                return Printer(fingerprint, printerVendor, jetdirect);
            }

            if (storageVendor)
            {
                return new SystemClassification(
                    "NAS" + VendorSuffix(fingerprint.MacVendor),
                    Confidence.High,
                    Evidence(fingerprint, "storage vendor"));
            }

            if (fingerprint.SmbOpen && domainController
                && (windowsTtl || hasNetBios || smbReportedWindows || rdp || netbios))
            {
                int dcSignals = 1
                    + (windowsTtl ? 1 : 0)
                    + (hasNetBios ? 1 : 0)
                    + (smbReportedWindows ? 1 : 0)
                    + (rdp || netbios ? 1 : 0);
                return new SystemClassification(
                    vm ? "Windows Server (DC, VM)" : "Windows Server (DC)",
                    ConfidenceFrom(dcSignals),
                    Evidence(fingerprint, "domain controller"));
            }

            if (fingerprint.SmbOpen)
            {
                if (windowsTtl || smbReportedWindows || rdp || netbios || hasNetBios)
                {
                    int signals = (windowsTtl ? 1 : 0)
                        + (smbReportedWindows ? 1 : 0)
                        + (rdp ? 1 : 0)
                        + (netbios ? 1 : 0)
                        + (hasNetBios ? 1 : 0)
                        + (fingerprint.TimeViaSmb ? 1 : 0);
                    return new SystemClassification(
                        vm ? "Windows (VM)" : "Windows",
                        ConfidenceFrom(signals),
                        Evidence(fingerprint, "SMB and Windows signals"));
                }

                if (unixTtl && ssh)
                {
                    return Linux(fingerprint, vm, "SMB and SSH with TTL 64");
                }

                return new SystemClassification(
                    vm ? "SMB device (VM)" : "SMB device",
                    Confidence.Low,
                    Evidence(fingerprint, "SMB only"));
            }

            if (networkVendor || (networkTtl && (telnet || !ssh)))
            {
                int signals = (networkVendor ? 1 : 0)
                    + (networkTtl ? 1 : 0)
                    + (telnet ? 1 : 0);
                return new SystemClassification(
                    "Network device" + VendorSuffix(fingerprint.MacVendor),
                    ConfidenceFrom(signals),
                    Evidence(fingerprint, "network device signals"));
            }

            if (ssh || (unixTtl && web))
            {
                return Linux(fingerprint, vm, "SSH or Linux-style web ports");
            }

            if (fingerprint.GotTime && fingerprint.TimeViaSmb)
            {
                return new SystemClassification(
                    vm ? "Windows (VM)" : "Windows",
                    Confidence.Low,
                    Evidence(fingerprint, "NetRemoteTOD answered"));
            }

            if (windowsTtl)
            {
                return new SystemClassification(
                    vm ? "Windows (VM)" : "Windows",
                    Confidence.Low,
                    Evidence(fingerprint, "TTL 128 only"));
            }

            if (unixTtl)
            {
                return Linux(fingerprint, vm, "TTL 64 only");
            }

            if (fingerprint.GotTime && !fingerprint.TimeViaSmb)
            {
                return new SystemClassification(
                    vm ? "Linux (VM)" : "Linux/Unix",
                    Confidence.Low,
                    Evidence(fingerprint, "NTP only"));
            }

            return new SystemClassification(
                "Unknown",
                Confidence.Low,
                Evidence(fingerprint, "no distinguishing evidence"));
        }

        private static SystemClassification Linux(
            HostFingerprint fingerprint,
            bool vm,
            string headline)
        {
            int signals = (TtlClass(fingerprint.Ttl) == 64 ? 1 : 0)
                + (HasPort(fingerprint, 22) ? 1 : 0)
                + ((HasPort(fingerprint, 80) || HasPort(fingerprint, 443)) ? 1 : 0)
                + (fingerprint.SmbOpen ? 1 : 0);

            return new SystemClassification(
                vm ? "Linux (VM)" : "Linux/Unix",
                ConfidenceFrom(signals),
                Evidence(fingerprint, headline));
        }

        private static SystemClassification Printer(
            HostFingerprint fingerprint,
            bool printerVendor,
            bool jetdirect)
        {
            int signals = (printerVendor ? 2 : 0) + (jetdirect ? 1 : 0);
            return new SystemClassification(
                "Printer" + VendorSuffix(fingerprint.MacVendor),
                ConfidenceFrom(signals),
                Evidence(fingerprint, "printer signals"));
        }

        private static Confidence ConfidenceFrom(int signals)
        {
            if (signals >= 3)
            {
                return Confidence.High;
            }

            if (signals == 2)
            {
                return Confidence.Medium;
            }

            return Confidence.Low;
        }

        private static bool HasPort(HostFingerprint fingerprint, int port)
        {
            return fingerprint.OpenPorts.Contains(port);
        }

        private static bool HasText(string value)
        {
            return !string.IsNullOrEmpty(value);
        }

        private static string VendorSuffix(string vendor)
        {
            return HasText(vendor) ? " (" + vendor + ")" : string.Empty;
        }

        /// <summary>Compact one-line evidence for the details panel.</summary>
        private static string Evidence(HostFingerprint fingerprint, string headline)
        {
            StringBuilder builder = new StringBuilder();
            builder.Append(headline);

            if (fingerprint.Ttl.HasValue)
            {
                builder.Append(" · TTL ")
                    .Append(fingerprint.Ttl.Value.ToString(CultureInfo.InvariantCulture));
            }

            if (HasText(fingerprint.MacVendor))
            {
                builder.Append(" · ").Append(fingerprint.MacVendor);
            }

            if (HasText(fingerprint.MacAddress))
            {
                builder.Append(" · MAC ").Append(fingerprint.MacAddress);
            }

            if (fingerprint.OpenPorts.Count > 0)
            {
                builder.Append(" · ports ");
                for (int i = 0; i < fingerprint.OpenPorts.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(',');
                    }

                    builder.Append(fingerprint.OpenPorts[i]
                        .ToString(CultureInfo.InvariantCulture));
                }
            }

            if (HasText(fingerprint.NetBiosName))
            {
                builder.Append(" · NB ").Append(fingerprint.NetBiosName);
            }

            if (HasText(fingerprint.SmbName))
            {
                builder.Append(" · SMB ")
                    .Append(fingerprint.SmbVersionMajor.ToString(CultureInfo.InvariantCulture))
                    .Append('.')
                    .Append(fingerprint.SmbVersionMinor.ToString(CultureInfo.InvariantCulture));
            }

            if (fingerprint.GotTime)
            {
                builder.Append(fingerprint.TimeViaSmb ? " · NetRemoteTOD" : " · NTP");
            }

            if (!fingerprint.DeepIdentify)
            {
                builder.Append(" · deep identify off");
            }

            return builder.ToString();
        }
    }
}
