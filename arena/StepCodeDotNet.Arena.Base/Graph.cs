using System.Buffers;

namespace StepCodeDotNet.Arena;

public sealed record StepWriteOptions(bool Renumber = false, bool IncludeReferences = false, bool Compatible = false, bool ValidateCombinations = false);
public sealed record InverseAttribute(string Owner, string Name, string Source, string Attribute,
    Func<StepEntityRef, bool> AcceptsTarget, Func<StepEntityRef, bool> AcceptsSource);

public static unsafe partial class Part21<S> where S : ISchema
{
    // Reuse generated codecs to follow even nested aggregate/SELECT edges in field order.
    private static void Visit(StepEntityRef root, ArrayBufferWriter<byte> scratch,
        Action<string, StepEntityRef> edge, bool compatible)
    {
        if (root.SchemaId != S.Id) throw new InvalidOperationException("Wrong schema");
        scratch.Clear();
        var writer = new StepWriter(scratch) { Edge = edge, Compatible = compatible };
        if (root.IsComplex)
            foreach (var part in root.Parts.Span) WritePart(ref writer, part, true);
        else WritePart(ref writer, root, false);
    }

    public static StepEntityRef[] Closure(ReadOnlySpan<StepEntityRef> roots, bool compatible = false)
    {
        HashSet<nint> seen = [];
        List<StepEntityRef> result = [];
        void Add(string field, StepEntityRef entity)
        {
            if (seen.Add((nint)entity.Raw)) result.Add(entity);
        }
        foreach (var root in roots) Add(null, root);
        var scratch = new ArrayBufferWriter<byte>();
        Action<string, StepEntityRef> follow = Add;
        for (int i = 0; i < result.Count; i++) Visit(result[i], scratch, follow, compatible);
        return [.. result];
    }

    public static StepEntityRef[] Referrers(ReadOnlySpan<StepEntityRef> graph, StepEntityRef target,
        string inverse = null)
    {
        var rules = inverse == null ? null : S.Inverses.Where(x =>
            x.Name.Equals(inverse, StringComparison.OrdinalIgnoreCase) && x.AcceptsTarget(target)).ToArray();
        if (rules?.Length == 0) throw new ArgumentException("Unknown inverse for target", nameof(inverse));
        List<StepEntityRef> result = [];
        var scratch = new ArrayBufferWriter<byte>();
        StepEntityRef source = default;
        bool matched = false;
        void Follow(string field, StepEntityRef reference)
        {
            if (matched || reference.Raw != target.Raw) return;
            if (rules != null && !rules.Any(x => x.Attribute == field && x.AcceptsSource(source))) return;
            matched = true;
            result.Add(source);
        }
        Action<string, StepEntityRef> follow = Follow;
        foreach (var root in graph)
        {
            source = root;
            matched = false;
            Visit(root, scratch, follow, true);
        }
        return [.. result];
    }
}
