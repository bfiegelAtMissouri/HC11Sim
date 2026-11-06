namespace HC11Sim.Core;

public enum AddrMode { Inherent, Immediate, Direct, Extended, IndexedX, IndexedY, Relative }

/// <summary>Bit-manipulation operand shape: none, address+mask (BSET/BCLR), address+mask+branch (BRSET/BRCLR).</summary>
public enum BitOp { None, Bit, BitBranch }

/// <summary>One row of the M68HC11 instruction set table (one mnemonic in one addressing mode).</summary>
public sealed record OpcodeInfo(
    string Mnemonic,
    AddrMode Mode,
    byte Prebyte,      // 0x00 when the opcode has no prebyte; otherwise 0x18, 0x1A, or 0xCD
    byte Opcode,
    int Bytes,         // total instruction length including prebyte
    int Cycles,        // E-clock cycles from the reference table
    string Flags,      // S X H I N Z V C; '-' unaffected, '*' affected, '0'/'1' forced, 'v' clear-only
    bool Immediate16,  // immediate operand is 16 bits
    BitOp Bit)
{
    public bool HasPrebyte => Prebyte != 0;
    public int OperandBytes => Bytes - 1 - (HasPrebyte ? 1 : 0);
}

public static partial class OpcodeTable
{
    /// <summary>Decode table indexed by prebyte page (0 = none, 1 = $18, 2 = $1A, 3 = $CD) and opcode.</summary>
    /// <remarks>Built lazily: the order of static field initializers across partial-class files is not defined.</remarks>
    private static OpcodeInfo?[,]? decode;

    private static Dictionary<string, OpcodeInfo[]>? byMnemonic;

    /// <summary>Canonical mnemonic (upper case) to its addressing-mode variants.</summary>
    public static IReadOnlyDictionary<string, OpcodeInfo[]> ByMnemonic =>
        byMnemonic ??= All.GroupBy(o => o.Mnemonic).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Alternate mnemonics accepted in addition to the official Motorola mnemonics: those Wookie 2.3.6 accepts
    /// (found by assembling test programs in Wookie).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["LDA"] = "LDAA", ["LDB"] = "LDAB", ["STA"] = "STAA", ["STB"] = "STAB",
        ["CMPD"] = "CPD", ["CMPX"] = "CPX", ["CMPY"] = "CPY",
        ["ORA"] = "ORAA", ["ORB"] = "ORAB", ["LDAD"] = "LDD", ["STAD"] = "STD",
    };

    public static int PageOf(byte prebyte) => prebyte switch { 0x00 => 0, 0x18 => 1, 0x1A => 2, 0xCD => 3, _ => -1 };

    public static bool IsPrebyte(byte b) => b == 0x18 || b == 0x1A || b == 0xCD;

    public static OpcodeInfo? Decode(byte prebyte, byte opcode)
    {
        int page = PageOf(prebyte);
        decode ??= BuildDecode();
        return page < 0 ? null : decode[page, opcode];
    }

    public static OpcodeInfo[]? Lookup(string mnemonic)
    {
        if (Aliases.TryGetValue(mnemonic, out var canonical)) mnemonic = canonical;
        // TEST is a factory test-mode instruction; Wookie does not accept it.
        if (mnemonic.Equals("TEST", StringComparison.OrdinalIgnoreCase)) return null;
        return ByMnemonic.TryGetValue(mnemonic, out var v) ? v : null;
    }

    private static OpcodeInfo?[,] BuildDecode()
    {
        var t = new OpcodeInfo?[4, 256];
        foreach (var o in All)
        {
            int page = PageOf(o.Prebyte);
            // ASL/LSL, BCC/BHS and BCS/BLO share opcodes; keep the first (ASL, BCC, BCS) for disassembly.
            t[page, o.Opcode] ??= o;
        }
        return t;
    }
}
