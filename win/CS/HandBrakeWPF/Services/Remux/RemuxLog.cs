// --------------------------------------------------------------------------------------------------------------------
// <copyright file="RemuxLog.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   Small log for the Remux feature: %AppData%\ReBrake\logs\remux.log
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.Services.Remux
{
    using System;
    using System.IO;

    public static class RemuxLog
    {
        private static readonly object Gate = new object();

        public static string FilePath { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReBrake", "logs", "remux.log");

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    FileInfo info = new FileInfo(FilePath);
                    if (info.Exists && info.Length > 2_000_000)
                    {
                        File.Delete(FilePath + ".old");
                        File.Move(FilePath, FilePath + ".old");
                    }

                    File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
                }
            }
            catch
            {
                // logging must never break remuxing
            }
        }
    }
}
