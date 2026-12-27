namespace StepCodeDotNet.Base;

using System.Globalization;

public class StepParser(IStepObjCreator creater)
{
    public IStepObj[] Resolve(string stepPath) => creater.CreateStepObjs(ReadInstances(stepPath));

    /// <summary>Read DATA instances without requiring a generated EXPRESS schema.</summary>
    public static StepDocument Parse(string stepPath) => new(ReadInstances(stepPath));

    private static List<LineExpress> ReadInstances(string path)
    {
        var file = File.ReadAllText(path).AsSpan();
        var lines = new List<LineExpress>();
        bool inData = false;
        bool foundData = false;
        while (!file.IsEmpty)
        {
            SkipSeparators(ref file);
            if (file.IsEmpty || file.StartsWith("END-ISO-10303-21;")) break;
            var original = ReadStatement(ref file);
            // Part 21 ignores physical line delimiters, even inside tokens.
            var statement = original;
            if (statement.ContainsAny('\r', '\n', '\t'))
                statement = statement.ToString().Replace("\r", "").Replace("\n", "").Replace("\t", "");
            var reader = new RecordReader(statement);
            if (!inData)
            {
                if (reader.IsSection("DATA"))
                    foundData = inData = true;
                continue;
            }
            if (reader.IsSection("ENDSEC"))
            {
                inData = false;
                continue;
            }
            lines.Add(reader.ReadInstance(original));
        }
        if (inData || !foundData) throw new FormatException("Missing DATA or ENDSEC.");
        return lines;
    }

    private static void SkipSeparators(ref ReadOnlySpan<char> input)
    {
        while (true)
        {
            input = input.TrimStart();
            if (input.StartsWith(@"\N\") || input.StartsWith(@"\F\"))
            {
                input = input[3..];
                continue;
            }
            if (!input.StartsWith("/*")) return;
            int end = input[2..].IndexOf("*/");
            if (end < 0) throw new FormatException("Unterminated STEP comment.");
            input = input[(end + 4)..];
        }
    }

    // Only a semicolon outside comments and quoted strings ends a statement.
    private static ReadOnlySpan<char> ReadStatement(ref ReadOnlySpan<char> file)
    {
        int i = 0;
        while (i < file.Length)
        {
            int offset = file[i..].IndexOfAny(';', '\'', '/');
            if (offset < 0) break;
            i += offset;
            if (file[i] == ';')
            {
                var statement = file[..(i + 1)];
                file = file[(i + 1)..];
                return statement;
            }
            if (file[i] == '\'')
            {
                // Doubled apostrophes close and immediately reopen the quoted region.
                int end = file[(i + 1)..].IndexOf('\'');
                if (end < 0) throw new FormatException("Unterminated STEP string.");
                i += end + 2;
            }
            else if (file[i..].StartsWith("/*"))
            {
                var rest = file[i..];
                SkipSeparators(ref rest);
                i = file.Length - rest.Length;
            }
            else i++;
        }
        throw new FormatException("Missing statement terminator.");
    }

    private ref struct RecordReader(ReadOnlySpan<char> input)
    {
        private ReadOnlySpan<char> rest = input;
        private int id;

        private FormatException Expected(string what) => new($"Expected {what} in instance #{id}.");

        private bool Take(char c)
        {
            SkipSeparators(ref rest);
            if (rest.IsEmpty || rest[0] != c) return false;
            rest = rest[1..];
            return true;
        }

        private void Require(char c)
        {
            if (!Take(c)) throw Expected($"'{c}'");
        }

        public bool IsSection(string name)
        {
            if (!rest.StartsWith(name)) return false;
            rest = rest[name.Length..];
            return Take(';') || (name == "DATA" && Take('('));
        }

        public LineExpress ReadInstance(ReadOnlySpan<char> original)
        {
            Require('#');
            id = ReadId();
            Require('=');
            IExpress body;
            if (Take('('))
            {
                var parts = new List<EntityExpress>();
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                do
                {
                    var part = ReadEntity();
                    if (!names.Add(part.EntityName)) throw Expected($"unique partial record {part.EntityName}");
                    parts.Add(part);
                } while (!Take(')'));
                body = new ComplexExpress(parts.AsReadOnly(), original.ToString());
            }
            else body = ReadEntity();
            Require(';');
            return new(id, body);
        }

        private int ReadId()
        {
            int length = Digits();
            if (!int.TryParse(rest[..length], NumberStyles.None, CultureInfo.InvariantCulture, out int value))
                throw Expected("instance number");
            rest = rest[length..];
            return value;
        }

        private string ReadName()
        {
            int i = rest.StartsWith("!") ? 1 : 0;
            if (i >= rest.Length || !(char.IsAsciiLetter(rest[i]) || rest[i] == '_'))
                throw Expected("keyword");
            while (i < rest.Length && (char.IsAsciiLetterOrDigit(rest[i]) || rest[i] == '_')) i++;
            string name = rest[..i].ToString();
            rest = rest[i..];
            return name;
        }

        private EntityExpress ReadEntity()
        {
            SkipSeparators(ref rest);
            string name = ReadName();
            Require('(');
            return new(name, ReadArguments());
        }

        private List<IExpress> ReadArguments()
        {
            var args = new List<IExpress>();
            if (Take(')')) return args;
            do
            {
                args.Add(ReadParameter());
            } while (Take(','));
            Require(')');
            return args;
        }

        private IExpress ReadParameter()
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            SkipSeparators(ref rest);
            if (rest.IsEmpty) throw Expected("parameter");
            char c = rest[0];
            switch (c)
            {
                case '$': rest = rest[1..]; return new DollarExpress();
                case '*': rest = rest[1..]; return new AsteriskExpress();
                case '#': rest = rest[1..]; return new RefExpress(ReadId());
                case '(': rest = rest[1..]; return new ListExpress(ReadArguments());
                case '\'': return ReadString();
                case '"': return ReadBinary();
                case '.':
                    rest = rest[1..];
                    string name = ReadName();
                    if (!rest.StartsWith(".")) throw Expected("closing enumeration dot");
                    rest = rest[1..];
                    return name switch
                    {
                        "T" => new BooleanExpress(true),
                        "F" => new BooleanExpress(false),
                        _ => new EnumExpress(name)
                    };
                case '+' or '-' or >= '0' and <= '9':
                    return ReadNumber();
                default:
                    // A typed parameter has exactly one argument, unlike a partial record.
                    string type = ReadName();
                    Require('(');
                    var value = ReadParameter();
                    Require(')');
                    return new EntityExpress(type, [value]);
            }
        }

        private StringExpress ReadString()
        {
            int i = 1;
            while (true)
            {
                int end = rest[i..].IndexOf('\'');
                if (end < 0) throw Expected("closing apostrophe");
                i += end + 1;
                if (i == rest.Length || rest[i] != '\'') break;
                i++;
            }
            string value = StepString.Decode(rest[1..(i - 1)], id);
            rest = rest[i..];
            return new(value);
        }

        private BinaryExpress ReadBinary()
        {
            int end = rest[1..].IndexOf('"') + 1;
            if (end == 0) throw Expected("closing binary quote");
            var digits = rest[1..end];
            if (digits.Contains('\\'))
                digits = digits.ToString().Replace(@"\N\", "").Replace(@"\F\", "");
            if (digits.IsEmpty || digits[0] is < '0' or > '3') throw Expected("binary literal");
            foreach (char digit in digits[1..])
                if (!char.IsAsciiHexDigitUpper(digit)) throw Expected("hexadecimal digit");
            // Padding occupies the high bits of the first nibble.
            int padding = digits[0] - '0';
            if (padding != 0 && (digits.Length == 1 || digits[1] >= '0' + (16 >> padding)))
                throw Expected("zero-filled binary padding");
            rest = rest[(end + 1)..];
            return new(digits.ToString());
        }

        private readonly int Digits(int start = 0)
        {
            int i = start;
            while (i < rest.Length && char.IsAsciiDigit(rest[i])) i++;
            return i - start;
        }

        private IExpress ReadNumber()
        {
            int i = rest[0] is '+' or '-' ? 1 : 0;
            int digits = Digits(i);
            if (digits == 0) throw Expected("number");
            i += digits;
            bool real = i < rest.Length && rest[i] == '.';
            if (real)
            {
                i++;
                i += Digits(i);
                if (i < rest.Length && rest[i] is 'E' or 'e')
                {
                    i++;
                    if (i < rest.Length && rest[i] is '+' or '-') i++;
                    int exponent = Digits(i);
                    if (exponent == 0) throw Expected("exponent");
                    i += exponent;
                }
            }
            var number = rest[..i];
            rest = rest[i..];
            if (real && double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && double.IsFinite(d))
                return new RealExpress(d);
            if (!real && int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                return new IntegerExpress(n);
            throw Expected("representable number");
        }
    }
}
