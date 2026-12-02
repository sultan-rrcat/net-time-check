using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.NetworkInformation;

class Program
{
    static void Main()
    {
        List<string> ips = new List<string>();
        for (int i = 1; i < 255; i++)
        {
            ips.Add($"200.200.200.{i}");
        }

        using Ping ping = new Ping();

        for (int i = 0; i < ips.Count; i++)
        {
            string ip = ips[i];
            PingReply reply = ping.Send(ip, 500);

            if (reply.Status == IPStatus.Success)
            {
                Console.WriteLine($"{ip}: ONLINE ✅");
                CheckTime(ip);
            }
            else
            {
                Console.WriteLine($"{ip}: OFFLINE ❌");
            }
        }

        Console.WriteLine("Press 'Enter' to exit");
        Console.ReadLine();
    }

    static void CheckTime(string ip, int timeoutMs = 3000)
    {
        ProcessStartInfo psi = new ProcessStartInfo
        {
            FileName = "net.exe",
            Arguments = $@"time \\{ip}",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using Process process = Process.Start(psi);
        if (process == null)
        {
            Console.WriteLine($"Could not start net.exe for {ip}");
            return;
        }

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(timeoutMs))
        {
            try { process.Kill(); } catch { }
            Console.WriteLine($"Timed out checking time on {ip}");
            return;
        }

        string output = outputTask.GetAwaiter().GetResult();
        string error = errorTask.GetAwaiter().GetResult();

        if (process.ExitCode == 0)
        {
            Console.WriteLine($"Success ({ip}): {output.Trim()}");
        }
        else
        {
            string message = string.IsNullOrWhiteSpace(error) ? output : error;
            Console.WriteLine($"Failed on {ip} (Exit Code {process.ExitCode}): {message.Trim()}");
        }
    }
}