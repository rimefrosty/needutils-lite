using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace RimeToolsNext.Core;

/// <summary>
/// Checks GitHub Releases for a newer Need Utils Lite, downloads it, verifies its SHA-256 checksum,
/// and swaps it in after the app closes.
/// </summary>
internal static class AppUpdate
{
    const string Repo = "rimefrosty/needutils-lite";
    const string ExeAsset = "NeedUtilsLite.exe";
    const string HashAsset = "NeedUtilsLite.exe.sha256";

    public sealed record Release(string Version, string Notes, string ExeUrl, string HashUrl);

    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("NeedUtilsLite/" + AppInfo.Version);
        return client;
    }

    /// <summary>The newer release, or null if this version is current, or the check couldn't complete.</summary>
    public static async Task<Release?> CheckAsync()
    {
        try
        {
            using var response = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            if (!response.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;

            var tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!System.Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) return null;
            if (!System.Version.TryParse(AppInfo.Version, out var current) || latest <= current) return null;

            string? exeUrl = null, hashUrl = null;
            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString();
                var url = asset.GetProperty("browser_download_url").GetString();
                if (name == ExeAsset) exeUrl = url;
                if (name == HashAsset) hashUrl = url;
            }
            if (exeUrl == null || hashUrl == null) return null;

            var notes = root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";
            return new Release(tag.TrimStart('v', 'V'), notes.Trim(), exeUrl, hashUrl);
        }
        catch (Exception ex)
        {
            AppLog.Info("Update check failed: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Streams the new exe to a .part file beside this one, hashing it as it arrives, so the whole file is never held in memory.
    /// The file is moved into place only after its SHA-256 matches. Returns an error message, or null on success.
    /// </summary>
    public static async Task<string?> DownloadAsync(Release release)
    {
        var pending = PendingPath();
        var part = pending + ".part";
        try
        {
            var expected = (await Http.GetStringAsync(release.HashUrl).ConfigureAwait(false))
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];

            using var response = await Http.GetAsync(release.ExeUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            {
                await using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                await using var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                var buffer = new byte[81920];
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length)).ConfigureAwait(false)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
                }
            }

            var actual = Convert.ToHexString(hash.GetHashAndReset());
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                DeleteQuietly(part);
                return "The download didn't match its checksum, so it was not installed.";
            }

            File.Move(part, pending, true);
            return null;
        }
        catch (Exception ex)
        {
            DeleteQuietly(part);
            AppLog.Error("Update download failed", ex);
            return "The update could not be downloaded: " + ex.Message;
        }
    }

    static void DeleteQuietly(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* a leftover partial file is harmless and is replaced next time */ }
    }

    /// <summary>
    /// Starts a small helper that waits for this program to close, replaces the exe with the downloaded one,
    /// and starts it again. The caller should close the app straight after this.
    /// </summary>
    public static void InstallAndRestart()
    {
        var current = Environment.ProcessPath!;
        var pid = Environment.ProcessId;
        var script = Path.Combine(Path.GetTempPath(), "needutils-update.cmd");

        File.WriteAllText(script, string.Join("\r\n",
            "@echo off",
            ":wait",
            $"tasklist /FI \"PID eq {pid}\" | find \"{pid}\" >nul && (timeout /t 1 /nobreak >nul & goto wait)",
            $"move /Y \"{PendingPath()}\" \"{current}\" >nul",
            $"start \"\" \"{current}\"",
            "del \"%~f0\"") + "\r\n");

        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{script}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        });
    }

    static string PendingPath() =>
        Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "NeedUtilsLite.new.exe");
}
