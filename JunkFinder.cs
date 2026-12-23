using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace CosmoteerSaveTrimmer;

public sealed record JunkEntry(Junk Kind, SaveNode List, SaveNode Entry, int Id);

public static class JunkFinder
{
    public const int ScrapParts = 20;
    // The smallest asteroids the game makes are 100 tiles, so anything below that broke off something.
    public const int SmallestAsteroid = 100;
    private const int NobodysShip = -3;

    // Anything the rest of the save still refers to stays, or the game could fail to load it.
    public static List<JunkEntry> Find(SaveNode sim, Junk kinds, HashSet<int> usedElsewhere)
    {
        var junk = Candidates(sim).Where(j => (kinds & j.Kind) != 0).ToList();
        var used = new HashSet<int>(usedElsewhere);
        var reached = new HashSet<SaveNode>();
        var skip = junk.Select(j => j.Entry).ToHashSet();
        Reach(sim, skip, reached, used);

        while (true)
        {
            var needed = junk.Where(j => used.Contains(j.Id) || Inside(j.Entry).Any(reached.Contains)).ToList();
            if (needed.Count == 0) return junk;
            foreach (var entry in needed)
            {
                junk.Remove(entry);
                skip.Remove(entry.Entry);
                Reach(entry.Entry, skip, reached, used);
            }
        }
    }

    public static HashSet<int> Ids(SaveNode root, SaveNode? except)
    {
        var ids = new HashSet<int>();
        Reach(root, [], except == null ? [] : [except], ids);
        return ids;
    }

    private static IEnumerable<JunkEntry> Candidates(SaveNode sim)
    {
        if (sim.Find("Nuggets", "Nuggets") is { } items)
            foreach (var item in items.Items.Where(i => i.Type == NodeType.Map)) yield return new(Junk.Items, items, item, Id(item));

        if (sim.Find("Ships") is { } ships)
            foreach (var ship in ships.Items.Where(s => s.Type == NodeType.Map))
                if (Kind(ship) is var kind and not Junk.None) yield return new(kind, ships, ship, Id(ship));

        if (sim.Find("Stasis", "StasisSpawners") is not { } sleeping) yield break;
        var found = new ConcurrentBag<JunkEntry>();
        Parallel.ForEach(sleeping.Items.Where(s => s.Type == NodeType.Map).ToArray(), entry =>
        {
            if (entry["Value"] is not { Type: NodeType.Map } value) return;
            var kind = entry["Type"]?.Text switch
            {
                "StasisNugget" => Junk.Items,
                "SerializedStasisShip" when value["_shipAllegiance"]?.Int == NobodysShip && Unpack(value["ShipData"]) is { } ship => Kind(ship),
                _ => Junk.None,
            };
            if (kind != Junk.None) found.Add(new(kind, sleeping, entry, Id(value)));
        });
        foreach (var entry in found) yield return entry;
    }

    private static Junk Kind(SaveNode ship)
    {
        if (ship.Find("Metadata", "PlayerIndex")?.Int != NobodysShip || ship.Find("Parts", "Parts") is not { } parts) return Junk.None;
        if (ship.Find("Crew", "Assigned")?.List.Count > 0 || ship.Find("Crew", "OnShip")?.List.Count > 0) return Junk.None;
        return ship["RulesID"]?.Text switch
        {
            "cosmoteer.asteroid" or "cosmoteer.megaroid" => parts.Items.Sum(Tiles) < SmallestAsteroid ? Junk.Rocks : Junk.None,
            "cosmoteer.terran" => parts.List.Count < ScrapParts ? Junk.Scraps : Junk.Wrecks,
            _ => Junk.None,
        };
    }

    private static int Tiles(SaveNode part) =>
        PartSize.Match(part["RulesID"]?.Text ?? "") is { Success: true } size ? int.Parse(size.Groups[1].Value) * int.Parse(size.Groups[2].Value) : 1;

    private static readonly Regex PartSize = new(@"_(\d+)x(\d+)", RegexOptions.Compiled);

    private static int Id(SaveNode node) => (node["UniqueID"] ?? node["ReservedObjectID"])?.Int ?? 0;

    private static void Reach(SaveNode from, HashSet<SaveNode> skip, HashSet<SaveNode> reached, HashSet<int> ids)
    {
        var left = new Stack<(SaveNode Node, bool InList)>([(from, false)]);
        while (left.Count > 0)
        {
            var next = left.Pop();
            // An entry's own place in its list doesn't count as something using it.
            if (next.InList && skip.Contains(next.Node) || !reached.Add(next.Node)) continue;
            if (next.Node.Data.Length == 4 && next.Node.Int != 0) ids.Add(next.Node.Int);
            foreach (var child in next.Node.Children) left.Push((child, next.Node.Type == NodeType.List));
            if (next.Node.Type == NodeType.Map && Unpack(next.Node["ShipData"]) is { } ship) left.Push((ship, false));
        }
    }

    private static IEnumerable<SaveNode> Inside(SaveNode entry)
    {
        var seen = new HashSet<SaveNode>();
        var left = new Stack<SaveNode>([entry]);
        while (left.Count > 0)
        {
            var node = left.Pop();
            if (!seen.Add(node)) continue;
            yield return node;
            foreach (var child in node.Children) left.Push(child);
        }
    }

    public static bool IsPacked(SaveNode? node) => node?.Data is { Length: > 2 } data && data[0] == 0x1f && data[1] == 0x8b;

    public static SaveNode? Unpack(SaveNode? node) => IsPacked(node) ? SaveNode.Read(new MemoryStream(Unpack(node!.Data))) : null;

    public static byte[] Unpack(byte[] packed)
    {
        using var zip = new GZipStream(new MemoryStream(packed), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zip.CopyTo(raw);
        return raw.ToArray();
    }

    public static byte[] Pack(Action<Stream> write, CompressionLevel level)
    {
        var packed = new MemoryStream();
        using (var zip = new GZipStream(packed, level))
        using (var buffer = new BufferedStream(zip, 1 << 16)) write(buffer);
        return packed.ToArray();
    }
}
