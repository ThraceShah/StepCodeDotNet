using System.Text;

namespace StepCodeDotNet.Arena;

public enum ResolutionKind { ShortName, Extension, Unknown, RelaxedReference, InferredSelect, Narrowing, Alias, MissingElement }
public readonly record struct ResolutionNotice(int LineId, ResolutionKind Kind, string Detail);
public sealed record StepResolveOptions(bool Compatible = false, Action<ResolutionNotice> Report = null,
    bool ValidateCombinations = false);

// Opaque records retain their source fragments, but references bind to actual graph
// nodes so closure export and renumbering never substitute inside strings/comments.
internal struct OpaqueRecord
{
    public StepRawHeader Header;
    public ArenaString Name;
    public ArenaSpan<ArenaString> Fragments;
    public ArenaSpan<StepEntityRef> References;
}

public unsafe ref partial struct StepReader
{
    public readonly bool Compatible => Options?.Compatible == true;
    public readonly void Notice(ResolutionKind kind, string detail) => Options?.Report?.Invoke(new(id, kind, detail));

    internal StepEntityRef Allocate<S>(bool local) where S : ISchema
    {
        var name = Name();

        if (Compatible && ShortNames.TryGetValue(StepReader.Key(name), out var pair) && Ascii.EqualsIgnoreCase(name, pair.Short))
        {
            Notice(ResolutionKind.ShortName, Encoding.ASCII.GetString(pair.Full));
            name = pair.Full;
        }
        try
        {
            var result = S.Allocate(Arena, id, name, local);
            if (S.IsExtension(result.Kind))
            {
                if (!Compatible) throw Expected("declared entity " + Encoding.ASCII.GetString(name));
                Notice(ResolutionKind.Extension, Encoding.ASCII.GetString(name));
            }
            return result;
        }
        catch (FormatException) when (Compatible)
        {
            Notice(ResolutionKind.Unknown, Encoding.ASCII.GetString(name));
            var p = Arena.Alloc<OpaqueRecord>();
            p->Header = StepRawHeader.Create(id, ushort.MaxValue, local ? (ushort)0 : S.Id);
            p->Name = Arena.Copy(name);
            return new(p);
        }
    }

    internal void ReadOpaque(StepEntityRef entity)
    {
        var record = (OpaqueRecord*)entity.Raw;
        Name();
        var start = rest;
        SkipGroup();
        var tail = rest;
        rest = start[..^tail.Length];
        List<ArenaString> fragments = [];
        List<StepEntityRef> references = [];
        start = rest;
        while (!rest.IsEmpty)
        {
            int i = rest.IndexOfAny("#'/"u8);
            if (i < 0) break;
            rest = rest[i..];
            if (rest[0] == 39) Quoted();
            else if (rest.StartsWith("/*"u8)) Skip(ref rest);
            else if (rest[0] == '#')
            {
                fragments.Add(Arena.Copy(start[..^rest.Length]));
                references.Add(BoundReference());
                start = rest;
            }
            else rest = rest[1..];
        }
        fragments.Add(Arena.Copy(start));
        rest = tail;
        record->Fragments = Arena.Array<ArenaString>(fragments.Count);
        record->References = Arena.Array<StepEntityRef>(references.Count);
        fragments.CopyTo(record->Fragments.Span);
        references.CopyTo(record->References.Span);
    }

    private StepEntityRef BoundReference() =>
        Index.TryGetValue(Reference(), out var e) ? e : throw Expected("bound reference");

    private static readonly Dictionary<uint, (byte[] Short, byte[] Full)> ShortNames = BuildNames();

    private static Dictionary<uint, (byte[], byte[])> BuildNames()
    {
        Dictionary<string, byte[]> names = new()
        {
            ["APPCNT"] = "APPLICATION_CONTEXT"u8.ToArray(),
            ["APPRDF"] = "APPLICATION_PROTOCOL_DEFINITION"u8.ToArray(),
            ["A2PL3D"] = "AXIS2_PLACEMENT_3D"u8.ToArray(),
            ["APDTTM"] = "APPROVAL_DATE_TIME"u8.ToArray(),
            ["APPRL"] = "APPROVAL_ROLE"u8.ToArray(),
            ["APPROR"] = "APPROVAL_PERSON_ORGANIZATION"u8.ToArray(),
            ["APPRVL"] = "APPROVAL"u8.ToArray(),
            ["APPSTT"] = "APPROVAL_STATUS"u8.ToArray(),
            ["CCDSAP"] = "CC_DESIGN_APPROVAL"u8.ToArray(),
            ["CDDATA"] = "CC_DESIGN_DATE_AND_TIME_ASSIGNMENT"u8.ToArray(),
            ["CDPAOA"] = "CC_DESIGN_PERSON_AND_ORGANIZATION_ASSIGNMENT"u8.ToArray(),
            ["CDSC"] = "CC_DESIGN_SECURITY_CLASSIFICATION"u8.ToArray(),
            ["CLNDT"] = "CALENDAR_DATE"u8.ToArray(),
            ["CLSSHL"] = "CLOSED_SHELL"u8.ToArray(),
            ["CRTPNT"] = "CARTESIAN_POINT"u8.ToArray(),
            ["CUTO"] = "COORDINATED_UNIVERSAL_TIME_OFFSET"u8.ToArray(),
            ["DMNEXP"] = "DIMENSIONAL_EXPONENTS"u8.ToArray(),
            ["DRCTN"] = "DIRECTION"u8.ToArray(),
            ["DSGCNT"] = "DESIGN_CONTEXT"u8.ToArray(),
            ["DTANTM"] = "DATE_AND_TIME"u8.ToArray(),
            ["DTTMRL"] = "DATE_TIME_ROLE"u8.ToArray(),
            ["FBSR"] = "FACETED_BREP_SHAPE_REPRESENTATION"u8.ToArray(),
            ["FCOTBN"] = "FACE_OUTER_BOUND"u8.ToArray(),
            ["FCSRF"] = "FACE_SURFACE"u8.ToArray(),
            ["FCTBR"] = "FACETED_BREP"u8.ToArray(),
            ["GBSSR"] = "GEOMETRICALLY_BOUNDED_SURFACE_SHAPE_REPRESENTATION"u8.ToArray(),
            ["GMTST"] = "GEOMETRIC_SET"u8.ToArray(),
            ["LCLTM"] = "LOCAL_TIME"u8.ToArray(),
            ["LMWU"] = "LENGTH_MEASURE_WITH_UNIT"u8.ToArray(),
            ["MCHCNT"] = "MECHANICAL_CONTEXT"u8.ToArray(),
            ["ORGNZT"] = "ORGANIZATION"u8.ToArray(),
            ["PAMWU"] = "PLANE_ANGLE_MEASURE_WITH_UNIT"u8.ToArray(),
            ["PAOR"] = "PERSON_AND_ORGANIZATION_ROLE"u8.ToArray(),
            ["PDFWSS"] = "PRODUCT_DEFINITION_FORMATION_WITH_SPECIFIED_SOURCE"u8.ToArray(),
            ["PLYLP"] = "POLY_LOOP"u8.ToArray(),
            ["PRANOR"] = "PERSON_AND_ORGANIZATION"u8.ToArray(),
            ["PRCTRL"] = "PRODUCT_CATEGORY_RELATIONSHIP"u8.ToArray(),
            ["PRDCT"] = "PRODUCT"u8.ToArray(),
            ["PRDCTG"] = "PRODUCT_CATEGORY"u8.ToArray(),
            ["PRDDFN"] = "PRODUCT_DEFINITION"u8.ToArray(),
            ["PRDFSH"] = "PRODUCT_DEFINITION_SHAPE"u8.ToArray(),
            ["PRPC"] = "PRODUCT_RELATED_PRODUCT_CATEGORY"u8.ToArray(),
            ["PRSADD"] = "PERSONAL_ADDRESS"u8.ToArray(),
            ["SCCLLV"] = "SECURITY_CLASSIFICATION_LEVEL"u8.ToArray(),
            ["SCRCLS"] = "SECURITY_CLASSIFICATION"u8.ToArray(),
            ["SHDFRP"] = "SHAPE_DEFINITION_REPRESENTATION"u8.ToArray(),
            ["SHPRPR"] = "SHAPE_REPRESENTATION"u8.ToArray(),
            ["SHRPRL"] = "SHAPE_REPRESENTATION_RELATIONSHIP"u8.ToArray(),
            ["TRMCRV"] = "TRIMMED_CURVE"u8.ToArray(),
            ["UMWU"] = "UNCERTAINTY_MEASURE_WITH_UNIT"u8.ToArray(),
            ["LNGUNT"] = "LENGTH_UNIT"u8.ToArray(),
            ["NMDUNT"] = "NAMED_UNIT"u8.ToArray(),
            ["SUNT"] = "SI_UNIT"u8.ToArray(),
            ["CNBSUN"] = "CONVERSION_BASED_UNIT"u8.ToArray(),
            ["PLANUN"] = "PLANE_ANGLE_UNIT"u8.ToArray(),
            ["SLANUN"] = "SOLID_ANGLE_UNIT"u8.ToArray(),
            ["GMRPCN"] = "GEOMETRIC_REPRESENTATION_CONTEXT"u8.ToArray(),
            ["GC"] = "GLOBAL_UNCERTAINTY_ASSIGNED_CONTEXT"u8.ToArray(),
            ["GUAC"] = "GLOBAL_UNIT_ASSIGNED_CONTEXT"u8.ToArray(),
            ["RPRCNT"] = "REPRESENTATION_CONTEXT"u8.ToArray(),
        };
        return names.ToDictionary(x => Key(Encoding.ASCII.GetBytes(x.Key)), x => (Encoding.ASCII.GetBytes(x.Key), x.Value));
    }
}
