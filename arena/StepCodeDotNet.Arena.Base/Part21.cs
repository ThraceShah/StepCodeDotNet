using System.Text;
using System.Buffers;

namespace StepCodeDotNet.Arena;

public interface ISchema
{
    static abstract Redeclaration[] Redeclarations { get; }
    static abstract string Check(StepEntityRef e, ushort kind, bool combination);
    static abstract InverseAttribute[] Inverses { get; }
    static abstract bool IsExtension(ushort kind);
    static abstract ushort Id { get; }
    static abstract ReadOnlySpan<byte> Name { get; }
    static abstract StepEntityRef Allocate(StepArena arena, int id, ReadOnlySpan<byte> name, bool local);
    static abstract void Read(ref StepReader reader, StepEntityRef root, StepEntityRef part);
    static abstract void Write(ref StepWriter writer, StepEntityRef part, bool local);
}

public static unsafe partial class Part21<S> where S : ISchema
{
    public static StepEntityRef[] Resolve(StepArena arena, string path) => Resolve(arena, path, out _);

    public static StepEntityRef[] Resolve(StepArena arena, string path, out StepHeader header, StepResolveOptions options = null)
    {
        using var stream = File.OpenRead(path);
        return Resolve(arena, stream, out header, options);
    }

    // Leave the caller's stream open. A forward-only source needs a seekable
    // backing store for the second pass, bounded by disk rather than managed RAM.
    public static StepEntityRef[] Resolve(StepArena arena, Stream input, out StepHeader header, StepResolveOptions options = null)
    {
        if (input is FileStream fs && fs.CanSeek)
        {
            if (fs.Position >= fs.Length) throw new FormatException("Empty STEP stream");
            using var file = new MappedInput(fs);
            var result = Resolve(arena, file.Address + fs.Position, file.Length - fs.Position, out header, options);
            fs.Position = file.Length;
            return result;
        }
        if (input is MemoryStream memory && memory.TryGetBuffer(out var segment))
        {
            if (memory.Position >= memory.Length) throw new FormatException("Empty STEP stream");
            var result = Resolve(arena, segment.AsSpan((int)memory.Position), out header, options);
            memory.Position = memory.Length;
            return result;
        }
        using var temporary = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose);
        input.CopyTo(temporary);
        temporary.Position = 0;
        return Resolve(arena, temporary, out header, options);
    }

    public static StepEntityRef[] Resolve(StepArena arena, ReadOnlySpan<byte> input) => Resolve(arena, input, out _);

    public static StepEntityRef[] Resolve(StepArena arena, ReadOnlySpan<byte> input, out StepHeader header, StepResolveOptions options = null)
    {
        fixed (byte* start = input) return Resolve(arena, start, input.Length, out header, options);
    }

    // Advance a span window at record boundaries. Offsets remain 64 bit on both passes.
    private static void Window(ref StepReader r, byte* start, long length, ref long end)
    {
        if (end == length || r.rest.Length > int.MaxValue / 2) return;
        long offset = end - r.rest.Length;
        end = Math.Min(length, offset + int.MaxValue);
        r.rest = new(start + offset, (int)(end - offset));
    }

    private static StepEntityRef[] Resolve(StepArena arena, byte* start, long length, out StepHeader header, StepResolveOptions options = null)
    {
        using var index = new EntityIndex((int)Math.Min(length / 32, 4_194_304));
        long end = 0;
        var r = new StepReader { Index = index, Arena = arena, Options = options };
        Window(ref r, start, length, ref end);
        header = StepHeader.Parse(ref r);
        r.Data();
        var data = r.rest;
        var dataEnd = end;
        List<StepEntityRef> rows = [];
        List<StepEntityRef> parts = [];
        while (true)
        {
            if (r.Peek() != '#')
            {
                r.ExpectSection("ENDSEC"u8);
                r.Peek();
                if (!r.rest.StartsWith("DATA"u8)) break;
                r.Data();
                continue;
            }
            int id = r.Header();
            bool local = r.Take('(');
            parts.Clear();
            do
            {
                var p = r.Allocate<S>(local);
                foreach (var previous in parts)
                    if (previous.Kind == p.Kind && (!p.IsOpaque || Ascii.EqualsIgnoreCase(
                        ((OpaqueRecord*)previous.Raw)->Name.Bytes, ((OpaqueRecord*)p.Raw)->Name.Bytes))) throw r.Expected("unique part");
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
            Window(ref r, start, length, ref end);
        }
        if (header != null || !r.rest.IsEmpty)
        {
            r.ExpectSection("END-ISO-10303-21"u8);
            r.Peek();
            if (!r.rest.IsEmpty || end != length) throw r.Expected("end of exchange file");
        }
        r.rest = data;
        end = dataEnd;
        foreach (var root in rows)
        {
            Window(ref r, start, length, ref end);
            while (r.Peek() != '#')
            {
                r.ExpectSection("ENDSEC"u8);
                r.Data();
            }
            r.Header();
            if (root.IsComplex)
            {
                r.Require('(');
                foreach (var p in root.Parts.Span) ReadPart(ref r, root, p);
                r.Require(')');
            }
            else ReadPart(ref r, root, root);
            if (Check(root, false) is string error)
            {
                if (!r.Compatible) throw r.Expected(error);
                r.Notice(ResolutionKind.Narrowing, error);
            }
            if (options?.ValidateCombinations == true && CombinationError(root) is string violation)
                throw r.Expected(violation);
            r.Require(';');
        }
        return rows.ToArray();
    }

    private static void ReadPart(ref StepReader r, StepEntityRef root, StepEntityRef p)
    {
        if (p.IsOpaque) r.ReadOpaque(p);
        else S.Read(ref r, root, p);
    }

    private static void WritePart(ref StepWriter w, StepEntityRef p, bool local)
    {
        if (!w.Compatible && S.IsExtension(p.Kind)) throw new InvalidOperationException("CAD extension in strict output");
        if (!p.IsOpaque) { S.Write(ref w, p, local); return; }
        if (!w.Compatible) throw new InvalidOperationException("Opaque record in strict output");
        var record = (OpaqueRecord*)p.Raw;
        w.Field = null;
        w.Raw(record->Name.Bytes);
        w.Raw(record->Fragments[0].Bytes);
        for (int i = 0; i < record->References.Length; i++)
        {
            w.Reference(record->References[i]);
            w.Raw(record->Fragments[i+1].Bytes);
        }
    }

    public static void Write(IBufferWriter<byte> output, ReadOnlySpan<StepEntityRef> graph, StepHeader header = null, StepWriteOptions options = null)
    {
        if (options?.IncludeReferences == true) graph = Closure(graph, options.Compatible);
        using var index = new EntityIndex(Math.Min(graph.Length, 4_194_303) + 1);
        var w = new StepWriter(output) { Index = index, Compatible = options?.Compatible == true };
        if (options?.Renumber == true) w.Ids = new(graph.Length);
        foreach (var root in graph)
            if (root.SchemaId != S.Id || (w.Ids != null
                ? !w.Ids.TryAdd((nint)root.Raw, w.Ids.Count + 1)
                : root.LineId <= 0 || !w.Index.TryAdd(root.LineId, root)))
                throw new InvalidOperationException("Expected distinct positive ids in this schema");
        if (header != null) header.Write(ref w);
        else
        {
            w.Raw("ISO-10303-21;\nHEADER;\nFILE_DESCRIPTION((''),'2;1');\nFILE_NAME('','1970-01-01T00:00:00',(''),(''),'','','');\nFILE_SCHEMA(('"u8);
            w.Raw(S.Name);
            w.Raw("'));\nENDSEC;\nDATA;\n"u8);
        }
        foreach (var root in graph)
        {
            if (!w.Compatible && Check(root, false) is string error)
                throw new InvalidOperationException(error);
            if (options?.ValidateCombinations == true && CombinationError(root) is string violation)
                throw new InvalidOperationException(violation);
            w.Raw("#"u8);
            w.Integer(w.Id(root));
            w.Raw("="u8);
            if (root.IsComplex)
            {
                w.Raw("("u8);
                foreach (var p in root.Parts.Span) WritePart(ref w, p, true);
                w.Raw(")"u8);
            }
            else WritePart(ref w, root, false);
            w.Raw(";\n"u8);
        }
        w.Raw("ENDSEC;\nEND-ISO-10303-21;\n"u8);
        w.Flush();
    }
}
