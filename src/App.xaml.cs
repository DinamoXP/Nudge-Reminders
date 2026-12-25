using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Reminders
{
    public partial class App : Application
    {
        // A copy using a different data folder (NUDGE_DATA_DIR, for testing) runs separately
        private static readonly string InstanceName = "NudgeReminders-7c1f" +
            (Environment.GetEnvironmentVariable("NUDGE_DATA_DIR") is { Length: > 0 } d
                ? "-" + Path.GetFullPath(d).ToLowerInvariant().Replace('\\', '_').Replace(':', '_') : "");
        private Mutex? _mutex;
        private EventWaitHandle? _showSignal;
        private Forms.NotifyIcon? _tray;
        private System.Windows.Threading.DispatcherTimer? _updateTimer;

        public static Store Store { get; } = new();
        public static Notifier Notifier { get; private set; } = null!;
        public static new App Current => (App)Application.Current;
        public MainWindow? MainWin { get; private set; }
        public bool Quitting { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += (_, ex) =>
            {
                Logger.Write("Unhandled: " + ex.Exception);
                MessageBox.Show(ex.Exception.Message, AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
                ex.Handled = true;
            };

            // Only one copy runs: a second launch just brings the first one's window up.
            // After Update Now, the old copy may still be closing: wait for it.
            _mutex = new Mutex(false, InstanceName);
            bool first;
            try { first = _mutex.WaitOne(e.Args.Contains(Updater.UpdatedArg) ? 30000 : 0); }
            catch (AbandonedMutexException) { first = true; }
            _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + "-show");
            if (!first)
            {
                _mutex = null;
                // A toast click is delivered to the running copy by Windows, so only a normal launch shows the window.
                if (!e.Args.Contains(Toast.ActivatedArg)) _showSignal.Set();
                Shutdown();
                return;
            }
            new Thread(() =>
            {
                while (_showSignal.WaitOne()) Dispatcher.Invoke(ShowMain);
            }) { IsBackground = true }.Start();

            Updater.CleanupOld();
            Store.Load();
            ThemeManager.Apply(Store.Settings.Theme);
            ApplyStartWithWindows(Store.Settings.StartWithWindows);
            Notifier = new Notifier(Store);
            Toast.Activated += args => Dispatcher.BeginInvoke(() => OnToast(args));
            Toast.Initialize();

            CreateTray();
            MainWin = new MainWindow();
            bool minimized = e.Args.Contains("--minimized") || e.Args.Contains(Toast.ActivatedArg);
            if (Snapshot.Dir != null)
            {
                // Test mode: render off-screen without taking focus, then exit
                MainWin.ShowActivated = false;
                MainWin.WindowStartupLocation = WindowStartupLocation.Manual;
                MainWin.Left = -20000; MainWin.Top = -20000;
                MainWin.Show();
                _ = Snapshot.Run(MainWin);
                return;
            }
            if (!minimized) MainWin.Show();

            Notifier.Start();
            StartUpdateChecks();
        }

        // Updates
        /// <summary>Checks GitHub a few seconds after start, then once a day (if turned on in Settings).</summary>
        private void StartUpdateChecks()
        {
            _updateTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            _updateTimer.Tick += async (_, _) =>
            {
                _updateTimer.Interval = TimeSpan.FromHours(1);
                if (!Store.Settings.CheckForUpdates || Updater.Available != null) return;
                if (Updater.LastCheck is DateTime t && DateTime.Now - t < TimeSpan.FromHours(24)) return;
                try { await Updater.CheckAsync(); }
                catch (Exception ex) { Logger.Write("Update check: " + ex.Message); }
            };
            _updateTimer.Start();
        }

        /// <summary>Downloads the new version, checks it, swaps it in and restarts. False if it didn't happen.</summary>
        public async System.Threading.Tasks.Task<bool> InstallUpdateAsync(Window owner, Action<string> status)
        {
            var info = Updater.Available;
            if (info == null) return false;
            if (Updater.CannotSelfUpdate() is string why)
            {
                MessageBox.Show(owner, why, AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }
            try
            {
                status("Downloading… 0%");
                string file = await Updater.DownloadAsync(info, new Progress<double>(p => status($"Downloading… {p * 100:0}%")));
                status("Restarting…");
                Store.Save();
                Updater.SwapAndStart(file);
                Quit();
                return true;
            }
            catch (Exception ex)
            {
                Logger.Write("Update: " + ex);
                MessageBox.Show(owner, "The update didn't work: " + ex.Message + "\n\nYou can also download it from the project page.",
                    AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        public void ShowAbout()
        {
            ShowMain();
            if (MainWin == null) return;
            foreach (Window w in Windows)
                if (w is AboutWindow open) { open.Activate(); return; }
            new AboutWindow { Owner = MainWin }.ShowDialog();
        }

        private void OnToast(string argument)
        {
            var args = Toast.ParseArgs(argument);
            args.TryGetValue("action", out string? action);
            args.TryGetValue("id", out string? id);
            if (id == null) { ShowMain(); return; }

            switch (action)
            {
                case "complete":
                    Store.SetCompleted(id, true);
                    break;
                case "snooze":
                    var r = Store.Find(id);
                    if (r != null && !r.Completed)
                    {
                        // Only the notification moves; the reminder's own date (and its repeat) stays.
                        r.SnoozedUntil = DateTime.Now.AddMinutes(10);
                        r.Shown = false;
                        Store.AddOrUpdate(r);
                    }
                    break;
                default:
                    ShowMain();
                    MainWin?.Select(id);
                    break;
            }
        }

        private void CreateTray()
        {
            var icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application;
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open " + AppInfo.Name, null, (_, _) => ShowMain());
            menu.Items.Add("New reminder", null, (_, _) => { ShowMain(); MainWin?.NewReminder(); });
            menu.Items.Add("About", null, (_, _) => ShowAbout());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit", null, (_, _) => Quit());
            _tray = new Forms.NotifyIcon
            {
                Icon = icon,
                Text = AppInfo.Name,
                Visible = true,
                ContextMenuStrip = menu
            };
            _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowMain(); };
        }

        public void ShowMain()
        {
            MainWin ??= new MainWindow();
            MainWin.Show();
            if (MainWin.WindowState == WindowState.Minimized) MainWin.WindowState = WindowState.Normal;
            MainWin.Activate();
            MainWin.Topmost = true;   // reliably bring to front
            MainWin.Topmost = false;
            MainWin.Focus();
        }

        public void Quit()
        {
            Quitting = true;
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            MainWin?.Close();
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Toast.Shutdown();
            try { _mutex?.ReleaseMutex(); } catch { }
            _tray?.Dispose();
            base.OnExit(e);
        }

        public static void ApplyStartWithWindows(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (key == null) return;
                // Entries from earlier names (only if they are ours: they end with --minimized)
                foreach (var old in AppInfo.LegacyNames)
                    if (key.GetValue(old) is string legacy && legacy.EndsWith("--minimized")) key.DeleteValue(old);
                if (enabled) key.SetValue(AppInfo.Name, $"\"{Environment.ProcessPath}\" --minimized");
                else if (key.GetValue(AppInfo.Name) != null) key.DeleteValue(AppInfo.Name);
            }
            catch (Exception ex) { Logger.Write("Start with Windows: " + ex.Message); }
        }

        public static void OpenDataFolder()
        {
            Directory.CreateDirectory(Store.DataDir);
            Process.Start(new ProcessStartInfo("explorer.exe", Store.DataDir) { UseShellExecute = true });
        }
    }
}
