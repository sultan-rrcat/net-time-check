using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace NetTimeCheck
{
    /// <summary>
    /// Read-only SMB server information through NetServerGetInfo level 101, the
    /// same API family as NetRemoteTOD. For a host with TCP 445 open it returns
    /// the server name, the OS version the server reports, and role flags
    /// (domain controller, time source, print server).
    ///
    /// Access denied is normal for a standard user on some servers, so any
    /// failure simply means "no extra evidence". Like RemoteTOD, the call runs
    /// on a background thread with a hard timeout that Stop can cut short.
    /// </summary>
    public static class SmbServerInfo
    {
        private const int TimeoutMs = 1500;
        private const int PollMs = 50;
        private const int ErrorSuccess = 0;
        private const int Level101 = 101;

        private const int ServerTypeDomainCtrl = 0x00000008;
        private const int ServerTypeDomainBakCtrl = 0x00000010;
        private const int ServerTypeTimeSource = 0x00000020;
        private const int ServerTypePrintqServer = 0x00000200;

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetServerGetInfo(string serverName, int level, out IntPtr bufferPtr);

        [DllImport("netapi32.dll")]
        private static extern int NetApiBufferFree(IntPtr buffer);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ServerInfo101
        {
            public int PlatformId;
            public IntPtr Name;
            public int VersionMajor;
            public int VersionMinor;
            public int Type;
            public IntPtr Comment;
        }

        public static bool TryGet(
            string ip,
            CancellationToken token,
            out string name,
            out int versionMajor,
            out int versionMinor,
            out bool domainController,
            out bool printServer,
            out bool timeSource)
        {
            name = string.Empty;
            versionMajor = 0;
            versionMinor = 0;
            domainController = false;
            printServer = false;
            timeSource = false;

            if (token.IsCancellationRequested)
            {
                return false;
            }

            string capturedName = string.Empty;
            int capturedMajor = 0;
            int capturedMinor = 0;
            int capturedType = 0;
            bool success = false;
            IntPtr buffer = IntPtr.Zero;

            Thread worker = new Thread(() =>
            {
                try
                {
                    int code = NetServerGetInfo(@"\\" + ip, Level101, out buffer);
                    if (code != ErrorSuccess)
                    {
                        return;
                    }

                    ServerInfo101 info = (ServerInfo101)Marshal.PtrToStructure(
                        buffer, typeof(ServerInfo101));
                    capturedName = Marshal.PtrToStringUni(info.Name) ?? string.Empty;
                    capturedMajor = info.VersionMajor;
                    capturedMinor = info.VersionMinor;
                    capturedType = info.Type;
                    success = true;
                }
                catch (Exception)
                {
                    // Marshaling failure is just missing evidence.
                }
                finally
                {
                    if (buffer != IntPtr.Zero)
                    {
                        NetApiBufferFree(buffer);
                    }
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

            if (!success)
            {
                return false;
            }

            name = capturedName;
            versionMajor = capturedMajor;
            versionMinor = capturedMinor;
            domainController = (capturedType
                & (ServerTypeDomainCtrl | ServerTypeDomainBakCtrl)) != 0;
            printServer = (capturedType & ServerTypePrintqServer) != 0;
            timeSource = (capturedType & ServerTypeTimeSource) != 0;
            return true;
        }
    }
}
