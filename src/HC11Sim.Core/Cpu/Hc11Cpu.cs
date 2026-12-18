namespace HC11Sim.Core.Cpu;

[Flags]
public enum Ccr : byte { C = 0x01, V = 0x02, Z = 0x04, N = 0x08, I = 0x10, H = 0x20, X = 0x40, S = 0x80 }

public enum StepOutcome { Executed, Stopped, Waiting }

/// <summary>Information about the instruction a call to <see cref="Hc11Cpu.Step"/> executed.</summary>
public readonly record struct StepInfo(StepOutcome Outcome, ushort Address, OpcodeInfo? Instruction, int Cycles, string? Interrupt);

/// <summary>
/// 68HC11 CPU core. Opcode decoding, instruction lengths, and cycle counts come from <see cref="OpcodeTable"/>,
/// which is generated from the Freescale M68HC11E Programming Reference Guide.
/// </summary>
public sealed class Hc11Cpu
{
    public const ushort VectorIllegalOpcode = 0xFFF8, VectorSwi = 0xFFF6, VectorIrq = 0xFFF2, VectorXirq = 0xFFF4, VectorReset = 0xFFFE;

    /// <summary>
    /// True in the 68HC11's special bootstrap mode (Wookie's Rug Warrior Bootstrap mode), where the vectors are read
    /// from $BFC0-$BFFF instead of $FFC0-$FFFF (M68HC11 Reference Manual, section 3, bootstrap mode).
    /// </summary>
    public bool BootstrapVectors { get; set; }

    /// <summary>Where the CPU reads a vector: $FFxx normally, $BFxx in bootstrap mode.</summary>
    public ushort VectorAddress(ushort vector) => BootstrapVectors ? (ushort)(vector - 0x4000) : vector;

    private static readonly Mn[] mnemonicOf = BuildMnemonicMap();

    public byte A, B, CCR;
    public ushort X, Y, SP, PC;
    public long Cycles;

    /// <summary>The cycles of the instruction being executed (0 between instructions), so a TCNT read counts them.</summary>
    public int InstructionCycles { get; private set; }

    /// <summary>IRQ pin pulled low (level-sensitive, as in Wookie's IRQ button).</summary>
    public bool IrqAsserted;

    /// <summary>Interrupt requests from on-chip sources that share the IRQ vector (for example STAF with STAI set).</summary>
    public Func<bool>? InternalIrq { get; set; }

    /// <summary>
    /// The highest-priority on-chip interrupt with its own vector (the timer), or null. These rank below IRQ.
    /// </summary>
    public Func<(ushort Vector, string Name)?>? InternalInterrupt { get; set; }

    /// <summary>True if any IRQ source is requesting an interrupt (the pin or an on-chip source).</summary>
    public bool IrqPending => IrqAsserted || (InternalIrq?.Invoke() ?? false);

    /// <summary>XIRQ pin pulled low.</summary>
    public bool XirqAsserted;

    /// <summary>Registers are stacked by WAI and the CPU is waiting for an interrupt.</summary>
    public bool Waiting;

    /// <summary>Follow the Motorola documents (the default) or Wookie 2.3.6 where they disagree (WookieQuirks.md).</summary>
    public Behavior Behavior { get; set; } = Behavior.Specification;

    private bool WookieMode => Behavior == Behavior.Wookie;

    /// <summary>When true (Wookie's behavior), STOP halts the simulation regardless of the S bit.</summary>
    public bool StopAlwaysHalts = true;

    public IBus Bus { get; set; }

    public Hc11Cpu(IBus bus)
    {
        Bus = bus;
        Reset();
    }

    public ushort D
    {
        get => (ushort)((A << 8) | B);
        set { A = (byte)(value >> 8); B = (byte)value; }
    }

    /// <summary>
    /// Register state after reset as Wookie 2.3.6 sets it: X and I set, S clear (CCR = $50), other registers cleared.
    /// (A real 68HC11 also sets S at reset; Wookie does not, so STOP halts without clearing S first.)
    /// </summary>
    public void Reset()
    {
        A = B = 0;
        X = Y = SP = PC = 0;
        CCR = (byte)(Ccr.X | Ccr.I);
        Cycles = 0;
        Waiting = false;
    }

    public bool Flag(Ccr f) => (CCR & (byte)f) != 0;

    public void SetFlag(Ccr f, bool on)
    {
        if (on) CCR |= (byte)f; else CCR &= (byte)~f;
    }

    // ------------------------------------------------------------------ step

    public StepInfo Step()
    {
        // Interrupts are recognized between instructions.
        if (XirqAsserted && !Flag(Ccr.X)) return TakeInterrupt(VectorXirq, "XIRQ", setX: true);
        if (!Flag(Ccr.I))
        {
            if (IrqPending) return TakeInterrupt(VectorIrq, "IRQ", setX: false);
            if (InternalInterrupt?.Invoke() is { } source) return TakeInterrupt(source.Vector, source.Name, setX: false);
        }
        if (Waiting)
        {
            // The E clock keeps running during WAI, so the timer can wake the CPU.
            Cycles += 1;
            return new StepInfo(StepOutcome.Waiting, PC, null, 0, null);
        }

        ushort start = PC;
        byte pre = 0, op;
        try
        {
            byte first = Bus.Fetch(PC);
            op = first;
            if (OpcodeTable.IsPrebyte(first))
            {
                pre = first;
                op = Bus.Fetch((ushort)(PC + 1));
            }
        }
        catch (SimulationException ex) when (ex.IllegalOpcode)
        {
            return IllegalOpcodeTrap(start, ex);
        }
        var info = OpcodeTable.Decode(pre, op);
        if (info == null)
        {
            // An unknown opcode after a prebyte is illegal too; report the address of the first byte.
            return IllegalOpcodeTrap(start, new SimulationException($"Illegal opcode fetched at {start:x}", start, illegalOpcode: true));
        }
        PC = (ushort)(PC + (pre != 0 ? 2 : 1));

        int cycles = CyclesOf(info);
        InstructionCycles = cycles;
        var outcome = Execute(info, start);
        InstructionCycles = 0;
        Cycles += cycles;
        return new StepInfo(outcome, start, info, cycles, null);
    }

    /// <summary>
    /// The illegal opcode trap (M68HC11 Reference Manual, section 5.6.2): a non-maskable interrupt through the vector
    /// at $FFF8,FFF9 that stacks the registers, with the address of the illegal opcode's first byte as the return
    /// address, and sets I. If the program never set the vector, the trap would jump to an arbitrary address, so the
    /// simulation stops with the error instead (as Wookie does) and leaves the CPU unchanged.
    /// </summary>
    private StepInfo IllegalOpcodeTrap(ushort start, SimulationException error)
    {
        if (!Bus.IsVectorSet(VectorAddress(VectorIllegalOpcode))) throw error;
        PC = start;
        Bus.StackInstruction(start);
        StackAll();
        SetFlag(Ccr.I, true);
        PC = Read16(VectorAddress(VectorIllegalOpcode));
        Cycles += 14;
        return new StepInfo(StepOutcome.Executed, start, null, 14, "Illegal opcode trap");
    }

    private StepInfo TakeInterrupt(ushort vector, string name, bool setX)
    {
        ushort at = PC;
        bool wasWaiting = Waiting;
        if (!Waiting)
        {
            Bus.StackInstruction(PC);
            StackAll();
        }
        Waiting = false;
        SetFlag(Ccr.I, true);
        if (setX) SetFlag(Ccr.X, true);
        PC = Read16(VectorAddress(vector));
        // Motorola: 12 E cycles to stack the registers and fetch the vector. Wookie 2.3.6 (measured with TCNT,
        // wookie-tests/quirks/W15): 11 cycles, and 2 cycles to leave WAI, whose registers are already stacked.
        int cycles = WookieMode ? (wasWaiting ? 2 : 11) : 12;
        Cycles += cycles;
        return new StepInfo(StepOutcome.Executed, at, null, cycles, name);
    }

    // ------------------------------------------------------------------ cycle counts

    /// <summary>The E-clock cycles of an instruction: the reference guide's count, or Wookie's where it differs.</summary>
    public int CyclesOf(OpcodeInfo info) => WookieMode ? WookieCycles(info) : info.Cycles;

    /// <summary>The E-clock cycles Wookie 2.3.6 counts for an instruction (the guide's count for most).</summary>
    public static int WookieCycles(OpcodeInfo info) =>
        WookieCycleChange.TryGetValue((info.Mnemonic, info.Mode), out int change) ? info.Cycles + change : info.Cycles;

    /// <summary>
    /// Instructions whose cycle count in Wookie 2.3.6 differs from the M68HC11ERG table, with the difference.
    /// Measured in Wookie by reading TCNT before and after each instruction for every instruction and addressing mode
    /// (tests/HC11Sim.Tests/Golden/cpu); WookieQuirks.md lists them.
    /// </summary>
    private static readonly Dictionary<(string, AddrMode), int> WookieCycleChange = new()
    {
        [("ASLD", AddrMode.Inherent)] = -1, [("LSLD", AddrMode.Inherent)] = -1,
        [("BCLR", AddrMode.Direct)] = -3,
        [("BSET", AddrMode.Direct)] = -1,
        [("CPD", AddrMode.Direct)] = -1,
        [("CPX", AddrMode.Immediate)] = -1, [("CPX", AddrMode.Direct)] = -1, [("CPX", AddrMode.Extended)] = -1,
        [("CPX", AddrMode.IndexedX)] = -1, [("CPX", AddrMode.IndexedY)] = -1,
        [("CPY", AddrMode.Immediate)] = -1, [("CPY", AddrMode.Direct)] = -1, [("CPY", AddrMode.Extended)] = -1,
        [("CPY", AddrMode.IndexedX)] = -1, [("CPY", AddrMode.IndexedY)] = -1,
        [("MUL", AddrMode.Inherent)] = +1,
        [("SBCA", AddrMode.Direct)] = -1, [("SBCB", AddrMode.Direct)] = -1,
        [("TST", AddrMode.IndexedY)] = -1,
    };

    // ------------------------------------------------------------------ memory helpers

    private byte Fetch8() => Bus.Fetch(PC++);

    private ushort Fetch16()
    {
        byte hi = Bus.Fetch(PC++);
        byte lo = Bus.Fetch(PC++);
        return (ushort)((hi << 8) | lo);
    }

    /// <summary>
    /// Added to the cycle count while a byte is read, so a timer register read sees the right moment. Wookie 2.3.6
    /// reads the high byte of a 16-bit operand one E cycle before the low byte, so LDD TCNT gives a value $100 too
    /// low whenever the low byte has just rolled over to $00 (WookieQuirks.md). The Motorola 68HC11 latches both
    /// bytes of TCNT together for a 16-bit read.
    /// </summary>
    public int ReadCycleAdjust { get; private set; }

    private ushort Read16(ushort addr)
    {
        if (WookieMode) ReadCycleAdjust = -1;
        byte hi;
        try { hi = Bus.Read(addr); }
        finally { ReadCycleAdjust = 0; }
        return (ushort)((hi << 8) | Bus.Read((ushort)(addr + 1)));
    }

    private void Write16(ushort addr, ushort v)
    {
        Bus.Write(addr, (byte)(v >> 8));
        Bus.Write((ushort)(addr + 1), (byte)v);
    }

    private void Push8(byte v, string tag)
    {
        Bus.Push(SP, v, tag);
        --SP;
    }

    /// <summary>Pushes low byte first, so the high byte ends up at the lower address (big-endian on the stack).</summary>
    private void Push16(ushort v, string tagHigh, string tagLow)
    {
        Push8((byte)v, tagLow);
        Push8((byte)(v >> 8), tagHigh);
    }

    private byte Pull8()
    {
        ++SP;
        return Bus.Pull(SP);
    }

    private ushort Pull16()
    {
        byte hi = Pull8();
        byte lo = Pull8();
        return (ushort)((hi << 8) | lo);
    }

    private void StackAll()
    {
        Push16(PC, "RetH", "RetL");
        Push16(Y, "YH", "YL");
        Push16(X, "XH", "XL");
        Push8(A, "A");
        Push8(B, "B");
        Push8(CCR, "CCR");
    }

    // ------------------------------------------------------------------ flag helpers

    private void NZ8(int r)
    {
        SetFlag(Ccr.N, (r & 0x80) != 0);
        SetFlag(Ccr.Z, (r & 0xFF) == 0);
    }

    private void NZ16(int r)
    {
        SetFlag(Ccr.N, (r & 0x8000) != 0);
        SetFlag(Ccr.Z, (r & 0xFFFF) == 0);
    }

    private void Logic8(int r) { NZ8(r); SetFlag(Ccr.V, false); }

    private void Logic16(int r) { NZ16(r); SetFlag(Ccr.V, false); }

    /// <summary>
    /// EORA/EORB flags. Wookie 2.3.6 sets N when the result is negative but never clears it, in every addressing mode
    /// except EORB n,Y, which follows the manual (WookieQuirks.md).
    /// </summary>
    private void EorFlags(int r)
    {
        bool n = Flag(Ccr.N);
        Logic8(r);
        if (WookieMode && n) SetFlag(Ccr.N, true);
    }

    /// <summary>TAB/TBA flags. Wookie 2.3.6 sets N and Z from the value but never clears them (WookieQuirks.md).</summary>
    private void TransferFlags(int r)
    {
        bool n = Flag(Ccr.N), z = Flag(Ccr.Z);
        Logic8(r);
        if (!WookieMode) return;
        if (n) SetFlag(Ccr.N, true);
        if (z) SetFlag(Ccr.Z, true);
    }

    private byte Add8(byte a, byte m, bool withCarry)
    {
        int c = withCarry && Flag(Ccr.C) ? 1 : 0;
        int r = a + m + c;
        SetFlag(Ccr.H, ((a ^ m ^ r) & 0x10) != 0);
        SetFlag(Ccr.V, ((a ^ r) & (m ^ r) & 0x80) != 0);
        SetFlag(Ccr.C, r > 0xFF);
        NZ8(r);
        return (byte)r;
    }

    private byte Sub8(byte a, byte m, bool withCarry)
    {
        int c = withCarry && Flag(Ccr.C) ? 1 : 0;
        int r = a - m - c;
        SetFlag(Ccr.V, ((a ^ m) & (a ^ r) & 0x80) != 0);
        SetFlag(Ccr.C, r < 0);
        NZ8(r);
        return (byte)r;
    }

    /// <summary>
    /// SBCA/SBCB. Motorola: A - M - C, with V and C from that 9-bit subtraction. Wookie 2.3.6 first adds C to M in
    /// 8 bits and then subtracts, so M = $FF with C = 1 subtracts 0 (C = 0), and V comes out wrong when M + C = $80.
    /// The result is the same either way (WookieQuirks.md).
    /// </summary>
    private byte Sbc(byte a, byte m) =>
        WookieMode ? Sub8(a, (byte)(m + (Flag(Ccr.C) ? 1 : 0)), false) : Sub8(a, m, true);

    private ushort Add16(ushort a, ushort m)
    {
        int r = a + m;
        SetFlag(Ccr.V, ((a ^ r) & (m ^ r) & 0x8000) != 0);
        SetFlag(Ccr.C, r > 0xFFFF);
        NZ16(r);
        return (ushort)r;
    }

    private ushort Sub16(ushort a, ushort m)
    {
        int r = a - m;
        SetFlag(Ccr.V, ((a ^ m) & (a ^ r) & 0x8000) != 0);
        SetFlag(Ccr.C, r < 0);
        NZ16(r);
        return (ushort)r;
    }

    // Read-modify-write helpers (shared by memory and accumulator forms). V = N xor C for shifts and rotates.
    private byte Asl(byte m) { int r = m << 1; SetFlag(Ccr.C, (m & 0x80) != 0); NZ8(r); ShiftV(); return (byte)r; }
    private byte Asr(byte m) { int r = (m >> 1) | (m & 0x80); SetFlag(Ccr.C, (m & 1) != 0); NZ8(r); RightShiftV(m, r); return (byte)r; }
    private byte Lsr(byte m) { int r = m >> 1; SetFlag(Ccr.C, (m & 1) != 0); NZ8(r); RightShiftV(m, r); return (byte)r; }
    private byte Rol(byte m) { int r = (m << 1) | (Flag(Ccr.C) ? 1 : 0); SetFlag(Ccr.C, (m & 0x80) != 0); NZ8(r); ShiftV(); return (byte)r; }
    private byte Ror(byte m) { int r = (m >> 1) | (Flag(Ccr.C) ? 0x80 : 0); SetFlag(Ccr.C, (m & 1) != 0); NZ8(r); RightShiftV(m, r); return (byte)r; }
    private void ShiftV() => SetFlag(Ccr.V, Flag(Ccr.N) ^ Flag(Ccr.C));

    /// <summary>
    /// V after a right shift or rotate. Motorola: V = N xor C (after the shift). Wookie 2.3.6: V = bit 7 of the
    /// operand xor bit 7 of the result, which is the same for left shifts but not for right shifts (WookieQuirks.md).
    /// </summary>
    private void RightShiftV(int operand, int result)
    {
        if (WookieMode) SetFlag(Ccr.V, ((operand ^ result) & 0x80) != 0);
        else ShiftV();
    }

    private byte Com(byte m) { int r = ~m & 0xFF; Logic8(r); SetFlag(Ccr.C, true); return (byte)r; }
    private byte Neg(byte m) { int r = (0 - m) & 0xFF; NZ8(r); SetFlag(Ccr.V, r == 0x80); SetFlag(Ccr.C, r != 0); return (byte)r; }
    private byte Inc(byte m) { int r = (m + 1) & 0xFF; NZ8(r); SetFlag(Ccr.V, m == 0x7F); return (byte)r; }
    private byte Dec(byte m) { int r = (m - 1) & 0xFF; NZ8(r); SetFlag(Ccr.V, m == 0x80); return (byte)r; }
    private byte Clr() { CCR = (byte)((CCR & 0xF0) | (byte)Ccr.Z); return 0; }
    private void Tst(byte m) { Logic8(m); SetFlag(Ccr.C, false); }

    // ------------------------------------------------------------------ execute

    private static Mn MnemonicOf(OpcodeInfo info) => mnemonicOf[OpcodeTable.PageOf(info.Prebyte) * 256 + info.Opcode];

    private StepOutcome Execute(OpcodeInfo info, ushort start)
    {
        ushort ea = 0;
        sbyte rel = 0;
        byte mask = 0;

        switch (info.Mode)
        {
            case AddrMode.Immediate:
                ea = PC;
                PC = (ushort)(PC + (info.Immediate16 ? 2 : 1));
                break;
            case AddrMode.Direct: ea = Fetch8(); break;
            case AddrMode.Extended: ea = Fetch16(); break;
            case AddrMode.IndexedX: ea = (ushort)(X + Fetch8()); break;
            case AddrMode.IndexedY: ea = (ushort)(Y + Fetch8()); break;
            case AddrMode.Relative: rel = (sbyte)Fetch8(); break;
        }
        if (info.Bit != BitOp.None) mask = Fetch8();
        if (info.Bit == BitOp.BitBranch) rel = (sbyte)Fetch8();

        bool immediate = info.Mode == AddrMode.Immediate;
        byte M8() => immediate ? Bus.Fetch(ea) : Bus.Read(ea);
        ushort M16() => immediate
            ? (ushort)((Bus.Fetch(ea) << 8) | Bus.Fetch((ushort)(ea + 1)))
            : Read16(ea);
        void Branch(bool cond) { if (cond) PC = (ushort)(PC + rel); }
        bool C() => Flag(Ccr.C);
        bool Z() => Flag(Ccr.Z);
        bool N() => Flag(Ccr.N);
        bool V() => Flag(Ccr.V);

        var mn = MnemonicOf(info);
        switch (mn)
        {
            // ---- loads and stores
            case Mn.LDAA: A = M8(); Logic8(A); break;
            case Mn.LDAB: B = M8(); Logic8(B); break;
            case Mn.LDD: D = M16(); Logic16(D); break;
            case Mn.LDX: X = M16(); Logic16(X); break;
            case Mn.LDY: Y = M16(); Logic16(Y); break;
            case Mn.LDS:
                SP = M16(); Logic16(SP);
                Bus.StackPointerLoaded(SP, setsBase: true);
                break;
            case Mn.STAA: Bus.Write(ea, A); Logic8(A); break;
            case Mn.STAB: Bus.Write(ea, B); Logic8(B); break;
            case Mn.STD: Write16(ea, D); Logic16(D); break;
            case Mn.STX: Write16(ea, X); Logic16(X); break;
            case Mn.STY: Write16(ea, Y); Logic16(Y); break;
            case Mn.STS: Write16(ea, SP); Logic16(SP); break;

            // ---- arithmetic
            case Mn.ADDA: A = Add8(A, M8(), false); break;
            case Mn.ADDB: B = Add8(B, M8(), false); break;
            case Mn.ADCA: A = Add8(A, M8(), true); break;
            case Mn.ADCB: B = Add8(B, M8(), true); break;
            case Mn.ABA: A = Add8(A, B, false); break;
            case Mn.ADDD: D = Add16(D, M16()); break;
            case Mn.SUBA: A = Sub8(A, M8(), false); break;
            case Mn.SUBB: B = Sub8(B, M8(), false); break;
            case Mn.SBCA: A = Sbc(A, M8()); break;
            case Mn.SBCB: B = Sbc(B, M8()); break;
            case Mn.SBA: A = Sub8(A, B, false); break;
            case Mn.SUBD: D = Sub16(D, M16()); break;
            case Mn.CMPA: Sub8(A, M8(), false); break;
            case Mn.CMPB: Sub8(B, M8(), false); break;
            case Mn.CBA: Sub8(A, B, false); break;
            case Mn.CPD: Sub16(D, M16()); break;
            case Mn.CPX: Sub16(X, M16()); break;
            case Mn.CPY: Sub16(Y, M16()); break;
            case Mn.ABX: X = (ushort)(X + B); break;
            case Mn.ABY: Y = (ushort)(Y + B); break;
            case Mn.MUL:
                D = (ushort)(A * B);
                SetFlag(Ccr.C, (B & 0x80) != 0);
                break;
            case Mn.IDIV:
                if (X == 0)
                {
                    X = 0xFFFF; // remainder in D is indeterminate per the Reference Manual; D is left unchanged
                    SetFlag(Ccr.C, true);
                }
                else
                {
                    ushort q = (ushort)(D / X), r = (ushort)(D % X);
                    X = q; D = r;
                    SetFlag(Ccr.C, false);
                }
                SetFlag(Ccr.Z, X == 0);
                SetFlag(Ccr.V, false);
                break;
            case Mn.FDIV:
            {
                bool divZero = X == 0, overflow = X <= D;
                if (overflow)
                {
                    X = 0xFFFF; // remainder indeterminate; D left unchanged
                }
                else
                {
                    uint num = (uint)D << 16;
                    ushort q = (ushort)(num / X), r = (ushort)(num % X);
                    X = q; D = r;
                }
                SetFlag(Ccr.Z, X == 0);
                SetFlag(Ccr.V, overflow);
                SetFlag(Ccr.C, divZero);
                break;
            }
            case Mn.DAA when WookieMode:
                WookieDaa();
                break;
            case Mn.DAA:
            {
                int a = A, hi = a >> 4, lo = a & 0x0F, corr = 0;
                bool carry = C();
                if (Flag(Ccr.H) || lo > 9) corr |= 0x06;
                if (carry || hi > 9 || (hi > 8 && lo > 9)) { corr |= 0x60; carry = true; }
                int r = a + corr;
                A = (byte)r;
                NZ8(r);
                SetFlag(Ccr.C, carry);
                // V is not defined for DAA; it is left as computed by the binary add of the correction.
                SetFlag(Ccr.V, ((a ^ r) & (corr ^ r) & 0x80) != 0);
                break;
            }

            // ---- logic
            case Mn.ANDA: A &= M8(); Logic8(A); break;
            case Mn.ANDB: B &= M8(); Logic8(B); break;
            case Mn.ORAA: A |= M8(); Logic8(A); break;
            case Mn.ORAB: B |= M8(); Logic8(B); break;
            case Mn.EORA: A ^= M8(); EorFlags(A); break;
            case Mn.EORB when info.Mode == AddrMode.IndexedY: B ^= M8(); Logic8(B); break;   // Wookie: as the manual here
            case Mn.EORB: B ^= M8(); EorFlags(B); break;
            case Mn.BITA: Logic8(A & M8()); break;
            case Mn.BITB: Logic8(B & M8()); break;

            // ---- read-modify-write on memory
            case Mn.ASL: case Mn.LSL: Bus.Write(ea, Asl(Bus.Read(ea))); break;
            case Mn.ASR when WookieMode && info.Mode == AddrMode.IndexedY:
                // Wookie 2.3.6 reads the operand at Y + offset but writes the result to X + offset (WookieQuirks.md).
                Bus.Write((ushort)(X + Bus.Fetch((ushort)(PC - 1))), Asr(Bus.Read(ea)));
                break;
            case Mn.ASR: Bus.Write(ea, Asr(Bus.Read(ea))); break;
            case Mn.LSR: Bus.Write(ea, Lsr(Bus.Read(ea))); break;
            case Mn.ROL: Bus.Write(ea, Rol(Bus.Read(ea))); break;
            case Mn.ROR:
            {
                byte r = Ror(Bus.Read(ea));
                if (WookieMode) SetFlag(Ccr.V, false);    // Wookie 2.3.6 clears V for ROR on memory (WookieQuirks.md)
                Bus.Write(ea, r);
                break;
            }
            case Mn.COM: Bus.Write(ea, Com(Bus.Read(ea))); break;
            case Mn.NEG: Bus.Write(ea, Neg(Bus.Read(ea))); break;
            case Mn.INC: Bus.Write(ea, Inc(Bus.Read(ea))); break;
            case Mn.DEC: Bus.Write(ea, Dec(Bus.Read(ea))); break;
            case Mn.CLR: Bus.Write(ea, Clr()); break;
            case Mn.TST: Tst(Bus.Read(ea)); break;

            // ---- accumulator forms
            case Mn.ASLA: case Mn.LSLA: A = Asl(A); break;
            case Mn.ASLB: case Mn.LSLB: B = Asl(B); break;
            case Mn.ASRA: A = Asr(A); break;
            case Mn.ASRB: B = Asr(B); break;
            case Mn.LSRA: A = Lsr(A); break;
            case Mn.LSRB: B = Lsr(B); break;
            case Mn.ROLA: A = Rol(A); break;
            case Mn.ROLB: B = Rol(B); break;
            case Mn.RORA: A = Ror(A); break;
            case Mn.RORB: B = Ror(B); break;
            case Mn.COMA: A = Com(A); break;
            case Mn.COMB: B = Com(B); break;
            case Mn.NEGA: A = Neg(A); break;
            case Mn.NEGB: B = Neg(B); break;
            case Mn.INCA: A = Inc(A); break;
            case Mn.INCB: B = Inc(B); break;
            case Mn.DECA: A = Dec(A); break;
            case Mn.DECB: B = Dec(B); break;
            case Mn.CLRA: A = Clr(); break;
            case Mn.CLRB: B = Clr(); break;
            case Mn.TSTA: Tst(A); break;
            case Mn.TSTB: Tst(B); break;
            case Mn.ASLD: case Mn.LSLD:
            {
                int d = D, r = d << 1;
                SetFlag(Ccr.C, (d & 0x8000) != 0);
                D = (ushort)r; NZ16(r); ShiftV();
                break;
            }
            case Mn.LSRD:
            {
                int d = D, r = d >> 1;
                SetFlag(Ccr.C, (d & 1) != 0);
                D = (ushort)r; NZ16(r);
                if (WookieMode) SetFlag(Ccr.V, ((d ^ r) & 0x8000) != 0);   // Wookie: bit 15 changed (WookieQuirks.md)
                else ShiftV();
                break;
            }

            // ---- index registers and transfers
            case Mn.INX: ++X; SetFlag(Ccr.Z, X == 0); break;
            case Mn.DEX: --X; SetFlag(Ccr.Z, X == 0); break;
            case Mn.INY: ++Y; SetFlag(Ccr.Z, Y == 0); break;
            case Mn.DEY: --Y; SetFlag(Ccr.Z, Y == 0); break;
            case Mn.XGDX: (D, X) = (X, D); break;
            case Mn.XGDY: (D, Y) = (Y, D); break;
            case Mn.TAB: B = A; TransferFlags(B); break;
            case Mn.TBA: A = B; TransferFlags(A); break;
            case Mn.TPA: A = CCR; break;
            case Mn.TAP: CCR = ClampX(A); break;

            // ---- stack
            case Mn.INS:
                Bus.StackInstruction(start);
                Bus.StackPointerAdjusted(SP, (ushort)(SP + 1));
                ++SP;
                break;
            case Mn.DES:
                Bus.StackInstruction(start);
                Bus.StackPointerAdjusted(SP, (ushort)(SP - 1));
                --SP;
                break;
            case Mn.TSX: WookieUncheckedStack(start); X = (ushort)(SP + 1); break;
            case Mn.TSY: WookieUncheckedStack(start); Y = (ushort)(SP + 1); break;
            case Mn.TXS: SP = (ushort)(X - 1); Bus.StackPointerLoaded(SP, setsBase: false); break;
            case Mn.TYS: SP = (ushort)(Y - 1); Bus.StackPointerLoaded(SP, setsBase: false); break;
            case Mn.PSHA: Bus.StackInstruction(start); Push8(A, "A"); break;
            case Mn.PSHB: Bus.StackInstruction(start); Push8(B, "B"); break;
            case Mn.PSHX: Bus.StackInstruction(start); Push16(X, "XH", "XL"); break;
            case Mn.PSHY: Bus.StackInstruction(start); Push16(Y, "YH", "YL"); break;
            case Mn.PULA: Bus.StackInstruction(start); A = Pull8(); break;
            case Mn.PULB: Bus.StackInstruction(start); B = Pull8(); break;
            case Mn.PULX: Bus.StackInstruction(start); X = Pull16(); break;
            case Mn.PULY: Bus.StackInstruction(start); Y = Pull16(); break;

            // ---- jumps, subroutines, interrupts
            case Mn.JMP: PC = ea; break;
            case Mn.JSR:
                Bus.StackInstruction(start);
                Push16(PC, "RetH", "RetL");
                PC = ea;
                break;
            case Mn.BSR:
                Bus.StackInstruction(start);
                Push16(PC, "RetH", "RetL");
                PC = (ushort)(PC + rel);
                break;
            case Mn.RTS: Bus.StackInstruction(start); PC = Pull16(); break;
            case Mn.RTI:
            {
                WookieUncheckedStack(start);
                byte ccr = Pull8();
                B = Pull8();
                A = Pull8();
                X = Pull16();
                Y = Pull16();
                PC = Pull16();
                CCR = ClampX(ccr);
                break;
            }
            case Mn.SWI:
                WookieUncheckedStack(start);
                StackAll();
                SetFlag(Ccr.I, true);
                PC = Read16(VectorAddress(VectorSwi));
                break;
            case Mn.WAI:
                WookieUncheckedStack(start);
                StackAll();
                Waiting = true;
                return StepOutcome.Waiting;
            case Mn.STOP:
                if (StopAlwaysHalts || !Flag(Ccr.S)) return StepOutcome.Stopped;
                break;
            case Mn.NOP: break;

            // ---- condition code operations
            case Mn.CLC: SetFlag(Ccr.C, false); break;
            case Mn.SEC: SetFlag(Ccr.C, true); break;
            case Mn.CLV: SetFlag(Ccr.V, false); break;
            case Mn.SEV: SetFlag(Ccr.V, true); break;
            case Mn.CLI: SetFlag(Ccr.I, false); break;
            case Mn.SEI: SetFlag(Ccr.I, true); break;

            // ---- branches
            case Mn.BRA: Branch(true); break;
            case Mn.BRN: break;
            case Mn.BCC: case Mn.BHS: Branch(!C()); break;
            case Mn.BCS: case Mn.BLO: Branch(C()); break;
            case Mn.BEQ: Branch(Z()); break;
            case Mn.BNE: Branch(!Z()); break;
            case Mn.BMI: Branch(N()); break;
            case Mn.BPL: Branch(!N()); break;
            case Mn.BVS: Branch(V()); break;
            case Mn.BVC: Branch(!V()); break;
            case Mn.BHI: Branch(!C() && !Z()); break;
            case Mn.BLS: Branch(C() || Z()); break;
            case Mn.BGE: Branch(N() == V()); break;
            case Mn.BLT: Branch(N() != V()); break;
            case Mn.BGT: Branch(!Z() && N() == V()); break;
            case Mn.BLE: Branch(Z() || N() != V()); break;

            // ---- bit manipulation
            case Mn.BSET: { byte r = (byte)(Bus.Read(ea) | mask); Bus.Write(ea, r); Logic8(r); break; }
            case Mn.BCLR:
            {
                byte r = (byte)(Bus.Read(ea) & ~mask);
                Bus.Write(ea, r);
                if (WookieMode) NZ8(r);       // Wookie 2.3.6 leaves V unchanged; Motorola clears it (WookieQuirks.md)
                else Logic8(r);
                break;
            }
            case Mn.BRSET: Branch((~Bus.Read(ea) & mask) == 0); break;
            case Mn.BRCLR: Branch((Bus.Read(ea) & mask) == 0); break;

            default:
                throw new SimulationException($"Illegal opcode fetched at {start:x4}", start);
        }
        return StepOutcome.Executed;
    }

    /// <summary>
    /// DAA as Wookie 2.3.6 does it: the nine rows of the Motorola DAA table (Reference Manual, DAA in appendix A) give
    /// the correction and the new C. For any other combination of C, H, and the two digits (which a BCD addition
    /// cannot produce), Wookie adds 1 and sets C. N and Z come from the result; H and V are unchanged.
    /// </summary>
    private void WookieDaa()
    {
        int a = A, hi = a >> 4, lo = a & 0x0F;
        bool c = Flag(Ccr.C), h = Flag(Ccr.H);
        int add; bool carry;
        if (!c && !h && hi <= 9 && lo <= 9) { add = 0x00; carry = false; }
        else if (!c && !h && hi <= 8 && lo >= 10) { add = 0x06; carry = false; }
        else if (!c && h && hi <= 9 && lo <= 3) { add = 0x06; carry = false; }
        else if (!c && !h && hi >= 10 && lo <= 9) { add = 0x60; carry = true; }
        else if (!c && !h && hi >= 9 && lo >= 10) { add = 0x66; carry = true; }
        else if (!c && h && hi >= 10 && lo <= 3) { add = 0x66; carry = true; }
        else if (c && !h && hi <= 2 && lo <= 9) { add = 0x60; carry = true; }
        else if (c && !h && hi <= 2 && lo >= 10) { add = 0x66; carry = true; }
        else if (c && h && hi <= 3 && lo <= 3) { add = 0x66; carry = true; }
        else { add = 0x01; carry = true; }
        A = (byte)(a + add);
        NZ8(A);
        SetFlag(Ccr.C, carry);
    }

    /// <summary>
    /// The "stack undefined" check for RTI, SWI, WAI, TSX, and TSY. Wookie 2.3.6 does not check these (it checks JSR,
    /// BSR, RTS, PSH, PUL, INS, and DES), so with Behavior.Wookie they run with an undefined stack
    /// (wookie-tests/quirks/W16).
    /// </summary>
    private void WookieUncheckedStack(ushort start)
    {
        if (!WookieMode) Bus.StackInstruction(start);
    }

    /// <summary>The X bit can be cleared by TAP or RTI but cannot be set by software.</summary>
    private byte ClampX(byte newCcr)
    {
        if (!Flag(Ccr.X)) newCcr &= (byte)~Ccr.X;
        return newCcr;
    }

    /// <summary>Mnemonic per (prebyte page, opcode). Shared opcodes (ASL/LSL, BCC/BHS, BCS/BLO) keep the first entry; they execute identically.</summary>
    private static Mn[] BuildMnemonicMap()
    {
        var map = new Mn[4 * 256];
        var seen = new bool[4 * 256];
        foreach (var o in OpcodeTable.All)
        {
            int k = OpcodeTable.PageOf(o.Prebyte) * 256 + o.Opcode;
            if (seen[k]) continue;
            seen[k] = true;
            map[k] = Enum.Parse<Mn>(o.Mnemonic);
        }
        return map;
    }
}
