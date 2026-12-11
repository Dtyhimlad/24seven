using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TwentyFourSeven.Windows;

/// <summary>Check the configured instance's public manifest, without credentials or redirects.</summary>
internal static class DesktopUpdates
{
    internal sealed record Release(Version Version, Uri DownloadPage);
    public static Version Installed => Version.TryParse(
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version, out var version)
        ? version : new Version(0, 1, 0, 0);

    public static async Task<Release?> CheckAsync(string address)
    {
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var server)
            || server.Scheme != Uri.UriSchemeHttps || server.UserInfo.Length != 0
            || server.AbsolutePath != "/" || server.Query.Length != 0 || server.Fragment.Length != 0)
            throw new InvalidOperationException("Indique o endereço HTTPS base do servidor.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = timeout.Token;
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        using var response = await client.GetAsync(new Uri(server, "downloads/manifest.json"),
            HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > 65536) throw new InvalidDataException("Manifesto demasiado grande.");
        using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var memory = new MemoryStream();
        var buffer = new byte[4096];
        int n;
        while ((n = await stream.ReadAsync(buffer.AsMemory(), ct)) > 0)
        {
            if (memory.Length + n > 65536) throw new InvalidDataException("Manifesto demasiado grande.");
            memory.Write(buffer, 0, n);
        }
        using var manifest = JsonDocument.Parse(memory.ToArray());
        var root = manifest.RootElement;
        if (root.GetProperty("schema").GetInt32() != 1) throw new InvalidDataException("Manifesto incompatível.");
        var commit = root.GetProperty("commit").GetString() ?? "";
        if (!Regex.IsMatch(commit, "^[a-f0-9]{40}$")) throw new InvalidDataException("Versão do servidor inválida.");
        var packages = root.GetProperty("apps").EnumerateArray().Where(a => a.GetProperty("platform").GetString() == "windows").ToArray();
        if (packages.Length == 0) return null;
        if (packages.Length != 1) throw new InvalidDataException("Manifesto ambíguo.");
        var package = packages[0];
        var filename = package.GetProperty("filename").GetString();
        if (filename == $"24seven-windows-x64-{commit[..12]}.zip") return null;
        if (filename != $"24seven-windows-x64-{commit[..12]}.exe"
            || !Version.TryParse(package.GetProperty("version").GetString(), out var version)
            || version.Revision < 0
            || !Regex.IsMatch(package.GetProperty("sha256").GetString() ?? "", "^[a-f0-9]{64}$")
            || package.GetProperty("bytes").GetInt64() <= 0)
            throw new InvalidDataException("Pacote de atualização inválido.");
        return new Release(version, new Uri(server, "/?settings=downloads"));
    }

    public static void Open(Release release) => Process.Start(new ProcessStartInfo(release.DownloadPage.AbsoluteUri) { UseShellExecute = true });
}
