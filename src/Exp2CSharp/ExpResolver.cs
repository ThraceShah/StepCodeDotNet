using System.Text;
using StepCodeDotNet.Interop;
using static StepCodeDotNet.Interop.IExpress;
using static StepCodeDotNet.Interop.ScopeEx;
using static StepCodeDotNet.Interop.VariableEx;

namespace Exp2CSharp;

internal unsafe class ExpResolver(string schemaPath, string outputDir)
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

    private readonly HashSet<nint> namedTypes = [];

    public void Resolve()
    {
        var schema = new Schema();
        EXPRESSinitialize();
        var model = EXPRESScreate();
        try
        {
            fixed (byte* path = Encoding.UTF8.GetBytes(schemaPath + "\0"))
                EXPRESSparse(model, null, (sbyte*)path);
            if (ERRORoccurred) throw new FormatException($"Cannot parse {schemaPath}.");
            EXPRESSresolve(model);
            if (ERRORoccurred) throw new FormatException($"Cannot resolve {schemaPath}.");

            // A native built-in or anonymous aggregate may carry an internal symbol.
            // Only declared types have a generated C# name.
            Visit(model, OBJ_SCHEMA, scope =>
                Visit(scope, (sbyte)'t', type => namedTypes.Add((nint)type)));
            Visit(model, OBJ_SCHEMA, scope =>
            {
                Visit(scope, (sbyte)'t', type => ReadType(schema, type));
                Visit(scope, (sbyte)'e', entity => ReadEntity(schema, entity));
            });
        }
        finally
        {
            EXPRESScleanup();
            EXPRESSdestroy(model);
        }
        schema.WriteProject(Path.GetFileNameWithoutExtension(schemaPath), outputDir);
    }

    private static void Visit(Scope_* scope, sbyte kind, Linked_list_ex.UnsafeAction<Scope_> visit)
    {
        HashEntry cursor;
        HASHlistinit_by_type(scope->symbol_table, &cursor, kind);
        Scope_* entry;
        while ((entry = (Scope_*)DICTdo(&cursor)) != null) visit(entry);
    }

    private void ReadEntity(Schema schema, Scope_* entity)
    {
        var parents = new List<string>();
        var attributes = new List<AttributeDef>();
        var supers = ENTITYget_supertypes(entity);
        if (supers != null)
            Linked_list_ex.For<Scope_>(supers, parent => parents.Add(parent->symbol.Name));
        var attrs = ENTITYget_attributes(entity);
        if (attrs != null)
            Linked_list_ex.For<Variable_>(attrs, attr =>
            {
                if (VARis_derived(attr) || attr->inverse_symbol != null || attr->inverse_attribute != null) return;
                attributes.Add(new(attr->name->symbol.Name, TypeOf(attr->type), attr->flags.optional != 0));
            });
        schema.Entities.Add(entity->symbol.Name, new([.. parents], [.. attributes]));
    }

    private void ReadType(Schema schema, Scope_* type)
    {
        string name = type->symbol.Name;
        var body = TYPEget_body(type);
        if (TYPEis_select(type) || TYPEis_enumeration(type))
        {
            var values = new List<string>();
            if (TYPEis_select(type))
                Linked_list_ex.For<Scope_>(body->list, item => values.Add(item->symbol.Name));
            else
                Linked_list_ex.For<Expression_>(body->list, item => values.Add(item->symbol.Name));
            (TYPEis_select(type) ? schema.Selects : schema.Enums).Add(name, [.. values]);
        }
        else if (TYPEis_aggregate(type))
            schema.Aggregates.Add(name, TypeOf(body->@base));
        else
            schema.Scalars.Add(name, Primitive(body->type));
    }

    private string TypeOf(Scope_* type)
    {
        var body = TYPEget_body(type);
        if (body->type == type_enum.entity_) return body->entity->symbol.Name;
        if (namedTypes.Contains((nint)type) || TYPEis_select(type) || TYPEis_enumeration(type)) return type->symbol.Name;
        if (TYPEis_aggregate(type)) return $"List<{TypeOf(body->@base)}>";
        return Primitive(body->type);
    }

    private static string Primitive(type_enum kind) => kind switch
    {
        type_enum.integer_ => "INTEGER",
        type_enum.number_ => "NUMBER",
        type_enum.real_ => "REAL",
        type_enum.string_ => "STRING",
        type_enum.boolean_ => "BOOLEAN",
        type_enum.binary_ => "BINARY",
        type_enum.logical_ => "LOGICAL",
        _ => throw new NotSupportedException($"Unsupported EXPRESS type {kind}")
    };
}
