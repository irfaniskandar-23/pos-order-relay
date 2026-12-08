namespace PosApi;

/// <summary>
/// The POS's answer when it fails: the text the order's timeline shows.
/// </summary>
public sealed record PosErrorDto(
    string Error
);