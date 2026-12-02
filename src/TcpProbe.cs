using System;
using System.Net.Sockets;
using System.Threading;

namespace NetTimeCheck
{
    /// <summary>
    /// TCP connect probe with a hard timeout. "Refused" and "timed out" both mean
    /// "closed" here: for classification we only care whether SMB answered.
    /// </summary>
    public static class TcpProbe
    {
        public const int SmbPort = 445;

        private const int ConnectTimeoutMs = 2000;

        public static bool IsOpen(string ip, int port)
        {
            TcpClient client = new TcpClient();
            IAsyncResult pending = null;
            WaitHandle handle = null;
            try
            {
                pending = client.BeginConnect(ip, port, null, null);
                handle = pending.AsyncWaitHandle;

                if (!handle.WaitOne(ConnectTimeoutMs))
                {
                    return false;
                }

                // Throws SocketException when the connection was refused/reset;
                // reaching this line means a real TCP handshake completed.
                client.EndConnect(pending);
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
            finally
            {
                // Aborts a connect that is still pending, then releases the handle.
                client.Close();
                if (handle != null)
                {
                    handle.Close();
                }
            }
        }
    }
}
