namespace OrderPlane.Functions.Core.Ingest;

/// <summary>
/// What became of a webhook call. Saved and already stored both mean "we have it" (ADR-0003 §2).
/// </summary>
public enum IngestOutcome
{
    Saved,
    AlreadyStored,
    UnknownPlatform,
    Unreadable,
}
