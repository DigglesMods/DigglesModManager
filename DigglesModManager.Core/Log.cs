using log4net;
using log4net.Appender;
using log4net.Core;
using log4net.Layout;
using log4net.Repository.Hierarchy;
using System;
using System.IO;
using System.Reflection;

namespace DigglesModManager
{
    /// <summary>
    /// Logging of the mod manager with log4net into <see cref="Paths.LogFileName"/> in the game directory.
    /// The log file is rotated at <see cref="MaxFileSize"/>: only one backup (e.g. diggles-mod-manager.1.log) is kept.
    /// </summary>
    public static class Log
    {
        public const string MaxFileSize = "5MB";
        public const int MaxBackupFiles = 1;

        private static readonly object _lock = new object();
        private static ILog _logger;
        private static string _configuredFile;

        /// <summary>
        /// Configures the logging for the current <see cref="Paths.ExePath"/>.
        /// Should be called after the game directory is detected. It is also called automatically at the first log entry.
        /// </summary>
        public static void Configure()
        {
            lock (_lock)
            {
                var logFile = Path.Combine(Paths.ExePath, Paths.LogFileName);
                if (_logger != null && string.Equals(_configuredFile, logFile, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var layout = new PatternLayout("%date{yyyy-MM-dd HH:mm:ss} %-5level %message%newline%exception");
                layout.ActivateOptions();

                var appender = new RollingFileAppender
                {
                    Name = "File",
                    File = logFile,
                    AppendToFile = true,
                    RollingStyle = RollingFileAppender.RollingMode.Size,
                    MaximumFileSize = MaxFileSize,
                    MaxSizeRollBackups = MaxBackupFiles,
                    StaticLogFileName = true,
                    PreserveLogFileNameExtension = true,
                    Encoding = GameEncoding.Log,
                    // the file is only opened while writing, so it can be read or deleted while the mod manager is running
                    LockingModel = new FileAppender.MinimalLock(),
                    Layout = layout,
                };
                appender.ActivateOptions();

                var repository = (Hierarchy)LogManager.GetRepository(Assembly.GetExecutingAssembly());
                repository.ResetConfiguration();
                repository.Root.RemoveAllAppenders();
                repository.Root.AddAppender(appender);
                repository.Root.Level = Level.Info;
                repository.Configured = true;

                _logger = LogManager.GetLogger(Assembly.GetExecutingAssembly(), "DigglesModManager");
                _configuredFile = logFile;
            }
        }

        private static ILog Logger
        {
            get
            {
                if (_logger == null)
                {
                    Configure();
                }
                return _logger;
            }
        }

        private static string WithLocation(string message, FileInfo fileInfo, int line)
        {
            return $"in \"{fileInfo.FullName}\" at line {line}: {message}";
        }

        public static void Info(string message)
        {
            Logger.Info(message);
        }

        public static void Warning(string message)
        {
            Logger.Warn(message);
        }

        public static void Warning(string message, FileInfo fileInfo, int line)
        {
            Logger.Warn(WithLocation(message, fileInfo, line));
        }

        public static void Error(string message)
        {
            Logger.Error(message);
        }

        public static void Error(string message, Exception exception)
        {
            Logger.Error(message, exception);
        }

        public static void Error(string message, FileInfo fileInfo, int line)
        {
            Logger.Error(WithLocation(message, fileInfo, line));
        }
    }
}
