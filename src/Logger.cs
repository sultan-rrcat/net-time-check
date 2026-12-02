using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace NetTimeCheck
{
    /// <summary>
    /// Minimal daily log in %LOCALAPPDATA%\NetTimeCheck\logs. Nothing is written
    /// next to the exe, and logging must never break a scan, so write failures
    /// are swallowed on purpose.
    /// </summary>
    public static class Logger
    {
        private const string AppFolderName = "NetTimeCheck";
        private const string LogFolderName = "logs";

        private static readonly object Sync = new object();
        private static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppFolderName,
            LogFolderName);

        /// <summary>Today's log file; created by the first write.</summary>
        public static string CurrentLogPath
        {
            get
            {
                string name = "log-"
                    + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    + ".txt";
                return Path.Combine(Folder, name);
            }
        }

        public static void Info(string message)
        {
            Write("INFO ", message);
        }

        public static void Warn(string message)
        {
            Write("WARN ", message);
        }

        public static void Error(string message)
        {
            Write("ERROR", message);
        }

        public static void Error(string message, Exception ex)
        {
            Write("ERROR", ex == null ? message : message + " | " + ex);
        }

        private static void Write(string level, string message)
        {
            try
            {
                string line = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}{3}",
                    DateTime.Now,
                    level,
                    message,
                    Environment.NewLine);

                lock (Sync)
                {
                    Directory.CreateDirectory(Folder);
                    File.AppendAllText(CurrentLogPath, line, Encoding.UTF8);
                }
            }
            catch (IOException)
            {
                // Disk full, file locked, ...: a log line is never worth a crash.
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (SecurityException)
            {
            }
        }
    }
}
