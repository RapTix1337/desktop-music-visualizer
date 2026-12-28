using System.Diagnostics;
using System.Net.Http;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace MusicVisualizer.App;

/// <summary>
/// Asks GitHub for a newer version and fetches it silently. Nothing else in this program uses the internet.
/// What has been fetched waits until <see cref="Install"/>.
/// </summary>
internal sealed class Updates : IDisposable
{
    private const string Project = "https://github.com/RapTix1337/desktop-music-visualizer";

    private readonly UpdateManager _manager;
    private readonly TimeSpan _first, _interval;
    private volatile VelopackAsset? _waiting;
    private volatile CancellationTokenSource? _work;

    /// <param name="source">Where the releases are. It has to use the given way to the internet, which is closed while this is switched off.</param>
    /// <param name="installed">For tests: what is installed.</param>
    /// <param name="first">How long after switching on it asks for the first time.</param>
    /// <param name="interval">How long it waits before it asks again.</param>
    public Updates(Func<IFileDownloader, IUpdateSource> source, IVelopackLocator? installed, TimeSpan first, TimeSpan interval)
    {
        _manager = new(source(new Internet(() => _work?.Token ?? new(canceled: true))), null, installed);
        (_first, _interval) = (first, interval);
        if (Possible) _waiting = _manager.UpdatePendingRestart;
    }

    /// <param name="place">For checks: a folder or an address with releases, instead of GitHub.</param>
    /// <param name="interval">For checks: the length of both waits.</param>
    public static Updates Find(string? place = null, TimeSpan? interval = null) => new(
        internet => place is null ? new GithubSource(Project, null, prerelease: false, internet)
            : place.StartsWith("http") ? new SimpleWebSource(place, internet) : new SimpleFileSource(new(place)),
        null,
        interval ?? TimeSpan.FromMinutes(1),
        interval ?? TimeSpan.FromHours(12));

    /// <summary>False for a program file that has only been built or copied.</summary>
    public bool Possible => _manager.IsInstalled;

    /// <summary>The newer version that is ready to be installed, or null.</summary>
    public string? Waiting => _waiting?.Version.ToString();

    /// <summary>Whether it asks at all. Off means: no connection to the internet.</summary>
    public bool Automatic
    {
        get => _work is not null;
        set
        {
            if (value == Automatic || !Possible) return;
            _work?.Cancel();
            _work = value ? new() : null;
            if (_work is { Token: var stop }) _ = Task.Run(() => Watch(stop));
        }
    }

    /// <summary>
    /// Lets the updater replace the program as soon as it has ended, and start it again with the same arguments.
    /// False if that is not possible; otherwise the program has to end now.
    /// </summary>
    public bool Install()
    {
        if (_waiting is not { } version) return false;
        try
        {
            _manager.WaitExitThenApplyUpdates(version, silent: true, restart: true, Environment.GetCommandLineArgs()[1..]);
            return true;
        }
        catch (Exception e)
        {
            Debug.WriteLine(e); // for example because a virus scanner has removed the updater
            return false;
        }
    }

    public void Dispose() => Automatic = false;

    private async Task Watch(CancellationToken stop)
    {
        try
        {
            for (var wait = _first; ; wait = _interval)
            {
                await Task.Delay(wait, stop);
                try
                {
                    if (await _manager.CheckForUpdatesAsync() is not { } found || found.TargetFullRelease.Version == _waiting?.Version) continue;
                    stop.ThrowIfCancellationRequested();
                    try { await _manager.DownloadUpdatesAsync(found, null, stop); }
                    finally { _waiting = _manager.UpdatePendingRestart; } // what waited before is gone, even if this has failed
                }
                catch (Exception e) when (!stop.IsCancellationRequested)
                {
                    Debug.WriteLine(e); // no internet, or GitHub has a problem: ask again later
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) when (stop.IsCancellationRequested) { }
    }

    /// <summary>Lets nothing out as soon as this is switched off, not even the rest of a search that is under way.</summary>
    private sealed class Internet(Func<CancellationToken> closed) : HttpClientFileDownloader
    {
        protected override HttpClient CreateHttpClient(IDictionary<string, string>? headers, double timeout)
        {
            var client = base.CreateHttpClient(headers, timeout);
            closed().Register(client.Dispose); // ends what it is doing, and it cannot be used again
            return client;
        }
    }
}
