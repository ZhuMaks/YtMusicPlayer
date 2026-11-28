using System.Windows.Input;

namespace YtMusicPlayer.Controls;

/// <summary>A shortcut tile with an icon, a title and a subtitle that runs a command when tapped.</summary>
public partial class ActionTile : ContentView
{
    public static readonly BindableProperty TitleProperty =
        BindableProperty.Create(nameof(Title), typeof(string), typeof(ActionTile), string.Empty);

    public static readonly BindableProperty SubtitleProperty =
        BindableProperty.Create(nameof(Subtitle), typeof(string), typeof(ActionTile), string.Empty,
            propertyChanged: (b, _, n) => ((ActionTile)b).SubtitleLabel.IsVisible = !string.IsNullOrEmpty((string?)n));

    public static readonly BindableProperty IconProperty =
        BindableProperty.Create(nameof(Icon), typeof(ImageSource), typeof(ActionTile));

    public static readonly BindableProperty IconBackgroundProperty =
        BindableProperty.Create(nameof(IconBackground), typeof(Color), typeof(ActionTile), Colors.Transparent);

    public static readonly BindableProperty CommandProperty =
        BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(ActionTile));

    public ActionTile()
    {
        InitializeComponent();
        SubtitleLabel.IsVisible = false;
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public ImageSource? Icon
    {
        get => (ImageSource?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public Color IconBackground
    {
        get => (Color)GetValue(IconBackgroundProperty);
        set => SetValue(IconBackgroundProperty, value);
    }

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }
}
