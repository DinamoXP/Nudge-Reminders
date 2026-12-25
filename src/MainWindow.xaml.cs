using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;

namespace Reminders
{
    public class NavItem
    {
        public string Kind { get; set; } = "";       // all | upcoming | pastdue | important | completed | list
        public string? ListId { get; set; }
        public string Name { get; set; } = "";
        public string Glyph { get; set; } = "";
        public string? Color { get; set; }
        public int Count { get; set; }
        public bool IsAlert { get; set; }
        public bool HasGlyph => Color == null;
        public bool HasDot => Color != null;
        public bool HasCount => Count > 0;
        public System.Windows.Media.Brush? DotBrush =>
            Color == null ? null : (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(Color)!;
    }

    public partial class MainWindow : Window
    {
        public static readonly RoutedCommand NewCommand = new();
        public static readonly RoutedCommand SearchCommand = new();

        private Store S => App.Store;
        private NavItem _current = new() { Kind = "all", Name = "All reminders" };
        private bool _loading;

        public MainWindow()
        {
            InitializeComponent();
            DarkTitleBar.Attach(this);
            FitToScreen();
            Updater.Changed += OnUpdaterChanged;
            Closed += (_, _) => Updater.Changed -= OnUpdaterChanged;
            ShowUpdateBanner();
            _loading = true;
            SortBox.SelectedIndex = S.Settings.SortBy switch { "Title" => 1, "Created" => 2, _ => 0 };
            DescendingToggle.IsChecked = S.Settings.SortDescending;
            ShowCompletedBox.IsChecked = S.Settings.ShowCompleted;
            _loading = false;

            StateChanged += (_, _) => UpdateMaximized();
            UpdateMaximized();
            S.Changed += () => Dispatcher.Invoke(RefreshAll);
            RefreshAll();
            ViewsBox.SelectedIndex = 0;

            // Re-evaluate "past due" colouring and Today/Tomorrow labels every minute,
            // and the sidebar counts too when the day changes (date-only reminders turn overdue at midnight)
            var day = DateTime.Today;
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            t.Tick += (_, _) =>
            {
                if (DateTime.Today != day) { day = DateTime.Today; RefreshAll(); }
                else RefreshItems();
            };
            t.Start();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!App.Current.Quitting && S.Settings.CloseToTray)
            {
                e.Cancel = true;   // keep running in the tray so notifications still fire
                Hide();
                return;
            }
            base.OnClosing(e);
            if (!App.Current.Quitting) App.Current.Quit();
        }

        // Refresh
        private void RefreshAll()
        {
            var r = S.Reminders;
            var views = new List<NavItem>
            {
                new() { Kind = "all", Name = "All reminders", Glyph = "", Count = r.Count(x => !x.Completed) },
                new() { Kind = "upcoming", Name = "Upcoming", Glyph = "", Count = r.Count(IsUpcoming) },
                new() { Kind = "pastdue", Name = "Overdue", Glyph = "", Count = r.Count(x => x.IsPastDue), IsAlert = true },
                new() { Kind = "important", Name = "Important", Glyph = "", Count = r.Count(x => x.Important && !x.Completed) },
                new() { Kind = "completed", Name = "Completed", Glyph = "", Count = 0 },
            };
            var lists = S.Lists.Select(l => new NavItem
            {
                Kind = "list",
                ListId = l.Id,
                Name = l.Name,
                Color = string.IsNullOrEmpty(l.Color) ? ReminderList.Palette[0] : l.Color,
                Count = r.Count(x => x.ListId == l.Id && !x.Completed)
            }).ToList();

            _loading = true;
            ViewsBox.ItemsSource = views;
            ListsBox.ItemsSource = lists;
            if (_current.Kind == "list")
            {
                var match = lists.FirstOrDefault(l => l.ListId == _current.ListId);
                if (match != null) { ListsBox.SelectedItem = match; _current = match; }
                else { _current = views[0]; ViewsBox.SelectedIndex = 0; }
            }
            else
            {
                var match = views.First(v => v.Kind == _current.Kind);
                ViewsBox.SelectedItem = match;
                _current = match;
            }
            _loading = false;
            RefreshItems();
        }

        private static bool IsUpcoming(Reminder x) =>
            !x.Completed && x.Date.HasValue && !x.IsPastDue;

        private void RefreshItems()
        {
            ViewTitle.Text = _current.Name;
            bool showCompleted = ShowCompletedBox.IsChecked == true;
            ShowCompletedBox.Visibility = _current.Kind is "completed" or "pastdue" or "upcoming" ? Visibility.Collapsed : Visibility.Visible;

            IEnumerable<Reminder> q = _current.Kind switch
            {
                "upcoming" => S.Reminders.Where(IsUpcoming),
                "pastdue" => S.Reminders.Where(x => x.IsPastDue),
                "important" => S.Reminders.Where(x => x.Important && (showCompleted || !x.Completed)),
                "completed" => S.Reminders.Where(x => x.Completed),
                "list" => S.Reminders.Where(x => x.ListId == _current.ListId && (showCompleted || !x.Completed)),
                _ => S.Reminders.Where(x => showCompleted || !x.Completed),
            };

            var search = SearchBox.Text.Trim();
            if (search.Length > 0)
                q = q.Where(x => x.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                              || x.Description.Contains(search, StringComparison.CurrentCultureIgnoreCase));

            bool desc = DescendingToggle.IsChecked == true;
            var sortBy = (SortBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Time";
            List<Reminder> items = sortBy switch
            {
                "Title" => (desc ? q.OrderByDescending(x => x.Title, StringComparer.CurrentCultureIgnoreCase)
                                 : q.OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase)).ToList(),
                "Created" => (desc ? q.OrderByDescending(x => x.Created) : q.OrderBy(x => x.Created)).ToList(),
                // By date: grouped into Overdue / Today / Tomorrow / Upcoming / No date / Completed
                _ => (desc ? q.OrderBy(x => x.SectionOrder).ThenByDescending(x => x.Date)
                           : q.OrderBy(x => x.SectionOrder).ThenBy(x => x.Date)).ToList(),
            };

            bool inList = _current.Kind == "list";
            foreach (var i in items)
            {
                i.ListName = S.ListName(i.ListId);
                i.ListColor = S.ListColor(i.ListId);
                i.ShowList = !inList;
                i.NotifyAll();
            }

            var view = new System.Windows.Data.ListCollectionView(items);
            if (sortBy == "Time") view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(Reminder.Section)));
            ReminderItems.ItemsSource = view;

            // Summary under the title
            var scope = _current.Kind == "list" ? S.Reminders.Where(x => x.ListId == _current.ListId) : S.Reminders;
            int open = scope.Count(x => !x.Completed), overdue = scope.Count(x => x.IsPastDue),
                today = scope.Count(x => !x.Completed && x.Date.HasValue && x.Date.Value.Date == DateTime.Today);
            var parts = new List<string> { open == 1 ? "1 open" : $"{open} open" };
            if (today > 0) parts.Add($"{today} due today");
            if (overdue > 0) parts.Add($"{overdue} overdue");
            ViewSubtitle.Text = _current.Kind == "completed"
                ? $"{items.Count} completed"
                : string.Join("  ·  ", parts);

            EmptyState.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyButton.Visibility = search.Length == 0 && _current.Kind != "completed" ? Visibility.Visible : Visibility.Collapsed;
            (EmptyIcon.Text, EmptyTitle.Text, EmptyText.Text) =
                search.Length > 0 ? ("\uE721", "No matches", $"Nothing matches “{search}”.")
                : _current.Kind == "completed" ? ("\uE73E", "Nothing completed yet", "Completed reminders show up here.")
                : _current.Kind == "pastdue" ? ("\uE73E", "You're all caught up", "Nothing is overdue.")
                : _current.Kind == "important" ? ("\uE734", "No important reminders", "Star a reminder to see it here.")
                : ("\uE73E", "All caught up", "Add a reminder and it will show up here.");
        }

        public void Select(string reminderId)
        {
            var r = S.Find(reminderId);
            if (r != null) Edit(r);
        }

        // Sidebar
        private void ViewsBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || ViewsBox.SelectedItem is not NavItem item) return;
            _loading = true; ListsBox.SelectedItem = null; _loading = false;
            _current = item;
            RefreshItems();
        }

        private void ListsBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || ListsBox.SelectedItem is not NavItem item) return;
            _loading = true; ViewsBox.SelectedItem = null; _loading = false;
            _current = item;
            RefreshItems();
        }

        private void NewList_Click(object sender, RoutedEventArgs e)
        {
            var name = InputDialog.Ask(this, "New list", "List name:", "");
            if (string.IsNullOrWhiteSpace(name)) return;
            var list = S.AddList(name.Trim());
            _current = new NavItem { Kind = "list", ListId = list.Id, Name = list.Name };
            S.Save();
        }

        private NavItem? MenuList(object sender) =>
            ((sender as MenuItem)?.Parent as System.Windows.Controls.ContextMenu)?.PlacementTarget is ListBoxItem lbi ? lbi.DataContext as NavItem : null;

        private void RenameList_Click(object sender, RoutedEventArgs e)
        {
            var item = MenuList(sender);
            var list = S.Lists.FirstOrDefault(l => l.Id == item?.ListId);
            if (list == null) return;
            var name = InputDialog.Ask(this, "Rename list", "List name:", list.Name);
            if (string.IsNullOrWhiteSpace(name)) return;
            list.Name = name.Trim();
            S.Save();
        }

        private void DeleteList_Click(object sender, RoutedEventArgs e)
        {
            var item = MenuList(sender);
            if (item?.ListId == null) return;
            if (item.ListId == ReminderList.DefaultId)
            {
                MessageBox.Show(this, "The default list can't be deleted, but you can rename it.", AppInfo.Name);
                return;
            }
            int count = S.Reminders.Count(r => r.ListId == item.ListId);
            if (MessageBox.Show(this, $"Delete the list “{item.Name}” and its {count} reminder(s)?", "Delete list",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            S.DeleteList(item.ListId);
        }

        private void ExportList_Click(object sender, RoutedEventArgs e)
        {
            var item = MenuList(sender);
            if (item?.ListId != null) ExportList(item.ListId, this);
        }

        /// <summary>Imports .ics files (Settings > General > Data).</summary>
        public void Import(Window owner)
        {
            var dlg = new OpenFileDialog { Filter = "iCalendar files (*.ics)|*.ics|All files|*.*", Multiselect = true, Title = "Import reminders" };
            if (dlg.ShowDialog(owner) != true) return;
            int total = 0;
            foreach (var file in dlg.FileNames)
            {
                try
                {
                    var (calName, items) = Ics.Import(File.ReadAllText(file));
                    var name = calName ?? Path.GetFileNameWithoutExtension(file);
                    var list = S.Lists.FirstOrDefault(l => l.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
                    list ??= S.AddList(name);
                    foreach (var r in items)
                    {
                        r.ListId = list.Id;
                        if (S.Reminders.Any(x => x.Uid == r.Uid)) r.Uid = Guid.NewGuid().ToString();
                        S.Reminders.Add(r);
                    }
                    total += items.Count;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(owner, $"Could not import {Path.GetFileName(file)}:\n{ex.Message}", "Import", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            S.Save();
            MessageBox.Show(owner, $"Imported {total} reminder(s).", "Import");
        }

        /// <summary>Exports one list, or everything when listId is null, to an .ics file.</summary>
        public void ExportList(string? listId, Window owner)
        {
            var name = listId == null ? "All reminders" : S.ListName(listId);
            var dlg = new SaveFileDialog { Filter = "iCalendar file (*.ics)|*.ics", FileName = MakeFileName(name) + ".ics", Title = "Export reminders" };
            if (dlg.ShowDialog(owner) != true) return;
            var items = S.Reminders.Where(r => listId == null || r.ListId == listId);
            File.WriteAllText(dlg.FileName, Ics.Export(name, items), new UTF8Encoding(false));
        }

        private static string MakeFileName(string s) =>
            string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

        /// <summary>On a small screen (e.g. 1024 x 768) the default 1080 x 720 window would hang off the edges.</summary>
        private void FitToScreen()
        {
            var area = SystemParameters.WorkArea;
            if (Width > area.Width - 24) Width = Math.Max(MinWidth, area.Width - 24);
            if (Height > area.Height - 24) Height = Math.Max(MinHeight, area.Height - 24);
        }

        private void About_Click(object sender, RoutedEventArgs e) => App.Current.ShowAbout();

        // Update banner
        private bool _updateDismissed;

        private void OnUpdaterChanged() => Dispatcher.BeginInvoke(ShowUpdateBanner);

        private void ShowUpdateBanner()
        {
            var info = Updater.Available;
            if (info == null || _updateDismissed) { UpdateBanner.Visibility = Visibility.Collapsed; return; }
            UpdateText.Text = $"{AppInfo.Name} {info.Version.ToString(3)} is available.";
            UpdateBanner.Visibility = Visibility.Visible;
        }

        private async void UpdateNow_Click(object sender, RoutedEventArgs e)
        {
            UpdateNowButton.IsEnabled = false;
            bool ok = await App.Current.InstallUpdateAsync(this, s => UpdateText.Text = s);
            if (!ok) { UpdateNowButton.IsEnabled = true; ShowUpdateBanner(); }
        }

        private void DismissUpdate_Click(object sender, RoutedEventArgs e)
        {
            _updateDismissed = true;   // until the app restarts; About still offers it
            ShowUpdateBanner();
        }

        private void Preferences_Click(object sender, RoutedEventArgs e)
        {
            new PreferencesWindow { Owner = this }.ShowDialog();
            RefreshAll();
        }

        // Header
        private void NewReminder_Click(object sender, RoutedEventArgs e) => NewReminder();
        private void NewCommand_Executed(object sender, ExecutedRoutedEventArgs e) => NewReminder();
        private void SearchCommand_Executed(object sender, ExecutedRoutedEventArgs e) { SearchBox.Focus(); SearchBox.SelectAll(); }

        public void NewReminder()
        {
            var r = new Reminder();
            if (_current.Kind == "list" && _current.ListId != null) r.ListId = _current.ListId;
            if (_current.Kind == "important") r.Important = true;
            var win = new ReminderEditWindow(r, isNew: true) { Owner = IsVisible ? this : null };
            win.ShowDialog();
        }

        private void Edit(Reminder r)
        {
            var win = new ReminderEditWindow(r.Clone(), isNew: false) { Owner = IsVisible ? this : null };
            win.ShowDialog();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshItems();
        }

        private void Sort_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            S.Settings.SortBy = (SortBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Time";
            S.Settings.SortDescending = DescendingToggle.IsChecked == true;
            S.Save();
        }

        private void ShowCompleted_Click(object sender, RoutedEventArgs e)
        {
            S.Settings.ShowCompleted = ShowCompletedBox.IsChecked == true;
            S.Save();
        }

        // Cards
        private static Reminder? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as Reminder;

        private void Complete_Click(object sender, RoutedEventArgs e)
        {
            var r = ItemOf(sender);
            if (r != null) S.SetCompleted(r.Id, (sender as CheckBox)?.IsChecked == true);
        }

        private void Important_Click(object sender, RoutedEventArgs e)
        {
            var r = ItemOf(sender);
            if (r != null) S.SetImportant(r.Id, (sender as ToggleButton)?.IsChecked == true);
        }

        private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 && ItemOf(sender) is Reminder r) { Edit(r); e.Handled = true; }
        }

        private Reminder? MenuReminder(object sender)
        {
            DependencyObject? d = sender as DependencyObject;
            while (d != null && d is not System.Windows.Controls.ContextMenu) d = LogicalTreeHelperParent(d);
            return ((d as System.Windows.Controls.ContextMenu)?.PlacementTarget as FrameworkElement)?.DataContext as Reminder;
        }

        private static DependencyObject? LogicalTreeHelperParent(DependencyObject d) =>
            LogicalTreeHelper.GetParent(d) ?? (d as FrameworkElement)?.Parent;

        private void EditItem_Click(object sender, RoutedEventArgs e)
        {
            if (MenuReminder(sender) is Reminder r) Edit(r);
        }

        private void DeleteItem_Click(object sender, RoutedEventArgs e)
        {
            if (MenuReminder(sender) is not Reminder r) return;
            if (MessageBox.Show(this, $"Delete “{r.Title}”?", "Delete reminder", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                S.Delete(r.Id);
        }

        private void MoveMenu_SubmenuOpened(object sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem menu || MenuReminder(menu) is not Reminder r) return;
            menu.Items.Clear();
            foreach (var l in S.Lists)
            {
                var mi = new MenuItem { Header = l.Name, IsCheckable = true, IsChecked = l.Id == r.ListId };
                var listId = l.Id;
                mi.Click += (_, _) =>
                {
                    var target = S.Find(r.Id);
                    if (target == null) return;
                    target.ListId = listId;
                    S.AddOrUpdate(target);
                };
                menu.Items.Add(mi);
            }
        }

        private void More_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement b) return;
            DependencyObject? d = b;
            while (d != null && !(d is Border bd && bd.Name == "Card")) d = System.Windows.Media.VisualTreeHelper.GetParent(d);
            if (d is Border card && card.ContextMenu != null)
            {
                card.ContextMenu.PlacementTarget = card;
                card.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                card.ContextMenu.HorizontalOffset = card.ActualWidth - 180;
                card.ContextMenu.IsOpen = true;
            }
        }

        // Title bar
        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void Maximize_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private static readonly bool IsWindows11 = Environment.OSVersion.Version.Build >= 22000;

        private void UpdateMaximized()
        {
            // A maximised custom-chrome window extends past the screen edges by the resize border
            bool max = WindowState == WindowState.Maximized;
            var t = SystemParameters.WindowResizeBorderThickness;
            RootBorder.Padding = max ? new Thickness(t.Left + 4, t.Top + 4, t.Right + 4, t.Bottom + 4) : new Thickness(0);
            // Windows 10 draws no edge round a custom-chrome window (Windows 11 does), so it would
            // blend into what is behind it; a 1 px border matches the frame of the dialogs.
            RootBorder.BorderThickness = max || IsWindows11 ? new Thickness(0) : new Thickness(1);
            MaxButton.Content = max ? "\uE923" : "\uE922";
            MaxButton.ToolTip = max ? "Restore" : "Maximize";
            System.Windows.Automation.AutomationProperties.SetName(MaxButton, max ? "Restore" : "Maximize");
        }
    }
}
