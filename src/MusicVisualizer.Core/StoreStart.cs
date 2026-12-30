namespace MusicVisualizer.Core;

/// <summary>Whether Windows starts a program from the Microsoft Store when the user signs in. Same numbers as in Windows.</summary>
public enum StoreStart
{
    Off = 0,
    /// <summary>The user has switched it off in Windows, and only there it can be switched on again.</summary>
    OffByUser = 1,
    On = 2,
    OffByPolicy = 3,
    OnByPolicy = 4,
}

/// <summary>What has to be done when the user clicks the switch.</summary>
public enum StartStep { None, SwitchOn, SwitchOff, OpenSettings }

public static class StoreStarts
{
    public static bool Starts(this StoreStart state) => state is StoreStart.On or StoreStart.OnByPolicy;

    public static StartStep StepTo(this StoreStart state, bool on) =>
        state.Starts() == on ? StartStep.None
        : state is StoreStart.Off ? StartStep.SwitchOn
        : state is StoreStart.On ? StartStep.SwitchOff
        : StartStep.OpenSettings;
}
