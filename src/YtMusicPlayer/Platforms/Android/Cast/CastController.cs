using System.Windows.Input;
using Android.Gms.Cast.Framework;
using AndroidX.MediaRouter.App;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.Cast;

/// <summary>
/// Google Cast on Android: finds cast devices on the Wi-Fi, connects, and tells
/// <see cref="CastAudioPlayer"/> when a session starts or ends.
/// </summary>
/// <remarks>
/// Without Google Play services (some phones, a few TVs) the cast context cannot start:
/// then <see cref="IsAvailable"/> stays false, the button is hidden and nothing else changes.
/// </remarks>
public sealed partial class CastController : ObservableObject, ICastController
{
    private CastContext? _context;
    private CastStateListener? _listener;

    public CastController() => MainThread.BeginInvokeOnMainThread(Start);

    /// <summary>Raised on the main thread when a cast session starts (non-null) or ends (null).</summary>
    public event EventHandler<CastSession?>? SessionChanged;

    /// <summary>The connected session, if any.</summary>
    public CastSession? Session { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Icon))]
    public partial bool IsCasting { get; private set; }

    [ObservableProperty]
    public partial bool IsAvailable { get; private set; }

    public string Icon => IsCasting ? "icon_cast_connected.png" : "icon_cast.png";

    public ICommand ShowDevicesCommand => ShowDevicesInternalCommand;

    private void Start()
    {
        try
        {
            _context = CastContext.GetSharedInstance(Platform.AppContext);
        }
        catch (Exception ex)
        {
            // No Google Play services (or an old version): casting is simply not offered.
            System.Diagnostics.Debug.WriteLine($"[Cast] Not available: {ex.Message}");
            return;
        }

        IsAvailable = true;
        _listener = new CastStateListener(OnCastStateChanged);
        _context.AddCastStateListener(_listener);
        OnCastStateChanged((int)_context.CastState);
    }

    private void OnCastStateChanged(int state)
    {
        var session = state == (int)CastStates.Connected ? _context?.SessionManager?.CurrentCastSession : null;
        if (ReferenceEquals(session, Session))
        {
            return;
        }

        Session = session;
        IsCasting = session is not null;
        SessionChanged?.Invoke(this, session);
    }

    [RelayCommand]
    private void ShowDevicesInternal()
    {
        if (_context is null || Platform.CurrentActivity is not { } activity)
        {
            return;
        }

        try
        {
            // Connected: the device's controls (volume, stop casting). Otherwise: the device list.
            if (IsCasting)
            {
                new MediaRouteControllerDialog(activity).Show();
            }
            else
            {
                var dialog = new MediaRouteChooserDialog(activity);
                if (_context.MergedSelector is { } selector)
                {
                    dialog.RouteSelector = selector;
                }

                dialog.Show();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Cast] The device dialog failed: {ex}");
        }
    }

    private sealed class CastStateListener(Action<int> onChanged) : Java.Lang.Object, ICastStateListener
    {
        public void OnCastStateChanged(int newState) => onChanged(newState);
    }
}
