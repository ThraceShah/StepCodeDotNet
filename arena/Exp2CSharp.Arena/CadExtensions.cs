namespace ArenaGen;

// Additional wire declarations are distinguished from the long form. Only the
// compatible resolver and writer admit these kinds. Sources in IndustrialVerification.md.
internal static class CadExtensions
{
    public static void Add(string name, Schema schema)
    {
        if (name == "automotive_design")
        {
            Extend("mechanical_context", new(["product_context"], []));
            Extend("design_context", new(["product_definition_context"], []));
            Extend("product_type", new(["product_related_product_category"], []));
        }
        if (name == "ap203_configuration_controlled_3d_design_of_mechanical_parts_and_assemblies_mim_lf")
            Extend("product_category_relationship", new([], [
                new("name", "label"), new("description", "text"),
                new("category", "product_category"), new("sub_category", "product_category")
            ]));

        void Extend(string type, EntityDef declaration)
        {
            if (declaration.Parents.Any(p => !schema.Entities.ContainsKey(p)) ||
                declaration.Attributes.Any(a => !schema.Entities.ContainsKey(a.Type) && !schema.Scalars.ContainsKey(a.Type))) return;
            if (schema.Entities.TryAdd(type, declaration)) schema.Extensions.Add(type);
        }
    }
}
