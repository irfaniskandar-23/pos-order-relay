namespace OpsPortal.Api.Clients;

/// <summary>The call didn't reach the order plane, or came back without results.</summary>
public sealed class OrderPlaneCallFailedException(string message, Exception? inner = null) : Exception(message, inner);
