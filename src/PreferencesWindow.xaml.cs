using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Reminders
{
    public partial class PreferencesWindow : Window
    {
        private bool _ready;   // no preview sounds while the window is filling in

        public PreferencesWindow()
        {
            InitializeComponent();
            DarkTitleBar.Attach(this);
            var s = App.Store.Settings;
            SoundBox.IsChecked = s.PlaySound;
            StartupBox.IsChecked = s.StartWithWindows;
            TrayBox.IsChecked = s.CloseToTray;
            SundayBox.IsChecked = s.WeekStartsSunday;
            UpdatesBox.IsChecked = s.CheckForUpdates;
            DataPath.Text = ShortPath(Store.DataFile);
            ThemeBox.SelectedIndex = Math.Max(0, Array.IndexOf(ThemeManager.Modes, s.Theme));
            FillSounds(s.Sound);
            _ready = true;
        }

        private void FillSounds(string selected)
        {
            SoundCombo.Items.Clear();
            SoundCombo.Items.Add(new ComboBoxItem { Content = "Windows default", Tag = Sounds.WindowsDefault });
            foreach (var (key, name) in Sounds.BuiltIn)
                SoundCombo.Items.Add(new ComboBoxItem { Content = name, Tag = key });
            if (Sounds.IsFile(selected))
                SoundCombo.Items.Add(new ComboBoxItem { Content = Sounds.DisplayName(selected), Tag = selected, ToolTip = selected[Sounds.FilePrefix.Length..] });
            SoundCombo.SelectedItem = SoundCombo.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == selected)
                                      ?? SoundCombo.Items[1];
        }

        private string SelectedSound => (SoundCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? Sounds.BuiltIn[0].Key;

        private void SoundCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_ready) Sounds.Play(SelectedSound);
        }

        private void Preview_Click(object sender, RoutedEventArgs e)
        {
            if (!Sounds.Play(SelectedSound))
                System.Windows.MessageBox.Show(this, "This sound could not be played.", "Settings",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void ChooseSound_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose a notification sound",
                Filter = "WAV sound (*.wav)|*.wav",
                InitialDirectory = Environment.ExpandEnvironmentVariables(@"%WINDIR%\Media"),
            };
            if (dlg.ShowDialog(this) != true) return;
            if (!Sounds.CanPlayFile(dlg.FileName))
            {
                System.Windows.MessageBox.Show(this,
                    "This file can't be played. Choose a standard (PCM) .wav file.",
                    "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _ready = false;
            FillSounds(Sounds.FilePrefix + dlg.FileName);
            _ready = true;
            Sounds.Play(SelectedSound);
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var s = App.Store.Settings;
            s.PlaySound = SoundBox.IsChecked == true;
            s.Sound = SelectedSound;
            s.StartWithWindows = StartupBox.IsChecked == true;
            s.CloseToTray = TrayBox.IsChecked == true;
            s.WeekStartsSunday = SundayBox.IsChecked == true;
            s.CheckForUpdates = UpdatesBox.IsChecked == true;
            var theme = (ThemeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "System";
            if (theme != s.Theme) { s.Theme = theme; ThemeManager.Apply(theme); }
            App.ApplyStartWithWindows(s.StartWithWindows);
            App.Store.Save();
            DialogResult = true;
        }

        private void Test_Click(object sender, RoutedEventArgs e)
        {
            // Test with what is on screen, even before Save.
            var s = App.Store.Settings;
            (bool oldPlay, string oldSound) = (s.PlaySound, s.Sound);
            s.PlaySound = SoundBox.IsChecked == true;
            s.Sound = SelectedSound;
            App.Notifier.Show(new Reminder
            {
                Id = "test-notification",
                Title = "Test reminder",
                Description = "Notifications are working.",
            });
            (s.PlaySound, s.Sound) = (oldPlay, oldSound);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            Sounds.Stop();
            base.OnClosing(e);
        }

        /// <summary>Shows %APPDATA%\... instead of the full path, so the user name isn't on screen (or in screenshots).</summary>
        private static string ShortPath(string path)
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (Snapshot.Dir != null) return @"%APPDATA%\" + AppInfo.Name + @"\data.json";
            return path.StartsWith(appData, StringComparison.OrdinalIgnoreCase) ? "%APPDATA%" + path[appData.Length..] : path;
        }

        private void OpenData_Click(object sender, RoutedEventArgs e) => App.OpenDataFolder();
    }
}
