using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Velopack.Sources;

namespace MusicVisualizer.Tests;

/// <summary>Answers like the releases of a project on GitHub, but on this computer, and counts every question.</summary>
internal sealed class FakeGithub : IDisposable
{
    public const string App = "Test.MusicVisualizer";

    private readonly HttpListener _server;
    private readonly string _address;
    private readonly List<(string Version, bool Unfinished, byte[] Package)> _releases = [];
    private readonly List<string> _asked = [];
    private readonly List<long> _times = [];

    public FakeGithub()
    {
        for (var port = 21000 + Environment.ProcessId % 2000; ; port++)
        {
            _address = $"http://localhost:{port}/";
            _server = new() { Prefixes = { _address } }; // one that could not start cannot be used again
            try { _server.Start(); break; }
            catch (HttpListenerException) when (port < 65000) { } // taken
        }
        _ = Task.Run(Answer);
    }

    /// <summary>What goes wrong from now on.</summary>
    public volatile Trouble Trouble;

    /// <summary>The names of everything that has been asked for.</summary>
    public IReadOnlyList<string> Asked { get { lock (_asked) return [.. _asked]; } }

    /// <summary>When that was, see <see cref="System.Diagnostics.Stopwatch.GetTimestamp"/>.</summary>
    public IReadOnlyList<long> Times { get { lock (_asked) return [.. _times]; } }

    public IUpdateSource Source(IFileDownloader internet) => new Local(_address, internet);

    public void Publish(string version, bool unfinished = false)
    {
        lock (_releases) _releases.Add((version, unfinished, Package(version)));
    }

    public void Dispose() => _server.Close();

    /// <summary>What a package and an installed copy say about themselves.</summary>
    public static string Manifest(string version) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <package xmlns="http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd">
          <metadata><id>{App}</id><version>{version}</version><title>Test</title><authors>Test</authors><description>Test</description><channel>win</channel><mainExe>MusicVisualizer.exe</mainExe></metadata>
        </package>
        """;

    /// <summary>The smallest package the updater accepts.</summary>
    public static byte[] Package(string version)
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry($"{App}.nuspec").Open()))
                writer.Write(Manifest(version));
            using var filler = zip.CreateEntry("lib/app/filler.bin", CompressionLevel.NoCompression).Open();
            filler.Write(RandomNumberGenerator.GetBytes(300_000));
        }
        return file.ToArray();
    }

    public static string FileName(string version) => $"{App}-{version}-full.nupkg";

    private async Task Answer()
    {
        while (_server.IsListening)
        {
            HttpListenerContext question;
            try { question = await _server.GetContextAsync(); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
            _ = Task.Run(() => Answer(question));
        }
    }

    private void Answer(HttpListenerContext question)
    {
        var parts = question.Request.Url!.AbsolutePath.Trim('/').Split('/');
        lock (_asked)
        {
            _asked.Add(parts[^1]);
            _times.Add(System.Diagnostics.Stopwatch.GetTimestamp());
        }
        try
        {
            if (Trouble == Trouble.Hesitates) Thread.Sleep(200);
            using var answer = question.Response;
            if (Trouble == Trouble.Refuses) answer.StatusCode = 500;
            else if (parts[^1] == "releases") Send(answer, List());
            else if (Release(parts[0]) is not { } release) answer.StatusCode = 404;
            else if (parts[^1].EndsWith(".json")) Send(answer, Index(release.Version, release.Package));
            else SendPackage(answer, release.Package);
        }
        catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException or InvalidOperationException) { } // the other side has hung up
    }

    private (string Version, bool Unfinished, byte[] Package)? Release(string version)
    {
        lock (_releases) return _releases.Where(r => r.Version == version).Select(r => ((string, bool, byte[])?)r).FirstOrDefault();
    }

    private byte[] List()
    {
        lock (_releases)
            return JsonSerializer.SerializeToUtf8Bytes(_releases.Select((r, i) => new
            {
                name = r.Version,
                prerelease = r.Unfinished,
                published_at = DateTime.UnixEpoch.AddDays(i),
                assets = new[] { "releases.win.json", FileName(r.Version) }.Select(f => new { name = f, url = $"{_address}{r.Version}/{f}", browser_download_url = $"{_address}{r.Version}/{f}" }),
            }));
    }

    private static byte[] Index(string version, byte[] package) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        Assets = new[]
        {
            new
            {
                PackageId = App, Version = version, Type = "Full", FileName = FileName(version), Size = package.Length,
                SHA1 = Convert.ToHexString(SHA1.HashData(package)), SHA256 = Convert.ToHexString(SHA256.HashData(package)),
            },
        },
    });

    private void SendPackage(HttpListenerResponse answer, byte[] package)
    {
        answer.ContentLength64 = package.Length;
        switch (Trouble)
        {
            case Trouble.HangsUp:
                answer.OutputStream.Write(package, 0, package.Length / 2);
                answer.OutputStream.Flush();
                answer.Abort();
                break;
            case Trouble.SendsSomethingElse:
                answer.OutputStream.Write(RandomNumberGenerator.GetBytes(package.Length));
                break;
            case Trouble.IsSlow:
                for (var at = 0; at < package.Length; at += 10_000)
                {
                    answer.OutputStream.Write(package, at, Math.Min(10_000, package.Length - at));
                    answer.OutputStream.Flush();
                    Thread.Sleep(100);
                }
                break;
            default:
                answer.OutputStream.Write(package);
                break;
        }
    }

    private static void Send(HttpListenerResponse answer, byte[] json)
    {
        answer.ContentType = "application/json";
        answer.OutputStream.Write(json);
    }

    /// <summary>What the app uses, only with another address.</summary>
    private sealed class Local(string address, IFileDownloader internet) : GithubSource(address + "owner/project", null, false, internet)
    {
        protected override Uri GetApiBaseUrl(Uri repoUrl) => new(address);
    }
}

public enum Trouble { None, Refuses, HangsUp, SendsSomethingElse, IsSlow, Hesitates }
