namespace GrabSimulator;

/// <summary>
/// The mock POS's switch body, turning one failure on or off for one customer (M2 design).
/// </summary>
public sealed record SwitchRequestDto(
    bool On,

    int? PosCustomerId
);
