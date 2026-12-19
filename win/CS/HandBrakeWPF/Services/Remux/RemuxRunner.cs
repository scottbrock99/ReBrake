// --------------------------------------------------------------------------------------------------------------------
// <copyright file="RemuxRunner.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   Runs FFmpeg for one remux job and reports progress.
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.Services.Remux
{
    using System;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    public class RemuxResult
    {
        public bool Success { get; set; }

        public bool Cancelled { get; set; }

        public string Log { get; set; }
    }

    public static class RemuxRunner
    {
        /// <param name="progress">Receives 0..1.</param>
        public static async Task<RemuxResult> RunAsync(string ffmpegPath, RemuxPlan plan, TimeSpan duration, IProgress<double> progress, CancellationToken token)
        {
            ProcessStartInfo psi = new ProcessStartInfo(ffmpegPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = false,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (string arg in plan.Arguments)
            {
                psi.ArgumentList.Add(arg);
            }

            // Only clean up a failed output if this run is what created (or was told to replace) it.
            bool mayDelete = !File.Exists(plan.OutputPath) || plan.Arguments.Contains("-y");

            StringBuilder log = new StringBuilder();
            log.AppendLine("ffmpeg " + string.Join(" ", plan.Arguments.ConvertAll(Quote)));

            using Process p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (s, e) =>
            {
                if (e.Data == null) return;
                double? fraction = ParseProgressLine(e.Data, duration);
                if (fraction.HasValue) progress?.Report(fraction.Value);
            };
            p.ErrorDataReceived += (s, e) =>
            {
                if (e.Data == null) return;
                lock (log) log.AppendLine(e.Data);
            };

            RemuxLog.Write("remux start: " + log.ToString().Trim());

            // Start off the UI thread: process start can stall while antivirus scans the exe.
            bool started = await Task.Run(() => p.Start()).ConfigureAwait(true);
            if (!started)
            {
                throw new InvalidOperationException("Could not start FFmpeg.");
            }

            p.BeginOutputReadLine();
            p.BeginErrorReadLine();

            bool cancelled = false;
            using (token.Register(() =>
            {
                cancelled = true;
                try { p.Kill(true); } catch { /* already gone */ }
            }))
            {
                await p.WaitForExitAsync(CancellationToken.None).ConfigureAwait(true);
            }

            await Task.Run(() => p.WaitForExit()).ConfigureAwait(true); // flush async readers off the UI thread

            if (cancelled)
            {
                if (mayDelete) TryDelete(plan.OutputPath);
                return new RemuxResult { Cancelled = true, Log = log.ToString() };
            }

            bool ok = p.ExitCode == 0 && File.Exists(plan.OutputPath);
            if (!ok && mayDelete)
            {
                TryDelete(plan.OutputPath);
            }
            else
            {
                progress?.Report(1.0);
            }

            RemuxLog.Write($"remux {(ok ? "ok" : "FAILED (exit " + p.ExitCode + ")")}: {plan.OutputPath}" + (ok ? string.Empty : Environment.NewLine + log));
            return new RemuxResult { Success = ok, Log = log.ToString() };
        }

        public static double? ParseProgressLine(string line, TimeSpan duration)
        {
            if (line == "progress=end") return 1.0;
            if (duration.TotalSeconds <= 0) return null;

            // FFmpeg's out_time_ms is actually microseconds, like out_time_us.
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal) || line.StartsWith("out_time_ms=", StringComparison.Ordinal))
            {
                string v = line.Substring(line.IndexOf('=') + 1);
                if (long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long us) && us >= 0)
                {
                    return Math.Min(1.0, us / 1_000_000.0 / duration.TotalSeconds);
                }
            }

            return null;
        }

        public static string Quote(string s) => s.Contains(' ') || s.Contains('"') ? "\"" + s.Replace("\"", "\\\"") + "\"" : s;

        private static void TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // leave partial file; nothing else to do
            }
        }
    }
}
