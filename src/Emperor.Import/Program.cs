using Emperor.Assets;
using Emperor.Sim;

if (args is ["maps", var maps, ..])
{
    // Checks every map; with a second folder, also writes a picture of each map's tiles and spice.
    int bad = 0, count = 0;
    var unknown = new SortedDictionary<int, int>();
    var names = new SortedDictionary<string, int>();
    var tiles = new long[256];
    foreach (string file in Directory.GetFiles(maps, "test.xbf", SearchOption.AllDirectories).Order())
    {
        string name = Path.GetFileName(Path.GetDirectoryName(file))!;
        count++;
        try
        {
            MapFile map = MapFile.Parse(File.ReadAllBytes(file));
            foreach (byte t in map.Tiles) tiles[t]++;
            foreach (int id in map.Unknown.Keys) unknown[id] = unknown.GetValueOrDefault(id) + 1;
            foreach (MapBuilding b in map.Buildings) names[b.Name] = names.GetValueOrDefault(b.Name) + 1;
            Console.WriteLine($"{name}: {map.Width}x{map.Height}, spice {map.Spice.Count(s => s > 0)} tiles (max {map.Spice.DefaultIfEmpty().Max()}), {map.SpiceMounds.Count} mounds, {map.Buildings.Count} buildings");
            if (args.Length > 2) WritePicture(map, Path.Combine(args[2], name.Replace(' ', '_') + ".ppm"));
        }
        catch (InvalidDataException e)
        {
            bad++;
            Console.WriteLine($"{name}: FAILED {e.Message}");
        }
    }
    Console.WriteLine($"{count} maps, {bad} failed. Tiles by type: {string.Join(", ", tiles.Select((n, i) => (n, i)).Where(t => t.n > 0).Select(t => $"{t.i}:{t.n}"))}");
    Console.WriteLine($"Unknown records: {string.Join(", ", unknown.Select(u => $"{u.Key:X2} in {u.Value}"))}");
    Console.WriteLine($"Building names: {string.Join(", ", names.OrderByDescending(n => n.Value).Take(30).Select(n => $"{n.Key} {n.Value}"))}");
    return bad == 0 ? 0 : 1;
}

if (args is ["discs", var place, .. var images] && images.Length > 0)
{
    // Does everything at once: finds the discs among the images, drives and folders, and brings in what the engine reads.
    IReadOnlyList<GameDisc> discs = GameDisc.FindAll(images);
    foreach (GameDisc disc in discs) Console.WriteLine($"Disc {disc.Number}: {disc.Path}{(DiscImport.Has(place, disc.Number) ? " (already there)" : "")}");
    int shown = 0;
    try
    {
        DiscImport.Run(discs, place, part =>
        {
            if ((int)(part * 10) <= shown) return;
            shown = (int)(part * 10);
            Console.WriteLine($"{shown * 10}%");
        });
    }
    catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
    Console.WriteLine($"Done: {string.Join(", ", Enumerable.Range(1, 4).Select(n => $"disc {n} {(DiscImport.Has(place, n) ? "is there" : "is missing")}"))}");
    return 0;
}

if (args is ["sounds", var gameFiles])
{
    // Decodes every sound, and checks that what the scripts and the models ask for is there.
    int bad = 0;
    string soundFolder = Path.Combine(gameFiles, "SOUND");
    var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (string file in Directory.GetFiles(soundFolder, "*.BAG").Order())
    {
        using var bag = new SoundArchive(File.OpenRead(file));
        double seconds = 0, blocks = 0, jumps = 0;
        int mp3 = 0;
        foreach (SoundEntry entry in bag.Entries.Values)
        {
            known.Add(entry.Name);
            if (entry.IsMp3)
            {
                byte[] raw = bag.Raw(entry);
                if (raw is not [0xFF, >= 0xE0, ..]) { bad++; Console.WriteLine($"{entry.Name} does not start like an MP3"); }
                mp3++;
                continue;
            }
            short[] s = bag.Decode(entry).Samples;
            seconds += s.Length / (double)entry.Rate / entry.Channels;
            // Each block starts with a sample stored in full, which has to fit the end of the one before.
            int perBlock = (entry.BlockSize - 4) * 2 + 1;
            for (int i = perBlock; entry.IsAdpcm && i < s.Length; i += perBlock)
            {
                blocks++;
                if (Math.Abs(s[i] - s[i - 1]) > 6000) jumps++;
            }
        }
        Console.WriteLine($"{Path.GetFileName(file)}: {bag.Entries.Count} sounds, {mp3} of them MP3, {seconds:F0} s decoded, {jumps} of {blocks} blocks start with a jump");
    }
    var effects = SoundScript.Load(Path.Combine(soundFolder, "Sfx"), "Sfx.txt");
    var missing = effects.Values.SelectMany(e => e.Sounds).Where(s => !known.Contains(s)).Distinct().ToList();
    Console.WriteLine($"{effects.Count} events, {effects.Values.Count(e => e.Sounds.Count > 0)} with sounds; {missing.Count} sounds missing: {string.Join(' ', missing.Take(20))}");
    var talk = SoundScript.Load(Path.Combine(soundFolder, "Dialog"), "UIDialog.txt");
    Console.WriteLine($"{talk.Count} announcements, missing: {string.Join(' ', talk.Values.Where(t => t.Data == null || !known.Contains(t.Data)).Select(t => t.Name))}");
    var music = SoundScript.Load(Path.Combine(soundFolder, "Music"), "Music.txt");
    Console.WriteLine($"{music.Count} pieces of music, missing: {string.Join(' ', music.Values.Where(t => t.Data != null && !known.Contains(t.Data)).Select(t => t.Name))}");
    if (File.Exists(Path.Combine(soundFolder, "sounds.txt")) && Directory.Exists(Path.Combine(gameFiles, "STRINGS0001")))
    {
        MissionTexts spoken = MissionTexts.Load(Path.Combine(gameFiles, "STRINGS0001"), Path.Combine(soundFolder, "sounds.txt"));
        void Voices(string what, IReadOnlyList<string> texts, Func<int, IReadOnlyList<string>> parts)
        {
            var wanted = Enumerable.Range(0, texts.Count).Where(n => MissionTexts.Of(texts, n) != null).Select(parts).ToList();
            Console.WriteLine($"{what}: {wanted.Count} texts, {wanted.Count(w => w.Any(known.Contains))} spoken, {wanted.Count(w => w.Count > 1)} of them in parts, {wanted.Count(w => w.Count > 0 && !w.All(known.Contains))} with a recording missing");
        }
        Voices("Messages", spoken.Messages, spoken.SpokenMessage);
        Voices("Hints", spoken.Hints, spoken.SpokenHint);
        Voices("Briefings", spoken.Briefings, spoken.SpokenBriefing);
        Voices("Debriefings", spoken.Debriefings, spoken.SpokenDebriefing);
    }
    int cues = 0, models = 0;
    var unknown = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    foreach (string file in Directory.GetFiles(Path.Combine(gameFiles, "3DDATA0001"), "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".xbf", StringComparison.OrdinalIgnoreCase)))
    {
        XbfModel model;
        try { model = XbfModel.Parse(File.ReadAllBytes(file)); }
        catch (InvalidDataException) { continue; }
        if (model.Cues.Count > 0) models++;
        foreach (XbfCue cue in model.Cues)
        {
            cues++;
            if (!effects.ContainsKey(cue.Sound)) unknown[cue.Sound] = unknown.GetValueOrDefault(cue.Sound) + 1;
        }
    }
    Console.WriteLine($"{cues} cues in {models} models; {unknown.Values.Sum()} without an event: {string.Join(' ', unknown.OrderByDescending(u => u.Value).Take(20).Select(u => u.Key + ":" + u.Value))}");
    return bad == 0 ? 0 : 1;
}

if (args is ["missions", var campaign, ..])
{
    // Plays the beginning of every mission of the campaign, with a computer in the person's place.
    int length = args.Length > 2 ? int.Parse(args[2]) : 3000;
    IReadOnlyList<MissionEntry> missions = MissionEntry.ParseAll(File.ReadAllBytes(Path.Combine(campaign, "MISSIONS0001", "header.tok")));
    MissionTexts texts = MissionTexts.Load(Path.Combine(campaign, "STRINGS0001"));
    var lines = new System.Collections.Concurrent.ConcurrentDictionary<int, string>();
    int bad = 0;
    Parallel.ForEach(missions.Where(m => m.House != null && m.Phase >= 0), m =>
    {
        try
        {
            bool battle = m.Phase is >= 1 and <= 3 or 20;
            House mine = m.House!, foe = m.Enemies.FirstOrDefault(e => e != mine) ?? House.All.First(h => h != mine);
            string Of(string atreides, string harkonnen, string ordos, House h) => h == House.Atreides ? atreides : h == House.Harkonnen ? harkonnen : ordos;
            string map = m.Phase switch
            {
                0 => Of("U1", "U3", "U2", mine), 10 => Of("H1", "H3", "H2", mine), 11 => Of("D1", "V1", "D2", mine), 12 => Of("A1", "A3", "A2", foe), 13 => "E1", 14 => "C1", 15 => "V1",
                20 => Of("T33", "T1", "T31", House.All.FirstOrDefault(h => m.Name.StartsWith(h.Code, StringComparison.OrdinalIgnoreCase)) ?? foe),
                _ => $"T{3 + m.Number % 27}",
            };
            var start = new MissionStart(map, m.Name, mine.Code, foe.Code, battle, m.Defends, battle ? 5 : 8, m.Allies.Select(a => a.Name).Take(MinorHouse.Most).ToList(), battle ? [1, 1] : []);
            World world = OriginalMission.Create(campaign, start, Difficulty.Normal, 7).World;
            world.SetSight(world.Players[0], Sight.Fog);
            List<ComputerPlayer> players = OriginalMission.Computers(start).Prepend(new ComputerPlayer(0, OriginalSkirmish.Computer)).ToList();
            int said = 0, silent = 0;
            while (world.Tick < length && world.MissionResult == MissionResult.Open)
            {
                world.Step(players.SelectMany(p => p.Think(world)).ToList());
                foreach (MissionMessage message in world.Events.OfType<MissionMessage>())
                    if (MissionTexts.Of(texts.Messages, message.Text) == null) silent++; else said++;
            }
            lines[m.Number] = $"{m.Name} on {map}: {world.MissionResult} after {world.Tick} ticks, {world.Players.Count} sides, {world.AllUnits.Count()} units, {world.Buildings.Count} buildings, {said} messages" + (silent > 0 ? $", {silent} without a text" : "");
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or NullReferenceException)
        {
            Interlocked.Increment(ref bad);
            lines[m.Number] = $"{m.Name}: FAILED {e}";
        }
    });
    foreach (var (_, line) in lines.OrderBy(l => l.Key)) Console.WriteLine(line);
    Console.WriteLine($"{lines.Count} missions, {bad} failed");
    return bad == 0 ? 0 : 1;
}

if (args is ["skirmish", var game, ..])
{
    // Lets the computer play itself on every multiplayer map, or on the one given.
    int limit = 24000; // 16 minutes
    int trouble = 0;
    // An optional number after the map, or "all", is the tech level.
    int tech = args.Length > 3 ? int.Parse(args[3]) : World.MaxTechLevel;
    // Then the houses, such as "ordos harkonnen".
    House[] houses = [House.Atreides, House.Harkonnen];
    for (int i = 0; i < 2 && args.Length > 4 + i; i++)
        houses[i] = House.Find(args[4 + i]) ?? throw new ArgumentException($"There is no house {args[4 + i]}.");
    // Then the first player's difficulty; the second gets the opposite.
    Difficulty difficulty = args.Length > 6 ? Enum.Parse<Difficulty>(args[6], ignoreCase: true) : Difficulty.Normal;
    foreach (string id in args.Length > 2 && args[2] != "all" ? [args[2]] : OriginalSkirmish.Maps(game).Keys.ToArray())
    {
        try
        {
            var match = OriginalSkirmish.Create(game, id, techLevel: tech, first: houses[0], second: houses[1], difficulty: difficulty);
            World world = match.World;
            foreach (Player p in world.Players) world.SetSight(p, Sight.Fog, OriginalSkirmish.ComputerSeesAllFrom); // as in the game
            if (match.Worms is { } worms) world.SetWorms(worms, seed: 1);
            int signs = 0, eaten = 0;
            var players = new[] { new ComputerPlayer(0, OriginalSkirmish.Computer), new ComputerPlayer(1, OriginalSkirmish.Computer) };
            bool Alive(int p) => !world.IsBeaten(p);
            var earned = new long[2];
            int most = 0, slow = 0, shots = 0, turned = 0;
            var ranks = new int[2, 4];
            var drops = new int[2];
            HashSet<string>[] built = [[], []], upgraded = [[], []];
            double worst = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (world.Tick < limit && Alive(0) && Alive(1))
            {
                double start = clock.Elapsed.TotalMilliseconds;
                long[] before = [world.Players[0].Credits, world.Players[1].Credits];
                world.Step(players.SelectMany(p => p.Think(world)).ToList());
                double took = clock.Elapsed.TotalMilliseconds - start;
                worst = Math.Max(worst, took);
                if (took > 50) slow++;
                for (int p = 0; p < 2; p++) earned[p] += Math.Max(0, world.Players[p].Credits - before[p]);
                shots += world.Events.OfType<ShotFired>().Count();
                signs += world.Events.OfType<WormSign>().Count();
                eaten += world.Events.OfType<Destroyed>().Count(d => d.Entity is Unit u && world.Events.OfType<WormBite>().Any(b => b.Unit == u));
                turned += world.Events.OfType<ChangedSides>().Count(c => c.Unit.IsDeviated);
                foreach (Promoted p in world.Events.OfType<Promoted>()) ranks[p.Unit.Home, p.Unit.Level]++;
                foreach (Destroyed d in world.Events.OfType<Destroyed>()) if (d.Entity is Unit { Detonated: true, Type.Pilot: not null }) drops[d.Entity.Owner]++;
                most = Math.Max(most, world.Units.Count);
                if (world.Tick % 100 == 0) foreach (Building b in world.Buildings) 
                {
                    built[b.Owner].Add(b.Type.Name);
                    if (b.Upgraded) upgraded[b.Owner].Add(b.Type.Name);
                }
            }
            string result = !Alive(1) ? houses[0].Name + " win" : !Alive(0) ? houses[1].Name + " win" : "no winner";
            bool ok = earned.All(e => e > 0) && shots > 0;
            if (!ok) trouble++;
            Console.WriteLine($"{(ok ? "ok  " : "ODD ")} {id,-4} {world.Map.Width}x{world.Map.Height} {result} at {world.Tick / OriginalRules.TicksPerSecond / 60.0:F1} min, income {earned[0]}/{earned[1]}, waves {players[0].Waves}/{players[1].Waves}, up to {most} units, {turned} deviated, {drops[0]}/{drops[1]} Eyes in the Sky, {signs} worms took {eaten} units, promoted {ranks[0, 1]}+{ranks[0, 2]}+{ranks[0, 3]}/{ranks[1, 1]}+{ranks[1, 2]}+{ranks[1, 3]}, {string.Join('/', built.Select(b => b.Count))} kinds of buildings, {string.Join('/', upgraded.Select(b => b.Count))} upgraded, starport {string.Join('/', built.Select(b => b.Any(n => n.EndsWith("Starport")) ? "yes" : "no"))}, {clock.Elapsed.TotalMilliseconds / world.Tick:F2} ms per tick, worst {worst:F0}, {slow} over 50 ms");
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
        {
            trouble++;
            Console.WriteLine($"FAIL {id}: {e.Message}");
        }
    }
    return trouble == 0 ? 0 : 1;
}

if (args is ["models", var art])
{
    // Reads every model and texture and prints totals that can be compared with other readers.
    int models = 0, broken = 0, pictures = 0;
    long nodes = 0, vertices = 0, faces = 0, keys = 0, shapes = 0, animations = 0, junk = 0;
    double sum = 0;
    foreach (string file in Directory.GetFiles(art, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
    {
        try
        {
            if (file.EndsWith(".tga", StringComparison.OrdinalIgnoreCase))
            {
                TgaImage.Parse(File.ReadAllBytes(file));
                pictures++;
            }
            if (!file.EndsWith(".xbf", StringComparison.OrdinalIgnoreCase)) continue;
            XbfModel model = XbfModel.Parse(File.ReadAllBytes(file));
            models++;
            animations += model.Animations.Count;
            foreach (XbfNode n in model.AllNodes)
            {
                nodes++;
                vertices += n.Vertices.Length;
                faces += n.Faces.Length;
                keys += n.KeyMatrices.Length;
                shapes += n.Shapes.Length;
                foreach (XbfVertex v in n.Vertices) if (Math.Abs(v.Position.X) < 1e6) sum += Math.Abs(v.Position.X); else junk++;
                foreach (var m in n.KeyMatrices) if (Math.Abs(m.M42) < 1e6) sum += Math.Abs(m.M42); else junk++;
                foreach (var s in n.Shapes) sum += Math.Abs(s[0].Position.Z);
            }
        }
        catch (InvalidDataException e)
        {
            broken++;
            Console.WriteLine($"{Path.GetRelativePath(art, file)}: {e.Message}");
        }
    }
    Console.WriteLine($"{models} models, {pictures} pictures, {broken} broken; {nodes} parts, {vertices} vertices, {faces} faces, {keys} keys, {shapes} shapes, {animations} animations, sum {sum:F0}, {junk} junk numbers");
    return broken == 0 ? 0 : 1;
}

if (args is ["rules", var folder])
{
    var rules = new OriginalRules(RulesFile.Parse(File.ReadAllText(Path.Combine(folder, "MODEL0001", "Rules.txt"), System.Text.Encoding.Latin1)));
    foreach (string b in new[] { "ATConYard", "ATRefinery", "ATBarracks", "ATFactory", "HKConYard", "HKRefinery", "HKBarracks", "HKFactory", "ORConYard", "ORRefinery", "ORBarracks", "ORFactory" })
    {
        BuildingType type = rules.Building(b);
        Console.WriteLine($"{b}: {type.Width}x{type.Height}, health {type.MaxHealth}, dock {type.Dock}, exit {type.Exit}");
        foreach (UnitType u in type.Produces ?? [])
            Console.WriteLine($"  {u.Name}: cost {u.Cost}, {u.BuildTicks} ticks, speed {u.Speed}, health {u.MaxHealth} {u.Armour}, {(u.Weapon is { } w ? $"{w.Name} {w.Damage} range {w.Range / (double)World.CellSize} every {w.ReloadTicks}" : "no weapon")}");
    }
    return 0;
}

if (args is not ["extract", var index, var data, var target])
{
    Console.Error.WriteLine("Usage: Emperor.Import discs <extracted folder> <disc images, drives or folders>\n       Emperor.Import extract <index.RFH> <data.RFD> <target folder>\n       Emperor.Import maps <folder> [picture folder]\n       Emperor.Import models <folder>\n       Emperor.Import rules <extracted folder>\n       Emperor.Import missions <extracted folder> [ticks]\n       Emperor.Import skirmish <extracted folder> [map id or all] [tech level] [house] [house] [easy, normal or hard for the first]\n       Emperor.Import sounds <extracted folder>");
    return 2;
}

string root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
using var archive = RfhArchive.Open(index, data);
int failed = 0, odd = 0;
foreach (RfhEntry entry in archive.Entries)
{
    string path = Path.GetFullPath(Path.Combine(root, entry.Path.TrimStart('/')));
    if (!path.StartsWith(root)) // never write outside the target, whatever the archive says
    {
        Console.Error.WriteLine($"Skipped unsafe path {entry.Path}");
        failed++;
        continue;
    }
    try
    {
        byte[] bytes = archive.Read(entry);
        if (bytes.Length != entry.Size) odd++;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path)) Console.Error.WriteLine($"Duplicate {entry.Path}");
        File.WriteAllBytes(path, bytes);
    }
    catch (Exception e) when (e is IOException or InvalidDataException)
    {
        Console.Error.WriteLine($"{entry.Path}: {e.Message}");
        failed++;
    }
}
Console.WriteLine($"{Path.GetFileName(index)}: {archive.Entries.Count} entries, {failed} failed, {odd} with an unexpected size");
return failed == 0 ? 0 : 1;

static void WritePicture(MapFile map, string path)
{
    (byte, byte, byte)[] colours = [(214, 170, 110), (120, 105, 95), (75, 45, 30), (95, 85, 80), (160, 125, 95), (240, 215, 165), (0, 0, 0), (190, 150, 60)];
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    using var file = File.Create(path);
    file.Write(System.Text.Encoding.ASCII.GetBytes($"P6 {map.Width} {map.Height} 255\n"));
    for (int i = 0; i < map.Tiles.Length; i++)
    {
        var (r, g, b) = map.Spice.Length > 0 && map.Spice[i] > 0 ? ((byte)230, (byte)90, (byte)20)
            : map.Tiles[i] < colours.Length ? colours[map.Tiles[i]] : ((byte)255, (byte)0, (byte)255);
        file.Write([r, g, b]);
    }
}
