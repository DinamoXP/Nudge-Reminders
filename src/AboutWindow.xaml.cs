using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace Reminders
{
    public partial class AboutWindow : Window
    {
        private bool _busy;

        public AboutWindow()
        {
            InitializeComponent();
            DarkTitleBar.Attach(this);
            Title = "About " + AppInfo.Name;
            NameText.Text = AppInfo.Name;
            var built = Updater.BuildTime;
            VersionText.Text = $"Version {Updater.CurrentText}" +
                               (built > DateTime.MinValue ? $"  ·  built {built:d MMM yyyy, HH:mm}" : "");
            CopyrightText.Text = $"© {Math.Max(2026, DateTime.Now.Year)} ";
            AuthorText.Text = AppInfo.Author;
            AuthorLink.NavigateUri = new Uri(AppInfo.Website);
            AuthorLink.ToolTip = "www.karaduz.com";

            ProjectLink.NavigateUri = new Uri(AppInfo.RepoUrl);
            ReleasesLink.NavigateUri = new Uri(AppInfo.RepoUrl + "/releases");
            IssuesLink.NavigateUri = new Uri(AppInfo.RepoUrl + "/issues");
            LicenseLink.NavigateUri = new Uri(AppInfo.RepoUrl + "/blob/main/LICENSE");
            UpstreamLink.NavigateUri = new Uri(AppInfo.Upstream);

            Updater.Changed += OnUpdaterChanged;
            Closed += (_, _) => Updater.Changed -= OnUpdaterChanged;
            ShowState();
        }

        private void OnUpdaterChanged() => Dispatcher.BeginInvoke(ShowState);

        private void ShowState()
        {
            if (_busy) return;
            var info = Updater.Available;
            if (info != null)
            {
                UpdateStatus.Text = $"Version {info.Version.ToString(3)} is available. You have {Updater.CurrentText}.";
                UpdateButton.Visibility = Visibility.Visible;
            }
            else
            {
                UpdateStatus.Text = Updater.LastCheck is DateTime t
                    ? $"You have the latest version. Last checked {t:HH:mm}."
                    : App.Store.Settings.CheckForUpdates
                        ? "Checks for new versions at start and once a day."
                        : "Automatic checks are off (Settings > Updates).";
                UpdateButton.Visibility = Visibility.Collapsed;
            }
        }

        private async void Check_Click(object sender, RoutedEventArgs e)
        {
            CheckButton.IsEnabled = false;
            UpdateStatus.Text = "Checking…";
            try
            {
                await Updater.CheckAsync();
                ShowState();
            }
            catch (Exception ex)
            {
                Logger.Write("Update check: " + ex.Message);
                UpdateStatus.Text = "Couldn't reach GitHub. Check your internet connection and try again.";
            }
            finally { CheckButton.IsEnabled = true; }
        }

        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            _busy = true;
            CheckButton.IsEnabled = UpdateButton.IsEnabled = false;
            bool ok = await App.Current.InstallUpdateAsync(this, s => UpdateStatus.Text = s);
            _busy = false;
            if (!ok)
            {
                CheckButton.IsEnabled = UpdateButton.IsEnabled = true;
                ShowState();
            }
        }

        private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
            catch (Exception ex) { Logger.Write("Open link: " + ex.Message); }
            e.Handled = true;
        }
    }
}
