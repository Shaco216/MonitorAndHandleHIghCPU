using System;
using System.Diagnostics;
using System.Threading;

class Program
{
    private const double CpuThreshold = 90.0;
    private const int CheckIntervalMs = 5000;
    private const int CpuSampleMs = 500;

    static void Main()
    {
        Console.Title = "CPU Process Monitor";
        Console.WriteLine("CPU Process Monitor Started");
        Console.WriteLine(new string('-', 85));
        Console.WriteLine();

        //while (true)
        //{
        PrintHeader();

        var processes = Process.GetProcesses();

        foreach (var process in processes)
        {
            try
            {
                if (process.HasExited)
                    continue;

                double cpuUsage = GetCpuUsage(process);

                PrintProcessRow(process, cpuUsage);

                if (cpuUsage > CpuThreshold)
                {
                    RestartProcess(process);
                }
            }
            catch
            {
                PrintSkipped(process);
            }
        }

        Console.WriteLine();
        Console.WriteLine("Scan complete. Waiting...");
        Thread.Sleep(CheckIntervalMs);
        Console.Clear();
        //}
    }

    static void PrintHeader()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"Scan Time: {DateTime.Now}");
        Console.WriteLine(new string('-', 85));
        Console.WriteLine(
            $"{Pad("Process", 25)}" +
            $"{Pad("PID", 8)}" +
            $"{Pad("Threads", 10)}" +
            $"{Pad("CPU %", 10)}" +
            $"{Pad("Status", 10)}"
        );
        Console.WriteLine(new string('-', 85));
        Console.ResetColor();
    }

    static void PrintProcessRow(Process process, double cpuUsage)
    {
        string status = cpuUsage > CpuThreshold ? "HIGH" : "OK";

        if (cpuUsage > CpuThreshold)
            Console.ForegroundColor = ConsoleColor.Red;
        else
            Console.ForegroundColor = ConsoleColor.Green;

        Console.WriteLine(
            $"{Pad(process.ProcessName, 25)}" +
            $"{Pad(process.Id.ToString(), 8)}" +
            $"{Pad(process.Threads.Count.ToString(), 10)}" +
            $"{Pad(cpuUsage.ToString("F2"), 10)}" +
            $"{Pad(status, 10)}"
        );

        Console.ResetColor();
    }

    static void PrintSkipped(Process process)
    {
        Console.ForegroundColor = ConsoleColor.DarkYellow;

        Console.WriteLine(
            $"{Pad(process.ProcessName, 25)}" +
            $"{Pad(process.Id.ToString(), 8)}" +
            $"{Pad("-", 10)}" +
            $"{Pad("-", 10)}" +
            $"{Pad("SKIPPED", 10)}"
        );

        Console.ResetColor();
    }

    static void RestartProcess(Process process)
    {
        try
        {
            string filePath = process.MainModule.FileName;
            string processName = process.ProcessName;
            int pid = process.Id;

            process.Kill();
            process.WaitForExit();

            Process.Start(filePath);

            Console.ForegroundColor = ConsoleColor.Blue;
            Console.WriteLine(
                $"{Pad(processName, 25)}" +
                $"{Pad(pid.ToString(), 8)}" +
                $"{Pad("-", 10)}" +
                $"{Pad("-", 10)}" +
                $"{Pad("RESTARTED", 10)}"
            );
            Console.ResetColor();
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.DarkRed;
            Console.WriteLine(
                $"{Pad(process.ProcessName, 25)}" +
                $"{Pad(process.Id.ToString(), 8)}" +
                $"{Pad("-", 10)}" +
                $"{Pad("-", 10)}" +
                $"{Pad("ERROR", 10)}"
            );

            Console.WriteLine($"   Restart failed: {ex.Message}");
            Console.ResetColor();
        }
    }

    static double GetCpuUsage(Process process)
    {
        TimeSpan startCpu = process.TotalProcessorTime;
        DateTime startTime = DateTime.UtcNow;

        Thread.Sleep(CpuSampleMs);

        if (process.HasExited)
            return 0;

        TimeSpan endCpu = process.TotalProcessorTime;
        DateTime endTime = DateTime.UtcNow;

        double cpuUsedMs = (endCpu - startCpu).TotalMilliseconds;
        double totalMsPassed = (endTime - startTime).TotalMilliseconds;

        return cpuUsedMs / (Environment.ProcessorCount * totalMsPassed) * 100;
    }

    static string Pad(string text, int length)
    {
        if (text.Length > length)
            return text.Substring(0, length - 3) + "...";

        return text.PadRight(length);
    }
}