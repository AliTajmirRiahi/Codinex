using System;
using System.IO;
using System.Text;

namespace Codinex.VisualStudio.CommitMessages
{
    /// <summary>
    /// Standalone troubleshooting snippet for the Git Changes commit-message button.
    /// If enabled for diagnostics, writes to %TEMP%\Codinex-GitCommit-debug.log.
    /// </summary>
    public static class TempDebugLog
    {
        private const long MaxBytes = 5 * 1024 * 1024;
        private static readonly object Gate = new object();

        public static string FilePath { get; } =
            Path.Combine(Path.GetTempPath(), "Codinex-GitCommit-debug.log");

        public static void Write(string area, string message)
        {
            try
            {
                lock (Gate)
                {
                    var info = new FileInfo(FilePath);
                    if (info.Exists && info.Length > MaxBytes)
                    {
                        File.Delete(FilePath);
                    }

                    File.AppendAllText(
                        FilePath,
                        $"{DateTime.Now:HH:mm:ss.fff} [T{Environment.CurrentManagedThreadId}] {area}: {message}{Environment.NewLine}",
                        Encoding.UTF8);
                }
            }
            catch
            {
                // Diagnostics must never disturb Visual Studio.
            }
        }
    }
}
