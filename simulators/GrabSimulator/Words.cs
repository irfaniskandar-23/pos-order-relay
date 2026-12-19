namespace GrabSimulator;

public static class Words
{
    /// <summary>
    /// "1 order" or "3 orders", so the presenter's screen reads naturally.
    /// </summary>
    public static string Counted(int count, string one, string many)
    {
        if (count == 1)
        {
            return $"1 {one}";
        }

        return $"{count} {many}";
    }
}
