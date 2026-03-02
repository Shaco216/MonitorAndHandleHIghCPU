using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Threading;

class Program
{
    private static double CpuThreshold = 90.0;
    private const int CheckIntervalMs = 5000;
    private const int CpuSampleMs = 500;
    private const string ThresholdFileName = "Threshhold.txt";

    static void Main()
    {
        Console.Title = "CPU Process Monitor";
        Console.WriteLine("CPU Process Monitor Started");
        Console.WriteLine(new string('-', 85));
        Console.WriteLine();

        CpuThreshold = LoadCpuThreshold();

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

    static double LoadCpuThreshold()
    {
        var candidatePaths = new[]
        {
            Path.Combine(AppContext.BaseDirectory, ThresholdFileName),
            Path.Combine(Environment.CurrentDirectory, ThresholdFileName),
            ThresholdFileName
        };

        foreach (var path in candidatePaths)
        {
            try
            {
                if (!File.Exists(path))
                    continue;

                var text = File.ReadAllText(path).Trim();

                if (string.IsNullOrEmpty(text))
                    continue;

                if (double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var value) ||
                    double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out value))
                {
                    // Clamp to reasonable CPU percentage range
                    if (value < 0) value = 0;
                    if (value > 100) value = 100;

                    Console.ForegroundColor = ConsoleColor.Cyan;
                    Console.WriteLine($"Loaded CPU threshold {value:F2}% from '{path}'");
                    Console.ResetColor();

                    return value;
                }
                else
                {
                    Console.ForegroundColor = ConsoleColor.DarkYellow;
                    Console.WriteLine($"Unable to parse threshold in '{path}': '{text}'");
                    Console.ResetColor();
                }
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.DarkRed;
                Console.WriteLine($"Failed reading threshold file '{path}': {ex.Message}");
                Console.ResetColor();
            }
        }

        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine($"Using default CPU threshold {CpuThreshold:F2}%");
        Console.ResetColor();

        return CpuThreshold;
    }

    static void PrintHeader()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"Scan Time: {DateTime.Now}    Threshold: {CpuThreshold:F02}%");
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
            string filePath = null;
            string args = string.Empty;

            // Try to get path from MainModule (may throw for system processes)
            try
            {
                filePath = process.MainModule?.FileName;
            }
            catch
            {
                // ignore - fallback to WMI below
            }

            // Try to get full command line via WMI (may require System.Management)
            string commandLine = null;
            try
            {
                commandLine = GetCommandLine(process.Id);
            }
            catch
            {
                // ignore, we may still have filePath
            }

            if (!string.IsNullOrEmpty(commandLine))
            {
                var (exe, remaining) = SplitCommandLine(commandLine);
                if (string.IsNullOrEmpty(filePath))
                    filePath = exe;
                else
                    args = remaining;
            }

            if (string.IsNullOrEmpty(filePath))
                throw new InvalidOperationException("Kann den Pfad zur ausführbaren Datei nicht ermitteln.");

            string folder = Path.GetDirectoryName(filePath);

            // Öffne Explorer und selektiere die Datei
            try
            {
                Process.Start("explorer.exe", $"/select,\"{filePath}\"");
            }
            catch
            {
                // Ignoriere Fehler beim Öffnen des Explorers
            }

            string processName = process.ProcessName;
            int pid = process.Id;

            // Beende Prozess
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit();
                }
            }
            catch (Exception exKill)
            {
                throw new InvalidOperationException($"Prozess konnte nicht beendet werden: {exKill.Message}");
            }

            // Starte EXE neu mit evtl. Argumenten
            var psi = new ProcessStartInfo
            {
                FileName = filePath,
                Arguments = args,
                UseShellExecute = true,
                WorkingDirectory = folder ?? string.Empty
            };

            Process.Start(psi);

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

    // Versucht per WMI die vollständige CommandLine zu lesen
    static string GetCommandLine(int pid)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                $"SELECT CommandLine FROM Win32_Process WHERE ProcessId = {pid}");
            using var results = searcher.Get();
            foreach (ManagementObject mo in results)
            {
                return mo["CommandLine"] as string;
            }
        }
        catch
        {
            // WMI kann fehlschlagen (z. B. Berechtigungen) -> null zurückgeben
        }

        return null;
    }

    // Einfache Aufteilung einer CommandLine in exe und restliche Argumente
    static (string exe, string args) SplitCommandLine(string commandLine)
    {
        if (string.IsNullOrEmpty(commandLine))
            return (null, null);

        commandLine = commandLine.Trim();

        if (commandLine.StartsWith("\""))
        {
            int secondQuote = commandLine.IndexOf('"', 1);
            if (secondQuote > 1)
            {
                string exe = commandLine.Substring(1, secondQuote - 1);
                string rest = commandLine.Length > secondQuote + 1 ? commandLine.Substring(secondQuote + 1).Trim() : string.Empty;
                return (exe, rest);
            }
        }
        else
        {
            int firstSpace = commandLine.IndexOf(' ');
            if (firstSpace > 0)
            {
                string exe = commandLine.Substring(0, firstSpace);
                string rest = commandLine.Substring(firstSpace + 1).Trim();
                return (exe, rest);
            }
            else
            {
                return (commandLine, string.Empty);
            }
        }

        return (commandLine, string.Empty);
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