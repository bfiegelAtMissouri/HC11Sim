namespace HC11Sim.Core;

/// <summary>
/// Which reference the simulator follows where Wookie 2.3.6 and the Motorola documentation disagree.
/// </summary>
/// <remarks>
/// Wookie 2.3.6 differs from the M68HC11 Reference Manual (M68HC11RM Rev. 6.1) and the Programming Reference Guide
/// (M68HC11ERG Rev. 2.1) in a number of places, found by running test programs in Wookie (tests/HC11Sim.Tests/Golden
/// and wookie-tests/quirks). <see cref="Wookie"/> reproduces each of them, so a program gives the same results in
/// HC11Sim as in Wookie. <see cref="Specification"/> follows the Motorola documents instead. WookieQuirks.md in the
/// repository lists every difference.
/// </remarks>
public enum Behavior
{
    /// <summary>Same results as Wookie 2.3.6, including where Wookie disagrees with the Motorola documents.</summary>
    Wookie,

    /// <summary>The 68HC11 as the Motorola reference manual and programming reference guide describe it (the default).</summary>
    Specification,
}
