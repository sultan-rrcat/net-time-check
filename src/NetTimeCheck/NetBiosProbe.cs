using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace NetTimeCheck
{
    /// <summary>
    /// Read-only NetBIOS node status query (NBSTAT, UDP 137). It returns the
    /// computer name, the workgroup/domain, and the role suffixes Windows and
    /// Samba register (0x1C = domain controller, 0x1B = master browser,
    /// 0x20 = file server). Modern Windows often disables this, so a failure is
    /// normal and never an error for the scan.
    ///
    /// The packet builder and parser are public and socket-free so
    /// learn/Verify can check them without a network.
    /// </summary>
    public static class NetBiosProbe
    {
        public const int NetBiosPort = 137;

        private const int TimeoutMs = 500;
        private const int PollSliceUs = 50000;   // 50 ms, so Stop is never blocked long
        private const int PacketSize = 50;

        public static bool TryQuery(
            string ip,
            CancellationToken token,
            out string name,
            out string domain,
            out bool domainController,
            out bool fileServer)
        {
            name = string.Empty;
            domain = string.Empty;
            domainController = false;
            fileServer = false;

            if (token.IsCancellationRequested)
            {
                return false;
            }

            try
            {
                using (UdpClient client = new UdpClient())
                {
                    client.Connect(ip, NetBiosPort);

                    byte[] request = BuildRequest();
                    client.Send(request, request.Length);

                    DateTime deadline = DateTime.UtcNow.AddMilliseconds(TimeoutMs);
                    while (!token.IsCancellationRequested && DateTime.UtcNow < deadline)
                    {
                        if (!client.Client.Poll(PollSliceUs, SelectMode.SelectRead))
                        {
                            continue;
                        }

                        IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                        byte[] response = client.Receive(ref from);
                        return TryParse(
                            response,
                            out name,
                            out domain,
                            out domainController,
                            out fileServer);
                    }
                }
            }
            catch (SocketException)
            {
                // Refused, unreachable, or reset: no NBSTAT data.
            }
            catch (ObjectDisposedException)
            {
                // Socket already torn down.
            }

            return false;
        }

        /// <summary>Builds the 50-byte NBSTAT query for the wildcard name "*".</summary>
        public static byte[] BuildRequest()
        {
            byte[] packet = new byte[PacketSize];

            // Transaction id 0, flags 0, QDCOUNT 1, other counts 0.
            packet[5] = 1;

            packet[12] = 0x20;   // 32 encoded name characters
            for (int i = 0; i < 16; i++)
            {
                byte value = i == 0 ? (byte)'*' : (byte)0;
                packet[13 + (i * 2)] = (byte)('A' + (value >> 4));
                packet[14 + (i * 2)] = (byte)('A' + (value & 0x0F));
            }

            packet[45] = 0x00;                    // end of name
            packet[46] = 0x00;
            packet[47] = 0x21;                    // NBSTAT
            packet[48] = 0x00;
            packet[49] = 0x01;                    // class IN
            return packet;
        }

        /// <summary>
        /// Parses a node-status reply. Suffix 0x00 unique is the computer name,
        /// 0x00 group is the workgroup/domain, 0x1C marks a domain controller.
        /// </summary>
        public static bool TryParse(
            byte[] packet,
            out string name,
            out string domain,
            out bool domainController,
            out bool fileServer)
        {
            name = string.Empty;
            domain = string.Empty;
            domainController = false;
            fileServer = false;

            if (packet == null || packet.Length < 12)
            {
                return false;
            }

            if (ReadUInt16(packet, 6) == 0)
            {
                return false;   // ANCOUNT 0: no node status
            }

            int offset = 12;
            if (!SkipName(packet, ref offset))
            {
                return false;
            }

            offset += 4;   // question type (2) + class (2)
            if (offset > packet.Length || !SkipName(packet, ref offset))
            {
                return false;
            }

            // type (2) + class (2) + TTL (4) + RDLENGTH (2)
            if (offset + 10 > packet.Length)
            {
                return false;
            }

            offset += 8;
            int dataLength = ReadUInt16(packet, offset);
            offset += 2;
            if (dataLength < 1 || offset + dataLength > packet.Length)
            {
                return false;
            }

            int entries = packet[offset];
            offset++;
            for (int i = 0; i < entries && offset + 18 <= packet.Length; i++)
            {
                string entry = DecodeName(packet, offset);
                int suffix = packet[offset + 15];
                bool group = (packet[offset + 16] & 0x80) != 0;
                offset += 18;

                if (suffix == 0x00 && !group && name.Length == 0)
                {
                    name = entry;
                }
                else if (suffix == 0x00 && group && domain.Length == 0)
                {
                    domain = entry;
                }

                if (suffix == 0x1C)
                {
                    domainController = true;
                }

                if (suffix == 0x20)
                {
                    fileServer = true;
                }
            }

            return name.Length > 0 || domain.Length > 0 || domainController || fileServer;
        }

        /// <summary>Skips one DNS-encoded name, including compression pointers.</summary>
        private static bool SkipName(byte[] packet, ref int offset)
        {
            while (offset < packet.Length)
            {
                int length = packet[offset];
                if (length == 0)
                {
                    offset++;
                    return true;
                }

                if ((length & 0xC0) == 0xC0)
                {
                    offset += 2;
                    return offset <= packet.Length;
                }

                offset += length + 1;
            }

            return false;
        }

        private static string DecodeName(byte[] packet, int offset)
        {
            char[] chars = new char[15];
            int count = 0;
            for (int i = 0; i < 15; i++)
            {
                byte value = packet[offset + i];
                if (value == 0)
                {
                    break;
                }

                chars[count] = (char)value;
                count++;
            }

            return new string(chars, 0, count).Trim();
        }

        private static int ReadUInt16(byte[] packet, int offset)
        {
            return (packet[offset] << 8) | packet[offset + 1];
        }
    }
}
