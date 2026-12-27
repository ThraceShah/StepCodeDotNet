using System.Buffers.Text;
using System.Text;

namespace StepCodeDotNet.Base;

// One cursor shared by the syntax visitor and generated field decoders.
public ref struct StepReader
{
    internal ReadOnlySpan<byte> rest;
    internal int id;
    internal StepReader(ReadOnlySpan<byte> input, int number = 0) { id = number; rest = input; }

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

    public int Integer()
    {
        Peek();
        if (!Utf8Parser.TryParse(rest, out int n, out int length)) throw Expected("integer");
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
        if (!real) return Integer();
        // The writer emits integral REALs with a trailing dot. At a parameter
        // delimiter up to nine digits fit exactly, including signed zero.
        if (i - start <= 9 && i + 1 < rest.Length && (char)rest[i + 1] is ',' or ')')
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
            int end = rest[i..].IndexOf((byte)'\'');
            if (end < 0) throw Expected("closing apostrophe");
            i += end + 1;
            if (i == rest.Length || rest[i] != '\'') break;
            i++;
        }
        var text = rest[..(i-1)];
        rest = rest[i..];
        return text;
    }

    public string Text() => ReadText(true);

    private string ReadText(bool capture)
    {
        var text = Quoted();
        if (text.Contains((byte)'\\')) return StepString.Decode(Encoding.UTF8.GetString(text), id);
        return capture ? Encoding.UTF8.GetString(text).Replace("''", "'") : null;
    }

    public string Binary()
    {
        Require('"');
        int end = rest.IndexOf((byte)'"');
        if (end < 0) throw Expected("closing binary quote");
        string digits = Encoding.UTF8.GetString(rest[..end]).Replace(@"\N\", "").Replace(@"\F\", "");
        ValidateBinary(digits);
        rest = rest[(end+1)..];
        return digits;
    }

    internal readonly void ValidateBinary(string digits)
    {
        if (string.IsNullOrEmpty(digits) || digits[0] is < '0' or > '3') throw Expected("binary literal");
        foreach (char digit in digits.AsSpan(1))
            if (!char.IsAsciiHexDigitUpper(digit)) throw Expected("hexadecimal digit");
        int padding = digits[0] - '0';
        if (padding != 0 && (digits.Length == 1 || digits[1] >= '0' + (16 >> padding)))
            throw Expected("zero-filled binary padding");
    }

    internal LineExpress Visit(ReadOnlySpan<byte> original, bool capture, SyntaxCache cache, out bool complex)
    {
        Header();
        IExpress body = null;
        complex = Take('(');
        if (complex)
        {
            List<EntityExpress> parts = capture ? [] : null;
            var names = cache.BeginParts();
            do
            {
                string name = cache.Name(Name());
                if (!names.Add(name)) throw Expected($"unique partial record {name}");
                var args = Arguments(capture, cache);
                parts?.Add(new(name, args));
            } while (!Take(')'));
            if (capture) body = new ComplexExpress(parts.AsReadOnly(), Encoding.UTF8.GetString(original));
        }
        else
        {
            var name = Name();
            var args = Arguments(capture, cache);
            if (capture) body = new EntityExpress(cache.Name(name), args);
        }
        Require(';');
        return capture ? new(id, body) : null;
    }

    private IExpress[] Arguments(bool capture, SyntaxCache cache)
    {
        Require('(');
        if (Take(')')) return [];
        if (!capture)
        {
            do { Parameter(false, cache); } while (Take(','));
            Require(')');
            return null;
        }
        var args = new StepBuffer<IExpress>();
        try
        {
            do { args.Add(Parameter(true, cache)); } while (Take(','));
            Require(')');
            return args.ToArray();
        }
        finally { args.Dispose(); }
    }

    private static readonly StringExpress Empty = new("");
    private static readonly DollarExpress Dollar = new();
    private static readonly AsteriskExpress Asterisk = new();
    private static readonly BooleanExpress True = new(true), False = new(false);

    private IExpress Parameter(bool capture, SyntaxCache cache)
    {
        switch (Peek())
        {
            case '$': rest = rest[1..]; return Dollar;
            case '*': rest = rest[1..]; return Asterisk;
            case '#':
                int reference = Reference();
                return capture ? cache.Reference(reference) : null;
            case '(':
                System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
                var args = Arguments(capture, cache);
                return capture ? new ListExpress(args) : null;
            case '\'':
                var text = ReadText(capture);
                return !capture ? null : text.Length == 0 ? Empty : new StringExpress(text);
            case '"':
                var digits = Binary();
                return capture ? new BinaryExpress(digits) : null;
            case '.':
                var name = EnumName();
                if (!capture) return null;
                if (name.SequenceEqual("T"u8)) return True;
                if (name.SequenceEqual("F"u8)) return False;
                return new EnumExpress(cache.Name(name));
            case '+' or '-' or >= '0' and <= '9':
                double n = Number(out bool real);
                if (!capture) return null;
                return real ? new RealExpress(n) : new IntegerExpress((int)n);
            default:
                System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
                var type = Name();
                Require('(');
                var value = Parameter(capture, cache);
                Require(')');
                return capture ? new EntityExpress(cache.Name(type), [value]) : null;
        }
    }
}
