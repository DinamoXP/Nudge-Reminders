using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Reminders
{
    /// <summary>
    /// Self-update from GitHub Releases. A release counts only when it has both
    /// AppInfo.AssetName and SHA256SUMS.txt (the release workflow adds both).
    /// The download must match its SHA256 line, then the running exe is renamed
    /// to .old (Windows allows renaming a running exe), the new one takes its
    /// place, and the app restarts. The .old file is removed on the next start.
    /// </summary>
    public static class Updater
    {
        public const string Repo = AppInfo.Repo;
        public const string AssetName = AppInfo.AssetName;
        public const string SumsName = "SHA256SUMS.txt";
        public const string RepoUrl = "https://github.com/" + Repo;
        public const string UpdatedArg = "--updated";

        // NUDGE_UPDATE_API lets a test point the check at a local server.
        private static string LatestUrl =>
            Environment.GetEnvironmentVariable("NUDGE_UPDATE_API") is { Length: > 0 } u
                ? u : $"https://api.github.com/repos/{Repo}/releases/latest";

        public record Info(Version Version, string Tag, string ExeUrl, string SumsUrl, string PageUrl);

        /// <summary>A newer release that is ready to install, once found.</summary>
        public static Info? Available { get; private set; }
        public static DateTime? LastCheck { get; private set; }
        public static event Action? Changed;

        public static Version Current
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Current.Build}";

        public static DateTime BuildTime
        {
            get
            {
                try { return File.GetLastWriteTime(Environment.ProcessPath!); }
                catch { return DateTime.MinValue; }
            }
        }

        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd($"{AppInfo.Repo.Split('/')[1]}/{CurrentText}");
            return c;
        }

        /// <summary>Asks GitHub for the latest release. Returns the newer release, or null.</summary>
        public static async Task<Info?> CheckAsync(CancellationToken ct = default)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await Http.SendAsync(req, ct);
            LastCheck = DateTime.Now;
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) { Set(null); return null; }   // no release yet
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (root.TryGetProperty("draft", out var d) && d.GetBoolean()) { Set(null); return null; }
            if (root.TryGetProperty("prerelease", out var p) && p.GetBoolean()) { Set(null); return null; }

            string tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!TryParseTag(tag, out var version) || version <= Current) { Set(null); return null; }

            string? exe = null, sums = null;
            if (root.TryGetProperty("assets", out var assets))
                foreach (var a in assets.EnumerateArray())
                {
                    string name = a.GetProperty("name").GetString() ?? "";
                    string url = a.GetProperty("browser_download_url").GetString() ?? "";
                    if (name.Equals(AssetName, StringComparison.OrdinalIgnoreCase)) exe = url;
                    else if (name.Equals(SumsName, StringComparison.OrdinalIgnoreCase)) sums = url;
                }
            // Still being built: wait until both files are there.
            if (exe == null || sums == null) { Set(null); return null; }

            string page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? RepoUrl : RepoUrl;
            var info = new Info(version, tag, exe, sums, page);
            Set(info);
            return info;
        }

        private static void Set(Info? info)
        {
            Available = info;
            Changed?.Invoke();
        }

        public static bool TryParseTag(string tag, out Version version)
        {
            string t = tag.Trim().TrimStart('v', 'V');
            if (Version.TryParse(t, out var v))
            {
                version = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
                return true;
            }
            version = new Version(0, 0, 0);
            return false;
        }

        /// <summary>Why this copy can't replace itself, or null when it can.</summary>
        public static string? CannotSelfUpdate()
        {
            string? exe = Environment.ProcessPath;
            if (exe == null || Path.GetFileName(exe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
                return "This copy runs from source, so it can't update itself.";
            try
            {
                string probe = Path.Combine(Path.GetDirectoryName(exe)!, $".update-test-{Environment.ProcessId}");
                File.WriteAllText(probe, "");
                File.Delete(probe);
            }
            catch
            {
                return "The app's folder is read-only (for example Program Files). Move the exe to a folder of your own to use Update Now.";
            }
            return null;
        }

        /// <summary>Downloads the new exe next to the running one and checks its SHA256. Returns its path.</summary>
        public static async Task<string> DownloadAsync(Info info, IProgress<double>? progress, CancellationToken ct = default)
        {
            string sums = await Http.GetStringAsync(info.SumsUrl, ct);
            string? expected = sums.Split('\n')
                .Select(l => l.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries))
                .Where(p => p.Length == 2 && p[1].Trim().TrimStart('*').Equals(AssetName, StringComparison.OrdinalIgnoreCase))
                .Select(p => p[0].ToLowerInvariant())
                .FirstOrDefault();
            if (expected == null) throw new InvalidOperationException($"{SumsName} has no line for {AssetName}.");

            string exe = Environment.ProcessPath!;
            string tmp = exe + ".new";
            using (var resp = await Http.GetAsync(info.ExeUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? 0;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None);
                var buf = new byte[81920];
                long done = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    done += n;
                    if (total > 0) progress?.Report((double)done / total);
                }
            }

            string actual;
            await using (var f = File.OpenRead(tmp))
                actual = Convert.ToHexString(await SHA256.HashDataAsync(f, ct)).ToLowerInvariant();
            if (actual != expected)
            {
                TryDelete(tmp);
                throw new InvalidOperationException($"The download doesn't match {SumsName}, so it wasn't used.");
            }
            return tmp;
        }

        /// <summary>Puts the new exe in place of the running one and starts it. The caller then quits.</summary>
        public static void SwapAndStart(string newExe)
        {
            string exe = Environment.ProcessPath!;
            string old = exe + ".old";
            for (int i = 2; File.Exists(old) && !TryDelete(old); i++)
                old = Path.Combine(Path.GetDirectoryName(exe)!, $"{Path.GetFileNameWithoutExtension(exe)}{i}.exe.old");

            File.Move(exe, old);
            try { File.Move(newExe, exe); }
            catch
            {
                File.Move(old, exe);   // put the working copy back
                throw;
            }
            Process.Start(new ProcessStartInfo(exe, UpdatedArg) { UseShellExecute = false });
        }

        /// <summary>Removes the old exe left by an update (it may still be closing for a few seconds).</summary>
        public static void CleanupOld()
        {
            string? exe = Environment.ProcessPath;
            if (exe == null) return;
            string dir = Path.GetDirectoryName(exe)!;
            string stem = Path.GetFileNameWithoutExtension(exe);
            _ = Task.Run(async () =>
            {
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    var left = Directory.GetFiles(dir, stem + "*.exe.old").Concat(Directory.GetFiles(dir, stem + ".exe.new"))
                                        .Where(f => !TryDelete(f)).ToList();
                    if (left.Count == 0) return;
                    await Task.Delay(2000);
                }
            });
        }

        private static bool TryDelete(string path)
        {
            try { File.Delete(path); return true; }
            catch (Exception ex) { Logger.Write($"Update cleanup: {ex.Message}"); return false; }
        }
    }
}
