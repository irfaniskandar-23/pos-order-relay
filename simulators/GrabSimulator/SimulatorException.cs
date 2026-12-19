namespace GrabSimulator;

/// <summary>
/// A failure the presenter can act on, printed as its message without a stack trace.
/// </summary>
public sealed class SimulatorException(string message) : Exception(message);
