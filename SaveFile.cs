using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace CosmoteerSaveTrimmer;

public sealed class SaveFile
{
    private static readonly byte[] Header = Encoding.ASCII.GetBytes("COSMOSAVE");
    private const string Extension = ".savedgame";

    public required string Path { get; init; }
    public required long Size { get; init; }
    public required List<Sector> Sectors { get; init; }

    public static SaveFile Open(string path)
    {
        var (_, state) = Read(path);
        var visited = Archive(state).ToDictionary(e => e["Key"]!.Target, e => e["Value"]!);
        var current = state.Find("CurrentMapNode");
        var missions = new HashSet<int>();
        FindMissionSectors(state.Find("GameMode", "Missions"), missions);
        var elsewhere = JunkFinder.Ids(state, state["Sim"]);

        var found = new List<(Sector Sector, SaveNode Node)>();
        foreach (var entry in state.Find("GameMode", "NodeData")!.Items)
        {
            var node = entry["Key"]!.Target;
            var info = entry["Value"]!;
            var id = node["UniqueID"]!.Int;
            found.Add((new Sector
            {
                Id = id,
                Name = node["Name"]?.Text ?? "",
                Kind = info["SectorTypeID"]?.Text ?? "",
                Tier = Tier(info.Find("TierRange")),
                Faction = Strongest(node.Find("FactionStrengths")),
                Location = node["Location"]!.Point,
                Connections = [.. node.Find("Connections")?.Items.Select(c => c.Target["UniqueID"]!.Int) ?? []],
                IsCurrent = node == current,
                IsVisited = node == current || visited.ContainsKey(node),
                KeepReason = node == current ? "You are here"
                    : info["NumFriendlyShips"]?.Int > 0 ? "Your ships are here"
                    : info.Find("HumanPlayerCrew")?.Items.Any(c => c["Value"]?.Int > 0) == true ? "Your crew is here"
                    : missions.Contains(id) ? "An active mission needs it" : null,
            }, node));
        }

        foreach (var (sector, node) in found.Where(s => s.Sector.IsVisited))
        {
            var sim = sector.IsCurrent ? state["Sim"]! : JunkFinder.Unpack(visited[node])!;
            sector.Size = sector.IsCurrent ? PackedSize([sim]) : visited[node].Data.Length;
            sector.Found = JunkFinder.Find(sim, Junk.All, elsewhere).GroupBy(j => j.Kind)
                .ToDictionary(g => g.Key, g => (g.Count(), PackedSize(g.Select(j => j.Entry))));
        }
        return new SaveFile { Path = path, Size = new FileInfo(path).Length, Sectors = [.. found.Select(f => f.Sector)] };
    }

    // Always writes a new file; the original is only ever read.
    public string Trim(Action<string> progress)
    {
        progress("Reading the save...");
        var (info, state) = Read(Path);
        var choices = Sectors.ToDictionary(s => s.Id);
        var elsewhere = JunkFinder.Ids(state, state["Sim"]);

        progress("Removing sectors...");
        var archive = state.Find("SimArchive");
        if (archive?.Type == NodeType.List) archive.List.RemoveAll(e => e != null && choices[SectorId(e)].Delete);
        NewSeeds(state, [.. Archive(state).Select(e => e["Key"]!.Target), state.Find("CurrentMapNode")!]);

        progress("Cleaning up what's left...");
        CleanUp(state["Sim"]!, Sectors.Find(s => s.IsCurrent)?.Clean ?? Junk.None, elsewhere);
        foreach (var entry in Archive(state))
        {
            var sim = JunkFinder.Unpack(entry["Value"])!;
            CleanUp(sim, choices[SectorId(entry)].Clean, elsewhere);
            entry["Value"]!.Data = JunkFinder.Pack(sim.Write, CompressionLevel.Optimal);
        }

        progress("Saving the copy...");
        var target = FreeName();
        var unfinished = target + ".tmp";
        try
        {
            using (var file = File.Create(unfinished))
            {
                file.Write(Header, 0, Header.Length);
                info.Write(file);
                using var zip = new GZipStream(file, CompressionLevel.Optimal);
                using var buffer = new BufferedStream(zip, 1 << 16);
                state.Write(buffer);
            }
            Read(unfinished);
            File.Move(unfinished, target);
        }
        finally
        {
            File.Delete(unfinished);
        }
        return target;
    }

    private static (SaveNode Info, SaveNode State) Read(string path)
    {
        using var file = File.OpenRead(path);
        var header = new byte[Header.Length];
        if (file.Read(header, 0, header.Length) < header.Length || !header.Take(5).SequenceEqual(Header.Take(5)))
            throw new InvalidDataException("This isn't a Cosmoteer save.");
        if (!header.SequenceEqual(Header))
            throw new InvalidDataException("This save is from an old version of the game. Load it in the game and save it again first.");

        var info = SaveNode.Read(file);
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zip.CopyTo(raw);
        raw.Position = 0;
        var state = SaveNode.Read(raw);
        if (state.Find("GameMode", "NodeData") == null || state["Sim"] == null) throw new InvalidDataException("Only career saves have a galaxy to trim.");
        return (info, state);
    }

    private static void CleanUp(SaveNode sim, Junk kinds, HashSet<int> usedElsewhere)
    {
        if (kinds != Junk.None)
            foreach (var list in JunkFinder.Find(sim, kinds, usedElsewhere).GroupBy(j => j.List))
            {
                var junk = list.Select(j => j.Entry).ToHashSet();
                list.Key.List.RemoveAll(e => e != null && junk.Contains(e));
            }

        // The game stores sleeping ships with its fastest, weakest compression.
        Parallel.ForEach(sim.Find("Stasis", "StasisSpawners")?.Items.ToArray() ?? [], entry =>
        {
            if (entry.Find("Value")?["ShipData"] is not { } data || !JunkFinder.IsPacked(data)) return;
            var raw = JunkFinder.Unpack(data.Data);
            var packed = JunkFinder.Pack(s => s.Write(raw, 0, raw.Length), CompressionLevel.Optimal);
            if (packed.Length < data.Data.Length) data.Data = packed;
        });
    }

    // The game builds a removed sector again from its seed. With the old seed it would hand out the same crew IDs again,
    // and crash if any of that crew is on your ships by now. This also repairs saves trimmed without new seeds.
    private static void NewSeeds(SaveNode state, HashSet<SaveNode> stored)
    {
        using var random = RandomNumberGenerator.Create();
        foreach (var entry in state.Find("GameMode", "NodeData")!.Items)
        {
            var node = entry["Key"]!.Target;
            if (stored.Contains(node)) continue;
            node["SimSeed"]!.Data = Seed(random);
            entry["Value"]!["RandomSeed"]!.Data = Seed(random);
        }
    }

    private static byte[] Seed(RandomNumberGenerator random)
    {
        var seed = new byte[sizeof(ulong)];
        random.GetBytes(seed);
        return seed;
    }

    private static void FindMissionSectors(SaveNode? missions, HashSet<int> found)
    {
        if (missions == null) return;
        if (missions.Type == NodeType.Map && missions["MapNodeID"] is { Type: NodeType.Data } id) found.Add(id.Int);
        if (missions.Type is NodeType.Map or NodeType.List)
            foreach (var child in missions.Children) FindMissionSectors(child, found);
    }

    private static IEnumerable<SaveNode> Archive(SaveNode state) => state.Find("SimArchive")?.Items ?? [];
    private static int SectorId(SaveNode entry) => entry["Key"]!.Target["UniqueID"]!.Int;

    private static string Tier(SaveNode? range)
    {
        if (range?["Min"] is not { } min || range["Max"] is not { } max) return "";
        return min.Int == max.Int ? $"{min.Int}" : $"{min.Int}-{max.Int}";
    }

    private static string Strongest(SaveNode? factions) =>
        factions?.Items.OrderByDescending(f => f["Value"] is { Data.Length: 4 } strength ? BitConverter.ToSingle(strength.Data, 0) : 0).FirstOrDefault()?["Key"]?.Text ?? "";

    private static long PackedSize(IEnumerable<SaveNode> nodes) =>
        JunkFinder.Pack(s => { foreach (var node in nodes) node.Write(s); }, CompressionLevel.Optimal).Length;

    private string FreeName()
    {
        var name = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!, System.IO.Path.GetFileNameWithoutExtension(Path) + "_trimmed");
        var free = name + Extension;
        for (var i = 2; File.Exists(free); i++) free = name + i + Extension;
        return free;
    }
}
