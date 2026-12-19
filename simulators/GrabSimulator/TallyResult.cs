namespace GrabSimulator;

/// <summary>
/// What the tally found at the mock POS for every order the simulator sent (SM-2).
/// </summary>
public sealed record TallyResult(
    int OrdersSent,

    int Webhooks,

    int ExpectedInPos,

    int InPos,

    int OldVersion,

    int Lost,

    int KeptOut,

    int WronglyInPos
)
{
    /// <summary>
    /// Nothing lost, every edit current, and nothing kept out turned up in the POS.
    /// </summary>
    public bool IsClean
    {
        get
        {
            return Lost == 0 && OldVersion == 0 && WronglyInPos == 0;
        }
    }
}
