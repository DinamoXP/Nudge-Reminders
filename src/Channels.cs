using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Reminders
{
    /// <summary>
    /// Delivers reminders by email (or a carrier's email-to-text address), webhook and
    /// Telegram, next to the Windows notification. Sending runs in the background and
    /// never holds up the app; a failure is retried once and then written to log.txt.
    /// </summary>
    public static class Channels
    {
        /// <summary>What a reminder looks like to a channel (taken on the UI thread).</summary>
        public record Message(string Id, string Title, string Description, string List, string When, DateTime? Due);

        /// <summary>Where email goes: a normal address, or a phone number at a carrier's email-to-text gateway.</summary>
        public record Target(string Key, string Name, string? Domain, string Note);

        // Carrier gateways change: AT&T closed its gateway in June 2025, Verizon is closing
        // vtext.com by March 2027. Keep this list and the notes in step with reality.
        public static readonly Target[] Targets =
        {
            new("email", "Email address", null, ""),
            new("verizon", "Text: Verizon", "vtext.com", "Verizon is retiring email-to-text by March 2027."),
            new("tmobile", "Text: T-Mobile / Metro", "tmomail.net", "T-Mobile's email-to-text is unreliable: test it before you count on it."),
            new("googlefi", "Text: Google Fi", "msg.fi.google.com", ""),
            new("uscellular", "Text: US Cellular", "email.uscc.net", ""),
            new("custom", "Text: other carrier", null, "Enter the whole address, for example 5551234567@gateway.example."),
        };

        public const string AttNote = "AT&T no longer delivers email as texts (since June 2025). For texts on AT&T, use Telegram.";

        /// <summary>Mail server presets: host, port, STARTTLS.</summary>
        public static readonly (string Key, string Name, string Host, int Port)[] SmtpPresets =
        {
            ("gmail", "Gmail", "smtp.gmail.com", 587),
            ("yahoo", "Yahoo Mail", "smtp.mail.yahoo.com", 587),
            ("icloud", "iCloud Mail", "smtp.mail.me.com", 587),
            ("custom", "Other mail server", "", 587),
        };

        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd($"NudgeReminders/{Updater.CurrentText}");
            return c;
        }

        public static Message MessageFor(Reminder r, Store store) => new(
            r.Id,
            string.IsNullOrWhiteSpace(r.Title) ? "Reminder" : r.Title,
            r.Description ?? "",
            store.ListName(r.ListId),
            r.DateText,
            r.Date);

        /// <summary>Sends a due reminder on every extra channel that is turned on, in the background.</summary>
        public static void SendInBackground(Reminder r, Store store)
        {
            var c = store.Settings.Channels.Clone();
            if (!c.AnyExtra) return;
            var m = MessageFor(r, store);
            _ = Task.Run(async () =>
            {
                var jobs = new System.Collections.Generic.List<Task>();
                if (c.Email) jobs.Add(WithRetry("Email", () => SendEmailAsync(c, m)));
                if (c.Webhook) jobs.Add(WithRetry("Webhook", () => SendWebhookAsync(c, m)));
                if (c.Telegram) jobs.Add(WithRetry("Telegram", () => SendTelegramAsync(c, m)));
                await Task.WhenAll(jobs);
            });
        }

        // One retry after 30 s covers a PC that just woke up and has no network yet.
        private static async Task WithRetry(string channel, Func<Task> send)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { await send(); return; }
                catch (Exception ex)
                {
                    if (attempt >= 2) { Logger.Write($"{channel} notification failed: {ex.Message}"); return; }
                    await Task.Delay(TimeSpan.FromSeconds(30));
                }
            }
        }

        // ---------- Email / text ----------

        /// <summary>The address email is sent to, or an explanation of what is missing.</summary>
        public static string Recipient(ChannelSettings c, out string? problem)
        {
            problem = null;
            var to = (c.EmailTo ?? "").Trim();
            var target = Targets.FirstOrDefault(t => t.Key == c.EmailTarget) ?? Targets[0];
            if (target.Domain == null)
            {
                if (!IsEmail(to)) problem = target.Key == "custom" ? "Enter the whole gateway address (number@gateway)." : "Enter a valid email address.";
                return to;
            }
            var digits = new string(to.Where(char.IsDigit).ToArray());
            if (digits.Length == 11 && digits[0] == '1') digits = digits[1..];   // drop the US country code
            if (digits.Length != 10) problem = "Enter the 10-digit phone number.";
            return digits + "@" + target.Domain;
        }

        public static bool IsTextMessage(ChannelSettings c) => c.EmailTarget != "email";

        private static bool IsEmail(string s)
        {
            try { return s.Length > 3 && new MailAddress(s).Address == s; }
            catch { return false; }
        }

        public static async Task SendEmailAsync(ChannelSettings c, Message m, CancellationToken ct = default)
        {
            var to = Recipient(c, out var problem);
            if (problem != null) throw new InvalidOperationException(problem);
            if (string.IsNullOrWhiteSpace(c.SmtpHost)) throw new InvalidOperationException("Enter the mail server.");
            if (string.IsNullOrWhiteSpace(c.SmtpUser)) throw new InvalidOperationException("Enter the email account it sends from.");
            if (c.SmtpPort == 465)
                throw new InvalidOperationException("Port 465 isn't supported. Use port 587 with \"Use SSL/TLS\" turned on.");
            string password = Secret.Unprotect(c.SmtpPassword);
            if (password.Length == 0) throw new InvalidOperationException("Enter the password (an app password for Gmail, Yahoo and iCloud).");

            using var mail = new MailMessage(c.SmtpUser.Trim(), to);
            mail.BodyEncoding = Encoding.UTF8;
            mail.SubjectEncoding = Encoding.UTF8;
            if (IsTextMessage(c))
            {
                // Texts are short and plain: no subject (gateways show it in brackets), about 150 characters.
                var text = $"Reminder: {m.Title}" + (m.When.Length > 0 ? $" ({m.When})" : "") +
                           (m.Description.Length > 0 ? ". " + m.Description : "");
                mail.Body = text.Length > 150 ? text[..147] + "..." : text;
                // Carrier gateways handle plain 7-bit text best (base64 can arrive as gibberish)
                if (mail.Body.All(ch => ch < 128))
                {
                    mail.BodyEncoding = Encoding.ASCII;
                    mail.BodyTransferEncoding = System.Net.Mime.TransferEncoding.SevenBit;
                }
                else mail.BodyTransferEncoding = System.Net.Mime.TransferEncoding.QuotedPrintable;
            }
            else
            {
                mail.Subject = "Reminder: " + m.Title;
                var sb = new StringBuilder();
                sb.AppendLine(m.Title);
                if (m.Description.Length > 0) sb.AppendLine().AppendLine(m.Description);
                sb.AppendLine();
                if (m.When.Length > 0) sb.AppendLine("When: " + m.When);
                sb.AppendLine("List: " + m.List);
                sb.AppendLine().Append("Sent by ").AppendLine(AppInfo.Name);
                mail.Body = sb.ToString();
                mail.BodyTransferEncoding = System.Net.Mime.TransferEncoding.QuotedPrintable;
            }

            using var smtp = new SmtpClient(c.SmtpHost.Trim(), c.SmtpPort)
            {
                EnableSsl = c.SmtpSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(c.SmtpUser.Trim(), password),
                Timeout = 20000,
            };
            await smtp.SendMailAsync(mail, ct);
        }

        // ---------- Webhook ----------

        /// <summary>
        /// POSTs JSON. "content" and "text" carry a ready-made line, so Discord and Slack
        /// webhooks show it as-is; the other fields are there for Home Assistant, n8n and the like.
        /// </summary>
        public static async Task SendWebhookAsync(ChannelSettings c, Message m, CancellationToken ct = default)
        {
            var url = Secret.Unprotect(c.WebhookUrl).Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http"))
                throw new InvalidOperationException("Enter the webhook address (https://...).");
            string line = $"\u23F0 {m.Title}" + (m.When.Length > 0 ? $" ({m.When})" : "") + (m.Description.Length > 0 ? "\n" + m.Description : "");
            var payload = new
            {
                app = AppInfo.Name,
                @event = "reminder.due",
                id = m.Id,
                title = m.Title,
                description = m.Description,
                list = m.List,
                when = m.When,
                due = m.Due.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(m.Due.Value, DateTimeKind.Local)).ToString("o") : null,
                content = line,
                text = line,
            };
            using var body = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await Http.PostAsync(uri, body, ct);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"The webhook answered {(int)resp.StatusCode} {resp.ReasonPhrase}.");
        }

        // ---------- Telegram ----------

        public static async Task SendTelegramAsync(ChannelSettings c, Message m, CancellationToken ct = default)
        {
            var token = Secret.Unprotect(c.TelegramToken).Trim();
            if (token.Length == 0) throw new InvalidOperationException("Enter the bot token.");
            if (string.IsNullOrWhiteSpace(c.TelegramChatId)) throw new InvalidOperationException("Enter the chat ID (or click Find).");
            string text = $"\u23F0 {m.Title}" + (m.Description.Length > 0 ? "\n" + m.Description : "") +
                          "\n" + (m.When.Length > 0 ? m.When + " \u00B7 " : "") + m.List;
            var payload = new { chat_id = c.TelegramChatId.Trim(), text, disable_web_page_preview = true };
            using var body = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await Http.PostAsync(TelegramUrl(token, "sendMessage"), body, ct);
            await ThrowIfTelegramError(resp, ct);
        }

        /// <summary>The chat of the latest message sent to the bot: (id, name). The user has to message the bot first.</summary>
        public static async Task<(string id, string name)> FindTelegramChatAsync(string token, CancellationToken ct = default)
        {
            token = token.Trim();
            if (token.Length == 0) throw new InvalidOperationException("Paste the bot token first.");
            using var resp = await Http.GetAsync(TelegramUrl(token, "getUpdates"), ct);
            var json = await ThrowIfTelegramError(resp, ct);
            using var doc = JsonDocument.Parse(json);
            foreach (var update in doc.RootElement.GetProperty("result").EnumerateArray().Reverse())
                foreach (var kind in new[] { "message", "edited_message", "channel_post", "my_chat_member" })
                    if (update.TryGetProperty(kind, out var msg) && msg.TryGetProperty("chat", out var chat))
                    {
                        string id = chat.GetProperty("id").GetRawText();
                        string name = chat.TryGetProperty("title", out var t) ? t.GetString() ?? ""
                            : chat.TryGetProperty("first_name", out var f) ? f.GetString() ?? "" : "";
                        return (id, name);
                    }
            throw new InvalidOperationException("No messages yet. Open your bot in Telegram, send it any message, then click Find again.");
        }

        private static string TelegramUrl(string token, string method)
        {
            // A bot token looks like 123456789:AAE...; anything else can't be one (and must not reach the URL).
            if (!System.Text.RegularExpressions.Regex.IsMatch(token, @"^\d+:[A-Za-z0-9_-]+$"))
                throw new InvalidOperationException("That isn't a bot token. It looks like 123456789:AAE... (from @BotFather).");
            return $"https://api.telegram.org/bot{token}/{method}";
        }

        private static async Task<string> ThrowIfTelegramError(HttpResponseMessage resp, CancellationToken ct)
        {
            var json = await resp.Content.ReadAsStringAsync(ct);
            if (resp.IsSuccessStatusCode) return json;
            string why = resp.ReasonPhrase ?? "";
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("description", out var d)) why = d.GetString() ?? why;
            }
            catch { }
            if ((int)resp.StatusCode == 401 || (int)resp.StatusCode == 404) why = "the bot token is wrong";
            throw new InvalidOperationException("Telegram: " + why);
        }
    }
}
