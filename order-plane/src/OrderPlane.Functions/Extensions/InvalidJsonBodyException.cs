namespace OrderPlane.Functions.Extensions;

/// <summary>
/// The caller's fault, not ours: the exception handler answers 400, never 500 (ADR-0026).
/// </summary>
public sealed class InvalidJsonBodyException(Exception? innerException)
    : Exception("The request body isn't valid JSON.", innerException);
