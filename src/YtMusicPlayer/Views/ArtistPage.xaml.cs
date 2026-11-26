using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>The author page (the channel that uploaded a track). Opened by navigation, not a tab.</summary>
public partial class ArtistPage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "artist";

    /// <summary>Navigation parameter: the track whose author to show.</summary>
    public const string TrackParameter = "Track";

    public ArtistPage(ArtistViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
