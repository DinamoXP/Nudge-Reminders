using System;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;

namespace Reminders
{
    /// <summary>
    /// Notification sounds. Toasts from an unpackaged app can only use Windows' own
    /// sound events, so for any other sound the toast is sent silent and the sound is
    /// played here. A setting value is "windows", a built-in key such as "chime", or
    /// "file:" followed by the path of the user's own .wav file.
    /// </summary>
    public static class Sounds
    {
        public const string WindowsDefault = "windows";
        public const string FilePrefix = "file:";

        public static readonly (string Key, string Name)[] BuiltIn =
        {
            ("chime", "Chime"), ("bell", "Bell"), ("dingdong", "Ding-dong"),
            ("marimba", "Marimba"), ("pop", "Pop"), ("glass", "Glass"),
            ("pulse", "Pulse"), ("harp", "Harp"), ("breeze", "Breeze"), ("alert", "Alert"),
        };

        private static SoundPlayer? _player;

        public static bool IsFile(string key) => key.StartsWith(FilePrefix, StringComparison.Ordinal);

        /// <summary>True when the toast itself should carry Windows' sound.</summary>
        public static bool UsesToastAudio(string key) => key == WindowsDefault;

        public static string DisplayName(string key)
        {
            if (key == WindowsDefault) return "Windows default";
            if (IsFile(key)) return Path.GetFileName(key[FilePrefix.Length..]);
            foreach (var (k, n) in BuiltIn) if (k == key) return n;
            return key;
        }

        /// <summary>Plays a sound. Returns false if it could not be played.</summary>
        public static bool Play(string key)
        {
            try
            {
                Stop();
                Stream? stream = null;
                if (key == WindowsDefault)
                {
                    string? path = WindowsReminderWav();
                    if (path == null) { SystemSounds.Asterisk.Play(); return true; }
                    stream = new MemoryStream(File.ReadAllBytes(path));
                }
                else if (IsFile(key))
                {
                    string path = key[FilePrefix.Length..];
                    if (!File.Exists(path)) { Logger.Write($"Sound file missing: {path}"); return false; }
                    stream = new MemoryStream(File.ReadAllBytes(path));
                }
                else
                {
                    var res = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/Sounds/{key}.wav"));
                    if (res == null) return false;
                    var ms = new MemoryStream();
                    using (res.Stream) res.Stream.CopyTo(ms);
                    ms.Position = 0;
                    stream = ms;
                }
                _player = new SoundPlayer(stream);
                _player.Play();   // asynchronous
                return true;
            }
            catch (Exception ex)
            {
                Logger.Write($"Could not play sound '{key}': {ex.Message}");
                return false;
            }
        }

        public static void Stop()
        {
            try { _player?.Stop(); _player?.Stream?.Dispose(); } catch { }
            _player = null;
        }

        /// <summary>Checks a user-chosen file can be played (PCM .wav).</summary>
        public static bool CanPlayFile(string path)
        {
            try
            {
                using var p = new SoundPlayer(path);
                p.Load();
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// False while the user is in a full-screen game or app, presenting, or in quiet
        /// time: Windows hides the toast then, so its sound should not play either.
        /// </summary>
        public static bool UserAcceptsSound()
        {
            try
            {
                if (SHQueryUserNotificationState(out int state) != 0) return true;
                // 2 busy (full screen), 3 Direct3D full screen, 4 presentation, 6 quiet time
                return state is not (2 or 3 or 4 or 6);
            }
            catch { return true; }
        }

        private static string? WindowsReminderWav()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"AppEvents\Schemes\Apps\.Default\Notification.Reminder\.Current");
                string? path = k?.GetValue(null) as string;
                if (string.IsNullOrWhiteSpace(path)) return null;
                path = Environment.ExpandEnvironmentVariables(path);
                return File.Exists(path) ? path : null;
            }
            catch { return null; }
        }

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int state);
    }
}
