using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Clipa.Core.Logging;

namespace Clipa.App.Services
{
    /// <summary>Log local rotativo: clipa.log + até 3 arquivos antigos de 1 MB.</summary>
    internal sealed class FileLogger : ILogSink
    {
        private const long MaxBytes = 1024 * 1024;
        private const int KeepFiles = 3;

        private readonly object _lock = new object();
        private readonly string _directory;
        private readonly string _path;

        public FileLogger(string directory)
        {
            _directory = directory;
            Directory.CreateDirectory(directory);
            _path = Path.Combine(directory, "clipa.log");
        }

        public string FilePath { get { return _path; } }

        public void Write(LogLevel level, string message)
        {
            string line = string.Format(CultureInfo.InvariantCulture, "{0:yyyy-MM-dd HH:mm:ss.fff} [{1,-5}] [T{2}] {3}{4}",
                DateTime.Now, level.ToString().ToUpperInvariant(), Thread.CurrentThread.ManagedThreadId, message, Environment.NewLine);
            lock (_lock)
            {
                try
                {
                    RotateIfNeeded();
                    File.AppendAllText(_path, line, Encoding.UTF8);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }

        private void RotateIfNeeded()
        {
            var info = new FileInfo(_path);
            if (!info.Exists || info.Length < MaxBytes) return;

            for (int i = KeepFiles - 1; i >= 1; i--)
            {
                string src = Archive(i), dst = Archive(i + 1);
                if (!File.Exists(src)) continue;
                if (File.Exists(dst)) File.Delete(dst);
                File.Move(src, dst);
            }
            string first = Archive(1);
            if (File.Exists(first)) File.Delete(first);
            File.Move(_path, first);
        }

        private string Archive(int n)
        {
            return Path.Combine(_directory, "clipa." + n.ToString(CultureInfo.InvariantCulture) + ".log");
        }
    }
}
