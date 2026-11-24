namespace YtMusicPlayer.Data.Entities;

/// <summary>Where a history entry comes from.</summary>
public enum PlaySource
{
    /// <summary>Played in this app.</summary>
    App = 0,

    /// <summary>Imported from an external history (Google Takeout).</summary>
    Imported = 1,
}
