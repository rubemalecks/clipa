using System;
using System.Globalization;
using System.IO;

namespace Clipa.Core.Export
{
    /// <summary>Nomes de arquivo Clipa_yyyy-MM-dd_HH-mm-ss-fff.ext sem sobrescrita silenciosa.</summary>
    public static class CaptureFileNames
    {
        public const string Prefix = "Clipa_";
        private const int MaxAttempts = 1000;

        public static string BuildBaseName(DateTime timestamp)
        {
            return Prefix + timestamp.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
        }

        public static string NextAvailablePath(string directory, DateTime timestamp, string suffix,
            string extension, Func<string, bool> exists)
        {
            if (directory == null) throw new ArgumentNullException("directory");
            if (exists == null) throw new ArgumentNullException("exists");
            if (string.IsNullOrEmpty(extension)) throw new ArgumentException("Extensão obrigatória.", "extension");
            if (extension[0] != '.') extension = "." + extension;

            string baseName = BuildBaseName(timestamp) + (suffix ?? string.Empty);
            string path = Path.Combine(directory, baseName + extension);
            for (int n = 2; exists(path); n++)
            {
                if (n > MaxAttempts) throw new IOException("Não foi possível gerar um nome de arquivo livre.");
                path = Path.Combine(directory, baseName + "_" + n.ToString(CultureInfo.InvariantCulture) + extension);
            }
            return path;
        }
    }
}
