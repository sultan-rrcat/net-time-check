using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace NetTimeCheck
{
    /// <summary>
    /// Operator-supplied hostnames, one "ip=hostname" line per host in
    /// %LOCALAPPDATA%\NetTimeCheck\hostnames.txt. The file is the source of
    /// truth: it is read at startup and rewritten after every edit, so a name
    /// survives restarts and can also be prepared by hand before a scan.
    /// </summary>
    public static class HostNameStore
    {
        private const string AppFolderName = "NetTimeCheck";
        private const string FileName = "hostnames.txt";
        private const string HeaderLine =
            "# NetTimeCheck hostnames. One per line: ip=hostname. Lines starting with # are ignored.";

        private static readonly object Sync = new object();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppFolderName);

        /// <summary>Full path of the hostname file; the folder is created on first save.</summary>
        public static string FilePath
        {
            get { return Path.Combine(Folder, FileName); }
        }

        /// <summary>
        /// Reads the file. A missing or unreadable file yields an empty map:
        /// hostnames are a convenience, never a reason to block the scan.
        /// </summary>
        public static Dictionary<string, string> Load()
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    return new Dictionary<string, string>(StringComparer.Ordinal);
                }

                Dictionary<string, string> names = Parse(File.ReadAllLines(FilePath));
                Logger.Info("Hostname file loaded: " + names.Count + " entries from " + FilePath);
                return names;
            }
            catch (IOException ex)
            {
                Logger.Warn("Could not read hostname file " + FilePath + ": " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                Logger.Warn("Could not read hostname file " + FilePath + ": " + ex.Message);
            }
            catch (SecurityException ex)
            {
                Logger.Warn("Could not read hostname file " + FilePath + ": " + ex.Message);
            }

            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        /// <summary>
        /// Rewrites the whole file from the current map. The write goes to a
        /// temporary file first and then replaces the real one, so an interrupted
        /// save cannot leave a half-written hostname list behind.
        /// </summary>
        public static bool Save(IDictionary<string, string> names, out string error)
        {
            error = null;
            string tempPath = FilePath + ".tmp";

            lock (Sync)
            {
                try
                {
                    Directory.CreateDirectory(Folder);
                    File.WriteAllLines(tempPath, BuildLines(names), Utf8NoBom);

                    if (File.Exists(FilePath))
                    {
                        File.Replace(tempPath, FilePath, null);
                    }
                    else
                    {
                        File.Move(tempPath, FilePath);
                    }

                    return true;
                }
                catch (IOException ex)
                {
                    error = ex.Message;
                }
                catch (UnauthorizedAccessException ex)
                {
                    error = ex.Message;
                }
                catch (SecurityException ex)
                {
                    error = ex.Message;
                }
                finally
                {
                    DeleteTempFile(tempPath);
                }
            }

            Logger.Warn("Could not save hostname file " + FilePath + ": " + error);
            return false;
        }

        /// <summary>
        /// Parses "ip=hostname" lines. Blank lines, comments, invalid IPs and
        /// empty names are ignored; a repeated IP keeps the last line.
        /// </summary>
        public static Dictionary<string, string> Parse(IEnumerable<string> lines)
        {
            Dictionary<string, string> names =
                new Dictionary<string, string>(StringComparer.Ordinal);

            if (lines == null)
            {
                return names;
            }

            foreach (string raw in lines)
            {
                if (raw == null)
                {
                    continue;
                }

                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                int separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                string ip;
                string name = line.Substring(separator + 1).Trim();
                if (name.Length == 0
                    || !TryNormalizeIpv4(line.Substring(0, separator).Trim(), out ip))
                {
                    continue;
                }

                names[ip] = name;
            }

            return names;
        }

        /// <summary>Formats the map as a header plus one "ip=hostname" line per host, in IP order.</summary>
        public static List<string> BuildLines(IDictionary<string, string> names)
        {
            Dictionary<string, string> normalized =
                new Dictionary<string, string>(StringComparer.Ordinal);

            if (names != null)
            {
                foreach (KeyValuePair<string, string> pair in names)
                {
                    string ip;
                    string name = pair.Value == null ? string.Empty : pair.Value.Trim();
                    if (name.Length > 0 && TryNormalizeIpv4(pair.Key, out ip))
                    {
                        normalized[ip] = name;
                    }
                }
            }

            List<string> ips = new List<string>(normalized.Keys);
            ips.Sort(CompareIp);

            List<string> lines = new List<string>(ips.Count + 1);
            lines.Add(HeaderLine);
            foreach (string ip in ips)
            {
                lines.Add(ip + "=" + normalized[ip]);
            }

            return lines;
        }

        /// <summary>
        /// Accepts exactly four decimal octets 0-255 and returns the canonical
        /// form, so "200.200.200.01" and "200.200.200.1" are the same host.
        /// </summary>
        public static bool TryNormalizeIpv4(string text, out string ip)
        {
            ip = null;
            if (text == null)
            {
                return false;
            }

            string[] parts = text.Trim().Split('.');
            if (parts.Length != 4)
            {
                return false;
            }

            int[] octets = new int[4];
            for (int i = 0; i < parts.Length; i++)
            {
                int value;
                if (parts[i].Length == 0
                    || parts[i].Length > 3
                    || !int.TryParse(
                        parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out value)
                    || value > 255)
                {
                    return false;
                }

                octets[i] = value;
            }

            ip = octets[0].ToString(CultureInfo.InvariantCulture)
                + "." + octets[1].ToString(CultureInfo.InvariantCulture)
                + "." + octets[2].ToString(CultureInfo.InvariantCulture)
                + "." + octets[3].ToString(CultureInfo.InvariantCulture);
            return true;
        }

        private static void DeleteTempFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
                // A leftover .tmp file is harmless; the next save overwrites it.
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (SecurityException)
            {
            }
        }

        private static int CompareIp(string left, string right)
        {
            int[] a = Octets(left);
            int[] b = Octets(right);

            for (int i = 0; i < 4; i++)
            {
                int difference = a[i] - b[i];
                if (difference != 0)
                {
                    return difference;
                }
            }

            return string.CompareOrdinal(left, right);
        }

        private static int[] Octets(string ip)
        {
            int[] octets = new int[4];
            string[] parts = ip.Split('.');

            for (int i = 0; i < octets.Length && i < parts.Length; i++)
            {
                int value;
                if (int.TryParse(
                    parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out value))
                {
                    octets[i] = value;
                }
            }

            return octets;
        }
    }
}
