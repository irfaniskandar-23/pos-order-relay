using System.Text.Json;
using ErrorCatalog;
using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

/// <summary>The catalog's words for one reason code, in the shape the page shows (PRD CAT-1).</summary>
public static class ReasonWords
{
    public static OrderReasonDto For(Catalog catalog, string reasonCode)
    {
        CatalogEntry entry = catalog.Find(reasonCode);
        string whoFixes = JsonNamingPolicy.CamelCase.ConvertName(entry.WhoFixes.ToString());
        string rerun = JsonNamingPolicy.CamelCase.ConvertName(entry.Rerun.ToString());

        return new OrderReasonDto(reasonCode, entry.Title, entry.Explanation, whoFixes, rerun, entry.Action);
    }
}
