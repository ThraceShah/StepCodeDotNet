using System.Globalization;

namespace StepCodeDotNet.Base;

public sealed record StepHeader
{
    public string[] Description { get; init; } = [""];
    public string ImplementationLevel { get; init; } = "2;1";
    public string Name { get; init; } = "";
    public string Timestamp { get; init; } = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    public string[] Author { get; init; } = [""];
    public string[] Organization { get; init; } = [""];
    public string PreprocessorVersion { get; init; } = "StepCodeDotNet";
    public string OriginatingSystem { get; init; } = "StepCodeDotNet";
    public string Authorization { get; init; } = "";
    public string[] Schemas { get; init; } = ["UNKNOWN"];

    internal StepHeader Read(StepReader r)
    {
        var key = r.Name();
        r.Require('(');
        StepHeader result;
        if (key.SequenceEqual("FILE_DESCRIPTION"u8))
            result = this with { Description = Strings(ref r), ImplementationLevel = Next(ref r) };
        else if (key.SequenceEqual("FILE_SCHEMA"u8))
            result = this with { Schemas = Strings(ref r) };
        else if (key.SequenceEqual("FILE_NAME"u8))
        {
            var name = r.Text();
            var stamp = Next(ref r);
            r.Require(',');
            var author = Strings(ref r);
            r.Require(',');
            result = this with
            {
                Name = name, Timestamp = stamp, Author = author, Organization = Strings(ref r),
                PreprocessorVersion = Next(ref r), OriginatingSystem = Next(ref r), Authorization = AuthorizationValue(ref r)
            };
        }
        else throw r.Expected("standard header record");
        r.Require(')');
        r.Require(';');
        return result;
    }

    private static string AuthorizationValue(ref StepReader r)
    {
        r.Require(',');
        return r.Take('$') ? null : r.Text();
    }

    private static string Next(ref StepReader r)
    {
        r.Require(',');
        return r.Text();
    }

    private static string[] Strings(ref StepReader r)
    {
        r.Require('(');
        var values = new List<string>();
        do { values.Add(r.Text()); } while (r.Take(','));
        r.Require(')');
        return values.ToArray();
    }
}
