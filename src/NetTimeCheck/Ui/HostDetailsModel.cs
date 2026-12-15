using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NetTimeCheck
{
    /// <summary>
    /// Builds the structured content of the host details window as plain
    /// label/value sections. Pure: no WinForms, no I/O, so tests\Verify can
    /// check it and the window stays a dumb renderer.
    /// </summary>
    public static class HostDetailsModel
    {
        /// <summary>Display-only mark for control-room PCs; the flag lives in hostnames.json.</summary>
        public const string ControlRoomMarker = "*";

        private const string EmptyValue = "-";
        private const string None = "none";
        private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";
        private const string DriftFormat = "+0.0;-0.0;0.0";

        /// <summary>
        /// True once the host has a measured result. PENDING rows have nothing
        /// to show yet and SCANNING rows are mid-flight, so neither opens the
        /// details window.
        /// </summary>
        public static bool IsMeasured(HostStatus status)
        {
            return status != HostStatus.Pending && status != HostStatus.Scanning;
        }

        public static string WindowTitle(HostResult result)
        {
            return "Host details - " + (result != null ? result.Ip : EmptyValue);
        }

        /// <summary>
        /// The whole window content, in display order. Always the same four
        /// sections, so the operator finds a value in the same place for every
        /// host; missing values are shown as "-".
        /// </summary>
        public static List<Section> Build(HostResult result, HostNameEntry entry)
        {
            List<Section> sections = new List<Section>();
            if (result == null)
            {
                return sections;
            }

            HostFingerprint fingerprint = result.Fingerprint ?? new HostFingerprint();
            SystemClassification classification = result.Classification;
            bool controlRoom = entry != null && entry.ControlRoom;

            Section identity = new Section("Identity");
            identity.Add("IP", result.Ip);
            identity.Add("Hostname", entry != null && entry.Name.Length > 0 ? entry.Name : "(not set)");
            identity.Add("Control-room PC", controlRoom ? "yes" : "no");
            identity.Add("Status", StatusText(result.Status));
            sections.Add(identity);

            Section reachability = new Section("Reachability");
            reachability.Add("Ping", PingText(result));
            reachability.Add("TTL", fingerprint.Ttl.HasValue
                ? fingerprint.Ttl.Value.ToString(CultureInfo.InvariantCulture)
                : EmptyValue);
            reachability.Add("Last status/sync check", DateText(result.CheckedAt));
            sections.Add(reachability);

            Section time = new Section("Time");
            time.Add("Remote time (local)", DateText(result.RemoteLocal));
            time.Add("Remote time (UTC)", DateText(result.RemoteUtc));
            time.Add("Drift", DriftText(result.DriftSeconds));
            time.Add("Time source", string.IsNullOrEmpty(result.Message) ? None : result.Message);
            sections.Add(time);

            Section identification = new Section("Identification");
            identification.Add("System type", classification != null ? classification.Label : "Unknown");
            identification.Add("Confidence", ConfidenceText(
                classification != null ? classification.Confidence : Confidence.Low));
            identification.Add("Evidence",
                classification != null && classification.Evidence.Length > 0
                    ? classification.Evidence
                    : None);
            identification.Add("MAC", MacText(fingerprint));
            identification.Add("Open ports",
                fingerprint.OpenPorts.Count > 0 ? JoinPorts(fingerprint.OpenPorts) : EmptyValue);
            identification.Add("NetBIOS", NetBiosText(fingerprint));
            identification.Add("SMB", SmbText(fingerprint));
            sections.Add(identification);

            return sections;
        }

        /// <summary>Clipboard form of the sections; the window's Copy all button uses it.</summary>
        public static string ToPlainText(List<Section> sections)
        {
            StringBuilder text = new StringBuilder();
            if (sections == null)
            {
                return string.Empty;
            }

            foreach (Section section in sections)
            {
                text.AppendLine(section.Title);
                foreach (Field field in section.Fields)
                {
                    text.Append("  ").Append(field.Label).Append(": ").AppendLine(field.Value);
                }

                text.AppendLine();
            }

            return text.ToString().TrimEnd();
        }

        public static string StatusText(HostStatus status)
        {
            switch (status)
            {
                case HostStatus.Ok:
                    return "OK";
                case HostStatus.Drift:
                    return "DRIFT";
                case HostStatus.PingOnly:
                    return "PING ONLY";
                case HostStatus.AccessDenied:
                    return "ACCESS DENIED";
                case HostStatus.Unreachable:
                    return "UNREACHABLE";
                case HostStatus.Error:
                    return "ERROR";
                case HostStatus.Scanning:
                    return "SCANNING";
                default:
                    return "PENDING";
            }
        }

        public static string PingText(HostResult result)
        {
            if (result == null || !result.Pingable)
            {
                return "Offline";
            }

            return result.RttMs.HasValue
                ? "Online (" + result.RttMs.Value.ToString(CultureInfo.InvariantCulture) + " ms)"
                : "Online";
        }

        public static string ConfidenceText(Confidence confidence)
        {
            switch (confidence)
            {
                case Confidence.High:
                    return "high";
                case Confidence.Medium:
                    return "medium";
                default:
                    return "low";
            }
        }

        public static string JoinPorts(List<int> ports)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < ports.Count; i++)
            {
                if (i > 0)
                {
                    text.Append(", ");
                }

                text.Append(ports[i].ToString(CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }

        private static string DateText(DateTime? value)
        {
            return value.HasValue
                ? value.Value.ToString(TimeFormat, CultureInfo.InvariantCulture)
                : EmptyValue;
        }

        private static string DriftText(double? seconds)
        {
            return seconds.HasValue
                ? seconds.Value.ToString(DriftFormat, CultureInfo.InvariantCulture) + " s"
                : EmptyValue;
        }

        private static string MacText(HostFingerprint fingerprint)
        {
            if (fingerprint.MacAddress.Length == 0)
            {
                return EmptyValue;
            }

            return fingerprint.MacVendor.Length > 0
                ? fingerprint.MacAddress + " (" + fingerprint.MacVendor + ")"
                : fingerprint.MacAddress;
        }

        private static string NetBiosText(HostFingerprint fingerprint)
        {
            List<string> parts = new List<string>();
            if (fingerprint.NetBiosName.Length > 0)
            {
                parts.Add(fingerprint.NetBiosName);
            }

            if (fingerprint.NetBiosDomain.Length > 0)
            {
                parts.Add(fingerprint.NetBiosDomain);
            }

            if (fingerprint.NetBiosDomainController)
            {
                parts.Add("domain controller");
            }

            if (fingerprint.NetBiosFileServer)
            {
                parts.Add("file server");
            }

            return parts.Count > 0 ? string.Join(" / ", parts.ToArray()) : EmptyValue;
        }

        private static string SmbText(HostFingerprint fingerprint)
        {
            if (fingerprint.SmbName.Length == 0)
            {
                return EmptyValue;
            }

            List<string> parts = new List<string>();
            parts.Add(fingerprint.SmbName);
            parts.Add("OS " + fingerprint.SmbVersionMajor.ToString(CultureInfo.InvariantCulture)
                + "." + fingerprint.SmbVersionMinor.ToString(CultureInfo.InvariantCulture));

            if (fingerprint.SmbDomainController)
            {
                parts.Add("domain controller");
            }

            if (fingerprint.SmbTimeSource)
            {
                parts.Add("time source");
            }

            if (fingerprint.SmbPrintServer)
            {
                parts.Add("print server");
            }

            return string.Join(" / ", parts.ToArray());
        }

        /// <summary>One titled group of label/value rows in the details window.</summary>
        public sealed class Section
        {
            public Section(string title)
            {
                Title = title;
                Fields = new List<Field>();
            }

            public string Title { get; }
            public List<Field> Fields { get; }

            internal void Add(string label, string value)
            {
                Fields.Add(new Field(label, string.IsNullOrEmpty(value) ? EmptyValue : value));
            }
        }

        /// <summary>One label/value pair; the value is display-only text.</summary>
        public sealed class Field
        {
            public Field(string label, string value)
            {
                Label = label;
                Value = value;
            }

            public string Label { get; }
            public string Value { get; }
        }
    }
}
