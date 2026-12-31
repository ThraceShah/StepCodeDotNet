using System.Buffers.Text;
using System.Text;

namespace StepCodeDotNet.Arena;

public unsafe ref partial struct StepReader
{
    internal ReadOnlySpan<byte> rest;
    internal int id;
    internal StepResolveOptions Options;
    internal StepReader(ReadOnlySpan<byte> input, int number = 0) { id = number; rest = input; }

    public static StepReader OpenData(StepArena arena, ReadOnlySpan<byte> input)
    {
        var reader = new StepReader(input) { Arena = arena };
        StepHeader.Parse(ref reader);
        reader.Data();
        return reader;
    }

    public bool FollowedByUnit<T>() where T : unmanaged, IVisitor<T>
    {
        var scan = this;
        scan.Real();
        return scan.Take(',') && scan.Peek() == '#' && Index.TryGetValue(scan.Reference(), out var unit) && unit.Is<T>();
    }

    public readonly FormatException Expected(string what) => new($"Expected {what} in instance #{id}.");

    internal static void Skip(ref ReadOnlySpan<byte> input)
    {
        while (!input.IsEmpty)
        {
            if ((char)input[0] is ' ' or '\t' or '\n' or '\r') { input = input[1..]; continue; }
            if (input.StartsWith(@"\N\"u8) || input.StartsWith(@"\F\"u8))
            {
                input = input[3..];
                continue;
            }
            if (!input.StartsWith("/*"u8)) break;
            int end = input[2..].IndexOf("*/"u8);
            if (end < 0) throw new FormatException("Unterminated STEP comment.");
            input = input[(end + 4)..];
        }
    }

    public char Peek()
    {
        if (!rest.IsEmpty && (char)rest[0] is <= ' ' or '/' or '\\') Skip(ref rest);
        return rest.IsEmpty ? '\0' : (char)rest[0];
    }

    public bool Take(char c)
    {
        if (Peek() != c || rest.IsEmpty) return false;
        rest = rest[1..];
        return true;
    }

    public void Require(char c)
    {
        if (!Take(c)) throw Expected($"'{c}'");
    }

    public bool Missing(out char token)
    {
        token = Peek();
        if (token is not ('$' or '*')) return false;
        rest = rest[1..];
        return true;
    }

    internal bool Section(ReadOnlySpan<byte> name)
    {
        if (!rest.StartsWith(name)) return false;
        rest = rest[name.Length..];
        return Take(';') || (name.SequenceEqual("DATA"u8) && Take('('));
    }

    internal int Header()
    {
        Require('#');
        id = ReadId();
        Require('=');
        return id;
    }

    private int ReadId()
    {
        if (rest.IsEmpty || !char.IsAsciiDigit((char)rest[0]) ||
            !Utf8Parser.TryParse(rest, out int value, out int length)) throw Expected("instance number");
        rest = rest[length..];
        return value;
    }

    public int Reference()
    {
        Require('#');
        return ReadId();
    }

    public bool OpenType(ReadOnlySpan<byte> expected)
    {
        char c = Peek();
        if (!char.IsAsciiLetter(c) && c != '_') return false;
        if (!Ascii.EqualsIgnoreCase(Name(), expected)) throw Expected(Encoding.ASCII.GetString(expected));
        Require('(');
        return true;
    }

    // Dispatch is followed by a full ASCII match, including on collisions.
    public static uint Key(ReadOnlySpan<byte> name)
    {
        uint hash = 2166136261;
        foreach (byte b in name) hash = unchecked((hash ^ (uint)(b | 32)) * 16777619);
        return hash;
    }

    public ReadOnlySpan<byte> Name()
    {
        Peek();
        return Keyword();
    }

    private ReadOnlySpan<byte> Keyword()
    {
        int i = rest.StartsWith("!"u8) ? 1 : 0;
        if (i >= rest.Length || !(char.IsAsciiLetter((char)rest[i]) || rest[i] == '_'))
            throw Expected("keyword");
        while (i < rest.Length && (char.IsAsciiLetterOrDigit((char)rest[i]) || rest[i] == '_')) i++;
        var name = rest[..i];
        rest = rest[i..];
        return name;
    }

    public ReadOnlySpan<byte> EnumName()
    {
        Require('.');
        var name = Keyword();
        if (!rest.StartsWith("."u8)) throw Expected("closing enumeration dot");
        rest = rest[1..];
        return name;
    }

    public bool Boolean()
    {
        var name = EnumName();
        if (name.SequenceEqual("T"u8)) return true;
        if (name.SequenceEqual("F"u8)) return false;
        throw Expected("boolean");
    }

    public LOGICAL Logical()
    {
        var name = EnumName();
        if (name.SequenceEqual("T"u8)) return LOGICAL.TRUE;
        if (name.SequenceEqual("F"u8)) return LOGICAL.FALSE;
        if (name.SequenceEqual("U"u8)) return LOGICAL.UNKNOWN;
        throw Expected("logical");
    }

    public bool IsEnum(ReadOnlySpan<byte> name)
    {
        var scan = this;
        return scan.Peek() == '.' && Ascii.EqualsIgnoreCase(scan.EnumName(), name);
    }

    public bool IsInteger()
    {
        Peek();
        return Utf8Parser.TryParse(rest, out long _, out int n) && n < rest.Length && rest[n] != 46;
    }

    public long Integer()
    {
        Peek();
        if (!Utf8Parser.TryParse(rest, out long n, out int length)) throw Expected("integer");
        rest = rest[length..];
        return n;
    }

    public double Real() => Number(out _);

    private double Number(out bool real)
    {
        Peek();
        int i = !rest.IsEmpty && (char)rest[0] is '+' or '-' ? 1 : 0;
        int start = i;
        while (i < rest.Length && char.IsAsciiDigit((char)rest[i])) i++;
        if (i == start) throw Expected("number");
        real = i < rest.Length && rest[i] == '.';
        if (!real && i - start <= 9) return Integer();
        // The writer emits integral REALs with a trailing dot. At a parameter
        // delimiter up to nine digits fit exactly, including signed zero.
        if (real && i - start <= 9 && i + 1 < rest.Length && (char)rest[i + 1] is ',' or ')')
        {
            int magnitude = 0;
            for (int j = start; j < i; j++) magnitude = magnitude * 10 + (rest[j] - '0');
            double result = rest[0] == '-' ? -(double)magnitude : magnitude;
            rest = rest[(i + 1)..];
            return result;
        }
        // Utf8Parser consumes a decimal fraction and exponent. The enclosing
        // delimiter check rejects trailing garbage and incomplete exponents.
        if (!Utf8Parser.TryParse(rest, out double value, out int length) || !double.IsFinite(value))
            throw Expected("finite real");
        rest = rest[length..];
        return value;
    }

    internal void SkipGroup()
    {
        Require('(');
        int depth = 1;
        while (depth > 0)
        {
            int next = rest.IndexOfAny("()'/"u8);
            if (next < 0) throw Expected("closing parenthesis");
            rest = rest[next..];
            switch ((char)rest[0])
            {
                case '(' : depth++; break;
                case ')' : depth--; break;
                case '\'': Quoted(); continue;
                case '/' when rest.StartsWith("/*"u8): Skip(ref rest); continue;
            }
            rest = rest[1..];
        }
    }

    private ReadOnlySpan<byte> Quoted()
    {
        Require('\'');
        int i = 0;
        while (true)
        {
            int end = rest[i..].IndexOfAny((byte)'\'', (byte)'\\');
            if (end < 0) throw Expected("closing apostrophe");
            i += end;
            if (rest[i] == '\\')
            {
                int skip = rest[i..].StartsWith(@"\S\"u8) ? 4 :
                    rest[i..].StartsWith(@"\\"u8) ? 2 :
                    rest.Length - i >= 3 && rest[i+2] == '\\' ? 3 : 4;
                if (i > rest.Length - skip) throw Expected("escape");
                i += skip;
                continue;
            }
            i++;
            if (i == rest.Length || rest[i] != '\'') break;
            i++;
        }
        var text = rest[..(i-1)];
        rest = rest[i..];
        return text;
    }

    internal EntityIndex Index;
    public StepArena Arena;
    public StepEntityRef Entity<T>() where T : unmanaged, IVisitor<T>
    {
        var e = BoundReference();
        if (!e.Is<T>())
        {
            if (!Compatible) throw Expected("compatible reference");
            Notice(ResolutionKind.RelaxedReference, typeof(T).Name);
        }
        return e;
    }

    // Count immediate elements without materializing a managed list.
    public int OpenArray()
    {
        Require('(');
        var scan = this;
        if (scan.Peek() == ')') return 0;
        int count = 1;
        while (true)
        {
            int i = scan.rest.IndexOfAny(",()'/"u8);
            if (i < 0) throw Expected("array end");
            scan.rest = scan.rest[i..];
            switch ((char)scan.rest[0])
            {
                case ')': return count;
                case '(': scan.SkipGroup(); break;
                case '\'': scan.Quoted(); break;
                case '/':
                    if (!scan.rest.StartsWith("/*"u8)) throw Expected("comment");
                    Skip(ref scan.rest);
                    break;
                default: count++; scan.rest = scan.rest[1..]; break;
            }
        }
    }

    internal static bool ValidBinary(ReadOnlySpan<byte> value)
    {
        if (value.IsEmpty || value[0] is < 48 or > 51) return false;
        if (value.Length == 1) return value[0] == 48;
        foreach (byte b in value[1..]) if (!char.IsAsciiHexDigit((char)b)) return false;
        Utf8Parser.TryParse(value[1..2], out byte first, out _, 'X');
        return first < (16 >> (value[0] - 48));
    }

    public ArenaString Binary()
    {
        Require('"');
        int n = rest.IndexOf((byte)'"');
        if (n < 1 || !ValidBinary(rest[..n])) throw Expected("binary");
        var value = Arena.Copy(rest[..n]);
        rest = rest[(n+1)..];
        return value;
    }

    public ArenaString Text()
    {
        var s = Quoted();
        if (s.IndexOfAny((byte)'\'', (byte)'\\') < 0) return Arena.Copy(s);
        var buf = Arena.Array<byte>(s.Length);
        int n = 0;
        Encoding page = Encoding.Latin1;
        Span<byte> shifted = stackalloc byte[1];
        Span<char> character = stackalloc char[1];
        while (!s.IsEmpty)
        {
            if (s.StartsWith("''"u8) || s.StartsWith(@"\\"u8))
            {
                buf[n++] = s[0];
                s = s[2..];
            }
            else if (s.StartsWith(@"\S\"u8))
            {
                if (s.Length < 4 || s[3] is < 32 or > 126) throw Expected("shift character");
                shifted[0] = (byte)(128 + s[3]);
                page.GetChars(shifted, character);
                n += new Rune(character[0]).EncodeToUtf8(buf.Span[n..]);
                s = s[4..];
            }
            else if (s.Length >= 4 && s.StartsWith(@"\P"u8) && s[2] is >= 65 and <= 73 && s[3] == 92)
            {
                page = s[2] == 65 ? Encoding.Latin1 :
                    CodePagesEncodingProvider.Instance.GetEncoding(28591 + s[2] - 65) ?? throw Expected("ISO 8859 page");
                s = s[4..];
            }
            else if (s[0] != '\\') { buf[n++] = s[0]; s = s[1..]; }
            else if (s.StartsWith(@"\N\"u8) || s.StartsWith(@"\F\"u8)) s = s[3..];
            else if (s.StartsWith(@"\X\"u8) || s.StartsWith(@"\X2\"u8) || s.StartsWith(@"\X4\"u8))
            {
                int width = s[2] == '\\' ? 2 : s[2] == '2' ? 4 : 8;
                s = s[(width == 2 ? 3 : 4)..];
                do
                {
                    if (s.Length < width || !Utf8Parser.TryParse(s[..width], out int code, out int len, 'X')
                        || len != width || !Rune.TryCreate(code, out var rune)) throw Expected("Unicode scalar");
                    n += rune.EncodeToUtf8(buf.Span[n..]);
                    s = s[width..];
                } while (width != 2 && !s.StartsWith(@"\X0\"u8));
                if (width != 2) s = s[4..];
            }
            else throw Expected("string escape");
        }
        return new(buf.Ptr, n);
    }

    internal void ExpectSection(ReadOnlySpan<byte> name)
    {
        Peek();
        if (!rest.StartsWith(name)) throw Expected(Encoding.ASCII.GetString(name));
        rest = rest[name.Length..];
        Require(';');
    }

    internal void Data()
    {
        Peek();
        if (!rest.StartsWith("DATA"u8)) throw Expected("DATA");
        rest = rest[4..];
        if (Peek() == '(') SkipGroup();
        Require(';');
    }
}
