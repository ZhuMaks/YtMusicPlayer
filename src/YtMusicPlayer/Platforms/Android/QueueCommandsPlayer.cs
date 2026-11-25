using AndroidX.Media3.Common;

namespace YtMusicPlayer;

/// <summary>
/// Wraps the toolkit's ExoPlayer for the media session (Decorator pattern): the system media
/// controls get "previous" and "next" buttons that go to our queue.
/// </summary>
/// <remarks>
/// ExoPlayer only ever holds the one track that is playing (the queue lives in Core's PlayerService),
/// so on its own it reports "next" as unavailable and the notification shows no such button, and
/// "previous" only rewinds. This wrapper says both are available and hands the presses to the app.
/// Everything else goes straight to the wrapped player (that is what ForwardingPlayer does).
/// </remarks>
internal sealed class QueueCommandsPlayer : ForwardingPlayer
{
    // Player.COMMAND_SEEK_TO_PREVIOUS and Player.COMMAND_SEEK_TO_NEXT in Media3.
    private const int CommandSeekToPrevious = 7;
    private const int CommandSeekToNext = 9;

    private readonly Action _next;
    private readonly Action _previous;

    public QueueCommandsPlayer(IPlayer player, Action next, Action previous)
        : base(player)
    {
        _next = next;
        _previous = previous;
    }

    public override PlayerCommands? AvailableCommands =>
        base.AvailableCommands?.BuildUpon()?.Add(CommandSeekToPrevious)?.Add(CommandSeekToNext)?.Build();

    public override bool IsCommandAvailable(int command) =>
        command is CommandSeekToPrevious or CommandSeekToNext || base.IsCommandAvailable(command);

    // The session calls one of these for the notification's buttons (and headset / Bluetooth keys).
    public override void SeekToNext() => _next();

    public override void SeekToNextMediaItem() => _next();

    public override void SeekToPrevious() => _previous();

    public override void SeekToPreviousMediaItem() => _previous();
}
