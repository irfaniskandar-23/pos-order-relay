using ErrorCatalog;
using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

public sealed class AssistantSources(StoreSetupGuide guide, Catalog catalog)
{
    public const string Guide = "guide";
    public const string Reason = "reason";
    public const string SourceRoute = "api/assistant/sources";

    public Source? Find(string kind, string id)
    {
        if (kind == Guide)
        {
            StoreSetupGuide.Section? section = guide.Find(id);
            if (section is null)
            {
                return null;
            }

            return Create(kind, id, section.Heading, section.Text);
        }

        if (kind == Reason)
        {
            CatalogEntry entry = catalog.Find(id);
            if (entry == Catalog.Unclassified)
            {
                return null;
            }

            OrderReasonDto reason = ReasonWords.For(catalog, id);
            string causes = string.Join("\n", entry.LikelyCauses);
            string text = $"{reason.Code}\n{reason.Explanation}\n\nLikely causes\n{causes}\n\nWho fixes it: {reason.WhoFixes}\nNext step: {reason.Action}\nRe-run guidance: {reason.Rerun}";
            return Create(kind, id, reason.Title, text);
        }

        return null;
    }

    private static Source Create(string kind, string id, string title, string text)
    {
        string path = $"/{SourceRoute}/{kind}/{Uri.EscapeDataString(id)}";
        return new Source(new AssistantSourceDto(title, path), text);
    }

    public sealed record Source(AssistantSourceDto Link, string Text);
}
