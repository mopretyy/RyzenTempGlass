using System;

namespace RyzenTempGlass.Engine;

public readonly record struct BrightnessTransition(bool Ac, int Value);

public sealed record EngineApplyResult(
    bool Success,
    string Status,
    string Detail,
    string? ActiveKey,
    bool BrightnessWarning,
    int Code);
