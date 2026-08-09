namespace Pharmacy.Core;

/// <summary>
/// Money rounding, kept in one place so every figure agrees with the web app.
///
/// PHP's <c>round()</c> rounds halves away from zero; .NET's
/// <see cref="Math.Round(decimal, int)"/> defaults to banker's rounding, which
/// would send 2.125 to 2.12 where PHP sends it to 2.13. Always round money
/// through here, never through <c>Math.Round</c> directly.
/// </summary>
public static class Money
{
    public static decimal Round(decimal value, int decimals = 2)
        => Math.Round(value, decimals, MidpointRounding.AwayFromZero);
}
