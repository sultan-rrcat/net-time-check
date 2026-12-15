using System;
using System.Collections.Generic;
using System.Text;

namespace NetTimeCheck
{
    /// <summary>
    /// Curated MAC OUI table: the ~150 prefixes most likely on an operator LAN,
    /// grouped by the device kind they usually mean. It is embedded in the exe,
    /// not downloaded, so the tool stays air-gapped safe. A curated list is
    /// deliberate: the full IEEE registry is megabytes and needs a licensing
    /// review, while this table is small enough to audit by eye.
    ///
    /// A vendor name identifies the network adapter maker, not always the system
    /// vendor, so the classifier treats it as evidence, never as proof.
    /// </summary>
    public static class OuiVendorTable
    {
        private sealed class Vendor
        {
            public Vendor(string name, VendorCategory category)
            {
                Name = name;
                Category = category;
            }

            public string Name { get; }
            public VendorCategory Category { get; }
        }

        private static readonly Dictionary<string, Vendor> Vendors =
            new Dictionary<string, Vendor>(StringComparer.Ordinal);

        static OuiVendorTable()
        {
            // Virtual machines and hypervisors.
            Add("00:05:69", "VMware", VendorCategory.VirtualMachine);
            Add("00:0C:29", "VMware", VendorCategory.VirtualMachine);
            Add("00:1C:14", "VMware", VendorCategory.VirtualMachine);
            Add("00:50:56", "VMware", VendorCategory.VirtualMachine);
            Add("00:15:5D", "Hyper-V", VendorCategory.VirtualMachine);
            Add("00:03:FF", "Virtual PC", VendorCategory.VirtualMachine);
            Add("00:16:3E", "Xen", VendorCategory.VirtualMachine);
            Add("08:00:27", "VirtualBox", VendorCategory.VirtualMachine);
            Add("52:54:00", "QEMU", VendorCategory.VirtualMachine);
            Add("00:1C:42", "Parallels", VendorCategory.VirtualMachine);

            // Network infrastructure.
            Add("00:00:0C", "Cisco", VendorCategory.Network);
            Add("00:0E:84", "Cisco", VendorCategory.Network);
            Add("00:1A:A1", "Cisco", VendorCategory.Network);
            Add("00:1B:0C", "Cisco", VendorCategory.Network);
            Add("00:1B:54", "Cisco", VendorCategory.Network);
            Add("00:1E:13", "Cisco", VendorCategory.Network);
            Add("00:1E:14", "Cisco", VendorCategory.Network);
            Add("00:1F:26", "Cisco", VendorCategory.Network);
            Add("00:1F:27", "Cisco", VendorCategory.Network);
            Add("00:22:90", "Cisco", VendorCategory.Network);
            Add("00:23:04", "Cisco", VendorCategory.Network);
            Add("00:23:05", "Cisco", VendorCategory.Network);
            Add("00:24:13", "Cisco", VendorCategory.Network);
            Add("00:24:97", "Cisco", VendorCategory.Network);
            Add("00:25:45", "Cisco", VendorCategory.Network);
            Add("00:26:0B", "Cisco", VendorCategory.Network);
            Add("00:26:51", "Cisco", VendorCategory.Network);
            Add("00:26:52", "Cisco", VendorCategory.Network);
            Add("00:0B:86", "Aruba", VendorCategory.Network);
            Add("00:1A:1E", "Aruba", VendorCategory.Network);
            Add("00:24:6C", "Aruba", VendorCategory.Network);
            Add("00:05:85", "Juniper", VendorCategory.Network);
            Add("00:12:1E", "Juniper", VendorCategory.Network);
            Add("00:19:E2", "Juniper", VendorCategory.Network);
            Add("00:1B:C0", "Juniper", VendorCategory.Network);
            Add("00:1D:B5", "Juniper", VendorCategory.Network);
            Add("00:21:59", "Juniper", VendorCategory.Network);
            Add("00:22:83", "Juniper", VendorCategory.Network);
            Add("00:23:9C", "Juniper", VendorCategory.Network);
            Add("00:24:DC", "Juniper", VendorCategory.Network);
            Add("00:26:88", "Juniper", VendorCategory.Network);
            Add("2C:6B:F5", "Juniper", VendorCategory.Network);
            Add("00:09:0F", "Fortinet", VendorCategory.Network);
            Add("00:1B:17", "Palo Alto", VendorCategory.Network);
            Add("00:1C:7F", "Check Point", VendorCategory.Network);
            Add("00:06:B1", "SonicWall", VendorCategory.Network);
            Add("00:04:96", "Extreme", VendorCategory.Network);
            Add("00:E0:2B", "Extreme", VendorCategory.Network);
            Add("00:05:1E", "Brocade", VendorCategory.Network);
            Add("00:27:F8", "Brocade", VendorCategory.Network);
            Add("00:04:0D", "Avaya", VendorCategory.Network);
            Add("00:1B:4F", "Avaya", VendorCategory.Network);
            Add("00:0C:42", "MikroTik", VendorCategory.Network);
            Add("4C:5E:0C", "MikroTik", VendorCategory.Network);
            Add("64:D1:54", "MikroTik", VendorCategory.Network);
            Add("04:18:D6", "Ubiquiti", VendorCategory.Network);
            Add("24:A4:3C", "Ubiquiti", VendorCategory.Network);
            Add("78:8A:20", "Ubiquiti", VendorCategory.Network);
            Add("80:2A:A8", "Ubiquiti", VendorCategory.Network);
            Add("00:1C:73", "Arista", VendorCategory.Network);
            Add("00:18:82", "Huawei", VendorCategory.Network);
            Add("00:25:9E", "Huawei", VendorCategory.Network);
            Add("00:46:4B", "Huawei", VendorCategory.Network);
            Add("00:09:5B", "Netgear", VendorCategory.Network);
            Add("00:14:6C", "Netgear", VendorCategory.Network);
            Add("00:1B:2F", "Netgear", VendorCategory.Network);
            Add("00:24:B2", "Netgear", VendorCategory.Network);
            Add("00:05:5D", "D-Link", VendorCategory.Network);
            Add("00:0D:88", "D-Link", VendorCategory.Network);
            Add("00:11:95", "D-Link", VendorCategory.Network);
            Add("00:1B:11", "D-Link", VendorCategory.Network);
            Add("00:1C:F0", "D-Link", VendorCategory.Network);
            Add("00:1D:0F", "TP-Link", VendorCategory.Network);
            Add("00:23:CD", "TP-Link", VendorCategory.Network);
            Add("50:C7:BF", "TP-Link", VendorCategory.Network);
            Add("A0:F3:C1", "TP-Link", VendorCategory.Network);

            // Printers.
            Add("00:00:85", "Canon", VendorCategory.Printer);
            Add("00:1E:8F", "Canon", VendorCategory.Printer);
            Add("00:23:8E", "Canon", VendorCategory.Printer);
            Add("00:26:73", "Canon", VendorCategory.Printer);
            Add("00:00:48", "Epson", VendorCategory.Printer);
            Add("00:26:AB", "Epson", VendorCategory.Printer);
            Add("00:80:77", "Brother", VendorCategory.Printer);
            Add("00:1B:A9", "Brother", VendorCategory.Printer);
            Add("00:00:AA", "Xerox", VendorCategory.Printer);
            Add("00:00:74", "Ricoh", VendorCategory.Printer);
            Add("00:20:00", "Lexmark", VendorCategory.Printer);
            Add("00:04:00", "Lexmark", VendorCategory.Printer);

            // Storage.
            Add("00:11:32", "Synology", VendorCategory.Storage);
            Add("00:08:9B", "QNAP", VendorCategory.Storage);

            // Common PC / server vendors.
            Add("00:0B:DB", "Dell", VendorCategory.Computer);
            Add("00:0F:1F", "Dell", VendorCategory.Computer);
            Add("00:11:43", "Dell", VendorCategory.Computer);
            Add("00:12:3F", "Dell", VendorCategory.Computer);
            Add("00:13:72", "Dell", VendorCategory.Computer);
            Add("00:14:22", "Dell", VendorCategory.Computer);
            Add("00:15:C5", "Dell", VendorCategory.Computer);
            Add("00:18:8B", "Dell", VendorCategory.Computer);
            Add("00:1A:A0", "Dell", VendorCategory.Computer);
            Add("00:1C:23", "Dell", VendorCategory.Computer);
            Add("00:1D:09", "Dell", VendorCategory.Computer);
            Add("00:1E:C9", "Dell", VendorCategory.Computer);
            Add("00:21:70", "Dell", VendorCategory.Computer);
            Add("00:21:9B", "Dell", VendorCategory.Computer);
            Add("00:22:19", "Dell", VendorCategory.Computer);
            Add("00:23:AE", "Dell", VendorCategory.Computer);
            Add("00:24:E8", "Dell", VendorCategory.Computer);
            Add("00:26:B9", "Dell", VendorCategory.Computer);
            Add("B8:2A:72", "Dell", VendorCategory.Computer);
            Add("00:0D:9D", "HP", VendorCategory.Computer);
            Add("00:14:38", "HP", VendorCategory.Computer);
            Add("00:1B:78", "HP", VendorCategory.Computer);
            Add("00:1E:0B", "HP", VendorCategory.Computer);
            Add("00:1F:29", "HP", VendorCategory.Computer);
            Add("00:21:5A", "HP", VendorCategory.Computer);
            Add("00:23:7D", "HP", VendorCategory.Computer);
            Add("00:24:81", "HP", VendorCategory.Computer);
            Add("00:25:B3", "HP", VendorCategory.Computer);
            Add("00:26:55", "HP", VendorCategory.Computer);
            Add("2C:41:38", "HP", VendorCategory.Computer);
            Add("3C:D9:2B", "HP", VendorCategory.Computer);
            Add("9C:B6:54", "HP", VendorCategory.Computer);
            Add("A0:B3:CC", "HP", VendorCategory.Computer);
            Add("B4:99:BA", "HP", VendorCategory.Computer);
            Add("D8:9E:F3", "HP", VendorCategory.Computer);
            Add("00:09:6B", "IBM", VendorCategory.Computer);
            Add("00:0D:60", "IBM", VendorCategory.Computer);
            Add("00:11:25", "IBM", VendorCategory.Computer);
            Add("00:14:5E", "IBM", VendorCategory.Computer);
            Add("00:1A:64", "IBM", VendorCategory.Computer);
            Add("00:21:5E", "IBM", VendorCategory.Computer);
            Add("00:24:7E", "IBM", VendorCategory.Computer);
            Add("00:02:B3", "Intel", VendorCategory.Computer);
            Add("00:03:47", "Intel", VendorCategory.Computer);
            Add("00:04:23", "Intel", VendorCategory.Computer);
            Add("00:0E:0C", "Intel", VendorCategory.Computer);
            Add("00:13:02", "Intel", VendorCategory.Computer);
            Add("00:13:20", "Intel", VendorCategory.Computer);
            Add("00:15:17", "Intel", VendorCategory.Computer);
            Add("00:16:6F", "Intel", VendorCategory.Computer);
            Add("00:16:76", "Intel", VendorCategory.Computer);
            Add("00:18:DE", "Intel", VendorCategory.Computer);
            Add("00:19:D1", "Intel", VendorCategory.Computer);
            Add("00:1B:21", "Intel", VendorCategory.Computer);
            Add("00:1E:64", "Intel", VendorCategory.Computer);
            Add("00:1F:3C", "Intel", VendorCategory.Computer);
            Add("00:21:5C", "Intel", VendorCategory.Computer);
            Add("3C:A9:F4", "Intel", VendorCategory.Computer);
            Add("68:05:CA", "Intel", VendorCategory.Computer);
            Add("8C:16:45", "Intel", VendorCategory.Computer);
            Add("A4:34:D9", "Intel", VendorCategory.Computer);
            Add("00:03:93", "Apple", VendorCategory.Computer);
            Add("00:0A:27", "Apple", VendorCategory.Computer);
            Add("00:0D:93", "Apple", VendorCategory.Computer);
            Add("00:16:CB", "Apple", VendorCategory.Computer);
            Add("00:17:F2", "Apple", VendorCategory.Computer);
            Add("00:19:E3", "Apple", VendorCategory.Computer);
            Add("00:1B:63", "Apple", VendorCategory.Computer);
            Add("00:1C:B3", "Apple", VendorCategory.Computer);
            Add("00:1E:C2", "Apple", VendorCategory.Computer);
            Add("00:21:E9", "Apple", VendorCategory.Computer);
            Add("00:22:41", "Apple", VendorCategory.Computer);
            Add("00:23:12", "Apple", VendorCategory.Computer);
            Add("00:23:DF", "Apple", VendorCategory.Computer);
            Add("00:25:00", "Apple", VendorCategory.Computer);
            Add("00:25:BC", "Apple", VendorCategory.Computer);
            Add("00:26:08", "Apple", VendorCategory.Computer);
            Add("00:26:4A", "Apple", VendorCategory.Computer);
            Add("00:26:B0", "Apple", VendorCategory.Computer);
            Add("00:26:BB", "Apple", VendorCategory.Computer);
            Add("00:0C:6E", "ASUS", VendorCategory.Computer);
            Add("00:11:2F", "ASUS", VendorCategory.Computer);
            Add("00:1B:FC", "ASUS", VendorCategory.Computer);
            Add("2C:56:DC", "ASUS", VendorCategory.Computer);
            Add("00:12:FB", "Samsung", VendorCategory.Computer);
            Add("00:15:99", "Samsung", VendorCategory.Computer);
            Add("00:1D:25", "Samsung", VendorCategory.Computer);
            Add("5C:0A:5B", "Samsung", VendorCategory.Computer);
            Add("00:25:90", "Supermicro", VendorCategory.Computer);
            Add("00:30:48", "Supermicro", VendorCategory.Computer);
            Add("3C:EC:EF", "Supermicro", VendorCategory.Computer);
            Add("AC:1F:6B", "Supermicro", VendorCategory.Computer);
            Add("0C:C4:7A", "Supermicro", VendorCategory.Computer);
            Add("00:1A:4D", "Gigabyte", VendorCategory.Computer);
            Add("00:24:1D", "Gigabyte", VendorCategory.Computer);
            Add("00:E0:4C", "Realtek", VendorCategory.Computer);
            Add("00:10:18", "Broadcom", VendorCategory.Computer);
            Add("00:0A:F7", "Broadcom", VendorCategory.Computer);
            Add("00:02:C9", "Mellanox", VendorCategory.Computer);
            Add("24:8A:07", "Mellanox", VendorCategory.Computer);
        }

        private static void Add(string prefix, string name, VendorCategory category)
        {
            string key = Normalize(prefix);
            if (key.Length == 6)
            {
                Vendors[key] = new Vendor(name, category);
            }
        }

        /// <summary>
        /// Looks up the first three octets of a MAC. False means the prefix is
        /// not in the curated table, not that the device has no vendor.
        /// </summary>
        public static bool Lookup(string mac, out string vendor, out VendorCategory category)
        {
            vendor = string.Empty;
            category = VendorCategory.Unknown;

            string key = Normalize(mac);
            Vendor found;
            if (key.Length != 6 || !Vendors.TryGetValue(key, out found))
            {
                return false;
            }

            vendor = found.Name;
            category = found.Category;
            return true;
        }

        /// <summary>First six hex digits, separators ignored; empty if invalid.</summary>
        public static string Normalize(string mac)
        {
            if (string.IsNullOrEmpty(mac))
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder(6);
            foreach (char value in mac)
            {
                if (builder.Length == 6)
                {
                    break;
                }

                char upper = char.ToUpperInvariant(value);
                if ((upper >= '0' && upper <= '9') || (upper >= 'A' && upper <= 'F'))
                {
                    builder.Append(upper);
                }
                else if (value == ':' || value == '-' || value == '.' || value == ' ')
                {
                    // Separator, keep looking for the next hex digit.
                }
                else
                {
                    return string.Empty;
                }
            }

            return builder.ToString();
        }
    }
}
