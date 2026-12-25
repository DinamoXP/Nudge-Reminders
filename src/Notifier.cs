using System;
using System.Linq;
using System.Windows.Threading;

namespace Reminders
{
    /// <summary>
    /// Checks every few seconds for reminders whose time has come and shows a Windows
    /// notification for each (once). Checking the wall clock, not a countdown, means
    /// reminders missed while the PC slept or the app was closed are shown right away.
    /// </summary>
    public class Notifier
    {
        private readonly Store _store;
        private readonly DispatcherTimer _timer;

        public Notifier(Store store)
        {
            _store = store;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _timer.Tick += (_, _) => Check();
        }

        public void Start()
        {
            Check();
            _timer.Start();
        }

        public void Check()
        {
            var now = DateTime.Now;
            var due = _store.Reminders
                .Where(r => !r.Completed && !r.Shown && r.NotifyAt is DateTime at && at <= now)
                .ToList();
            if (due.Count == 0) return;

            bool windows = _store.Settings.Channels.Windows;
            foreach (var r in due)
            {
                if (windows) Show(r, sound: false);
                Channels.SendInBackground(r, _store);   // email, webhook, Telegram (whichever are on)
                r.Shown = true;
            }
            _store.Save();
            // One sound for the batch, even when several reminders are due together.
            if (windows) PlaySound(_store.Settings, test: false);
        }

        /// <summary>Shows the toast. With sound, also plays the chosen sound (used by the test button).</summary>
        public void Show(Reminder r, bool sound = true)
        {
            try
            {
                string E(string x) => Toast.Escape(x);
                string open = Toast.Args(("action", "open"), ("id", r.Id));
                string complete = Toast.Args(("action", "complete"), ("id", r.Id));
                string snooze = Toast.Args(("action", "snooze"), ("id", r.Id));
                string title = string.IsNullOrWhiteSpace(r.Title) ? "Reminder" : r.Title;
                string body = r.HasDescription ? $"<text>{E(r.Description)}</text>" : "";
                var st = _store.Settings;
                // The toast only carries audio for the Windows sound; other sounds are played by the app.
                string audio = st.PlaySound && Sounds.UsesToastAudio(st.Sound)
                    ? "<audio src=\"ms-winsoundevent:Notification.Reminder\"/>"
                    : "<audio silent=\"true\"/>";
                string xml =
                    $"<toast launch=\"{E(open)}\" scenario=\"reminder\">" +
                    "<visual><binding template=\"ToastGeneric\">" +
                    $"<text>{E(title)}</text>{body}<text placement=\"attribution\">{E(_store.ListName(r.ListId))}</text>" +
                    "</binding></visual>" +
                    "<actions>" +
                    $"<action content=\"Mark as completed\" arguments=\"{E(complete)}\" activationType=\"background\"/>" +
                    $"<action content=\"Snooze 10 min\" arguments=\"{E(snooze)}\" activationType=\"background\"/>" +
                    "</actions>" + audio + "</toast>";
                Toast.Show(xml, Tag(r.Id), "reminders");
                if (sound) PlaySound(st, test: true);
            }
            catch (Exception ex)
            {
                Logger.Write($"Notification failed for '{r.Title}': {ex.Message}");
            }
        }

        private static void PlaySound(AppSettings st, bool test)
        {
            if (!st.PlaySound || Sounds.UsesToastAudio(st.Sound)) return;
            // Real reminders stay quiet while Windows is hiding toasts (games, presentations).
            if (!test && !Sounds.UserAcceptsSound()) return;
            if (!Sounds.Play(st.Sound)) Sounds.Play(Sounds.BuiltIn[0].Key);
        }

        public static void Remove(string id)
        {
            try { Toast.Remove(Tag(id), "reminders"); } catch { }
        }

        // Toast tags are limited to 64 characters; a GUID is 36.
        private static string Tag(string id) => id.Length > 64 ? id[..64] : id;
    }
}
