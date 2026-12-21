namespace OpsPortal.Api.Clients;

public sealed class GeminiSettings
{
    public const string SectionName = "Gemini";

    public string ApiKey { get; set; } = "";

    public string Model { get; set; } = "";

    public bool DemoEnabled { get; set; }

    public int ReviewerDailyLimit { get; set; }

    public int AdminDailyLimit { get; set; }
}
