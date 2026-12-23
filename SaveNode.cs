using System.Text;

namespace CosmoteerSaveTrimmer;

public enum NodeType : byte { Unset, Data, List, Map, Link, Null }

// Saves are a tree of nodes. A node used in several places is written out once and referred to by number after that,
// so the same node object can show up more than once here too.
public sealed class SaveNode
{
    private const byte Reference = 255, Nothing = 254;

    public NodeType Type { get; private set; }
    private object? _content;

    public byte[] Data { get => _content as byte[] ?? []; set => _content = value; }
    public List<SaveNode?> List => _content as List<SaveNode?> ?? [];
    public IReadOnlyList<(string Name, SaveNode Node)> Map => _content as (string, SaveNode)[] ?? [];
    public SaveNode? Link => _content as SaveNode;

    public SaveNode Target => Type == NodeType.Link && Link != null ? Link.Target : this;
    public SaveNode? this[string name]
    {
        get
        {
            foreach (var (child, node) in Map)
                if (child.Equals(name, StringComparison.OrdinalIgnoreCase)) return node;
            return null;
        }
    }

    public IEnumerable<SaveNode> Items => List.OfType<SaveNode>();
    public IEnumerable<SaveNode> Children => Type switch
    {
        NodeType.List => Items,
        NodeType.Map => Map.Select(c => c.Node),
        NodeType.Link when Link != null => [Link],
        _ => [],
    };

    public SaveNode? Find(params string[] path)
    {
        SaveNode? node = this;
        foreach (var name in path) node = node?.Target[name];
        return node?.Target;
    }

    public int Int => Data.Length == 4 ? BitConverter.ToInt32(Data, 0) : 0;
    public string Text => Data.Length == 0 ? "" : new BinaryReader(new MemoryStream(Data)).ReadString();
    public PointF Point => Data.Length == 8 ? new(BitConverter.ToSingle(Data, 0), BitConverter.ToSingle(Data, 4)) : default;

    public static SaveNode Read(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, true);
        return Read(reader, []) ?? throw new InvalidDataException("The save is empty.");
    }

    private static SaveNode? Read(BinaryReader reader, List<SaveNode> known)
    {
        var type = reader.ReadByte();
        if (type == Nothing) return null;
        if (type == Reference) return known[(int)ReadNumber(reader)];

        var node = new SaveNode { Type = (NodeType)type };
        known.Add(node);
        switch (node.Type)
        {
            case NodeType.Data:
                var length = (int)ReadNumber(reader);
                node.Data = reader.ReadBytes(length);
                if (node.Data.Length != length) throw new EndOfStreamException();
                break;
            case NodeType.List:
                var count = (int)ReadNumber(reader);
                var list = new List<SaveNode?>(count);
                node._content = list;
                for (var i = 0; i < count; i++) list.Add(Read(reader, known));
                break;
            case NodeType.Map:
                var map = new (string, SaveNode)[ReadNumber(reader)];
                node._content = map;
                for (var i = 0; i < map.Length; i++) map[i] = (string.Intern(reader.ReadString()), Read(reader, known)!);
                break;
            case NodeType.Link:
                node._content = Read(reader, known);
                break;
            case NodeType.Unset or NodeType.Null:
                break;
            default:
                throw new InvalidDataException($"Unknown kind of data ({type}).");
        }
        return node;
    }

    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
        Write(writer, this, []);
    }

    private static void Write(BinaryWriter writer, SaveNode? node, Dictionary<SaveNode, uint> known)
    {
        if (node == null)
        {
            writer.Write(Nothing);
            return;
        }
        if (known.TryGetValue(node, out var id))
        {
            writer.Write(Reference);
            WriteNumber(writer, id);
            return;
        }

        known.Add(node, (uint)known.Count);
        writer.Write((byte)node.Type);
        switch (node.Type)
        {
            case NodeType.Data:
                WriteNumber(writer, (uint)node.Data.Length);
                writer.Write(node.Data);
                break;
            case NodeType.List:
                WriteNumber(writer, (uint)node.List.Count);
                foreach (var child in node.List) Write(writer, child, known);
                break;
            case NodeType.Map:
                WriteNumber(writer, (uint)node.Map.Count);
                foreach (var (name, child) in node.Map)
                {
                    writer.Write(name);
                    Write(writer, child, known);
                }
                break;
            case NodeType.Link:
                Write(writer, node.Link, known);
                break;
        }
    }

    // 1 to 4 bytes; the lowest bits of the first byte say how many.
    private static uint ReadNumber(BinaryReader reader)
    {
        uint value = reader.ReadByte();
        var bytes = (value & 1) == 0 ? 1 : (value & 2) == 0 ? 2 : (value & 4) == 0 ? 3 : 4;
        for (var i = 1; i < bytes; i++) value |= (uint)reader.ReadByte() << i * 8;
        return value >> Math.Min(bytes, 3);
    }

    private static void WriteNumber(BinaryWriter writer, uint value)
    {
        var bytes = value < 1 << 7 ? 1 : value < 1 << 14 ? 2 : value < 1 << 21 ? 3 : 4;
        value = value << Math.Min(bytes, 3) | bytes switch { 1 => 0u, 2 => 1u, 3 => 3u, _ => 7u };
        for (var i = 0; i < bytes; i++) writer.Write((byte)(value >> i * 8));
    }
}
