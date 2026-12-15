using System;
using System.Net;
using System.Net.Sockets;

namespace NetTimeCheck
{
    /// <summary>
    /// Hand-written NTP v3 client: 48-byte request to UDP 123, transmit timestamp
    /// parsed from bytes 40-47. No library, no writes, one host at a time.
    /// </summary>
    public static class NtpClient
    {
        public const int NtpPort = 123;

        private const int PacketSize = 48;
        private const int TimeoutMs = 2000;

        private const byte RequestFirstByte = 0x1B;   // LI=0, VN=3, Mode=3 (client)
        private const byte ModeMask = 0x07;
        private const byte ModeServer = 4;
        private const byte ModeBroadcast = 5;

        private const int TransmitTimestampOffset = 40;
        private const double FractionScale = 4294967296.0;   // 2^32

        // The NTP era starts in 1900, not 1970. Using the Unix epoch here is the
        // classic 70-year bug.
        private static readonly DateTime NtpEpoch =
            new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>Builds the 48-byte client request (U-03).</summary>
        public static byte[] BuildRequest()
        {
            byte[] packet = new byte[PacketSize];
            packet[0] = RequestFirstByte;
            return packet;
        }

        /// <summary>
        /// Validates a response and extracts the server transmit timestamp (U-04).
        /// Public and socket-free so it can be checked with a known packet.
        /// </summary>
        public static bool TryParse(byte[] packet, out DateTime remoteUtc, out string error)
        {
            remoteUtc = default(DateTime);
            error = string.Empty;

            if (packet == null || packet.Length < PacketSize)
            {
                error = "NTP reply too short";
                return false;
            }

            byte mode = (byte)(packet[0] & ModeMask);
            if (mode != ModeServer && mode != ModeBroadcast)
            {
                error = "NTP reply has wrong mode";
                return false;
            }

            // Stratum 0 is a kiss-o'-death: the server is refusing to serve time.
            // 16+ means the server itself is unsynchronised.
            byte stratum = packet[1];
            if (stratum == 0)
            {
                error = "NTP refused";
                return false;
            }

            if (stratum > 15)
            {
                error = "NTP server not synchronised";
                return false;
            }

            uint seconds = ReadBigEndianUInt32(packet, TransmitTimestampOffset);
            uint fraction = ReadBigEndianUInt32(packet, TransmitTimestampOffset + 4);

            remoteUtc = NtpEpoch.AddSeconds(seconds + (fraction / (double)FractionScale));
            return true;
        }

        /// <summary>Queries one host; false plus a message on any failure.</summary>
        public static bool TryQuery(string ip, out DateTime remoteUtc, out string error)
        {
            remoteUtc = default(DateTime);
            error = string.Empty;

            try
            {
                using (UdpClient client = new UdpClient())
                {
                    // Connect() pins the socket to this one address, so a stray
                    // reply from anywhere else is dropped by the OS.
                    client.Connect(ip, NtpPort);
                    client.Client.ReceiveTimeout = TimeoutMs;

                    byte[] request = BuildRequest();
                    client.Send(request, request.Length);

                    IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] response = client.Receive(ref from);
                    return TryParse(response, out remoteUtc, out error);
                }
            }
            catch (SocketException ex)
            {
                error = "NTP: " + ex.SocketErrorCode;
                return false;
            }
            catch (ObjectDisposedException)
            {
                error = "NTP: socket closed";
                return false;
            }
        }

        private static uint ReadBigEndianUInt32(byte[] packet, int offset)
        {
            return ((uint)packet[offset] << 24)
                 | ((uint)packet[offset + 1] << 16)
                 | ((uint)packet[offset + 2] << 8)
                 | packet[offset + 3];
        }
    }
}
