using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading;

namespace NetTimeCheck
{
    /// <summary>
    /// Small read-only TCP connect sweep for host identification. All ports are
    /// started at once and share one short deadline, so an unreachable host
    /// costs the budget once, not once per port. Refused, timed out and reset
    /// all mean closed: only a completed handshake counts as open.
    /// </summary>
    public static class PortScanProbe
    {
        /// <summary>Core set requested by the operator; 445 is probed separately.</summary>
        public static readonly int[] CorePorts = { 22, 23, 80, 139, 443, 3389, 9100 };

        private const int BudgetMs = 700;
        private const int PollMs = 10;

        public static List<int> Scan(string ip, CancellationToken token)
        {
            return Scan(ip, CorePorts, BudgetMs, token);
        }

        /// <summary>
        /// Returns the ports that completed a TCP handshake. A cancelled token
        /// stops the wait and closes every pending socket immediately.
        /// </summary>
        public static List<int> Scan(
            string ip,
            int[] ports,
            int budgetMs,
            CancellationToken token)
        {
            List<int> open = new List<int>();
            TcpClient[] clients = new TcpClient[ports.Length];
            IAsyncResult[] pending = new IAsyncResult[ports.Length];
            bool[] done = new bool[ports.Length];

            try
            {
                for (int i = 0; i < ports.Length; i++)
                {
                    clients[i] = new TcpClient();
                    try
                    {
                        pending[i] = clients[i].BeginConnect(ip, ports[i], null, null);
                    }
                    catch (SocketException)
                    {
                        done[i] = true;
                    }
                    catch (ObjectDisposedException)
                    {
                        done[i] = true;
                    }
                }

                int remaining = 0;
                for (int i = 0; i < ports.Length; i++)
                {
                    if (!done[i])
                    {
                        remaining++;
                    }
                }

                DateTime deadline = DateTime.UtcNow.AddMilliseconds(budgetMs);
                while (remaining > 0
                    && !token.IsCancellationRequested
                    && DateTime.UtcNow < deadline)
                {
                    for (int i = 0; i < ports.Length; i++)
                    {
                        if (done[i] || pending[i] == null || !pending[i].IsCompleted)
                        {
                            continue;
                        }

                        done[i] = true;
                        remaining--;
                        if (TryFinish(clients[i], pending[i]))
                        {
                            open.Add(ports[i]);
                        }
                    }

                    if (remaining > 0)
                    {
                        Thread.Sleep(PollMs);
                    }
                }
            }
            finally
            {
                for (int i = 0; i < clients.Length; i++)
                {
                    if (clients[i] != null)
                    {
                        // Also aborts a connect that is still pending.
                        clients[i].Close();
                    }
                }
            }

            return open;
        }

        private static bool TryFinish(TcpClient client, IAsyncResult pending)
        {
            try
            {
                client.EndConnect(pending);
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }
    }
}
