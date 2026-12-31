using System.IO.MemoryMappedFiles;
using System.Text;

namespace StepCodeDotNet.Arena;

// The mapping is borrowed only during resolution. No view into it escapes.
internal unsafe sealed class MappedInput : IDisposable
{
    private readonly MemoryMappedFile file;
    private readonly MemoryMappedViewAccessor view;
    private byte* address;
    public long Length => view.Capacity;
    public byte* Address => address + view.PointerOffset;

    public MappedInput(FileStream input)
    {
        if (input.Length == 0) throw new FormatException("Empty STEP file");
        file = MemoryMappedFile.CreateFromFile(input, null, 0, MemoryMappedFileAccess.Read,
            HandleInheritability.None, leaveOpen: true);
        try
        {
            view = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            view.SafeMemoryMappedViewHandle.AcquirePointer(ref address);
        }
        catch { view?.Dispose(); file.Dispose(); throw; }
    }

    public void Dispose()
    {
        view.SafeMemoryMappedViewHandle.ReleasePointer();
        view.Dispose();
        file.Dispose();
    }
}

public sealed class StepHeader
{
    public string[] Description { get; set; } = [""];
    public string ImplementationLevel { get; set; } = "2;1";
    public string Name { get; set; } = "";
    public string Timestamp { get; set; } = "1970-01-01T00:00:00";
    public string[] Authors { get; set; } = [""];
    public string[] Organizations { get; set; } = [""];
    public string PreprocessorVersion { get; set; } = "";
    public string OriginatingSystem { get; set; } = "";
    public string Authorization { get; set; } = "";
    public string[] Schemas { get; set; } = [];
    public List<byte[]> ExtraRecords { get; } = [];

    public string ApplicationProtocol => Schemas.Length != 1 ? null :
        Schemas[0].Split('{')[0].Trim().TrimEnd('.').ToUpperInvariant() switch
        {
            "CONFIG_CONTROL_DESIGN" => "AP203e1",
            "CONFIGURATION_CONTROL_3D_DESIGN_ED2_MIM_LF" or
            "AP203_CONFIGURATION_CONTROLLED_3D_DESIGN_OF_MECHANICAL_PARTS_AND_ASSEMBLIES_MIM_LF" => "AP203e2",
            "AUTOMOTIVE_DESIGN" or "AUTOMOTIVE_DESIGN_CC1" or "AUTOMOTIVE_DESIGN_CC2" or
            "AUTOMOTIVE_DESIGN_CC02" or "AUTOMOTIVE_DESIGN_CC04" or "AUTOMOTIVE_DESIGN_CC6" or "AP214IS" => "AP214",
            "AP242_MANAGED_MODEL_BASED_3D_ENGINEERING_MIM_LF" => "AP242",
            _ => null
        };

    public static unsafe StepHeader Read(string path)
    {
        using var input = File.OpenRead(path);
        using var file = new MappedInput(input);
        return Read(new ReadOnlySpan<byte>(file.Address, (int)Math.Min(file.Length, int.MaxValue)));
    }

    public static StepHeader Read(ReadOnlySpan<byte> input)
    {
        using var arena = new StepArena(4096);
        var reader = new StepReader(input) { Arena = arena };
        return Parse(ref reader) ?? throw reader.Expected("HEADER");
    }

    internal static StepHeader Parse(ref StepReader r)
    {
        if (r.rest.StartsWith(Encoding.UTF8.Preamble)) r.rest = r.rest[3..];
        r.Peek();
        if (r.rest.StartsWith("DATA"u8)) return null;
        if (r.rest.StartsWith("ISO-10303-21"u8)) r.ExpectSection("ISO-10303-21"u8);
        r.ExpectSection("HEADER"u8);
        r.Peek();
        if (r.Section("ENDSEC"u8)) return null; // DATA excerpts
        var h = new StepHeader();
        if (!r.OpenType("FILE_DESCRIPTION"u8)) throw r.Expected("FILE_DESCRIPTION");
        h.Description = Strings(ref r);
        h.ImplementationLevel = Next(ref r);
        r.Require(')'); r.Require(';');
        if (!r.OpenType("FILE_NAME"u8)) throw r.Expected("FILE_NAME");
        h.Name = r.Text().ToString();
        h.Timestamp = Next(ref r);
        r.Require(','); h.Authors = Strings(ref r);
        r.Require(','); h.Organizations = Strings(ref r);
        h.PreprocessorVersion = Next(ref r);
        h.OriginatingSystem = Next(ref r);
        r.Require(','); h.Authorization = r.Take('$') ? null : r.Text().ToString();
        r.Require(')'); r.Require(';');
        if (!r.OpenType("FILE_SCHEMA"u8)) throw r.Expected("FILE_SCHEMA");
        h.Schemas = Strings(ref r);
        r.Require(')'); r.Require(';');
        while (r.Peek() != 0 && !r.rest.StartsWith("ENDSEC"u8))
        {
            var start = r.rest;
            r.Name(); r.SkipGroup(); r.Require(';');
            h.ExtraRecords.Add(start[..^r.rest.Length].ToArray());
        }
        r.ExpectSection("ENDSEC"u8);
        return h;

        static string Next(ref StepReader r) { r.Require(','); return r.Text().ToString(); }
        static string[] Strings(ref StepReader r)
        {
            r.Require('(');
            List<string> values = [];
            do values.Add(r.Text().ToString()); while (r.Take(','));
            r.Require(')');
            return [.. values];
        }
    }

    internal void Write(ref StepWriter w)
    {
        using var a = new StepArena(4096);
        w.Raw("ISO-10303-21;\nHEADER;\nFILE_DESCRIPTION("u8);
        Strings(ref w, Description); Next(ref w, ImplementationLevel);
        w.Raw(");\nFILE_NAME("u8);
        w.Text(a.Text(Name)); Next(ref w, Timestamp);
        w.Raw(","u8); Strings(ref w, Authors);
        w.Raw(","u8); Strings(ref w, Organizations);
        Next(ref w, PreprocessorVersion); Next(ref w, OriginatingSystem); if (Authorization == null) w.Raw(",$"u8); else Next(ref w, Authorization);
        w.Raw(");\nFILE_SCHEMA("u8); Strings(ref w, Schemas); w.Raw(");\n"u8);
        foreach (var record in ExtraRecords) { w.Raw(record); w.Raw("\n"u8); }
        w.Raw("ENDSEC;\nDATA;\n"u8);

        void Next(ref StepWriter writer, string text) { writer.Raw(","u8); writer.Text(a.Text(text)); }
        void Strings(ref StepWriter writer, string[] values)
        {
            if (values.Length == 0) throw new InvalidOperationException("Empty header list");
            writer.Raw("("u8); writer.Text(a.Text(values[0]));
            for (int i = 1; i < values.Length; i++) Next(ref writer, values[i]);
            writer.Raw(")"u8);
        }
    }
}
