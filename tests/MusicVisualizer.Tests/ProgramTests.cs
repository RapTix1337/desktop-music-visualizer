using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public class ProgramTests
{
    private static readonly ProcessEntry[] Running =
    [
        new(4, 0, "System"), new(10, 4, "explorer.exe"),
        new(20, 10, "Spotify.exe"), new(21, 20, "Spotify.exe"), new(22, 21, "Spotify.exe"),
        new(30, 10, "brave.exe"), new(31, 30, "brave.exe"),
        new(40, 999, "game.exe"), new(41, 999, "game.exe"),
    ];

    [Fact]
    public void Main_process_is_found_whatever_the_case() => Assert.Equal([20], ProcessTree.Roots(Running, "spotify.EXE"));

    [Fact]
    public void Independent_instances_are_separate_roots() => Assert.Equal([40, 41], ProcessTree.Roots(Running, "game.exe"));

    [Fact]
    public void Missing_program_has_no_root() => Assert.Empty(ProcessTree.Roots(Running, "winamp.exe"));

    [Fact]
    public void Root_of_a_helper_process_is_the_main_process()
    {
        Assert.Equal(20, ProcessTree.RootOf(Running, 22));
        Assert.Equal(30, ProcessTree.RootOf(Running, 31));
        Assert.Equal(999, ProcessTree.RootOf(Running, 999));
    }

    [Fact]
    public void Parent_loop_does_not_hang()
    {
        ProcessEntry[] loop = [new(1, 2, "a.exe"), new(2, 1, "a.exe")];
        Assert.InRange(ProcessTree.RootOf(loop, 1), 1, 2);
        Assert.NotEmpty(ProcessTree.Roots(loop, "a.exe"));
    }

    [Fact]
    public void Instance_with_sound_wins() =>
        Assert.Equal(B, TargetChoice.Pick([A, B], current: null, withSound: new HashSet<int> { B.Id }));

    [Fact]
    public void Current_instance_is_kept_while_nothing_else_plays()
    {
        Assert.Equal(B, TargetChoice.Pick([A, B], current: B, withSound: new HashSet<int>()));
        Assert.Equal(B, TargetChoice.Pick([A, B], current: B, withSound: new HashSet<int> { A.Id, B.Id }));
    }

    [Fact]
    public void Restarted_program_counts_as_a_new_instance_even_with_the_same_number()
    {
        var restarted = A with { StartTime = A.StartTime + 1 };
        Assert.Equal(restarted, TargetChoice.Pick([restarted], current: A, withSound: new HashSet<int>()));
        Assert.NotEqual(A, restarted);
    }

    [Fact]
    public void Nothing_running_gives_nothing() => Assert.Null(TargetChoice.Pick([], current: A, withSound: new HashSet<int>()));

    private static readonly Instance A = new(40, 100), B = new(41, 200);

    [Theory]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify.exe", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", true)]
    [InlineData("Spotify.exe", "Spotify.exe", null, true)]
    [InlineData("Brave", "brave.exe", null, true)]
    [InlineData("MSEdge", "msedge.exe", null, true)]
    [InlineData("Brave", "Spotify.exe", null, false)]
    [InlineData("Brave", "Spotify.exe", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", false)]
    [InlineData("308046B0AF4A39CB", "firefox.exe", null, false)]
    [InlineData("", "Spotify.exe", null, false)]
    public void Media_session_belongs_to_the_program(string session, string file, string? appId, bool expected) =>
        Assert.Equal(expected, MediaSessionMatch.Belongs(session, file, appId));
}
