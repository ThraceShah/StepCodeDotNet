using System.Text;

namespace StepCodeDotNet.Base;

// Per-document, bounded, direct-mapped caches. Collisions just evict a slot.
// Only immutable leaves and ASCII keywords may be shared across records.
internal sealed class SyntaxCache
{
    private readonly string[] names = new string[512];
    private RefExpress[] references;
    private HashSet<string> parts;

    public HashSet<string> BeginParts()
    {
        parts ??= new(StringComparer.OrdinalIgnoreCase);
        parts.Clear();
        return parts;
    }

    public string Name(ReadOnlySpan<byte> key)
    {
        ref var slot = ref names[StepReader.Key(key) % (uint)names.Length];
        if (slot == null || !Ascii.Equals(key, slot)) slot = Encoding.ASCII.GetString(key);
        return slot;
    }

    public RefExpress Reference(int id)
    {
        references ??= new RefExpress[4096];
        ref var slot = ref references[id % references.Length];
        if (slot?.RefLineNumber != id) slot = new(id);
        return slot;
    }
}
