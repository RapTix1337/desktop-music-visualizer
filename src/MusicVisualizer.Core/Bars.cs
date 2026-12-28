namespace MusicVisualizer.Core;

/// <summary>Divides the audible range into bars that are equally wide to the ear.</summary>
public static class Bars
{
    public const int Count = 72;
    private const double Lowest = 40, Highest = 16000;

    /// <summary>Lower edge of a bar in Hz; <paramref name="index"/> may be fractional.</summary>
    public static double Edge(double index) => Lowest * Math.Pow(Highest / Lowest, index / Count);

    public static int IndexOf(double hz) =>
        Math.Clamp((int)(Count * Math.Log(hz / Lowest) / Math.Log(Highest / Lowest)), 0, Count - 1);
}
