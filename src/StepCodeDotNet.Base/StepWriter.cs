using System.Buffers;
using System.Buffers.Text;
using System.Runtime.CompilerServices;
using System.Text;

namespace StepCodeDotNet.Base;

public ref partial struct StepWriter
{
    private readonly IBufferWriter<byte> output;
    private Span<byte> buffer;
    private int used;
    private StepDocument document;
    private Graph graph;
    private int current;

    public StepWriter(IBufferWriter<byte> output) =>
        this.output = output ?? throw new ArgumentNullException(nameof(output));

    public void Flush()
    {
        if (used > 0) output.Advance(used);
        used = 0;
        buffer = default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Span<byte> Reserve(int size)
    {
        if (buffer.Length - used < size)
        {
            Flush();
            buffer = output.GetSpan(Math.Max(4096, size));
        }
        return buffer[used..];
    }

    public void Raw(scoped ReadOnlySpan<byte> token)
    {
        if (Discovering) return;
        token.CopyTo(Reserve(token.Length));
        used += token.Length;
    }

    private void Byte(byte value)
    {
        Reserve(1)[0] = value;
        used++;
    }

    public void Integer(int value)
    {
        Utf8Formatter.TryFormat(value, Reserve(11), out int length);
        used += length;
    }

    public void Real(double value)
    {
        // Keep the sign of -0.0 and retain REAL syntax for integral values.
        int whole = unchecked((int)value);
        if (value == whole && (whole != 0 || !double.IsNegative(value)))
        {
            Integer(whole);
            Byte((byte)'.');
            return;
        }
        if (!double.IsFinite(value)) throw Invalid("Non-finite real");
        var target = Reserve(32);
        Utf8Formatter.TryFormat(value, target, out int length);
        if (!target[..length].Contains((byte)'.'))
        {
            int e = target[..length].IndexOf((byte)'E');
            if (e < 0) e = length;
            target[e..length].CopyTo(target[(e+1)..]);
            target[e] = (byte)'.';
            length++;
        }
        used += length;
    }

    public void Boolean(bool value) => Raw(value ? ".T."u8 : ".F."u8);

    public void Logical(LOGICAL value)
    {
        if (value == LOGICAL.UNKNOWN) Raw(".U."u8);
        else if (value is LOGICAL.TRUE or LOGICAL.FALSE) Boolean(value == LOGICAL.TRUE);
        else throw Invalid("Invalid logical");
    }

    public void Binary(string digits)
    {
        new StepReader(default, current).ValidateBinary(digits);
        Byte((byte)'"');
        Ascii.FromUtf16(digits, Reserve(digits.Length), out int length);
        used += length;
        Byte((byte)'"');
    }

    public void Text(string text)
    {
        if (text == null) throw Invalid("Null string");
        Byte((byte)'\'');
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is >= ' ' and <= '~')
            {
                if (c is '\'' or '\\') Byte((byte)c);
                Byte((byte)c);
                continue;
            }
            if (!Rune.TryGetRuneAt(text, i, out var rune)) throw Invalid("Invalid UTF-16");
            i += rune.Utf16SequenceLength - 1;
            Raw(rune.IsBmp ? @"\X2\"u8 : @"\X4\"u8);
            Utf8Formatter.TryFormat(rune.Value, Reserve(8), out int n, new('X', rune.IsBmp ? (byte)4 : (byte)8));
            used += n;
            Raw(@"\X0\"u8);
        }
        Byte((byte)'\'');
    }

    private FormatException Invalid(string reason) => new($"{reason} in instance #{current}.");

    private void Strings(string[] values)
    {
        if (values is not { Length: > 0 }) throw Invalid("Empty header list");
        Byte((byte)'(');
        for (int i = 0; i < values.Length; i++)
        {
            if (i != 0) Byte((byte)',');
            Text(values[i]);
        }
        Byte((byte)')');
    }

    private void Begin(StepHeader h)
    {
        Raw("ISO-10303-21;\nHEADER;\nFILE_DESCRIPTION("u8);
        Strings(h.Description);
        Byte((byte)',');
        Text(h.ImplementationLevel);
        Raw(");\nFILE_NAME("u8);
        Text(h.Name);
        Byte((byte)',');
        Text(h.Timestamp);
        Byte((byte)',');
        Strings(h.Author);
        Byte((byte)',');
        Strings(h.Organization);
        Byte((byte)',');
        Text(h.PreprocessorVersion);
        Byte((byte)',');
        Text(h.OriginatingSystem);
        Byte((byte)',');
        if (h.Authorization == null) Raw("$"u8);
        else Text(h.Authorization);
        Raw(");\nFILE_SCHEMA("u8);
        Strings(h.Schemas);
        Raw(");\nENDSEC;\nDATA;\n"u8);
    }

    private void End()
    {
        Raw("ENDSEC;\nEND-ISO-10303-21;\n"u8);
        Flush();
    }

    private void StartLine(int id)
    {
        current = id;
        if (id <= 0) throw Invalid("Expected positive instance number");
        Byte((byte)'#');
        Integer(id);
        Byte((byte)'=');
    }

    public static void Write(IBufferWriter<byte> target, StepDocument doc, StepHeader header = null)
    {
        var w = new StepWriter(target) { document = doc };
        w.Begin(header ?? doc.Header);
        for (int i = 0; i < doc.Instances.Count; i++) w.Line(doc.Instances[i]);
        w.End();
    }

    public static void Write(Stream target, StepDocument doc, StepHeader header = null)
    {
        using var sink = new StreamSink(target);
        Write(sink, doc, header);
    }

    public static void Write(string path, StepDocument doc, StepHeader header = null)
    {
        using var file = File.Create(path);
        Write(file, doc, header);
    }

    public void Line(LineExpress line)
    {
        StartLine(line.LineNumber);
        if (line.Body is EntityExpress entity) Record(entity);
        else if (line.Body is ComplexExpress complex && complex.Parts.Count > 0)
        {
            Byte((byte)'(');
            for (int i = 0; i < complex.Parts.Count; i++)
            {
                var part = complex.Parts[i];
                for (int j = 0; j < i; j++)
                    if (string.Equals(part.EntityName, complex.Parts[j].EntityName, StringComparison.OrdinalIgnoreCase))
                        throw Invalid("Duplicate partial record");
                Record(part);
            }
            Byte((byte)')');
        }
        else throw Invalid("Expected entity or complex");
        Raw(";\n"u8);
    }

    private void Keyword(string name)
    {
        if (string.IsNullOrEmpty(name)) throw Invalid("Empty keyword");
        var span = Reserve(name.Length);
        int first = name[0] == '!' ? 1 : 0;
        if (first == name.Length) throw Invalid("Empty keyword");
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (i >= first && c != '_' && !char.IsAsciiLetter(c) && !(i > first && char.IsAsciiDigit(c)))
                throw Invalid($"Invalid keyword {name}");
            span[i] = (byte)c;
        }
        used += name.Length;
    }

    private void Record(EntityExpress entity)
    {
        Keyword(entity.EntityName);
        Parameters(entity.Args);
    }

    private void Parameters(IExpress[] args)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        Byte((byte)'(');
        for (int i = 0; i < args.Length; i++)
        {
            if (i != 0) Byte((byte)',');
            Parameter(args[i]);
        }
        Byte((byte)')');
    }

    public void Parameter(IExpress value)
    {
        switch (value)
        {
            case DollarExpress: Byte((byte)'$'); break;
            case AsteriskExpress: Byte((byte)'*'); break;
            case BooleanExpress b: Boolean(b.Value); break;
            case EnumExpress e: Byte((byte)'.'); Keyword(e.Value); Byte((byte)'.'); break;
            case StringExpress s: Text(s.Value); break;
            case BinaryExpress b: Binary(b.Value); break;
            case RealExpress r: Real(r.Value); break;
            case IntegerExpress i: Integer(i.Value); break;
            case RefExpress r:
                if (r.RefLineNumber <= 0 || document != null && !document.TryResolve(r, out _))
                    throw Invalid($"Unresolved reference #{r.RefLineNumber}");
                Byte((byte)'#');
                Integer(r.RefLineNumber);
                break;
            case ListExpress list: Parameters(list.ExpressList); break;
            case EntityExpress { Args.Length: 1 } typed: Record(typed); break;
            default: throw Invalid("Invalid parameter");
        }
    }

    private sealed class StreamSink(Stream stream) : IBufferWriter<byte>, IDisposable
    {
        private byte[] bytes = ArrayPool<byte>.Shared.Rent(65536);
        public void Advance(int count) => stream.Write(bytes.AsSpan(0, count));
        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            if (sizeHint > bytes.Length)
            {
                var next = ArrayPool<byte>.Shared.Rent(sizeHint);
                ArrayPool<byte>.Shared.Return(bytes);
                bytes = next;
            }
            return bytes;
        }
        public Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;
        public void Dispose() => ArrayPool<byte>.Shared.Return(bytes);
    }
}
