using Godot;

namespace Emperor.Game;

/// <summary>Full screen or window, remembered from game to game, and text and buttons that stay readable on large screens.</summary>
public partial class ScreenMode : Node
{
    private const string Settings = "user://settings.cfg";
    private const float PlainHeight = 900; // up to this many pixels nothing is enlarged

    /// <summary>Null to use what was chosen last time; an installed game starts in full screen, one run from the project in a window.</summary>
    public bool? Wanted { get; init; }
    /// <summary>Off in the self-test, which must not change the player's settings.</summary>
    public bool Remember { get; init; } = true;
    public bool Full { get; private set; }
    /// <summary>Whether the list of keys is shown.</summary>
    public bool ShowsHelp { get; private set; }
    /// <summary>Whether what is said in the campaign is written too.</summary>
    public bool Subtitles { get; private set; }

    public override void _Ready()
    {
        GetWindow().SizeChanged += Scale;
        GetWindow().MinSize = new Vector2I(960, 600);
        ShowsHelp = !Remember; // hidden until asked for, but the self-test checks that there is room for it
        var saved = new ConfigFile();
        bool full = OS.HasFeature("template");
        if (saved.Load(Settings) == Error.Ok)
        {
            full = saved.GetValue("screen", "full", full).AsBool();
            if (Remember)
            {
                ShowsHelp = saved.GetValue("screen", "help", ShowsHelp).AsBool();
                Subtitles = saved.GetValue("screen", "subtitles", Subtitles).AsBool();
            }
        }
        Set(Wanted ?? full);
        Scale();
    }

    public void Toggle()
    {
        Set(!Full);
        Keep("full", Full);
    }

    public void ToggleHelp()
    {
        ShowsHelp = !ShowsHelp;
        Keep("help", ShowsHelp);
    }

    public void ToggleSubtitles()
    {
        Subtitles = !Subtitles;
        Keep("subtitles", Subtitles);
    }

    private void Keep(string key, bool value)
    {
        if (!Remember) return;
        var saved = new ConfigFile();
        saved.Load(Settings); // keep whatever else is in there
        saved.SetValue("screen", key, value);
        saved.Save(Settings);
    }

    private void Set(bool full)
    {
        Full = full;
        if (full != (GetWindow().Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen))
            GetWindow().Mode = full ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
        // The map scrolls at the edge of the screen, where the mouse must not slip away to another monitor.
        Input.MouseMode = full ? Input.MouseModeEnum.Confined : Input.MouseModeEnum.Visible;
    }

    private void Scale() => GetWindow().ContentScaleFactor = Math.Max(1, GetWindow().Size.Y / PlainHeight);
}
