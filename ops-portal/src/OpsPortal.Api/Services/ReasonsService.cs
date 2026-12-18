using ErrorCatalog;
using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

/// <summary>Each catalog reason that can explain a status, so it never wakes the database (API contract, <c>GET /api/reasons</c>).</summary>
public sealed class ReasonsService(Catalog catalog) : IReasonsService
{
    public ReasonsDto Get()
    {
        List<ReasonDto> reasons = [];
        foreach (string code in catalog.Codes)
        {
            CatalogEntry entry = catalog.Find(code);
            IReadOnlyList<string> statuses = StatusGroups.ValuesFor(entry.Statuses);
            if (statuses.Count == 0)
            {
                continue;
            }

            reasons.Add(new ReasonDto(code, entry.Title, statuses));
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
