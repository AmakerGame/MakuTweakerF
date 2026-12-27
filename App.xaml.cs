using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using MicaWPF.Styles;
using MicaWPF.Core.Enums;
using MakuTweakerNew.Properties;

namespace MakuTweakerNew
{
    public partial class App : Application
    {
        private static Mutex _mutex = null;
        protected override void OnStartup(StartupEventArgs e)
        {
            string[] args = e.Args ?? Array.Empty<string>();
            if (CliCommands.TryHandle(args, out bool openApps))
            {
                Application.Current.Shutdown();
                return;
            }

            MigrateSettings();

            if (openApps && args.Length > 1)
            {
                e.Args[0] = "/app";
            }

            const string appName = "MakuTweaker_SingleInstance_Mutex";
            bool createdNew;

            _mutex = new Mutex(true, appName, out createdNew);

            if (!createdNew)
            {
                Application.Current.Shutdown();
                return;
            }

            Environment.SetEnvironmentVariable("LHM_NO_RING0", "1");
            base.OnStartup(e);
        }

        /// <summary>Переносит настройки пользователя при обновлении программы.</summary>
        private static void MigrateSettings()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MakuTweaker");
                string marker = Path.Combine(dir, "settings.version");
                const string current = "5.9.0";
                Directory.CreateDirectory(dir);
                if (!File.Exists(marker) || File.ReadAllText(marker).Trim() != current)
                {
                    try
                    {
                        Settings.Default.Upgrade();
                        Settings.Default.Save();
                    }
                    catch { }
                    File.WriteAllText(marker, current);
                }
            }
            catch { }
        }

        private readonly string logFolder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

        public App()
        {
            this.DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        private void OnDispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            HandleCrash("Unhandled UI Exception", e.Exception, 2);
            e.Handled = true;
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            HandleCrash("Unhandled Critical Exception", e.ExceptionObject as Exception, 1);
        }

        private void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            HandleCrash("Unhandled Task Exception", e.Exception, 3);
            e.SetObserved();
        }

        private void HandleCrash(string errorType, Exception? ex, int exitCode)
        {
            if (ex == null) return;

            Exception logException = ex;
            while (logException.InnerException != null) logException = logException.InnerException;
            string innerChain = ex.ToString();

            string errorDetails = $"MakuTweaker 5.9.0 Crash [{DateTime.Now:yyyy-MM-dd HH:mm:ss}]\n{errorType}\n\n" +
                                  GetExceptionDetails(logException) + "\n\n[Full Exception Chain]\n" + innerChain;

            try
            {
                Directory.CreateDirectory(logFolder);
                string logFilePath = Path.Combine(logFolder, $"makutw-crash_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt");

                string chatMessage = "If MakuTweaker crashed through no fault of your own, please report this crash in the GitHub Repository:\nhttps://github.com/MarkAdderly/MakuTweaker\n\n" +
                                     "Если MakuTweaker крашнулся не по вашей вине, то, пожалуйста, сообщите об этом на GitHub репозитории:\nhttps://github.com/MarkAdderly/MakuTweaker";

                errorDetails += "\n\n" + chatMessage;
                File.WriteAllText(logFilePath, errorDetails);

                iNKORE.UI.WPF.Modern.Controls.MessageBox.Show($"Unfortunately, MakuTweaker Has Crashed! :(\n\nError: {logException.Message}\n\nCrash Log Saved To Desktop.",
                                "MakuTweaker Crash", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch
            {
                iNKORE.UI.WPF.Modern.Controls.MessageBox.Show($"Unfortunately, MakuTweaker Has Crashed! :(\n\nError: {logException.Message}\n\nCrash Log Failed to Save.",
                                "MakuTweaker Crash", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            Application.Current.Shutdown(exitCode);
        }

        private string GetExceptionDetails(Exception ex)
        {
            string className = "Unknown Class / Page";
            string methodName = "Unknown Function";
            string lineNum = "ReleaveVerNoNumber";

            try
            {
                var stackTrace = new System.Diagnostics.StackTrace(ex, true);
                System.Diagnostics.StackFrame targetFrame = null;
                for (int i = 0; i < stackTrace.FrameCount; i++)
                {
                    var frame = stackTrace.GetFrame(i);
                    var method = frame?.GetMethod();
                    if (method != null && method.DeclaringType != null)
                    {
                        if (method.DeclaringType.FullName.StartsWith("MakuTweakerNew"))
                        {
                            targetFrame = frame;
                            break;
                        }
                    }
                }

                if (targetFrame == null && stackTrace.FrameCount > 0)
                {
                    targetFrame = stackTrace.GetFrame(0);
                }

                if (targetFrame != null)
                {
                    var method = targetFrame.GetMethod();
                    if (method != null)
                    {
                        methodName = method.Name;
                        className = method.DeclaringType?.FullName ?? method.DeclaringType?.Name ?? "Unknown Class";
                    }

                    int fileLineNumber = targetFrame.GetFileLineNumber();
                    if (fileLineNumber > 0)
                    {
                        lineNum = fileLineNumber.ToString();
                    }
                }
            }
            catch
            {
            }

            return $"[Crash Origin]\nPage/Class: {className}\nFunction: {methodName}\nLine: {lineNum}\n\n" +
                   $"[Message]\n{ex.Message}\n\n" +
                   $"[StackTrace]\n{ex.StackTrace}\n\n" +
                   $"[TargetSite]\n{ex.TargetSite}\n\n" +
                   $"[Data]\n{(ex.Data.Count > 0 ? string.Join(", ", ex.Data.Keys) : "No Data")}\n\n";
        }
    }
}
