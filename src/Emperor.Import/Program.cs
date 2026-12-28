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

if (args is ["skirmish", var game, ..])
{
    // Lets the computer play itself on every multiplayer map, or on the one given.
    int limit = 20 * 60 * OriginalRules.TicksPerSecond;
    int trouble = 0;
    foreach (string id in args.Length > 2 ? [args[2]] : OriginalSkirmish.Maps(game).Keys.ToArray())
    {
        try
        {
            var match = OriginalSkirmish.Create(game, id);
            World world = match.World;
            var players = new[] { new ComputerPlayer(0, OriginalSkirmish.Computer), new ComputerPlayer(1, OriginalSkirmish.Computer) };
            bool Alive(int p) => world.Units.Any(u => u.Owner == p) || world.Buildings.Any(b => b.Owner == p);
            var earned = new long[2];
            int most = 0, slow = 0, shots = 0;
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
                most = Math.Max(most, world.Units.Count);
            }
            string result = !Alive(1) ? "Atreides win" : !Alive(0) ? "Harkonnen win" : "no winner";
            bool ok = earned.All(e => e > 0) && shots > 0;
            if (!ok) trouble++;
            Console.WriteLine($"{(ok ? "ok  " : "ODD ")} {id,-4} {world.Map.Width}x{world.Map.Height} {result} at {world.Tick / OriginalRules.TicksPerSecond / 60.0:F1} min, income {earned[0]}/{earned[1]}, waves {players[0].Waves}/{players[1].Waves}, up to {most} units, {clock.Elapsed.TotalMilliseconds / world.Tick:F2} ms per tick, worst {worst:F0}, {slow} over 50 ms");
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
        {
            trouble++;
            Console.WriteLine($"FAIL {id}: {e.Message}");
        }
    }
    return trouble == 0 ? 0 : 1;
}

if (args is ["rules", var folder])
{
    var rules = new OriginalRules(RulesFile.Parse(File.ReadAllText(Path.Combine(folder, "MODEL0001", "Rules.txt"), System.Text.Encoding.Latin1)));
    foreach (string b in new[] { "ATConYard", "ATRefinery", "ATBarracks", "ATFactory", "HKConYard", "HKRefinery", "HKBarracks", "HKFactory", "ORBarracks", "ORFactory" })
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
    Console.Error.WriteLine("Usage: Emperor.Import extract <index.RFH> <data.RFD> <target folder>\n       Emperor.Import maps <folder> [picture folder]\n       Emperor.Import rules <extracted folder>\n       Emperor.Import skirmish <extracted folder> [map id]");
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
