using ErrorCatalog;
using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

/// <summary>Every reason in the error catalog, so it never wakes the database (API contract, <c>GET /api/reasons</c>).</summary>
public sealed class ReasonsService(Catalog catalog) : IReasonsService
{
    public ReasonsDto Get()
    {
        List<ReasonDto> reasons = [];
        foreach (string code in catalog.Codes)
        {
            CatalogEntry entry = catalog.Find(code);
            reasons.Add(new ReasonDto(code, entry.Title));
        }

        var inTitleOrder = reasons
            .OrderBy(TitleOf, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ReasonsDto(inTitleOrder);
    }

    private static string TitleOf(ReasonDto reason)
    {
        return reason.Title;
    }
}
