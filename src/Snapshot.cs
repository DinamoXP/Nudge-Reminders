using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Reminders
{
    /// <summary>
    /// Test helper: with NUDGE_SNAPSHOT_DIR set, the app renders its windows off-screen
    /// (never taking focus) to PNG files in that folder and exits. Used to check the design.
    /// </summary>
    public static class Snapshot
    {
        public static string? Dir => Environment.GetEnvironmentVariable("NUDGE_SNAPSHOT_DIR") is { Length: > 0 } d ? d : null;

        public static async Task Run(MainWindow main)
        {
            var dir = Dir!;
            Directory.CreateDirectory(dir);
            foreach (var theme in new[] { "Light", "Dark" })
            {
                ThemeManager.Apply(theme);
                await Shoot(main, Path.Combine(dir, $"main-{theme}.png"));

                var sample = App.Store.Reminders.FirstOrDefault(r => r.IsRepeating && r.RepeatType == RepeatType.Week) ?? App.Store.Reminders.First();
                var edit = new ReminderEditWindow(sample.Clone(), isNew: false);
                await ShowAndShoot(edit, Path.Combine(dir, $"edit-{theme}.png"));

                await ShowAndShoot(new PreferencesWindow(), Path.Combine(dir, $"settings-{theme}.png"));
                string[] pages = { "general", "notifications", "email", "webhook", "telegram" };
                for (int i = 1; i < pages.Length; i++)
                {
                    var prefs = new PreferencesWindow();
                    prefs.ShowPage(i);
                    await ShowAndShoot(prefs, Path.Combine(dir, $"settings-{pages[i]}-{theme}.png"));
                }
                await ShowAndShoot(new AboutWindow(), Path.Combine(dir, $"about-{theme}.png"));
            }
            App.Current.Quit();
        }

        private static async Task ShowAndShoot(Window w, string file)
        {
            w.ShowActivated = false;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -20000; w.Top = -20000;
            w.Show();
            await Shoot(w, file);
            w.Close();
        }

        private static async Task Shoot(Window w, string file)
        {
            await Task.Delay(1200);   // let layout, fonts and bindings settle
            // The window's template root includes the content's margins
            if (VisualTreeHelper.GetChildrenCount(w) == 0 || VisualTreeHelper.GetChild(w, 0) is not FrameworkElement root) return;
            root.UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(root);
            int width = (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), height = (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY);
            var rtb = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            // Paint the window background first (the root may be transparent)
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(w.Background ?? Brushes.White, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            rtb.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(file);
            enc.Save(fs);
        }
    }
}
