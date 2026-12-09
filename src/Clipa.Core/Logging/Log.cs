using System;
using System.Globalization;

namespace Clipa.Core.Logging
{
    public enum LogLevel
    {
        Debug,
        Info,
        Warn,
        Error
    }

    public interface ILogSink
    {
        void Write(LogLevel level, string message);
    }

    /// <summary>
    /// Fachada de log. Nunca registrar conteúdo capturado, nomes de janelas, clipboard ou teclas digitadas.
    /// </summary>
    public static class Log
    {
        private static volatile ILogSink _sink;

        public static void SetSink(ILogSink sink)
        {
            _sink = sink;
        }

        public static void Debug(string format, params object[] args) { Write(LogLevel.Debug, format, args); }
        public static void Info(string format, params object[] args) { Write(LogLevel.Info, format, args); }
        public static void Warn(string format, params object[] args) { Write(LogLevel.Warn, format, args); }
        public static void Error(string format, params object[] args) { Write(LogLevel.Error, format, args); }

        public static void Error(Exception ex, string format, params object[] args)
        {
            Write(LogLevel.Error, Format(format, args) + " | " + (ex == null ? "(sem exceção)" : ex.ToString()), null);
        }

        private static void Write(LogLevel level, string format, object[] args)
        {
            ILogSink sink = _sink;
            if (sink == null) return;
            try
            {
                sink.Write(level, Format(format, args));
            }
            catch
            {
                // Log nunca pode derrubar o aplicativo.
            }
        }

        private static string Format(string format, object[] args)
        {
            if (format == null) return string.Empty;
            if (args == null || args.Length == 0) return format;
            try
            {
                return string.Format(CultureInfo.InvariantCulture, format, args);
            }
            catch (FormatException)
            {
                return format;
            }
        }
    }
}
