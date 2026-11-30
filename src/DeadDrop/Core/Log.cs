using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace DeadDrop
{
    internal enum LogLevel { Debug, Info, Warn, Error }

    // Appends to DeadDrop.log next to the game. The loader already started the file.
    internal static class Log
    {
        private static readonly object Gate = new object();
        private static string path;
        private static string lastLine;
        private static int repeats;

        public static string Folder { get; private set; }
        public static LogLevel Level { get; set; } = LogLevel.Info;

        public static void Init()
        {
            Folder = AppDomain.CurrentDomain.BaseDirectory;
            if (string.IsNullOrEmpty(Folder) || !CanWrite(Folder))
            {
                Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeadDrop");
                Directory.CreateDirectory(Folder);
            }
            path = Path.Combine(Folder, "DeadDrop.log");
        }

        public static void Debug(string area, string text) => Write(LogLevel.Debug, area, text);
        public static void Info(string area, string text) => Write(LogLevel.Info, area, text);
        public static void Warn(string area, string text) => Write(LogLevel.Warn, area, text);
        public static void Error(string area, string text) => Write(LogLevel.Error, area, text);

        // Unity errors whose stack mentions our code also go into our log.
        public static void HookUnity() => Application.logMessageReceivedThreaded += OnUnityLog;
        public static void UnhookUnity() => Application.logMessageReceivedThreaded -= OnUnityLog;

        private static void OnUnityLog(string message, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error) return;
            if ((stack ?? "").IndexOf("DeadDrop", StringComparison.Ordinal) < 0) return;
            Error("Unity", message + Environment.NewLine + stack);
        }

        private static void Write(LogLevel level, string area, string text)
        {
            if (path == null || level < Level) return;
            string body = "[" + level.ToString().ToLowerInvariant() + "] [" + area + "] " + text;
            lock (Gate)
            {
                // Collapse the same line repeating, so a per-frame error cannot flood the file.
                if (body == lastLine) { repeats++; return; }
                var sb = new StringBuilder();
                if (repeats > 0) sb.Append(Stamp()).Append(" [info] [Log] Last line repeated ").Append(repeats).Append(" more times").AppendLine();
                sb.Append(Stamp()).Append(' ').Append(body).AppendLine();
                lastLine = body;
                repeats = 0;
                try { File.AppendAllText(path, sb.ToString(), Encoding.UTF8); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static string Stamp() => DateTime.Now.ToString("HH:mm:ss.fff");

        private static bool CanWrite(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, "DeadDrop.write-test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
