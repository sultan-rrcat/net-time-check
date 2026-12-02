using System;
using System.Globalization;

namespace NetTimeCheck
{
    /// <summary>
    /// Parses the subnet textbox and builds the host list. Pure: no I/O, no
    /// network access, so the accepted/rejected input set is easy to check.
    /// </summary>
    public static class SubnetInput
    {
        public const int FirstHostOctet = 1;
        public const int LastHostOctet = 254;

        private const int PrefixOctets = 3;
        private const int MaxOctetValue = 255;

        /// <summary>
        /// Accepts "a.b.c" or "a.b.c.0" (each octet 0-255, network octet must be 0)
        /// and returns the normalized "a.b.c". Everything else is rejected.
        /// </summary>
        public static bool TryParse(string text, out string prefix)
        {
            prefix = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string[] parts = text.Trim().Split('.');
            if (parts.Length != PrefixOctets && parts.Length != PrefixOctets + 1)
            {
                return false;
            }

            int[] octets = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!TryParseOctet(parts[i], out octets[i]))
                {
                    return false;
                }
            }

            // "1.2.3.4" names a host, not a /24: only the ".0" network form is allowed.
            if (parts.Length == PrefixOctets + 1 && octets[PrefixOctets] != 0)
            {
                return false;
            }

            prefix = string.Format(
                CultureInfo.InvariantCulture, "{0}.{1}.{2}", octets[0], octets[1], octets[2]);
            return true;
        }

        /// <summary>Builds x.x.x.1 through x.x.x.254 for a normalized prefix.</summary>
        public static string[] BuildAddresses(string prefix)
        {
            string normalized;
            if (!TryParse(prefix, out normalized))
            {
                throw new ArgumentException("Not a valid /24 prefix: " + prefix, nameof(prefix));
            }

            string[] addresses = new string[LastHostOctet - FirstHostOctet + 1];
            for (int host = FirstHostOctet; host <= LastHostOctet; host++)
            {
                addresses[host - FirstHostOctet] =
                    normalized + "." + host.ToString(CultureInfo.InvariantCulture);
            }

            return addresses;
        }

        private static bool TryParseOctet(string part, out int value)
        {
            // NumberStyles.None rejects signs and surrounding spaces, which
            // user input from a textbox might otherwise smuggle through.
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value))
            {
                return false;
            }

            return value >= 0 && value <= MaxOctetValue;
        }
    }
}
