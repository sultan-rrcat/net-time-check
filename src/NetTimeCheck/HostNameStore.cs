using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace NetTimeCheck
{
    /// <summary>
    /// One host: the operator's name plus whether the host is a control-room PC.
    /// </summary>
    public sealed class HostNameEntry
    {
        public HostNameEntry(string name, bool controlRoom)
        {
            Name = name ?? string.Empty;
            ControlRoom = controlRoom;
        }

        public string Name { get; }
        public bool ControlRoom { get; }
    }

    /// <summary>
    /// Operator-supplied hostnames and control-room marks in
    /// %LOCALAPPDATA%\NetTimeCheck\hostnames.json. The file is the source of
    /// truth: it is read at startup and before every scan, and rewritten after
    /// every edit, so a name or a control-room mark survives restarts and can
    /// also be prepared by hand.
    ///
    /// The JSON is parsed and written by hand because the app may not depend on
    /// System.Text.Json (net48) or any other package. A malformed file is
    /// ignored with a warning instead of crashing.
    /// </summary>
    public static class HostNameStore
    {
        private const string AppFolderName = "NetTimeCheck";
        private const string FileName = "hostnames.json";
        private const string LegacyFileName = "hostnames.txt";
        private const string HostsArrayKey = "hosts";
        private const string IpKey = "ip";
        private const string HostnameKey = "hostname";
        private const string ControlRoomKey = "control_room";
        private const string LegacyControlRoomKey = "control_rool";   // accepted, the file is hand-edited

        private static readonly object Sync = new object();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppFolderName);

        // Ensures the one-time migration/seed below runs at most once per process.
        private static bool _fileEnsured;

        /// <summary>Full path of the hostname file; the folder is created on first use.</summary>
        public static string FilePath
        {
            get { return Path.Combine(Folder, FileName); }
        }

        /// <summary>Old text format, read once for migration when hostnames.json is missing.</summary>
        public static string LegacyFilePath
        {
            get { return Path.Combine(Folder, LegacyFileName); }
        }

        /// <summary>
        /// Reads the file. A missing or unreadable file yields an empty map:
        /// hostnames are a convenience, never a reason to block the scan.
        /// </summary>
        public static Dictionary<string, HostNameEntry> Load(bool log = true)
        {
            try
            {
                EnsureFile(log);

                if (File.Exists(FilePath))
                {
                    string json = File.ReadAllText(FilePath, Encoding.UTF8);
                    Dictionary<string, HostNameEntry> entries;
                    if (!TryParse(json, out entries))
                    {
                        Logger.Warn("Hostname file is not valid JSON and was ignored: " + FilePath);
                        return new Dictionary<string, HostNameEntry>(StringComparer.Ordinal);
                    }

                    if (log)
                    {
                        Logger.Info("Hostname file loaded: " + entries.Count + " entries from " + FilePath);
                    }

                    return entries;
                }

                // Only reached when the file could not be created (read-only
                // profile); keep showing the old names instead of nothing.
                if (File.Exists(LegacyFilePath))
                {
                    Dictionary<string, HostNameEntry> legacy =
                        ParseLegacy(File.ReadAllLines(LegacyFilePath));
                    if (log)
                    {
                        Logger.Info("Legacy hostname file loaded: " + legacy.Count
                            + " entries from " + LegacyFilePath);
                    }

                    return legacy;
                }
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

            return new Dictionary<string, HostNameEntry>(StringComparer.Ordinal);
        }

        /// <summary>
        /// Creates hostnames.json when it does not exist, so the documented path
        /// is there from the first run and can be prepared by hand. When only
        /// the old hostnames.txt exists its names are migrated immediately
        /// instead of waiting for the next in-app edit. Runs once per process.
        /// </summary>
        private static void EnsureFile(bool log)
        {
            lock (Sync)
            {
                if (_fileEnsured)
                {
                    return;
                }

                _fileEnsured = true;

                try
                {
                    if (File.Exists(FilePath))
                    {
                        return;
                    }

                    bool fromLegacy = File.Exists(LegacyFilePath);
                    Dictionary<string, HostNameEntry> entries = fromLegacy
                        ? ParseLegacy(File.ReadAllLines(LegacyFilePath))
                        : new Dictionary<string, HostNameEntry>(StringComparer.Ordinal);

                    string error;
                    if (Save(entries, out error))
                    {
                        if (log)
                        {
                            Logger.Info(fromLegacy
                                ? "Migrated " + entries.Count + " legacy hostnames to " + FilePath
                                : "Created empty hostname file " + FilePath);
                        }
                    }
                    else if (log)
                    {
                        Logger.Warn("Could not create hostname file " + FilePath + ": " + error);
                    }
                }
                catch (IOException ex)
                {
                    Logger.Warn("Could not create hostname file " + FilePath + ": " + ex.Message);
                }
                catch (UnauthorizedAccessException ex)
                {
                    Logger.Warn("Could not create hostname file " + FilePath + ": " + ex.Message);
                }
                catch (SecurityException ex)
                {
                    Logger.Warn("Could not create hostname file " + FilePath + ": " + ex.Message);
                }
            }
        }

        /// <summary>
        /// Rewrites the whole file from the current map. The write goes to a
        /// temporary file first and then replaces the real one, so an interrupted
        /// save cannot leave a half-written hostname list behind.
        /// </summary>
        public static bool Save(IDictionary<string, HostNameEntry> entries, out string error)
        {
            error = null;
            string tempPath = FilePath + ".tmp";

            lock (Sync)
            {
                try
                {
                    Directory.CreateDirectory(Folder);
                    File.WriteAllText(tempPath, BuildJson(entries), Utf8NoBom);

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

        /// <summary>Convenience wrapper for tests and callers that ignore syntax errors.</summary>
        public static Dictionary<string, HostNameEntry> Parse(string json)
        {
            Dictionary<string, HostNameEntry> entries;
            TryParse(json, out entries);
            return entries;
        }

        /// <summary>
        /// Parses the JSON. False means the text is not valid JSON for our
        /// schema; the caller should ignore the file rather than trust it.
        /// </summary>
        public static bool TryParse(string json, out Dictionary<string, HostNameEntry> entries)
        {
            entries = new Dictionary<string, HostNameEntry>(StringComparer.Ordinal);

            JsonNode root;
            if (!new JsonParser(json).TryParse(out root))
            {
                return false;
            }

            JsonArray hosts = ToHostsArray(root);
            if (hosts == null)
            {
                return false;
            }

            FillEntries(hosts, entries);
            return true;
        }

        /// <summary>
        /// Reads the old "ip=hostname" text format once, for migration. Names
        /// from that file are never control-room PCs.
        /// </summary>
        public static Dictionary<string, HostNameEntry> ParseLegacy(IEnumerable<string> lines)
        {
            Dictionary<string, HostNameEntry> entries =
                new Dictionary<string, HostNameEntry>(StringComparer.Ordinal);

            if (lines == null)
            {
                return entries;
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

                entries[ip] = new HostNameEntry(name, false);
            }

            return entries;
        }

        /// <summary>Formats the map as a JSON object with one host per line, in IP order.</summary>
        public static string BuildJson(IDictionary<string, HostNameEntry> entries)
        {
            Dictionary<string, HostNameEntry> normalized =
                new Dictionary<string, HostNameEntry>(StringComparer.Ordinal);

            if (entries != null)
            {
                foreach (KeyValuePair<string, HostNameEntry> pair in entries)
                {
                    HostNameEntry entry = pair.Value;
                    string ip;
                    if (entry != null && TryNormalizeIpv4(pair.Key, out ip))
                    {
                        normalized[ip] = new HostNameEntry(entry.Name.Trim(), entry.ControlRoom);
                    }
                }
            }

            List<string> ips = new List<string>(normalized.Keys);
            ips.Sort(CompareIp);

            StringBuilder builder = new StringBuilder();
            builder.AppendLine("{");
            builder.AppendLine("  \"hosts\": [");
            for (int i = 0; i < ips.Count; i++)
            {
                HostNameEntry entry = normalized[ips[i]];
                builder.Append("    { \"ip\": \"").Append(Escape(ips[i]))
                    .Append("\", \"hostname\": \"").Append(Escape(entry.Name))
                    .Append("\", \"control_room\": ").Append(entry.ControlRoom ? "true" : "false")
                    .Append(" }");
                builder.AppendLine(i < ips.Count - 1 ? "," : string.Empty);
            }

            builder.AppendLine("  ]");
            builder.AppendLine("}");
            return builder.ToString();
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

        private static JsonArray ToHostsArray(JsonNode root)
        {
            JsonArray array = root as JsonArray;
            if (array != null)
            {
                return array;
            }

            JsonObject obj = root as JsonObject;
            if (obj == null)
            {
                return null;
            }

            JsonNode value;
            if (!obj.Members.TryGetValue(HostsArrayKey, out value))
            {
                return null;
            }

            return value as JsonArray;
        }

        private static void FillEntries(JsonArray hosts, IDictionary<string, HostNameEntry> entries)
        {
            foreach (JsonNode item in hosts.Items)
            {
                JsonObject host = item as JsonObject;
                if (host == null)
                {
                    continue;
                }

                string ip;
                if (!TryNormalizeIpv4(AsString(host, IpKey), out ip))
                {
                    continue;
                }

                string name = (AsString(host, HostnameKey) ?? string.Empty).Trim();
                bool controlRoom = AsBool(host, ControlRoomKey)
                    || AsBool(host, LegacyControlRoomKey);

                // An empty name is only kept when the host is still marked.
                if (name.Length == 0 && !controlRoom)
                {
                    continue;
                }

                entries[ip] = new HostNameEntry(name, controlRoom);
            }
        }

        private static string AsString(JsonObject obj, string key)
        {
            JsonNode node;
            if (!obj.Members.TryGetValue(key, out node))
            {
                return null;
            }

            JsonString text = node as JsonString;
            return text == null ? null : text.Value;
        }

        private static bool AsBool(JsonObject obj, string key)
        {
            JsonNode node;
            if (!obj.Members.TryGetValue(key, out node) || node == null)
            {
                return false;
            }

            JsonBool flag = node as JsonBool;
            if (flag != null)
            {
                return flag.Value;
            }

            JsonString text = node as JsonString;
            if (text != null)
            {
                return ParseYesNo(text.Value);
            }

            JsonNumber number = node as JsonNumber;
            return number != null && number.Raw == "1";
        }

        /// <summary>Accepts "Yes"/"No" as well as "true"/"false": the file is hand-edited.</summary>
        private static bool ParseYesNo(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            string trimmed = value.Trim();
            return string.Equals(trimmed, "yes", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase)
                || trimmed == "1";
        }

        private static string Escape(string value)
        {
            StringBuilder builder = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '\b':
                        builder.Append("\\b");
                        break;
                    case '\f':
                        builder.Append("\\f");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        if (c < ' ')
                        {
                            builder.Append("\\u")
                                .Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }

                        break;
                }
            }

            return builder.ToString();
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

        // ---------------------------------------------------------------------
        // Minimal JSON reader. It only has to accept what this app writes plus
        // what a hand-edited file may contain; anything else is a syntax error.
        // ---------------------------------------------------------------------

        private abstract class JsonNode
        {
        }

        private sealed class JsonObject : JsonNode
        {
            public Dictionary<string, JsonNode> Members { get; } =
                new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        }

        private sealed class JsonArray : JsonNode
        {
            public List<JsonNode> Items { get; } = new List<JsonNode>();
        }

        private sealed class JsonString : JsonNode
        {
            public JsonString(string value)
            {
                Value = value;
            }

            public string Value { get; }
        }

        private sealed class JsonBool : JsonNode
        {
            public JsonBool(bool value)
            {
                Value = value;
            }

            public bool Value { get; }
        }

        private sealed class JsonNumber : JsonNode
        {
            public JsonNumber(string raw)
            {
                Raw = raw;
            }

            public string Raw { get; }
        }

        private sealed class JsonParser
        {
            private readonly string _text;
            private int _index;

            public JsonParser(string text)
            {
                _text = text ?? string.Empty;
            }

            public bool TryParse(out JsonNode root)
            {
                root = null;
                try
                {
                    root = ParseValue();
                    SkipWhitespace();
                    return root != null && _index == _text.Length;
                }
                catch (FormatException)
                {
                    root = null;
                    return false;
                }
            }

            private JsonNode ParseValue()
            {
                SkipWhitespace();
                if (_index >= _text.Length)
                {
                    throw new FormatException();
                }

                char c = _text[_index];
                if (c == '{')
                {
                    return ParseObject();
                }

                if (c == '[')
                {
                    return ParseArray();
                }

                if (c == '"')
                {
                    return new JsonString(ParseString());
                }

                if (c == 't')
                {
                    ExpectWord("true");
                    return new JsonBool(true);
                }

                if (c == 'f')
                {
                    ExpectWord("false");
                    return new JsonBool(false);
                }

                if (c == 'n')
                {
                    ExpectWord("null");
                    return null;
                }

                return ParseNumber();
            }

            private JsonObject ParseObject()
            {
                JsonObject obj = new JsonObject();
                _index++;   // '{'
                SkipWhitespace();
                if (Consume('}'))
                {
                    return obj;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_index >= _text.Length || _text[_index] != '"')
                    {
                        throw new FormatException();
                    }

                    string key = ParseString();
                    SkipWhitespace();
                    Expect(':');
                    obj.Members[key] = ParseValue();
                    SkipWhitespace();

                    if (Consume('}'))
                    {
                        return obj;
                    }

                    if (!Consume(','))
                    {
                        throw new FormatException();
                    }
                }
            }

            private JsonArray ParseArray()
            {
                JsonArray array = new JsonArray();
                _index++;   // '['
                SkipWhitespace();
                if (Consume(']'))
                {
                    return array;
                }

                while (true)
                {
                    array.Items.Add(ParseValue());
                    SkipWhitespace();

                    if (Consume(']'))
                    {
                        return array;
                    }

                    if (!Consume(','))
                    {
                        throw new FormatException();
                    }
                }
            }

            private string ParseString()
            {
                Expect('"');
                StringBuilder builder = new StringBuilder();

                while (_index < _text.Length)
                {
                    char c = _text[_index++];
                    if (c == '"')
                    {
                        return builder.ToString();
                    }

                    if (c != '\\')
                    {
                        if (c < ' ')
                        {
                            throw new FormatException();
                        }

                        builder.Append(c);
                        continue;
                    }

                    if (_index >= _text.Length)
                    {
                        throw new FormatException();
                    }

                    char escaped = _text[_index++];
                    switch (escaped)
                    {
                        case '"':
                            builder.Append('"');
                            break;
                        case '\\':
                            builder.Append('\\');
                            break;
                        case '/':
                            builder.Append('/');
                            break;
                        case 'b':
                            builder.Append('\b');
                            break;
                        case 'f':
                            builder.Append('\f');
                            break;
                        case 'n':
                            builder.Append('\n');
                            break;
                        case 'r':
                            builder.Append('\r');
                            break;
                        case 't':
                            builder.Append('\t');
                            break;
                        case 'u':
                            builder.Append(ParseHex());
                            break;
                        default:
                            throw new FormatException();
                    }
                }

                throw new FormatException();
            }

            private char ParseHex()
            {
                if (_index + 4 > _text.Length)
                {
                    throw new FormatException();
                }

                int value = 0;
                for (int i = 0; i < 4; i++)
                {
                    char c = _text[_index + i];
                    int digit;
                    if (c >= '0' && c <= '9')
                    {
                        digit = c - '0';
                    }
                    else if (c >= 'a' && c <= 'f')
                    {
                        digit = c - 'a' + 10;
                    }
                    else if (c >= 'A' && c <= 'F')
                    {
                        digit = c - 'A' + 10;
                    }
                    else
                    {
                        throw new FormatException();
                    }

                    value = (value << 4) | digit;
                }

                _index += 4;
                return (char)value;
            }

            private JsonNode ParseNumber()
            {
                int start = _index;
                while (_index < _text.Length
                    && "+-.eE0123456789".IndexOf(_text[_index]) >= 0)
                {
                    _index++;
                }

                if (_index == start)
                {
                    throw new FormatException();
                }

                return new JsonNumber(_text.Substring(start, _index - start));
            }

            private bool Consume(char c)
            {
                if (_index < _text.Length && _text[_index] == c)
                {
                    _index++;
                    return true;
                }

                return false;
            }

            private void Expect(char c)
            {
                if (!Consume(c))
                {
                    throw new FormatException();
                }
            }

            private void ExpectWord(string word)
            {
                if (_index + word.Length > _text.Length
                    || string.CompareOrdinal(_text, _index, word, 0, word.Length) != 0)
                {
                    throw new FormatException();
                }

                _index += word.Length;
            }

            private void SkipWhitespace()
            {
                while (_index < _text.Length)
                {
                    char c = _text[_index];
                    if (c != ' ' && c != '\t' && c != '\r' && c != '\n')
                    {
                        break;
                    }

                    _index++;
                }
            }
        }
    }
}
