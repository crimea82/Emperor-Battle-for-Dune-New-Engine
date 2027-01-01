namespace Emperor.Assets;

/// <summary>One of the original's four discs: an image of it, or a drive or folder with its files.</summary>
public sealed class GameDisc
{
    public static readonly IReadOnlyList<string> ImageTypes = [".iso", ".bin", ".img", ".mdf"];

    private readonly DiscImage? image;
    public string Path { get; }
    /// <summary>1 to 4.</summary>
    public int Number { get; }

    private GameDisc(string path)
    {
        Path = path;
        image = Directory.Exists(path) ? null : new DiscImage(path);
        Number = Recognise();
    }

    /// <summary>Null if it is something else, or cannot be read.</summary>
    public static GameDisc? Find(string path)
    {
        try
        {
            var disc = new GameDisc(path);
            return disc.Number > 0 ? disc : null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The discs among these files and folders, and among the images next to them; the first one found of each.</summary>
    public static IReadOnlyList<GameDisc> FindAll(IEnumerable<string> paths)
    {
        var places = paths.ToList();
        foreach (string folder in places.Where(File.Exists).Select(p => System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(p))!).Concat(places.Where(Directory.Exists)).Distinct().ToList())
        {
            try { places.AddRange(Directory.GetFiles(folder).Where(f => ImageTypes.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())).Order(StringComparer.Ordinal)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return places.Distinct().Select(Find).OfType<GameDisc>().DistinctBy(d => d.Number).OrderBy(d => d.Number).ToList();
    }

    /// <summary>The first has the installer. The others, one for each house, are alike but for their music, which has the houses' names.</summary>
    private int Recognise()
    {
        using (Stream? cabinet = Open("INSTALL/Game1.cab"))
        using (Stream? maps = Open("INSTALL/DATA/MAPS0001.RFD"))
            if (cabinet != null && maps != null) return 1;
        using Stream? music = Open("MUSIC.BAG");
        using Stream? voices = Open("DIALOG.BAG");
        if (music == null || voices == null) return 0;
        using var pieces = new SoundArchive(music);
        int house = Array.FindIndex(["AT_", "HK_", "OR_"], h => pieces.Entries.Keys.Any(k => k.StartsWith(h, StringComparison.OrdinalIgnoreCase)));
        return house < 0 ? 0 : house + 2;
    }

    /// <summary>Null if there is no such file. Upper and lower case do not matter.</summary>
    public Stream? Open(string path)
    {
        if (image != null) return image.Open(path);
        string at = Path;
        foreach (string part in path.Split('/'))
        {
            string? next = Directory.GetFileSystemEntries(at).FirstOrDefault(f => System.IO.Path.GetFileName(f).Equals(part, StringComparison.OrdinalIgnoreCase));
            if (next == null) return null;
            at = next;
        }
        return File.Exists(at) ? File.OpenRead(at) : null;
    }
}

/// <summary>Brings the files that the engine reads from the player's own discs into a folder, laid out as the engine wants them.</summary>
public static class DiscImport
{
    /// <summary>Roughly what all four discs need.</summary>
    public const long SpaceNeeded = 1_600_000_000;
    private static readonly string[] OnDisc = ["3DDATA0001", "MAPS0001"], InCabinet = ["MODEL0001", "CAMPAIGN0001", "MISSIONS0001", "STRINGS0001", "UI0001"];

    /// <summary>Which of the discs are in there already.</summary>
    public static bool Has(string target, int disc) => disc == 1
        ? File.Exists(Path.Combine(target, "MODEL0001", "Rules.txt")) && Directory.Exists(Path.Combine(target, "MAPS0001"))
        : File.Exists(Path.Combine(target, "SOUND", $"MUSIC{disc}.BAG")) && File.Exists(Path.Combine(target, "SOUND", $"DIALOG{disc}.BAG"));

    /// <summary>
    /// Copies what is not there yet. The first disc goes to a folder beside the target, which takes its name only when everything is
    /// complete, so that a broken import leaves nothing that looks like a whole one.
    /// </summary>
    /// <param name="progress">Is told how much is done, from 0 to 1.</param>
    public static void Run(IReadOnlyList<GameDisc> discs, string target, Action<double>? progress = null, CancellationToken cancel = default)
    {
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        discs = discs.Where(d => !Has(target, d.Number)).OrderBy(d => d.Number).ToList();
        bool fresh = !Has(target, 1);
        if (fresh && !discs.Any(d => d.Number == 1)) throw new InvalidDataException("The first disc is needed.");
        string folder = fresh ? target + ".importing" : target;
        if (fresh)
        {
            if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()) throw new IOException($"There are other files in {target}. Please move them away first.");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        Directory.CreateDirectory(Path.Combine(folder, "SOUND"));
        try
        {
            var work = new Work(folder, progress, cancel);
            foreach (GameDisc disc in discs)
                if (disc.Number == 1) work.PlanFirst(disc); else work.PlanHouse(disc);
            work.Do();
            if (!fresh) return;
            if (Directory.Exists(target)) Directory.Delete(target); // it is empty
            Directory.Move(folder, target);
        }
        catch
        {
            if (fresh)
                try { Directory.Delete(folder, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next try does it
            throw;
        }
    }

    private sealed class Work(string folder, Action<double>? progress, CancellationToken cancel)
    {
        private readonly List<Action> steps = new();
        private long all, done;

        private void Advance(long bytes)
        {
            done += bytes;
            progress?.Invoke(all == 0 ? 1 : Math.Min(1, done / (double)all));
            cancel.ThrowIfCancellationRequested();
        }

        public void Do()
        {
            foreach (Action step in steps) step();
        }

        public void PlanFirst(GameDisc disc)
        {
            using Stream packed = Wanted(disc, "INSTALL/Game1.cab");
            var bytes = new byte[packed.Length];
            packed.ReadExactly(bytes);
            var cabinet = new Cabinet(bytes);
            byte[] Inside(string path) => cabinet.Read(path) ?? throw new InvalidDataException($"The first disc has no {path}.");
            foreach (string name in OnDisc) Extract(name, Inside($"data/{name}.RFH"), () => Wanted(disc, $"INSTALL/DATA/{name}.RFD"));
            foreach (string name in InCabinet) Extract(name, Inside($"data/{name}.RFH"), () => new MemoryStream(Inside($"data/{name}.RFD")));
            foreach (string path in cabinet.Files)
            {
                string[] parts = path.Split('/');
                string? to = parts.Length != 3 ? null : parts[1].ToLowerInvariant() switch
                {
                    "sfx" or "dialog" or "music" => $"SOUND/{char.ToUpperInvariant(parts[1][0])}{parts[1][1..].ToLowerInvariant()}/{parts[2]}",
                    "sounds" => $"SOUND/{parts[2]}",
                    _ => null,
                };
                if (to != null) steps.Add(() => Write(to, Inside(path)));
            }
            Copy(disc, "INSTALL/DATA/SFX/AUDIO.BAG", "AUDIO.BAG");
            Copy(disc, "INSTALL/DATA/DIALOG/DIALOG.BAG", "DIALOG.BAG");
            Copy(disc, "INSTALL/DATA/MUSIC/music.bag", "MUSIC1.BAG");
        }

        public void PlanHouse(GameDisc disc)
        {
            Copy(disc, "MUSIC.BAG", $"MUSIC{disc.Number}.BAG");
            Copy(disc, "DIALOG.BAG", $"DIALOG{disc.Number}.BAG");
        }

        private static Stream Wanted(GameDisc disc, string path) => disc.Open(path) ?? throw new InvalidDataException($"Disc {disc.Number} has no {path}.");

        /// <summary>Never writes outside the folder, whatever an archive says.</summary>
        private string Place(string path)
        {
            string root = folder + Path.DirectorySeparatorChar, full = Path.GetFullPath(Path.Combine(root, path));
            if (!full.StartsWith(root, StringComparison.Ordinal)) throw new InvalidDataException($"An archive has an unsafe path: {path}");
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            return full;
        }

        private void Write(string path, byte[] bytes) => File.WriteAllBytes(Place(path), bytes);

        private void Extract(string name, byte[] index, Func<Stream> data)
        {
            using (var list = new RfhArchive(index, Stream.Null)) all += list.Entries.Sum(e => (long)e.Size);
            steps.Add(() =>
            {
                using var archive = new RfhArchive(index, data());
                foreach (RfhEntry entry in archive.Entries)
                {
                    Write($"{name}/{entry.Path.TrimStart('/')}", archive.Read(entry));
                    Advance(entry.Size);
                }
            });
        }

        private void Copy(GameDisc disc, string path, string name)
        {
            using (Stream there = Wanted(disc, path)) all += there.Length;
            steps.Add(() =>
            {
                string to = Place($"SOUND/{name}"), part = to + ".part";
                try
                {
                    using (Stream from = Wanted(disc, path))
                    using (FileStream file = File.Create(part))
                    {
                        var buffer = new byte[1 << 20];
                        long left = from.Length;
                        for (int read; (read = from.Read(buffer)) > 0; left -= read)
                        {
                            file.Write(buffer, 0, read);
                            Advance(read);
                        }
                        if (left != 0) throw new InvalidDataException($"{path} on disc {disc.Number} ends too early.");
                    }
                    File.Move(part, to, true);
                }
                finally
                {
                    if (File.Exists(part)) File.Delete(part);
                }
            });
        }
    }
}
