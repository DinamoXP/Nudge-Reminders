using System.Windows;
using System.Windows.Controls;

namespace Reminders
{
    /// <summary>A small "type a name" dialog.</summary>
    public static class InputDialog
    {
        public static string? Ask(Window owner, string title, string label, string initial)
        {
            var app = Application.Current;
            var box = new TextBox { Text = initial, Margin = new Thickness(0, 0, 0, 20), MinWidth = 340, FontSize = 14 };
            var ok = new Button { Content = "Save", IsDefault = true, MinWidth = 96, Style = (Style)app.FindResource("PrimaryButton") };
            var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0),
                                      Style = (Style)app.FindResource("SecondaryButton") };

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            var panel = new StackPanel { Margin = new Thickness(28, 22, 28, 24) };
            panel.Children.Add(new TextBlock { Text = title, Style = (Style)app.FindResource("DialogTitle"), Margin = new Thickness(0, 0, 0, 16) });
            panel.Children.Add(new TextBlock { Text = label, Style = (Style)app.FindResource("FieldLabel") });
            panel.Children.Add(box);
            panel.Children.Add(buttons);

            var win = new Window
            {
                Title = title,
                Content = panel,
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Owner = owner.IsVisible ? owner : null,
                Style = (Style)app.FindResource("DialogWindow")
            };
            DarkTitleBar.Attach(win);
            ok.Click += (_, _) => win.DialogResult = true;
            win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
            return win.ShowDialog() == true ? box.Text : null;
        }
    }
}
