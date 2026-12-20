// --------------------------------------------------------------------------------------------------------------------
// <copyright file="UiFreezeWatchdog.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   ReBrake: logs what the UI thread is doing when it stops responding (to %AppData%\ReBrake\logs\remux.log).
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.Helpers
{
    using System;
    using System.Diagnostics;
    using System.Linq;
    using System.Reflection;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Windows.Threading;

    using HandBrakeWPF.Services.Remux;

    public static class UiFreezeWatchdog
    {
        private static int started;
        private static long lastBeatTicks;
        private static string currentOperation = "(none)";
        private static string lastFinishedOperation = "(none)";
        private static int uiOsThreadId;

        [DllImport("kernel32.dll")]
        private static extern int GetCurrentThreadId();

        /// <summary>Call once on the UI thread.</summary>
        public static void Start(Dispatcher dispatcher)
        {
            if (Interlocked.Exchange(ref started, 1) == 1)
            {
                return;
            }

            try { uiOsThreadId = GetCurrentThreadId(); } catch { uiOsThreadId = 0; }
            Interlocked.Exchange(ref lastBeatTicks, Stopwatch.GetTimestamp());

            dispatcher.Hooks.OperationStarted += (s, e) => currentOperation = Describe(e.Operation);
            dispatcher.Hooks.OperationCompleted += (s, e) => { lastFinishedOperation = currentOperation; currentOperation = "(idle)"; };

            // Heartbeat from the UI thread.
            DispatcherTimer beat = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(500) };
            beat.Tick += (s, e) => Interlocked.Exchange(ref lastBeatTicks, Stopwatch.GetTimestamp());
            beat.Start();

            Thread watcher = new Thread(Watch) { IsBackground = true, Name = "ReBrake UI watchdog" };
            watcher.Start();
            RemuxLog.Write("watchdog started");
        }

        private static void Watch()
        {
            bool reported = false;
            TimeSpan? cpuAtReport = null;
            while (true)
            {
                Thread.Sleep(1000);
                double silent = (Stopwatch.GetTimestamp() - Interlocked.Read(ref lastBeatTicks)) / (double)Stopwatch.Frequency;
                if (silent > 5 && !reported)
                {
                    cpuAtReport = UiThreadCpu();
                    RemuxLog.Write($"UI FREEZE: no response for {silent:0}s. Running: {currentOperation}. Last finished: {lastFinishedOperation}. UI thread CPU {cpuAtReport?.TotalSeconds:0.0}s");
                    reported = true;
                }
                else if (reported && silent > 5 && cpuAtReport != null && silent > 10)
                {
                    TimeSpan? now = UiThreadCpu();
                    double used = (now - cpuAtReport)?.TotalSeconds ?? -1;
                    RemuxLog.Write($"UI FREEZE continues ({silent:0}s). UI thread used {used:0.0}s CPU in the last stretch ({(used > 2 ? "busy: likely a layout/loop" : "idle: likely waiting/deadlock")}). Running: {currentOperation}");
                    cpuAtReport = null; // one follow-up line is enough
                }
                else if (reported && silent < 2)
                {
                    RemuxLog.Write("UI responsive again");
                    reported = false;
                }
            }
        }

        private static TimeSpan? UiThreadCpu()
        {
            try
            {
                using Process p = Process.GetCurrentProcess();
                ProcessThread t = p.Threads.Cast<ProcessThread>().FirstOrDefault(x => x.Id == uiOsThreadId);
                return t?.TotalProcessorTime;
            }
            catch
            {
                return null;
            }
        }

        private static string Describe(DispatcherOperation op)
        {
            try
            {
                PropertyInfo name = op.GetType().GetProperty("Name", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                string n = name?.GetValue(op) as string;
                return $"{n ?? "?"} [{op.Priority}]";
            }
            catch
            {
                return $"? [{op.Priority}]";
            }
        }
    }
}
