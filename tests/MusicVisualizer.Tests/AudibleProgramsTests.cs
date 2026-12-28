using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public class AudibleProgramsTests
{
    private static readonly ProcessEntry[] Running =
        [new(20, 1, "Spotify.exe"), new(21, 20, "Spotify.exe"), new(30, 1, "brave.exe"), new(31, 30, "brave.exe"), new(50, 1, "MusicVisualizer.exe")];

    [Fact]
    public void Chosen_program_comes_first_even_when_silent()
    {
        var list = AudiblePrograms.List(Running, [(31, 0.4f)], "Spotify.exe", [], 50);
        Assert.Equal([new("Spotify.exe", 20, 0), new("brave.exe", 30, 0.4f)], list);
    }

    [Fact]
    public void Chosen_program_that_is_not_running_stays_in_the_list() =>
        Assert.Equal([new("winamp.exe", null, 0)], AudiblePrograms.List(Running, [], "winamp.exe", [], 50));

    [Fact]
    public void Several_streams_of_a_program_are_one_entry_with_the_loudest_level() =>
        Assert.Equal([new("spotify.EXE", 20, 0.7f)], AudiblePrograms.List(Running, [(20, 0.2f), (21, 0.7f)], "spotify.EXE", [], 50));

    [Fact]
    public void Entry_stays_while_the_list_is_open()
    {
        var seen = new List<string>();
        AudiblePrograms.List(Running, [(31, 0.4f)], "Spotify.exe", seen, 50);
        Assert.Equal(["Spotify.exe", "brave.exe"], AudiblePrograms.List(Running, [], "Spotify.exe", seen, 50).Select(p => p.File));
    }

    [Fact]
    public void Switching_keeps_the_order_and_the_previous_choice()
    {
        var seen = new List<string>();
        AudiblePrograms.List(Running, [(31, 0.4f)], "Spotify.exe", seen, 50);
        Assert.Equal(["Spotify.exe", "brave.exe"], AudiblePrograms.List(Running, [(31, 0.4f)], "brave.exe", seen, 50).Select(p => p.File));
    }

    [Fact]
    public void Visualizer_itself_and_ended_programs_are_left_out() =>
        Assert.Single(AudiblePrograms.List(Running, [(50, 1f), (777, 1f)], "Spotify.exe", [], 50));
}
