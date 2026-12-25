using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Reminders
{
    public partial class ReminderEditWindow : Window
    {
        private readonly Reminder _r;
        private readonly bool _isNew;
        private readonly ToggleButton[] _dayButtons;

        public ReminderEditWindow(Reminder reminder, bool isNew)
        {
            InitializeComponent();
            DarkTitleBar.Attach(this);
            _r = reminder;
            _isNew = isNew;
            Title = isNew ? "New reminder" : "Edit reminder";
            HeaderText.Text = Title;
            DeleteButton.Visibility = isNew ? Visibility.Collapsed : Visibility.Visible;

            // Time choices every 30 minutes, shown in the user's time format
            for (int m = 0; m < 24 * 60; m += 30)
                TimeBox.Items.Add(DateTime.Today.AddMinutes(m).ToShortTimeString());

            var order = App.Store.Settings.WeekStartsSunday ? Recurrence.SundayFirst : Recurrence.MondayFirst;
            _dayButtons = order.Select(d => new ToggleButton
            {
                Content = d.ToString(),
                Tag = d,
                Style = (Style)FindResource("DayToggle"),
                Margin = new Thickness(0, 0, 6, 0),
                IsChecked = _r.RepeatDays.HasFlag(d),
                ToolTip = d.ToString()
            }).ToArray();
            foreach (var b in _dayButtons) DaysPanel.Children.Add(b);

            ListBox.ItemsSource = App.Store.Lists;
            ListBox.SelectedValue = _r.ListId;
            if (ListBox.SelectedIndex < 0) ListBox.SelectedIndex = 0;

            TitleBox.Text = _r.Title;
            DescriptionBox.Text = _r.Description;
            ImportantBox.IsChecked = _r.Important;

            DateCheck.IsChecked = _r.Date.HasValue;
            DatePick.SelectedDate = (_r.Date ?? DateTime.Today).Date;
            TimeCheck.IsChecked = _r.Date.HasValue && _r.HasTime;
            var defaultTime = _r.Date.HasValue && _r.HasTime ? _r.Date.Value
                : DateTime.Today.AddHours(DateTime.Now.Hour + 1);   // next full hour
            TimeBox.Text = defaultTime.ToShortTimeString();

            RepeatTypeBox.SelectedIndex = (int)_r.RepeatType;
            FrequencyBox.Text = Math.Max(1, _r.RepeatFrequency).ToString();
            if (_r.RepeatUntil.HasValue) { EndsOn.IsChecked = true; UntilPick.SelectedDate = _r.RepeatUntil; }
            else if (_r.RepeatTimes > 0) { EndsAfter.IsChecked = true; TimesBox.Text = _r.RepeatTimes.ToString(); }

            UpdateEnabled();
            Loaded += (_, _) => { TitleBox.Focus(); TitleBox.SelectAll(); };
        }

        private RepeatType SelectedRepeat =>
            Enum.TryParse<RepeatType>((RepeatTypeBox.SelectedItem as ComboBoxItem)?.Tag as string, out var t) ? t : RepeatType.Disabled;

        private void UpdateEnabled()
        {
            bool hasDate = DateCheck.IsChecked == true;
            DatePick.IsEnabled = hasDate;
            TimeCheck.IsEnabled = hasDate;
            TimeBox.IsEnabled = hasDate && TimeCheck.IsChecked == true;

            var rt = SelectedRepeat;
            bool repeating = rt != RepeatType.Disabled;
            EveryPanel.Visibility = repeating ? Visibility.Visible : Visibility.Collapsed;
            DaysPanel.Visibility = rt == RepeatType.Week ? Visibility.Visible : Visibility.Collapsed;
            EndsPanel.Visibility = repeating ? Visibility.Visible : Visibility.Collapsed;

            // Say what happens in months that don't have the picked day
            int day = (DatePick.SelectedDate ?? DateTime.Today).Day;
            string? hint = rt == RepeatType.Month && day > 28
                ? $"Months without a {day}{(day == 31 ? "st" : "th")} use their last day (for example Feb 28), then it goes back to the {day}{(day == 31 ? "st" : "th")}."
                : rt == RepeatType.Year && DatePick.SelectedDate is { Month: 2, Day: 29 }
                ? "In years without Feb 29 it comes on Feb 28."
                : null;
            MonthHint.Text = hint ?? "";
            MonthHint.Visibility = hint != null && hasDate ? Visibility.Visible : Visibility.Collapsed;
        }

        private void DatePick_Changed(object? sender, SelectionChangedEventArgs e)
        {
            if (IsInitialized) UpdateEnabled();
        }

        private void DateCheck_Click(object sender, RoutedEventArgs e)
        {
            if (DateCheck.IsChecked != true) TimeCheck.IsChecked = false;
            UpdateEnabled();
        }

        private void TimeCheck_Click(object sender, RoutedEventArgs e) => UpdateEnabled();

        private void RepeatType_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!IsInitialized) return;
            var rt = SelectedRepeat;
            // Repeating needs a start date; minutes and hours also need a time
            if (rt != RepeatType.Disabled && DateCheck.IsChecked != true) DateCheck.IsChecked = true;
            if (rt is RepeatType.Minute or RepeatType.Hour) TimeCheck.IsChecked = true;
            UpdateEnabled();
        }

        private void UntilPick_Changed(object sender, SelectionChangedEventArgs e) => EndsOn.IsChecked = true;
        private void TimesBox_GotFocus(object sender, RoutedEventArgs e) => EndsAfter.IsChecked = true;

        private static bool TryParseTime(string text, out TimeSpan time)
        {
            time = default;
            text = text.Trim();
            string[] formats = { "t", "T", "H:mm", "HH:mm", "h:mm tt", "h:mmtt", "htt", "h tt", "H", "HHmm" };
            foreach (var culture in new[] { CultureInfo.CurrentCulture, CultureInfo.InvariantCulture })
            {
                if (DateTime.TryParseExact(text, formats, culture, DateTimeStyles.None, out var dt) ||
                    DateTime.TryParse(text, culture, DateTimeStyles.NoCurrentDateDefault, out dt))
                {
                    time = dt.TimeOfDay;
                    return true;
                }
            }
            return false;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var title = TitleBox.Text.Trim();
            if (title.Length == 0)
            {
                MessageBox.Show(this, "Please enter a title.", "Reminder");
                TitleBox.Focus();
                return;
            }

            DateTime? date = null;
            bool hasTime = false;
            if (DateCheck.IsChecked == true)
            {
                date = (DatePick.SelectedDate ?? DateTime.Today).Date;
                if (TimeCheck.IsChecked == true)
                {
                    if (!TryParseTime(TimeBox.Text, out var t))
                    {
                        MessageBox.Show(this, "That time isn't valid. Try something like 14:30 or 2:30 PM.", "Reminder");
                        TimeBox.Focus();
                        return;
                    }
                    date = date.Value + t;
                    hasTime = true;
                }
            }

            var rt = SelectedRepeat;
            int freq = 1;
            if (rt != RepeatType.Disabled && (!int.TryParse(FrequencyBox.Text, out freq) || freq < 1 || freq > 999))
            {
                MessageBox.Show(this, "“Every” must be a number from 1 to 999.", "Reminder");
                FrequencyBox.Focus();
                return;
            }
            var days = RepeatDays.None;
            foreach (var b in _dayButtons) if (b.IsChecked == true) days |= (RepeatDays)b.Tag;
            if (rt == RepeatType.Week && days == RepeatDays.None && date.HasValue)
                days = Recurrence.Flag(date.Value.DayOfWeek);

            DateTime? until = null;
            int times = -1;
            if (rt != RepeatType.Disabled)
            {
                if (EndsOn.IsChecked == true)
                {
                    until = UntilPick.SelectedDate;
                    if (until == null) { MessageBox.Show(this, "Pick the date the repeat ends on.", "Reminder"); return; }
                    if (date.HasValue && until.Value.Date < date.Value.Date)
                    {
                        MessageBox.Show(this, "The end date is before the reminder's date.", "Reminder");
                        return;
                    }
                }
                else if (EndsAfter.IsChecked == true)
                {
                    if (!int.TryParse(TimesBox.Text, out times) || times < 1)
                    {
                        MessageBox.Show(this, "“After … times” must be 1 or more.", "Reminder");
                        TimesBox.Focus();
                        return;
                    }
                }
            }

            // A changed or future time means the notification should fire (again)
            bool timeChanged = date != _r.Date || hasTime != _r.HasTime;
            // A new or rescheduled repeating reminder that starts in the past begins at its next
            // occurrence (a bill on the 9th, added on the 25th, is next due on the 9th of next month).
            // An unchanged overdue one is left alone, so a missed occurrence still shows as overdue.
            bool scheduleChanged = _isNew || timeChanged || rt != _r.RepeatType || freq != _r.RepeatFrequency;
            _r.Title = title;
            _r.Description = DescriptionBox.Text.Trim();
            _r.ListId = ListBox.SelectedValue as string ?? ReminderList.DefaultId;
            _r.Important = ImportantBox.IsChecked == true;
            _r.Date = date;
            _r.HasTime = hasTime;
            if (timeChanged || _isNew) _r.Shown = false;
            _r.RepeatType = rt;
            _r.RepeatFrequency = freq;
            _r.RepeatDays = rt == RepeatType.Week ? days : RepeatDays.None;
            _r.RepeatUntil = until;
            _r.RepeatTimes = times;
            _r.RepeatMonthDay = rt is RepeatType.Month or RepeatType.Year && date.HasValue ? date.Value.Day : 0;
            if (scheduleChanged && Recurrence.MoveToUpcoming(_r, DateTime.Now, App.Store.Settings.WeekStartsSunday))
            {
                timeChanged = true;
                _r.Shown = false;
            }
            if (timeChanged) _r.SnoozedUntil = null;

            if (timeChanged) Notifier.Remove(_r.Id);
            App.Store.AddOrUpdate(_r);
            DialogResult = true;
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, $"Delete “{_r.Title}”?", "Delete reminder", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            App.Store.Delete(_r.Id);
            DialogResult = true;
        }
    }
}
