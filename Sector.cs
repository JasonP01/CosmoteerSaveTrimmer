namespace CosmoteerSaveTrimmer;

[Flags]
public enum Junk { None, Items = 1, Scraps = 2, Wrecks = 4, Rocks = 8, All = 15 }

public sealed class Sector
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public required string Tier { get; init; }
    public required string Faction { get; init; }
    public required PointF Location { get; init; }
    public required int[] Connections { get; init; }
    public required bool IsCurrent { get; init; }
    public required bool IsVisited { get; init; }
    public required string? KeepReason { get; init; }

    public long Size { get; set; }
    public Dictionary<Junk, (int Count, long Size)> Found { get; set; } = [];

    public bool Delete { get; set; }
    public Junk Clean { get; set; }

    public bool CanDelete => IsVisited && !IsCurrent && KeepReason == null;
}
