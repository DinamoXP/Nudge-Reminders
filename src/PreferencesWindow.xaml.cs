using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Reminders
{
    public partial class PreferencesWindow : Window
    {
        private bool _ready;   // no preview sounds or preset changes while the window is filling in
        private readonly FrameworkElement[] _pages;

        public PreferencesWindow()
        {
            InitializeComponent();
            DarkTitleBar.Attach(this);
            _pages = new FrameworkElement[] { PageGeneral, PageNotify, PageEmail, PageWebhook, PageTelegram };

            var s = App.Store.Settings;
            var c = s.Channels;

            // General
            ThemeBox.SelectedIndex = Math.Max(0, Array.IndexOf(ThemeManager.Modes, s.Theme));
            SundayBox.IsChecked = s.WeekStartsSunday;
            StartupBox.IsChecked = s.StartWithWindows;
            TrayBox.IsChecked = s.CloseToTray;
            UpdatesBox.IsChecked = s.CheckForUpdates;
            DataPath.Text = ShortPath(Store.DataFile);
            ExportListBox.ItemsSource = new[] { new ReminderList { Id = "", Name = "All reminders" } }.Concat(App.Store.Lists).ToList();
            ExportListBox.SelectedIndex = 0;

            // Notifications
            WinBox.IsChecked = c.Windows;
            EmailOnBox.IsChecked = c.Email;
            WebhookOnBox.IsChecked = c.Webhook;
            TelegramOnBox.IsChecked = c.Telegram;
            SoundBox.IsChecked = s.PlaySound;
            FillSounds(s.Sound);

            // Email & text
            foreach (var t in Channels.Targets) TargetBox.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t.Key });
            TargetBox.SelectedIndex = Math.Max(0, Array.FindIndex(Channels.Targets, t => t.Key == c.EmailTarget));
            ToBox.Text = c.EmailTo;
            foreach (var p in Channels.SmtpPresets) PresetBox.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p.Key });
            PresetBox.SelectedIndex = Math.Max(0, Array.FindIndex(Channels.SmtpPresets, p => p.Key == c.SmtpPreset));
            HostBox.Text = c.SmtpHost;
            PortBox.Text = c.SmtpPort.ToString();
            SslBox.IsChecked = c.SmtpSsl;
            UserBox.Text = c.SmtpUser;
            PassBox.Password = Secret.Unprotect(c.SmtpPassword);
            UpdateTarget();

            // Webhook, Telegram
            UrlBox.Text = Secret.Unprotect(c.WebhookUrl);
            TokenBox.Password = Secret.Unprotect(c.TelegramToken);
            ChatBox.Text = c.TelegramChatId;

            NavBox.SelectedIndex = 0;
            _ready = true;
        }

        /// <summary>Opens a page: 0 General, 1 Notifications, 2 Email and text, 3 Webhook, 4 Telegram.</summary>
        public void ShowPage(int index) => NavBox.SelectedIndex = index;

        private void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_pages == null) return;
            int i = Math.Max(0, NavBox.SelectedIndex);
            for (int p = 0; p < _pages.Length; p++) _pages[p].Visibility = p == i ? Visibility.Visible : Visibility.Collapsed;
            TestButton.Visibility = i == 0 ? Visibility.Hidden : Visibility.Visible;
            TestButton.Content = i == 1 ? "Send a test notification" : "Send a test";
            Status.Text = "";
        }

        private async void Test_Click(object sender, RoutedEventArgs e)
        {
            switch (NavBox.SelectedIndex)
            {
                case 1: await TestAll(); break;
                case 2: await RunTest(Channels.IsTextMessage(ReadChannels()) ? "Text" : "Email", c => Channels.SendEmailAsync(c, TestMessage)); break;
                case 3: await RunTest("Webhook", c => Channels.SendWebhookAsync(c, TestMessage)); break;
                case 4: await RunTest("Telegram", c => Channels.SendTelegramAsync(c, TestMessage)); break;
            }
        }

        private void SetStatus(string text, bool error = false)
        {
            Status.Foreground = (System.Windows.Media.Brush)FindResource(error ? "DangerBrush" : "TextTertiaryBrush");
            Status.Text = text;
        }

        private void GoTo_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is string t && int.TryParse(t, out int i)) ShowPage(i);
        }

        // ---------- Sounds ----------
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
                MessageBox.Show(this, "This sound could not be played.", "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                MessageBox.Show(this, "This file can't be played. Choose a standard (PCM) .wav file.",
                    "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _ready = false;
            FillSounds(Sounds.FilePrefix + dlg.FileName);
            _ready = true;
            Sounds.Play(SelectedSound);
        }

        // ---------- Email & text ----------
        private Channels.Target SelectedTarget =>
            Channels.Targets.FirstOrDefault(t => t.Key == (TargetBox.SelectedItem as ComboBoxItem)?.Tag as string) ?? Channels.Targets[0];

        private void Target_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (IsInitialized) UpdateTarget();
        }

        private void UpdateTarget()
        {
            var t = SelectedTarget;
            ToLabel.Text = t.Key == "email" ? "Email address" : t.Key == "custom" ? "Address" : "Phone number";
            var note = t.Key == "email" ? "" : string.IsNullOrEmpty(t.Note) ? Channels.AttNote : t.Note + " " + Channels.AttNote;
            TargetNote.Text = note;
            TargetNote.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Preset_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready) return;
            var key = (PresetBox.SelectedItem as ComboBoxItem)?.Tag as string;
            var p = Channels.SmtpPresets.FirstOrDefault(x => x.Key == key);
            if (p.Key == null || p.Key == "custom") return;
            HostBox.Text = p.Host;
            PortBox.Text = p.Port.ToString();
            SslBox.IsChecked = true;
        }

        // ---------- Reading the form ----------
        /// <summary>The channel settings as currently on screen (secrets encrypted), for saving and for tests.</summary>
        private ChannelSettings ReadChannels()
        {
            int.TryParse(PortBox.Text.Trim(), out int port);
            return new ChannelSettings
            {
                Windows = WinBox.IsChecked == true,
                Email = EmailOnBox.IsChecked == true,
                EmailTarget = SelectedTarget.Key,
                EmailTo = ToBox.Text.Trim(),
                SmtpPreset = (PresetBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "custom",
                SmtpHost = HostBox.Text.Trim(),
                SmtpPort = port > 0 ? port : 587,
                SmtpSsl = SslBox.IsChecked == true,
                SmtpUser = UserBox.Text.Trim(),
                SmtpPassword = Secret.Protect(PassBox.Password),
                Webhook = WebhookOnBox.IsChecked == true,
                WebhookUrl = Secret.Protect(UrlBox.Text.Trim()),
                Telegram = TelegramOnBox.IsChecked == true,
                TelegramToken = Secret.Protect(TokenBox.Password.Trim()),
                TelegramChatId = ChatBox.Text.Trim(),
            };
        }

        /// <summary>A problem with a turned-on channel: (page, message), or null when all is filled in.</summary>
        private (int page, string message)? Validate(ChannelSettings c)
        {
            if (!c.Windows && !c.AnyExtra) return (1, "Turn on at least one way to be notified.");
            if (c.Email)
            {
                Channels.Recipient(c, out var problem);
                if (problem != null) return (2, problem);
                if (c.SmtpHost.Length == 0 || c.SmtpUser.Length == 0 || PassBox.Password.Length == 0)
                    return (2, "Fill in the email account it sends from: server, email and app password.");
                if (c.SmtpPort == 465) return (2, "Port 465 isn't supported. Use port 587 with \"Use SSL/TLS\" turned on.");
            }
            if (c.Webhook && !Uri.TryCreate(UrlBox.Text.Trim(), UriKind.Absolute, out _))
                return (3, "Enter the webhook address (https://...).");
            if (c.Telegram && (TokenBox.Password.Trim().Length == 0 || c.TelegramChatId.Length == 0))
                return (4, "Enter the bot token and the chat ID (click Find).");
            return null;
        }

        // ---------- Tests ----------
        private static readonly Channels.Message TestMessage =
            new("test-notification", "Test reminder", "Notifications are working.", "Reminders", "Now", null);

        private async Task RunTest(string name, Func<ChannelSettings, Task> send)
        {
            TestButton.IsEnabled = false;
            SetStatus("Sending…");
            try
            {
                await send(ReadChannels());
                SetStatus($"{name}: sent. Check that it arrived.");
            }
            catch (Exception ex) { SetStatus($"{name}: {ex.GetBaseException().Message}", error: true); }
            finally { TestButton.IsEnabled = true; }
        }

        /// <summary>Tests every channel that is ticked, with what is on screen (even before Save).</summary>
        private async Task TestAll()
        {
            var c = ReadChannels();
            if (!c.Windows && !c.AnyExtra) { SetStatus("Nothing is turned on.", error: true); return; }
            if (c.Windows) ShowTestToast();
            var results = new System.Collections.Generic.List<string>();
            if (c.Windows) results.Add("Windows: sent");
            TestButton.IsEnabled = false;
            SetStatus("Sending…");
            async Task One(string name, Func<Task> send)
            {
                try { await send(); results.Add(name + ": sent"); }
                catch (Exception ex) { results.Add($"{name}: {ex.GetBaseException().Message}"); }
            }
            if (c.Email) await One(Channels.IsTextMessage(c) ? "Text" : "Email", () => Channels.SendEmailAsync(c, TestMessage));
            if (c.Webhook) await One("Webhook", () => Channels.SendWebhookAsync(c, TestMessage));
            if (c.Telegram) await One("Telegram", () => Channels.SendTelegramAsync(c, TestMessage));
            TestButton.IsEnabled = true;
            SetStatus(string.Join(" · ", results), error: results.Any(r => !r.EndsWith(": sent")));
        }

        private void ShowTestToast()
        {
            // Test with the sound on screen, even before Save.
            var s = App.Store.Settings;
            (bool oldPlay, string oldSound) = (s.PlaySound, s.Sound);
            s.PlaySound = SoundBox.IsChecked == true;
            s.Sound = SelectedSound;
            App.Notifier.Show(new Reminder { Id = "test-notification", Title = "Test reminder", Description = "Notifications are working." });
            (s.PlaySound, s.Sound) = (oldPlay, oldSound);
        }

        private async void FindChat_Click(object sender, RoutedEventArgs e)
        {
            FindButton.IsEnabled = false;
            SetStatus("Looking…");
            try
            {
                var (id, name) = await Channels.FindTelegramChatAsync(TokenBox.Password);
                ChatBox.Text = id;
                SetStatus(name.Length > 0 ? $"Found the chat with {name}." : "Found the chat.");
            }
            catch (Exception ex) { SetStatus(ex.GetBaseException().Message, error: true); }
            finally { FindButton.IsEnabled = true; }
        }

        // ---------- Data ----------
        private void Import_Click(object sender, RoutedEventArgs e) => App.Current.MainWin?.Import(this);

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            var list = ExportListBox.SelectedItem as ReminderList;
            App.Current.MainWin?.ExportList(string.IsNullOrEmpty(list?.Id) ? null : list!.Id, this);
        }

        private void OpenData_Click(object sender, RoutedEventArgs e) => App.OpenDataFolder();

        // ---------- Save ----------
        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var channels = ReadChannels();
            if (Validate(channels) is (int page, string message))
            {
                ShowPage(page);
                MessageBox.Show(this, message, "Settings", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var s = App.Store.Settings;
            s.PlaySound = SoundBox.IsChecked == true;
            s.Sound = SelectedSound;
            s.StartWithWindows = StartupBox.IsChecked == true;
            s.CloseToTray = TrayBox.IsChecked == true;
            s.WeekStartsSunday = SundayBox.IsChecked == true;
            s.CheckForUpdates = UpdatesBox.IsChecked == true;
            s.Channels = channels;
            var theme = (ThemeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "System";
            if (theme != s.Theme) { s.Theme = theme; ThemeManager.Apply(theme); }
            App.ApplyStartWithWindows(s.StartWithWindows);
            App.Store.Save();
            DialogResult = true;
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
    }
}
