namespace MatFamilyDesktop.Core.Models;

/// <summary>Where a family is kept: a MatFamily of its own, or MatCloud, whose app MatFamily is.</summary>
public enum FamilyHost
{
    Own,
    Cloud
}

/// <summary>What the person has set on this computer.</summary>
public sealed record AppSettings
{
    /// <summary>The address of MatFamily; empty as long as this computer is not connected to one.</summary>
    public string Server { get; init; } = "";
    /// <summary>What answers at <see cref="Server"/>.</summary>
    public FamilyHost Host { get; init; }
    /// <summary>The address the person signs in with.</summary>
    public string Account { get; init; } = "";
    public string AccountName { get; init; } = "";
    /// <summary>The circle shown last; 0 = the one the person sees first in the browser.</summary>
    public long Circle { get; init; }
    /// <summary>"de", "en" or empty for the language of the system.</summary>
    public string Language { get; init; } = "";
    /// <summary>"light", "dark" or empty for the one of the system.</summary>
    public string Theme { get; init; } = "";
    public bool TellsReminders { get; init; } = true;
    public bool TellsPosts { get; init; } = true;
    public bool UpdatesItself { get; init; } = true;
    public bool IsMenuFolded { get; init; }
    public WindowPlace? Window { get; init; }
}

/// <summary>Where the window was, in the words of MatDesktop.</summary>
public sealed record WindowPlace(int? X, int? Y, double Width, double Height, string Mode = "Normal");
