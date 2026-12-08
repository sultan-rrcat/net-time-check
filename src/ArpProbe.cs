using System;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NetTimeCheck
{
    /// <summary>
    /// On-link MAC lookup through SendARP (iphlpapi). ARP only works when the
    /// target is in a subnet this PC is directly attached to, so the probe
    /// refuses to ask the gateway about an off-link host: a gateway MAC would
    /// mislabel the device. Returns false quietly for off-link hosts.
    /// </summary>
    public static class ArpProbe
    {
        private const int TimeoutMs = 1000;
        private const int PollMs = 50;
        private const int MacLength = 6;

        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int SendARP(uint destIp, uint srcIp, byte[] macAddr, ref uint phyAddrLen);

        public static bool TryGetMac(string ip, CancellationToken token, out string mac)
        {
            mac = string.Empty;

            IPAddress address;
            if (!IPAddress.TryParse(ip, out address)
                || address.AddressFamily != AddressFamily.InterNetwork)
            {
                return false;
            }

            if (!IsOnLink(address) || token.IsCancellationRequested)
            {
                return false;
            }

            uint destination = BitConverter.ToUInt32(address.GetAddressBytes(), 0);
            string captured = string.Empty;
            bool found = false;

            // SendARP has no timeout parameter, so give it the same hard
            // background-thread boundary as the other remote calls.
            Thread worker = new Thread(() =>
            {
                try
                {
                    byte[] buffer = new byte[MacLength];
                    uint length = (uint)buffer.Length;
                    int code = SendARP(destination, 0, buffer, ref length);
                    if (code == 0 && length == MacLength)
                    {
                        captured = FormatMac(buffer);
                        found = true;
                    }
                }
                catch (Exception)
                {
                    // A failed ARP lookup is normal; the caller falls back to
                    // the other evidence.
                }
            });

            worker.IsBackground = true;
            worker.Start();

            DateTime deadline = DateTime.UtcNow.AddMilliseconds(TimeoutMs);
            bool finished = false;
            while (!finished && DateTime.UtcNow < deadline)
            {
                finished = worker.Join(PollMs);
                if (!finished && token.IsCancellationRequested)
                {
                    return false;
                }
            }

            if (!found)
            {
                return false;
            }

            mac = captured;
            return true;
        }

        /// <summary>True when the target shares a subnet with any local IPv4 interface.</summary>
        public static bool IsOnLink(IPAddress target)
        {
            if (target == null || target.AddressFamily != AddressFamily.InterNetwork)
            {
                return false;
            }

            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }

                    foreach (UnicastIPAddressInformation address in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (address.Address.AddressFamily != AddressFamily.InterNetwork
                            || address.IPv4Mask == null)
                        {
                            continue;
                        }

                        if (IsInSameSubnet(target, address.Address, address.IPv4Mask))
                        {
                            return true;
                        }
                    }
                }
            }
            catch (NetworkInformationException)
            {
                // An adapter changed while enumerating; treat it as off-link.
            }

            return false;
        }

        /// <summary>String overload for the pure on-link check in learn/Verify.</summary>
        public static bool IsInSameSubnet(string targetIp, string localIp, string mask)
        {
            IPAddress target;
            IPAddress local;
            IPAddress maskAddress;
            if (!IPAddress.TryParse(targetIp, out target)
                || !IPAddress.TryParse(localIp, out local)
                || !IPAddress.TryParse(mask, out maskAddress))
            {
                return false;
            }

            return IsInSameSubnet(target, local, maskAddress);
        }

        public static bool IsInSameSubnet(IPAddress target, IPAddress local, IPAddress mask)
        {
            if (target == null || local == null || mask == null
                || target.AddressFamily != AddressFamily.InterNetwork
                || local.AddressFamily != AddressFamily.InterNetwork
                || mask.AddressFamily != AddressFamily.InterNetwork)
            {
                return false;
            }

            byte[] targetBytes = target.GetAddressBytes();
            byte[] localBytes = local.GetAddressBytes();
            byte[] maskBytes = mask.GetAddressBytes();

            for (int i = 0; i < 4; i++)
            {
                if ((targetBytes[i] & maskBytes[i]) != (localBytes[i] & maskBytes[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static string FormatMac(byte[] buffer)
        {
            StringBuilder builder = new StringBuilder(17);
            for (int i = 0; i < MacLength; i++)
            {
                if (i > 0)
                {
                    builder.Append('-');
                }

                builder.Append(buffer[i].ToString("X2", CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }
    }
}
