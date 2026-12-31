using System.Text.Json;
using Emperor.Assets;
using Emperor.Sim;
using Godot;

namespace Emperor.Game;

/// <summary>Begins or goes on with a campaign: the map of Arrakis, the missions to choose from, and what is said before and after them. The game stands still while it is open.</summary>
public partial class CampaignScreen : CenterContainer
{
    public Main? Game { get; set; }
    public OptionButton Mine { get; } = new();
    public OptionButton Level { get; } = new();
    public Button Begin { get; } = new() { Text = "Begin a new campaign", CustomMinimumSize = new Vector2(0, 40) };
    public Button Attack { get; } = new() { Text = "To battle", CustomMinimumSize = new Vector2(0, 44) };
    public Button Leave { get; } = new() { Text = "Back (Esc)", CustomMinimumSize = new Vector2(0, 40) };
    private readonly Button another = new() { Text = "Another campaign…", CustomMinimumSize = new Vector2(0, 40) };
    public TerritoryMap Arrakis { get; } = new() { CustomMinimumSize = new Vector2(610, 520) };
    /// <summary>One button for each mission that can be played now.</summary>
    public VBoxContainer List { get; } = new();
    private readonly Label title = new() { HorizontalAlignment = HorizontalAlignment.Center };
    public Label Story { get; } = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly HBoxContainer choice = new(), body = new();
    private readonly Label state = new();

    public IReadOnlyList<MissionOffer> Offers { get; private set; } = [];
    public MissionOffer? Chosen { get; private set; }
    public Campaign? Campaign { get; private set; }
    private MissionTexts? texts;
    private string afterwards = "", told = ""; // the part of it that somebody says
    private IReadOnlyList<string> debriefing = []; // what is still to be heard about the last mission
    public MissionTexts Texts => texts ??= MissionTexts.Load(Path.Combine(Main.GameData, "STRINGS0001"), Path.Combine(Main.GameData, "SOUND", "sounds.txt"));

    /// <summary>The self-test has another folder.</summary>
    private static string File => Path.Combine(SavedGame.Folder, "..", "campaign.json");

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (House h in House.All) Mine.AddItem(h.Name);
        foreach (Difficulty d in Enum.GetValues<Difficulty>()) Level.AddItem(d.ToString());
        Level.Select((int)Difficulty.Normal);
        title.AddThemeFontSizeOverride("font_size", 26);
        foreach (HBoxContainer row in new[] { choice, body }) row.AddThemeConstantOverride("separation", 16);
        foreach (Control c in new Control[] { new Label { Text = "House" }, Mine, new Label { Text = "Difficulty" }, Level, Begin }) choice.AddChild(c);
        Begin.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var story = new ScrollContainer { CustomMinimumSize = new Vector2(430, 250), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        story.AddChild(Story);
        var list = new ScrollContainer { CustomMinimumSize = new Vector2(430, 200), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        List.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        list.AddChild(List);
        var side = new VBoxContainer();
        side.AddThemeConstantOverride("separation", 10);
        foreach (Control c in new Control[] { state, story, list, Attack }) side.AddChild(c);
        body.AddChild(Arrakis);
        body.AddChild(side);
        var last = new HBoxContainer();
        last.AddThemeConstantOverride("separation", 10);
        foreach (Button b in new[] { another, Leave })
        {
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            last.AddChild(b);
        }
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        foreach (Control c in new Control[] { title, choice, body, last }) column.AddChild(c);
        var margin = new MarginContainer();
        foreach (string edge in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + edge, 18);
        margin.AddChild(column);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.13f, 0.10f, 0.09f, 0.97f) });
        panel.AddChild(margin);
        AddChild(panel);
        Begin.Pressed += () => Start(House.All[Mine.Selected], (Difficulty)Level.Selected, System.Random.Shared.Next());
        another.Pressed += () => { choice.Visible = !choice.Visible; };
        Leave.Pressed += Hide;
        VisibilityChanged += () => { if (!Visible) Game?.Sounds?.Hush(); };
        Attack.Pressed += () =>
        {
            if (Chosen is not { } offer) return;
            Hide();
            Game!.Play(offer);
        };
        Arrakis.Picked += territory => { if (Offers.FirstOrDefault(o => o.Territory == territory) is { } offer) Choose(offer); };
        Visible = false;
    }

    public void Start(House house, Difficulty difficulty, int seed)
    {
        Campaign fresh = Assets.Campaign.Load(Main.GameData, null!);
        Campaign = Assets.Campaign.Begin(fresh.Rules, fresh.Missions, house, difficulty, seed);
        afterwards = told = "";
        debriefing = [];
        Keep();
        Refresh();
        Tell([]);
    }

    /// <summary>Goes on from there, as after loading a game.</summary>
    /// <returns>The same mission as the one that is being played.</returns>
    public MissionOffer? Resume(CampaignState state, MissionStart playing)
    {
        Campaign = Assets.Campaign.Load(Main.GameData, state);
        return Campaign.Offers().FirstOrDefault(o => o.Start.Map == playing.Map && o.Start.Entry == playing.Entry);
    }

    public void Open()
    {
        if (Campaign == null) Recall();
        Refresh();
        Show();
        Tell(debriefing);
        debriefing = [];
    }

    /// <summary>After a mission.</summary>
    public void Finish(MissionOffer offer, bool won, bool goal)
    {
        if (Campaign == null) return;
        CampaignState before = Campaign.State;
        Campaign.Finish(offer, won, goal);
        CampaignState now = Campaign.State;
        debriefing = Texts.SpokenDebriefing((won ? offer.Entry?.Win : offer.Entry?.Lose) ?? -1);
        told = IsHeard(debriefing) ? MissionTexts.Of(Texts.Debriefings, (won ? offer.Entry?.Win : offer.Entry?.Lose) ?? -1) ?? "" : "";
        afterwards = (won ? "Victory. " : "Defeat. ") + (MissionTexts.Of(Texts.Debriefings, (won ? offer.Entry?.Win : offer.Entry?.Lose) ?? -1) ?? (won ? "The enemy is beaten." : before.Phase is >= 1 and <= 3 ? $"{offer.Enemy.Name} holds the territory." : "Try again."));
        if (now.Won) afterwards += "\n\nArrakis is yours. The campaign is won.";
        else if (now.Lost) afterwards += "\n\nThe campaign is lost.";
        else if (now.Tech > before.Tech) afterwards += "\n\nNew units and buildings are available.";
        if (now is { Won: false, Lost: false } && now.Phase == before.Phase && Campaign.Rules.Phases.TryGetValue(now.Phase, out var phase) && phase.Warning > 0 && now.Idle >= phase.Warning)
            afterwards += $"\n\nNothing has been gained in {now.Idle} battles. After {phase.Lose} the campaign is lost.";
        Keep();
    }

    private void Keep()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(File))!);
            string half = File + ".part";
            System.IO.File.WriteAllText(half, JsonSerializer.Serialize(Campaign!.State, Recording.Json));
            System.IO.File.Move(half, File, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning(e.Message);
            afterwards += $"\n\nThe campaign could not be saved: {e.Message}";
        }
    }

    private void Recall()
    {
        if (!System.IO.File.Exists(File)) return;
        try
        {
            if (JsonSerializer.Deserialize<CampaignState>(System.IO.File.ReadAllText(File), Recording.Json) is not { Owners.Count: CampaignRules.Territories } state || House.Find(state.House) == null) return;
            Campaign = Assets.Campaign.Load(Main.GameData, state);
            Campaign.Offers();
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            GD.PushWarning($"The campaign cannot be read: {e.Message}");
            Campaign = null;
        }
    }

    private static string NameOf(House house) => $"House {house.Name}";
    private static string NameOf(int phase) => phase switch
    {
        CampaignRules.Start => "Arrival on Arrakis", 1 => "First phase", 2 => "Second phase", 3 => "Third phase", CampaignRules.Heighliner => "Aboard the Heighliner", CampaignRules.HomeDefence => "The homeworld is in danger",
        CampaignRules.HomeAttack => "Attack on the enemy's homeworld", CampaignRules.CivilAttack => "Civil war: attack", CampaignRules.CivilDefence => "Civil war: defence", _ => "The last battle",
    };

    private void Refresh()
    {
        choice.Visible = Campaign == null || Campaign.State.Won || Campaign.State.Lost;
        another.Visible = !choice.Visible;
        body.Visible = Campaign != null;
        if (Campaign == null)
        {
            title.Text = "Campaign for Arrakis";
            return;
        }
        CampaignState s = Campaign.State;
        title.Text = $"{NameOf(s.Player)}: " + (s.Won ? "The campaign is won" : s.Lost ? "The campaign is lost" : NameOf(s.Phase));
        state.Text = $"Territories: {string.Join(", ", House.All.Select(h => $"{h.Name} {s.Owners.Count(o => o == h.Code)}"))}\nTech level {s.Tech}, {s.Difficulty}" + (s.Friends.Count > 0 ? $", allies: {string.Join(", ", s.Friends)}" : "");
        Offers = Campaign.Offers();
        foreach (Node old in List.GetChildren())
        {
            List.RemoveChild(old);
            old.QueueFree();
        }
        foreach (MissionOffer offer in Offers)
        {
            var button = new Button { Text = What(offer), Alignment = HorizontalAlignment.Left, ToggleMode = true, ClipText = true };
            button.Pressed += () => Choose(offer);
            List.AddChild(button);
        }
        Arrakis.Show(s, Offers);
        Chosen = null;
        Attack.Disabled = Offers.Count == 0;
        if (Offers.Count > 0) Display(Offers[0]);
        else Story.Text = Afterwards;
    }

    private string What(MissionOffer offer) => offer.Territory < 0 ? NameOf(offer.Entry!.Phase) : $"{(offer.Start.Defends ? "Defend" : "Attack")} {Main.MapName(offer.Start.Map)} ({offer.Enemy.Name})";

    public void Choose(MissionOffer offer)
    {
        Display(offer);
        Tell([]);
    }

    /// <summary>These recordings, then the briefing for the chosen mission, instead of whatever was being said.</summary>
    private void Tell(IReadOnlyList<string> first)
    {
        if (Game?.OpenSounds() is not { } sounds) return;
        sounds.Hush();
        sounds.Speak([.. first, .. Briefing]);
    }

    /// <summary>The recordings for the text that <see cref="Display"/> shows.</summary>
    public IReadOnlyList<string> Briefing => MissionTexts.Of(Texts.Briefings, Chosen?.Entry?.Briefing ?? -1) != null
        ? Texts.SpokenBriefing(Chosen!.Entry!.Briefing) : Texts.SpokenHint(Chosen?.Entry?.Hint ?? -1);

    private bool IsHeard(IReadOnlyList<string> recordings) => Game?.OpenSounds()?.CanSay(recordings) == true;
    /// <summary>Without subtitles, what is heard is not written.</summary>
    private bool IsWritten(IReadOnlyList<string> recordings) => Game is not { Screen.Subtitles: false } || !IsHeard(recordings);
    private string Afterwards => told != "" && Game is { Screen.Subtitles: false } ? afterwards.Replace(" " + told, "") : afterwards;

    /// <summary>After subtitles were switched on or off.</summary>
    public void Rewrite()
    {
        if (Visible && Chosen != null) Display(Chosen);
    }

    private void Display(MissionOffer offer)
    {
        Chosen = offer;
        for (int i = 0; i < Offers.Count; i++) ((Button)List.GetChild(i)).SetPressedNoSignal(Offers[i] == offer);
        Arrakis.Chosen = offer.Territory;
        Arrakis.QueueRedraw();
        var parts = new List<string>();
        if (Afterwards != "") parts.Add(Afterwards);
        parts.Add(What(offer));
        if (MissionTexts.Of(Texts.Briefings, offer.Entry?.Briefing ?? -1) is { } briefing)
        {
            if (IsWritten(Briefing)) parts.Add(briefing);
        }
        else if (MissionTexts.Of(Texts.Hints, offer.Entry?.Hint ?? -1) is { } hint)
        {
            if (IsWritten(Briefing)) parts.Add(hint);
        }
        else parts.Add(offer.Start.Defends ? $"{NameOf(offer.Enemy)} attacks our territory. Destroy all of its forces." : $"Take this territory from {NameOf(offer.Enemy)}: destroy its base and all of its forces.");
        if (offer.Start.Minor.Count > 0) parts.Add($"On our side: {string.Join(", ", offer.Start.Minor)}.");
        Story.Text = string.Join("\n\n", parts);
    }
}

/// <summary>All territories in the colours of their owners. Only there with the original's campaign screen.</summary>
public partial class TerritoryMap : Control
{
    private IReadOnlyList<TerritoryShape>? shapes;
    private bool loaded;
    private CampaignState? state;
    private readonly HashSet<int> open = new();
    private float scale = 1;
    private Vector2 shift;
    public int Chosen { get; set; } = -1;
    public event Action<int>? Picked;

    public void Show(CampaignState state, IReadOnlyList<MissionOffer> offers)
    {
        if (!loaded)
        {
            loaded = true;
            try
            {
                shapes = CampaignMap.Load(Main.GameData);
            }
            catch (InvalidDataException e)
            {
                GD.PushWarning(e.Message);
            }
        }
        this.state = state;
        open.Clear();
        open.UnionWith(offers.Where(o => o.Territory >= 0).Select(o => o.Territory));
        Visible = shapes != null;
        QueueRedraw();
    }

    /// <summary>Where a territory is on the control.</summary>
    public Vector2 PlaceOf(int territory) => ToScreen(shapes![territory].Middle);
    private Vector2 ToScreen(System.Numerics.Vector2 p) => new Vector2(p.X, p.Y) * scale + shift;

    private void Fit()
    {
        var all = shapes!.SelectMany(s => s.Border).ToList();
        var from = new Vector2(all.Min(p => p.X), all.Min(p => p.Y));
        var to = new Vector2(all.Max(p => p.X), all.Max(p => p.Y));
        Vector2 room = Size - new Vector2(20, 20);
        scale = Math.Min(room.X / (to.X - from.X), room.Y / (to.Y - from.Y));
        shift = Size / 2 - (from + to) / 2 * scale;
    }

    public override void _Draw()
    {
        if (shapes == null || state == null) return;
        Fit();
        Font font = GetThemeDefaultFont();
        for (int t = 0; t < shapes.Count; t++)
        {
            Color colour = EntityView.ColourOf(House.Find(state.Owners[t])!);
            colour = t == Chosen ? colour.Lightened(0.35f) : open.Contains(t) ? colour : colour.Darkened(0.45f);
            IReadOnlyList<System.Numerics.Vector2> corners = shapes[t].Triangles;
            for (int i = 0; i + 2 < corners.Count; i += 3) DrawPrimitive([ToScreen(corners[i]), ToScreen(corners[i + 1]), ToScreen(corners[i + 2])], [colour, colour, colour], []);
        }
        foreach (int t in Enumerable.Range(0, shapes.Count).OrderBy(t => t == Chosen ? 1 : 0))
        {
            for (int i = 0; i + 1 < shapes[t].Border.Count; i += 2)
                DrawLine(ToScreen(shapes[t].Border[i]), ToScreen(shapes[t].Border[i + 1]), t == Chosen ? Colors.White : Colors.Black, t == Chosen ? 3 : 1.5f, true);
            string text = House.All.FirstOrDefault(h => CampaignRules.CapitalOf(h) == t) is { } home ? $"{home.Code}" : $"{t + 1}";
            Vector2 size = font.GetStringSize(text, fontSize: 14);
            DrawStringOutline(font, ToScreen(shapes[t].Middle) + new Vector2(-size.X / 2, 5), text, fontSize: 14, size: 4, modulate: Colors.Black);
            DrawString(font, ToScreen(shapes[t].Middle) + new Vector2(-size.X / 2, 5), text, fontSize: 14, modulate: open.Contains(t) ? Colors.White : Colors.Gray);
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        if (shapes == null || e is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click) return;
        Vector2 at = (click.Position - shift) / scale;
        for (int t = 0; t < shapes.Count; t++)
            if (shapes[t].Contains(new(at.X, at.Y))) Picked?.Invoke(t);
        AcceptEvent();
    }
}
