using System.Reflection;
using ErrorCatalog;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.UnitTests.Processing;

/// <summary>
/// Every reason code the order plane can write has words for support staff (PRD CAT-3).
/// </summary>
public sealed class ReasonCodesCatalogTests
{
    [Fact]
    public void Every_reason_code_has_a_catalog_entry()
    {
        var catalog = Catalog.Load();
        IEnumerable<string> codes = AllReasonCodes();

        IEnumerable<string> missing = codes.Except(catalog.Codes);

        Assert.Empty(missing);
    }

    [Fact]
    public void An_unknown_code_is_unclassified()
    {
        var catalog = Catalog.Load();

        CatalogEntry entry = catalog.Find("NOT_A_CODE");

        Assert.Same(Catalog.Unclassified, entry);
    }

    private static IEnumerable<string> AllReasonCodes()
    {
        FieldInfo[] fields = typeof(ReasonCodes).GetFields(BindingFlags.Public | BindingFlags.Static);
        return fields
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!);
    }
}
