using System;
using System.Linq;
using System.Windows;
using Microsoft.Win32;

namespace Reminders
{
    /// <summary>
    /// Applies the app's own light or dark palette (Themes/Light.xaml, Themes/Dark.xaml) on top of
    /// WPF's Fluent control styles, and follows Windows when the setting is "System".
    /// </summary>
    public static class ThemeManager
    {
        public static readonly string[] Modes = { "System", "Light", "Dark" };
        public static bool IsDark { get; private set; }
        private static ResourceDictionary? _palette;
        private static bool _listening;

        public static void Apply(string mode)
        {
            var app = Application.Current;
            IsDark = mode switch
            {
                "Dark" => true,
                "Light" => false,
                _ => DarkTitleBar.SystemIsDark()
            };

            app.ThemeMode = IsDark ? ThemeMode.Dark : ThemeMode.Light;

            // Our palette must come after the Fluent dictionaries so its keys win
            var dicts = app.Resources.MergedDictionaries;
            if (_palette != null) dicts.Remove(_palette);
            _palette = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/Themes/{(IsDark ? "Dark" : "Light")}.xaml")
            };
            dicts.Add(_palette);
            AddSystemAccentOverrides(_palette);
            RecolorFluentAccent(dicts, _palette);

            foreach (Window w in app.Windows) DarkTitleBar.Apply(w);

            if (!_listening)
            {
                _listening = true;
                SystemEvents.UserPreferenceChanged += (_, e) =>
                {
                    if (e.Category != UserPreferenceCategory.General) return;
                    app.Dispatcher.BeginInvoke(() =>
                    {
                        var current = App.Store.Settings.Theme;
                        if (current == "System") Apply(current);
                    });
                };
            }
        }

        /// <summary>.NET 9 Fluent templates also read SystemColors.AccentColor* keys; point them at the brand shades.</summary>
        private static void AddSystemAccentOverrides(ResourceDictionary palette)
        {
            System.Windows.Media.Color C(string key) => (System.Windows.Media.Color)palette[key];
            var pairs = new (object colorKey, object brushKey, string ours)[]
            {
                (SystemColors.AccentColorKey, SystemColors.AccentColorBrushKey, "SystemAccentColor"),
                (SystemColors.AccentColorLight1Key, SystemColors.AccentColorLight1BrushKey, "SystemAccentColorLight1"),
                (SystemColors.AccentColorLight2Key, SystemColors.AccentColorLight2BrushKey, "SystemAccentColorLight2"),
                (SystemColors.AccentColorLight3Key, SystemColors.AccentColorLight3BrushKey, "SystemAccentColorLight3"),
                (SystemColors.AccentColorDark1Key, SystemColors.AccentColorDark1BrushKey, "SystemAccentColorDark1"),
                (SystemColors.AccentColorDark2Key, SystemColors.AccentColorDark2BrushKey, "SystemAccentColorDark2"),
                (SystemColors.AccentColorDark3Key, SystemColors.AccentColorDark3BrushKey, "SystemAccentColorDark3"),
            };
            foreach (var (colorKey, brushKey, ours) in pairs)
            {
                var c = C(ours);
                palette[colorKey] = c;
                var b = new System.Windows.Media.SolidColorBrush(c);
                b.Freeze();
                palette[brushKey] = b;
            }
        }

        private static readonly string[] AccentKeys =
        {
            "SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3",
            "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3"
        };

        /// <summary>
        /// Fluent control templates take their accent from the Windows accent colour. Every Fluent brush
        /// whose colour is one of the Windows accent shades gets an override in our palette with the
        /// matching brand shade, so checkboxes, radio buttons, toggles and focus lines use our teal.
        /// </summary>
        private static void RecolorFluentAccent(System.Collections.ObjectModel.Collection<ResourceDictionary> dicts, ResourceDictionary palette)
        {
            var fluent = dicts.Where(d => d != palette && d.Source?.OriginalString.Contains("Styles.xaml") != true).ToList();

            object? FindIn(System.Collections.Generic.IEnumerable<ResourceDictionary> ds, string key)
            {
                foreach (var d in ds)
                {
                    if (d.Contains(key)) return d[key];
                    var inner = FindIn(d.MergedDictionaries, key);
                    if (inner != null) return inner;
                }
                return null;
            }

            var map = new System.Collections.Generic.Dictionary<System.Windows.Media.Color, System.Windows.Media.Color>();
            foreach (var key in AccentKeys)
                if (FindIn(fluent, key) is System.Windows.Media.Color system && palette[key] is System.Windows.Media.Color ours)
                    map.TryAdd(system, ours);
            // Some Fluent brushes (radio buttons) hard-code the default Windows blues instead of using the accent keys
            if (palette["SystemAccentColor"] is System.Windows.Media.Color brand)
                foreach (var hex in new[] { "#005A9E", "#005FB8", "#0078D4", "#003E92", "#60CDFF", "#4CC2FF" })
                    map.TryAdd((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex), brand);
            if (map.Count == 0) return;

            void Walk(ResourceDictionary d)
            {
                foreach (var k in d.Keys)
                {
                    if (palette.Contains(k)) continue;
                    if (d[k] is System.Windows.Media.SolidColorBrush b)
                    {
                        var c = b.Color;
                        var opaque = System.Windows.Media.Color.FromRgb(c.R, c.G, c.B);
                        if (map.TryGetValue(opaque, out var mapped))
                        {
                            var nb = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(c.A, mapped.R, mapped.G, mapped.B)) { Opacity = b.Opacity };
                            nb.Freeze();
                            palette[k] = nb;
                        }
                    }
                }
                foreach (var m in d.MergedDictionaries) Walk(m);
            }
            foreach (var d in fluent) Walk(d);
        }
    }
}
