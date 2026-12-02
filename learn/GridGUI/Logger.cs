using System;
using System.IO;
using System.Text;

static class Logger
{
    static readonly object _lock = new object();
    static readonly string _dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "MiniScanner","logs");
    public static void Info(string msg){ Write("INFO ", msg);}
    public static void Warn(string msg){ Write("WARN ", msg);}
    public static void Error(string msg, Exception ex = null)
    {
        Write("ERROR", ex==null? msg: msg+" | "+ex);
    }

    static void Write(string level, string msg)
    {
        try
        {
            string file = Path.Combine(_dir, "log-"+DateTime.Now.ToString("yyyy-MM-dd")+".txt");
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" ["+level+"] "+"[T"+System.Threading.Thread.CurrentThread.ManagedThreadId+"] "+msg+Environment.NewLine;
            lock (_lock)
            {
                Directory.CreateDirectory(_dir);
                File.AppendAllText(file, line, Encoding.UTF8);
            }
        }
        catch
        {
            //Logging must never crash the app. Swallow everything.
        }
    }
}