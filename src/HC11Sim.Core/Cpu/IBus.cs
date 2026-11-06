namespace HC11Sim.Core.Cpu;

/// <summary>
/// The CPU's view of memory. The simulator implements this to enforce Wookie's run-time checks
/// (unmapped memory, uninitialized reads, stack undefined, stack underflow) and to label stack bytes.
/// Implementations report a fault by throwing <see cref="SimulationException"/>.
/// </summary>
public interface IBus
{
    /// <summary>Instruction-stream read (opcode or operand byte).</summary>
    byte Fetch(ushort address);

    /// <summary>Data read by an instruction.</summary>
    byte Read(ushort address);

    /// <summary>Data write by an instruction.</summary>
    void Write(ushort address, byte value);

    /// <summary>Push one byte at <paramref name="address"/> (the current SP). <paramref name="tag"/> names its source, e.g. "A", "XH", "RetL".</summary>
    void Push(ushort address, byte value, string tag);

    /// <summary>Pull one byte from <paramref name="address"/> (SP after increment).</summary>
    byte Pull(ushort address);

    /// <summary>Called before any instruction that uses the stack executes.</summary>
    void StackInstruction(ushort instructionAddress);

    /// <summary>
    /// Called when SP is loaded by LDS (<paramref name="setsBase"/> true) or by TXS/TYS (false).
    /// TXS/TYS define the stack only if it was undefined; LDS always sets the stack base.
    /// </summary>
    void StackPointerLoaded(ushort sp, bool setsBase);

    /// <summary>Called when INS/DES or a hole-closing change moves SP without a pull or push.</summary>
    void StackPointerAdjusted(ushort oldSp, ushort newSp);

    /// <summary>True when both bytes of an interrupt vector hold a value the program wrote.</summary>
    bool IsVectorSet(ushort vector) => true;
}

/// <summary>A run-time error that stops the simulation, worded as Wookie words it.</summary>
public sealed class SimulationException(string message, ushort address, bool illegalOpcode = false) : Exception(message)
{
    public ushort Address { get; } = address;

    /// <summary>True for "Illegal opcode fetched": the CPU takes the illegal opcode trap when its vector is set.</summary>
    public bool IllegalOpcode { get; } = illegalOpcode;
}
