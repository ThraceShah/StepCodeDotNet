namespace Exp2CSharp;

internal sealed class ExpResolver(string schemaPath, string outputDir)
{
    internal const string CSPROJ = """
    <Project Sdk="Microsoft.NET.Sdk">
    <PropertyGroup>
        <TargetFramework>net10.0</TargetFramework>
        <ImplicitUsings>enable</ImplicitUsings>
        <Nullable>disable</Nullable>
        <NoWarn>CS8981</NoWarn>
    </PropertyGroup>
    <ItemGroup>
        <Reference Include="StepCodeDotNet.Base">
            <HintPath>StepCodeDotNet.Base.dll</HintPath>
        </Reference>
    </ItemGroup>
    </Project>
    """;

    public void Resolve()
    {
        var (name, schema) = ExpressParser.Parse(File.ReadAllText(schemaPath));
        schema.WriteProject(name, outputDir);
    }
}
