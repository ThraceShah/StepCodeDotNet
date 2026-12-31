using System.Buffers;

namespace StepCodeDotNet.Arena;

public interface ISchema
{
    static abstract ushort Id { get; }
    static abstract ReadOnlySpan<byte> Name { get; }
    static abstract StepEntityRef Allocate(StepArena arena, int id, ReadOnlySpan<byte> name, bool local);
    static abstract void Read(ref StepReader reader, StepEntityRef root, StepEntityRef part);
    static abstract void Write(ref StepWriter writer, StepEntityRef part, bool local);
}

public static unsafe class Part21<S> where S : ISchema
{
    public static StepEntityRef[] Resolve(StepArena arena, string path)
    {
        using var file = File.OpenRead(path);
        int n = checked((int)file.Length);
        var buffer = ArrayPool<byte>.Shared.Rent(n);
        try
        {
            file.ReadExactly(buffer.AsSpan(0, n));
            return Resolve(arena, buffer.AsSpan(0, n));
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    public static StepEntityRef[] Resolve(StepArena arena, ReadOnlySpan<byte> input)
    {
        using var index = new EntityIndex(input.Length / 32);
        var r = new StepReader(input) { Index = index, Arena = arena };
        r.Data();
        var data = r.rest;
        List<StepEntityRef> rows = [];
        List<StepEntityRef> parts = [];
        while (r.Peek() == '#')
        {
            int id = r.Header();
            bool local = r.Take('(');
            parts.Clear();
            do
            {
                var p = S.Allocate(arena, id, r.Name(), local);
                foreach (var previous in parts)
                    if (previous.Kind == p.Kind) throw r.Expected("unique part");
                parts.Add(p);
                r.SkipGroup();
            } while (local && !r.Take(')'));
            r.Require(';');
            var root = parts[0];
            if (local)
            {
                var c = arena.Alloc<ComplexRoot>();
                c->Header = StepRawHeader.Create(id, 0, S.Id);
                c->Parts = arena.Array<StepEntityRef>(parts.Count);
                parts.CopyTo(c->Parts.Span);
                root = new(c);
            }
            if (id <= 0 || !r.Index.TryAdd(id, root)) throw r.Expected("unique positive id");
            rows.Add(root);
        }
        if (!r.Section("ENDSEC"u8)) throw r.Expected("ENDSEC;");
        r.rest = data;
        foreach (var root in rows)
        {
            r.Header();
            if (root.IsComplex)
            {
                r.Require('(');
                foreach (var p in root.Parts.Span) S.Read(ref r, root, p);
                r.Require(')');
            }
            else S.Read(ref r, root, root);
            r.Require(';');
        }
        return rows.ToArray();
    }

    public static void Write(IBufferWriter<byte> output, ReadOnlySpan<StepEntityRef> graph)
    {
        using var index = new EntityIndex(Math.Min(graph.Length, 4_194_303) + 1);
        var w = new StepWriter(output) { Index = index };
        foreach (var root in graph)
            if (root.SchemaId != S.Id || root.LineId <= 0 || !w.Index.TryAdd(root.LineId, root))
                throw new InvalidOperationException("Expected distinct positive ids in this schema");
        w.Raw("ISO-10303-21;\nHEADER;\nFILE_DESCRIPTION((''),'2;1');\nFILE_NAME('','1970-01-01T00:00:00',(''),(''),'','','');\nFILE_SCHEMA(('"u8);
        w.Raw(S.Name);
        w.Raw("'));\nENDSEC;\nDATA;\n"u8);
        foreach (var root in graph)
        {
            w.Raw("#"u8);
            w.Integer(root.LineId);
            w.Raw("="u8);
            if (root.IsComplex)
            {
                w.Raw("("u8);
                foreach (var p in root.Parts.Span) S.Write(ref w, p, true);
                w.Raw(")"u8);
            }
            else S.Write(ref w, root, false);
            w.Raw(";\n"u8);
        }
        w.Raw("ENDSEC;\nEND-ISO-10303-21;\n"u8);
        w.Flush();
    }
}
