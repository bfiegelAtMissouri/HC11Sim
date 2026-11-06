using HC11Sim.Core.Cpu;
using HC11Sim.Core.Simulation;

namespace HC11Sim.Core.Help;

/// <summary>
/// Explains the instruction that just ran in words: the arithmetic it did (in hex, unsigned, and signed), and why
/// each condition code came out as it did, or why a branch was or was not taken. The flag reasons are the Motorola
/// rules (M68HC11 Reference Manual, appendix A). Where the flags HC11Sim actually set differ from those rules (with
/// Wookie behavior, the instructions listed in WookieQuirks.md), the explanation says so.
/// </summary>
public static class StepExplainer
{
    private static readonly HashSet<string> Word = new(StringComparer.Ordinal)
    { "ADDD", "SUBD", "CPD", "CPX", "CPY", "LDD", "LDX", "LDY", "LDS", "STD", "STX", "STY", "STS" };

    /// <summary>The explanation, or null for an instruction with nothing to explain (JSR, PSHA, NOP, ...).</summary>
    /// <param name="memory">Reads memory as it is now (after the instruction), without side effects.</param>
    /// <param name="writtenAs">The mnemonic as written in the source, when it is another name for the instruction
    /// (BHS for BCC, BLO for BCS), so the explanation uses it.</param>
    public static string? Explain(LastStep step, CpuState after, Func<int, byte> memory, string? writtenAs = null)
    {
        var info = step.Instruction;
        string mn = info.Mnemonic.ToUpperInvariant();
        var before = step.Before;
        var e = new Context(step, after, memory, mn) { WrittenAs = writtenAs?.ToUpperInvariant() };
        string? text = mn switch
        {
            "ADDA" or "ADDB" or "ADCA" or "ADCB" => Add8(e, Acc(mn, before), e.M, mn.StartsWith("ADC") ? before.CCR & 1 : 0, Acc(mn, after)),
            "ABA" => Add8(e, before.A, before.B, 0, after.A, "A + B"),
            "ADDD" => Add16(e, before.D, e.M, after.D),
            "SUBA" or "SUBB" or "SBCA" or "SBCB" or "CMPA" or "CMPB" =>
                Sub8(e, Acc(mn, before), e.M, mn.StartsWith("SBC") ? before.CCR & 1 : 0, mn.StartsWith("CMP")),
            "SBA" => Sub8(e, before.A, before.B, 0, compare: false, "A − B"),
            "CBA" => Sub8(e, before.A, before.B, 0, compare: true, "A − B"),
            "SUBD" or "CPD" => Sub16(e, before.D, e.M, mn == "CPD", "D"),
            "CPX" => Sub16(e, before.X, e.M, compare: true, "X"),
            "CPY" => Sub16(e, before.Y, e.M, compare: true, "Y"),
            "INCA" or "INCB" or "INC" or "DECA" or "DECB" or "DEC" => IncDec(e, mn.StartsWith("INC")),
            "INX" or "INY" or "DEX" or "DEY" => $"{mn}: {Reg16Name(mn)} = {H16(Reg16(mn, before))} → {H16(Reg16(mn, after))}. " +
                                               $"Only Z changes: Z = {Bit(after, Ccr.Z)} ({(Reg16(mn, after) == 0 ? "the result is zero" : "the result is not zero")}).",
            "NEGA" or "NEGB" or "NEG" => Neg(e),
            "CLRA" or "CLRB" or "CLR" => $"{mn}: the result is $00, so N = 0 and Z = 1; V = 0 and C = 0 always.",
            "COMA" or "COMB" or "COM" => Unary(e, (v, r) => $"every bit inverted: {H8(v)} → {H8(r)}", "V = 0 and C = 1 always"),
            "TSTA" or "TSTB" or "TST" => Unary(e, (v, _) => $"tests {H8(v)} ({v} unsigned, {S8(v)} signed)", "V = 0 and C = 0 always", noResult: true),
            "LDAA" or "LDAB" or "LDD" or "LDX" or "LDY" or "LDS" or "ANDA" or "ANDB" or "ORAA" or "ORAB" or "EORA" or "EORB"
                or "BITA" or "BITB" or "TAB" or "TBA" or "STAA" or "STAB" or "STD" or "STX" or "STY" or "STS" => Logic(e),
            "ASLA" or "ASLB" or "ASL" or "LSLA" or "LSLB" or "LSL" or "ASRA" or "ASRB" or "ASR" or "LSRA" or "LSRB" or "LSR"
                or "ROLA" or "ROLB" or "ROL" or "RORA" or "RORB" or "ROR" => Shift8(e),
            "ASLD" or "LSLD" or "LSRD" => Shift16(e),
            "MUL" => $"MUL: A × B = {H8(before.A)} × {H8(before.B)} = {before.A} × {before.B} = {before.A * before.B} = {H16(after.D)} in D. " +
                     $"C = {Bit(after, Ccr.C)} (bit 7 of B, the low byte of the product; ADCA #0 after MUL rounds A).",
            "IDIV" => before.X == 0
                ? $"IDIV: division by zero: X = $FFFF and C = 1."
                : $"IDIV: D ÷ X = {before.D} ÷ {before.X} = {before.D / before.X} remainder {before.D % before.X}: the quotient goes to X ({H16(after.X)}), " +
                  $"the remainder to D ({H16(after.D)}). Z = {Bit(after, Ccr.Z)} (quotient {(after.X == 0 ? "is" : "is not")} zero), V = 0, C = 0.",
            "BRA" => $"BRA: always branches, to {H16(after.PC)}.",
            "BRN" => "BRN: never branches (it is a 2-byte, 3-cycle no-operation).",
            "BEQ" or "BNE" or "BCC" or "BHS" or "BCS" or "BLO" or "BPL" or "BMI" or "BVC" or "BVS"
                or "BHI" or "BLS" or "BGE" or "BLT" or "BGT" or "BLE" => Branch(e),
            "BRSET" or "BRCLR" => BitBranch(e),
            "BSET" or "BCLR" => BitSetClear(e),
            _ => null,
        };
        // Negative numbers with a minus sign, to match the − of the subtractions.
        return text == null ? null : System.Text.RegularExpressions.Regex.Replace(text, @"(?<![\w$])-(?=\d)", "−");
    }

    // ------------------------------------------------------------------ context

    private sealed class Context
    {
        public readonly LastStep Step;
        public readonly CpuState Before, After;
        public readonly Func<int, byte> Memory;
        public readonly string Mn;
        /// <summary>The operand value: the immediate value, or the byte or word read from memory.</summary>
        public readonly int M;
        /// <summary>Where the operand came from, for example "#$05" or "$B000" or "2,X = $B002".</summary>
        public readonly string Where;

        public Context(LastStep step, CpuState after, Func<int, byte> memory, string mn)
        {
            Step = step;
            Before = step.Before;
            After = after;
            Memory = memory;
            Mn = mn;
            var info = step.Instruction;
            bool word = Word.Contains(mn);
            int operandAt = step.Address + (info.HasPrebyte ? 2 : 1);
            if (info.Mode == AddrMode.Immediate)
            {
                M = info.Immediate16 ? memory(operandAt) << 8 | memory(operandAt + 1) : memory(operandAt);
                Where = "#" + (info.Immediate16 ? H16(M) : H8(M));
            }
            else if (step.Reads.Length > 0)
            {
                M = word && step.Reads.Length >= 2 ? step.Reads[0].Value << 8 | step.Reads[1].Value : step.Reads[0].Value;
                Where = H16(step.Reads[0].Address);
            }
            else
            {
                Where = "";
            }
        }

        public string? WrittenAs { get; init; }

        /// <summary>"M" with where it came from: "M (#$05)" or "M (at $B000)".</summary>
        public string MName => Where.Length == 0 ? "M" : Where[0] == '#' ? $"M ({Where})" : $"M (at {Where})";
    }

    // ------------------------------------------------------------------ arithmetic

    private static string Add8(Context e, int a, int m, int carryIn, int result, string? what = null)
    {
        int sum = a + m + carryIn;
        bool c = sum > 0xFF, v = ((a ^ result) & (m ^ result) & 0x80) != 0, h = ((a & 0xF) + (m & 0xF) + carryIn) > 0xF;
        string carry = carryIn != 0 ? " + C" : "";
        string expression = what != null ? what : $"{AccName(e.Mn)} + {e.MName}{carry}";
        string text = $"{e.Mn}: {expression} = {H8(a)} + {H8(m)}{(carryIn != 0 ? " + 1" : "")} = {H8(result & 0xFF)}. " +
                      $"Unsigned {a} + {m}{(carryIn != 0 ? " + 1" : "")} = {sum}{(c ? ", more than 255" : "")}; " +
                      $"signed {S8(a)} + {Paren(S8(m))}{(carryIn != 0 ? " + 1" : "")} = {S8(a) + S8(m) + carryIn}{(v ? ", outside −128 to 127" : "")}. ";
        return text + Flags(e,
            (Ccr.H, h, h ? "carry from bit 3 to bit 4" : "no carry from bit 3"),
            (Ccr.N, (result & 0x80) != 0, $"bit 7 of {H8(result & 0xFF)}"),
            (Ccr.Z, (result & 0xFF) == 0, (result & 0xFF) == 0 ? "the result is zero" : "the result is not zero"),
            (Ccr.V, v, v ? "signed overflow" : "no signed overflow"),
            (Ccr.C, c, c ? "carry out of bit 7: the unsigned sum does not fit in 8 bits" : "no carry out of bit 7"));
    }

    private static string Add16(Context e, int d, int m, int result)
    {
        int sum = d + m;
        bool c = sum > 0xFFFF, v = ((d ^ result) & (m ^ result) & 0x8000) != 0;
        return $"ADDD: D + {e.MName} = {H16(d)} + {H16(m)} = {H16(result)}. Unsigned {d} + {m} = {sum}{(c ? ", more than 65,535" : "")}; " +
               $"signed {S16(d)} + {Paren(S16(m))} = {S16(d) + S16(m)}{(v ? ", outside −32,768 to 32,767" : "")}. " +
               Flags(e,
                   (Ccr.N, (result & 0x8000) != 0, $"bit 15 of {H16(result)}"),
                   (Ccr.Z, result == 0, result == 0 ? "the result is zero" : "the result is not zero"),
                   (Ccr.V, v, v ? "signed overflow" : "no signed overflow"),
                   (Ccr.C, c, c ? "carry out of bit 15" : "no carry out of bit 15"));
    }

    private static string Sub8(Context e, int a, int m, int borrowIn, bool compare, string? what = null)
    {
        int result = (a - m - borrowIn) & 0xFF;
        bool c = a < m + borrowIn;
        bool v = ((a ^ m) & (a ^ result) & 0x80) != 0;
        string name = what ?? $"{AccName(e.Mn)} − {e.MName}{(e.Mn.StartsWith("SBC") ? " − C" : "")}";
        string text = $"{e.Mn}: {name} = {H8(a)} − {H8(m)}{(borrowIn != 0 ? " − 1" : "")} = {H8(result)}" +
                      (compare ? $"; a compare only sets the flags ({AccName(e.Mn, what)} is unchanged). " : ". ") +
                      $"Unsigned {a} − {m}{(borrowIn != 0 ? " − 1" : "")}{(c ? " needs a borrow" : $" = {a - m - borrowIn}")}; " +
                      $"signed {S8(a)} − {Paren(S8(m))}{(borrowIn != 0 ? " − 1" : "")} = {S8(a) - S8(m) - borrowIn}{(v ? ", outside −128 to 127" : "")}. ";
        return text + Flags(e,
            (Ccr.N, (result & 0x80) != 0, $"bit 7 of {H8(result)}"),
            (Ccr.Z, result == 0, result == 0 ? (compare ? "the values are equal" : "the result is zero") : (compare ? "the values differ" : "the result is not zero")),
            (Ccr.V, v, v ? "signed overflow" : "no signed overflow"),
            (Ccr.C, c, c ? (compare ? "borrow: unsigned, the first value is smaller" : "borrow: unsigned, M is larger") : "no borrow"));
    }

    private static string Sub16(Context e, int r, int m, bool compare, string reg)
    {
        int result = (r - m) & 0xFFFF;
        bool c = r < m, v = ((r ^ m) & (r ^ result) & 0x8000) != 0;
        return $"{e.Mn}: {reg} − {e.MName} = {H16(r)} − {H16(m)} = {H16(result)}" +
               (compare ? $"; a compare only sets the flags ({reg} is unchanged). " : ". ") +
               $"Unsigned {r} − {m}{(c ? " needs a borrow" : $" = {r - m}")}; signed {S16(r)} − {Paren(S16(m))} = {S16(r) - S16(m)}" +
               $"{(v ? ", outside −32,768 to 32,767" : "")}. " +
               Flags(e,
                   (Ccr.N, (result & 0x8000) != 0, $"bit 15 of {H16(result)}"),
                   (Ccr.Z, result == 0, result == 0 ? (compare ? "the values are equal" : "the result is zero") : (compare ? "the values differ" : "the result is not zero")),
                   (Ccr.V, v, v ? "signed overflow" : "no signed overflow"),
                   (Ccr.C, c, c ? "borrow: unsigned, the first value is smaller" : "no borrow"));
    }

    private static (int Value, int Result, string Where) Rmw(Context e)
    {
        string mn = e.Mn;
        if (mn.EndsWith('A') && e.Step.Instruction.Mode == AddrMode.Inherent) return (e.Before.A, e.After.A, "A");
        if (mn.EndsWith('B') && e.Step.Instruction.Mode == AddrMode.Inherent) return (e.Before.B, e.After.B, "B");
        int address = e.Step.Reads.Length > 0 ? e.Step.Reads[0].Address : 0;
        return (e.M, e.Memory(address), $"the byte at {H16(address)}");
    }

    private static string IncDec(Context e, bool inc)
    {
        var (value, result, where) = Rmw(e);
        bool v = inc ? value == 0x7F : value == 0x80;
        return $"{e.Mn}: {where} = {H8(value)} {(inc ? "+" : "−")} 1 = {H8(result)} (signed {S8(value)} → {S8(result)}). " +
               Flags(e,
                   (Ccr.N, (result & 0x80) != 0, $"bit 7 of {H8(result)}"),
                   (Ccr.Z, result == 0, result == 0 ? "the result is zero" : "the result is not zero"),
                   (Ccr.V, v, v ? (inc ? "$7F + 1: signed 127 + 1 does not fit" : "$80 − 1: signed −128 − 1 does not fit") : "no signed overflow")) +
               $" C does not change ({(inc ? "INC" : "DEC")} cannot detect an unsigned carry).";
    }

    private static string Neg(Context e)
    {
        var (value, result, where) = Rmw(e);
        return $"{e.Mn}: {where} = 0 − {H8(value)} = {H8(result)} (signed {S8(value)} → {S8(result)}). " +
               Flags(e,
                   (Ccr.N, (result & 0x80) != 0, $"bit 7 of {H8(result)}"),
                   (Ccr.Z, result == 0, result == 0 ? "the result is zero" : "the result is not zero"),
                   (Ccr.V, result == 0x80, result == 0x80 ? "−(−128) does not fit in 8 bits" : "no signed overflow"),
                   (Ccr.C, result != 0, result != 0 ? "C = 1 unless the result is $00" : "the result is $00"));
    }

    private static string Unary(Context e, Func<int, int, string> describe, string fixedFlags, bool noResult = false)
    {
        var (value, result, where) = Rmw(e);
        int shown = noResult ? value : result;
        return $"{e.Mn}: {where}: {describe(value, result)}. " +
               Flags(e,
                   (Ccr.N, (shown & 0x80) != 0, $"bit 7 of {H8(shown)}"),
                   (Ccr.Z, shown == 0, shown == 0 ? "the value is zero" : "the value is not zero")) + $" {fixedFlags}.";
    }

    /// <summary>Loads, stores, transfers, and AND/OR/EOR/BIT: N and Z come from the value, and V is cleared.</summary>
    private static string Logic(Context e)
    {
        string mn = e.Mn;
        bool word = Word.Contains(mn);
        int value = mn switch
        {
            "LDAA" or "ANDA" or "ORAA" or "EORA" or "TBA" => e.After.A,
            "LDAB" or "ANDB" or "ORAB" or "EORB" or "TAB" => e.After.B,
            "LDD" => e.After.D, "LDX" => e.After.X, "LDY" => e.After.Y, "LDS" => e.After.SP,
            "STAA" => e.Before.A, "STAB" => e.Before.B, "STD" => e.Before.D, "STX" => e.Before.X, "STY" => e.Before.Y, "STS" => e.Before.SP,
            "BITA" => e.Before.A & e.M, "BITB" => e.Before.B & e.M,
            _ => 0,
        };
        string what = mn switch
        {
            "ANDA" or "ANDB" => $"{AccName(mn)} AND {e.MName} = {H8(Acc(mn, e.Before))} AND {H8(e.M)} = {H8(value)}",
            "ORAA" or "ORAB" => $"{AccName(mn)} OR {e.MName} = {H8(Acc(mn, e.Before))} OR {H8(e.M)} = {H8(value)}",
            "EORA" or "EORB" => $"{AccName(mn)} EOR {e.MName} = {H8(Acc(mn, e.Before))} EOR {H8(e.M)} = {H8(value)}",
            "BITA" or "BITB" => $"{AccName(mn)} AND {e.MName} = {H8(Acc(mn, e.Before))} AND {H8(e.M)} = {H8(value)} (only the flags change)",
            "TAB" => $"B ← A = {H8(value)}",
            "TBA" => $"A ← B = {H8(value)}",
            _ when mn.StartsWith("ST") => $"stores {(word ? H16(value) : H8(value))}",
            _ => $"loads {(word ? H16(value) : H8(value))}{(e.Where.Length > 0 && e.Where[0] != '#' ? $" from {e.Where}" : "")}",
        };
        int top = word ? 0x8000 : 0x80;
        return $"{mn}: {what}. " +
               Flags(e,
                   (Ccr.N, (value & top) != 0, $"bit {(word ? 15 : 7)} of {(word ? H16(value) : H8(value))}"),
                   (Ccr.Z, value == 0, value == 0 ? "the value is zero" : "the value is not zero"),
                   (Ccr.V, false, "always cleared")) +
               (mn.StartsWith("LD") || mn.StartsWith("ST") || mn is "TAB" or "TBA" ? "" : " C does not change.");
    }

    private static string Shift8(Context e)
    {
        var (value, result, where) = Rmw(e);
        string kind = e.Mn[..3];
        bool left = kind is "ASL" or "LSL" or "ROL";
        int oldC = e.Before.CCR & 1;
        bool c = left ? (value & 0x80) != 0 : (value & 1) != 0;
        bool n = (result & 0x80) != 0;
        string how = kind switch
        {
            "ASL" or "LSL" => "shifted left; 0 enters bit 0 and bit 7 goes to C",
            "LSR" => "shifted right; 0 enters bit 7 and bit 0 goes to C",
            "ASR" => "shifted right; bit 7 is kept (the sign) and bit 0 goes to C",
            "ROL" => $"rotated left through C; the old C ({oldC}) enters bit 0 and bit 7 goes to C",
            _ => $"rotated right through C; the old C ({oldC}) enters bit 7 and bit 0 goes to C",
        };
        return $"{e.Mn}: {where} = %{Bin8(value)} {how}: %{Bin8(result)} ({H8(result)}). " +
               Flags(e,
                   (Ccr.N, n, $"bit 7 of {H8(result)}"),
                   (Ccr.Z, result == 0, result == 0 ? "the result is zero" : "the result is not zero"),
                   (Ccr.V, n ^ c, "V = N XOR C after the shift"),
                   (Ccr.C, c, left ? $"the old bit 7 was {(c ? 1 : 0)}" : $"the old bit 0 was {(c ? 1 : 0)}"));
    }

    private static string Shift16(Context e)
    {
        int value = e.Before.D, result = e.After.D;
        bool left = e.Mn != "LSRD";
        bool c = left ? (value & 0x8000) != 0 : (value & 1) != 0;
        bool n = (result & 0x8000) != 0;
        return $"{e.Mn}: D = {H16(value)} shifted {(left ? "left" : "right")} = {H16(result)} " +
               $"({(left ? "×" : "÷")} 2, unsigned {value} → {result}). " +
               Flags(e,
                   (Ccr.N, n, $"bit 15 of {H16(result)}"),
                   (Ccr.Z, result == 0, result == 0 ? "the result is zero" : "the result is not zero"),
                   (Ccr.V, n ^ c, "V = N XOR C after the shift"),
                   (Ccr.C, c, left ? $"the old bit 15 was {(c ? 1 : 0)}" : $"the old bit 0 was {(c ? 1 : 0)}"));
    }

    // ------------------------------------------------------------------ branches

    private static string Branch(Context e)
    {
        byte ccr = e.Before.CCR;
        int n = ccr >> 3 & 1, z = ccr >> 2 & 1, v = ccr >> 1 & 1, c = ccr & 1;
        var (rule, value, meaning) = e.Mn switch
        {
            "BEQ" => ("Z = 1", z == 1, "equal, or the result was zero"),
            "BNE" => ("Z = 0", z == 0, "not equal, or the result was not zero"),
            "BCC" or "BHS" => ("C = 0", c == 0, "unsigned: higher or the same"),
            "BCS" or "BLO" => ("C = 1", c == 1, "unsigned: lower"),
            "BPL" => ("N = 0", n == 0, "the result was positive or zero"),
            "BMI" => ("N = 1", n == 1, "the result was negative"),
            "BVC" => ("V = 0", v == 0, "no signed overflow"),
            "BVS" => ("V = 1", v == 1, "signed overflow"),
            "BHI" => ("C + Z = 0", (c | z) == 0, "unsigned: higher"),
            "BLS" => ("C + Z = 1", (c | z) == 1, "unsigned: lower or the same"),
            "BGE" => ("N ⊕ V = 0", (n ^ v) == 0, "signed: greater or equal"),
            "BLT" => ("N ⊕ V = 1", (n ^ v) == 1, "signed: less"),
            "BGT" => ("Z + (N ⊕ V) = 0", (z | (n ^ v)) == 0, "signed: greater"),
            _ => ("Z + (N ⊕ V) = 1", (z | (n ^ v)) == 1, "signed: less or equal"),
        };
        string flags = $"N = {n}, Z = {z}, V = {v}, C = {c}";
        string name = (e.Mn, e.WrittenAs) switch
        {
            ("BCC", "BHS") => "BHS (the same instruction as BCC)",
            ("BCS", "BLO") => "BLO (the same instruction as BCS)",
            ("BCC", _) => "BCC (also written BHS)",
            ("BCS", _) => "BCS (also written BLO)",
            _ => e.Mn,
        };
        int next = (e.Step.Address + e.Step.Instruction.Bytes) & 0xFFFF;
        return value
            ? $"{name} branches when {rule} ({meaning}). With {flags}, that is true, so the branch was taken, to {H16(e.After.PC)}."
            : $"{name} branches when {rule} ({meaning}). With {flags}, that is false, so the branch was not taken; the next instruction is at {H16(next)}.";
    }

    private static string BitBranch(Context e)
    {
        var info = e.Step.Instruction;
        int operandAt = e.Step.Address + (info.HasPrebyte ? 2 : 1);
        int mask = e.Memory(operandAt + 1);
        int value = e.M;
        bool set = e.Mn == "BRSET";
        bool taken = set ? (value & mask) == mask : (value & mask) == 0;
        string where = e.Where.Length > 0 ? $"at {e.Where} " : "";
        return $"{e.Mn}: the byte {where}is {H8(value)} = %{Bin8(value)}; the mask is {H8(mask)} = %{Bin8(mask)}. " +
               $"{e.Mn} branches when every bit the mask selects is {(set ? 1 : 0)}: {H8(value)} AND {H8(mask)} = {H8(value & mask)}, " +
               $"so the branch was {(taken ? $"taken, to {H16(e.After.PC)}" : "not taken")}.";
    }

    private static string BitSetClear(Context e)
    {
        var info = e.Step.Instruction;
        int operandAt = e.Step.Address + (info.HasPrebyte ? 2 : 1);
        int mask = e.Memory(operandAt + 1);
        int address = e.Step.Reads.Length > 0 ? e.Step.Reads[0].Address : 0;
        int result = e.Memory(address);
        bool set = e.Mn == "BSET";
        return $"{e.Mn}: the byte at {H16(address)} = %{Bin8(e.M)} {(set ? "OR" : "AND NOT")} the mask %{Bin8(mask)} = %{Bin8(result)} ({H8(result)}): " +
               $"the bits the mask selects are now {(set ? 1 : 0)}, and the others are unchanged. " +
               Flags(e,
                   (Ccr.N, (result & 0x80) != 0, $"bit 7 of {H8(result)}"),
                   (Ccr.Z, result == 0, result == 0 ? "the result is zero" : "the result is not zero"),
                   (Ccr.V, false, "always cleared"));
    }

    // ------------------------------------------------------------------ flags

    /// <summary>
    /// "N = 1 (bit 7 of $FF), Z = 0 (...)" for each flag, with the value HC11Sim set. When that differs from the Motorola
    /// rule (a Wookie difference), the flag says so.
    /// </summary>
    private static string Flags(Context e, params (Ccr Flag, bool Motorola, string Why)[] flags)
    {
        var parts = new List<string>();
        foreach (var (flag, motorola, why) in flags)
        {
            bool actual = (e.After.CCR & (byte)flag) != 0;
            string name = flag.ToString();
            parts.Add(actual == motorola
                ? $"{name} = {(actual ? 1 : 0)} ({why})"
                : $"{name} = {(actual ? 1 : 0)}: Wookie behavior; the Motorola rule gives {name} = {(motorola ? 1 : 0)} ({why}; see WookieQuirks.md)");
        }
        return string.Join(", ", parts) + ".";
    }

    private static int Bit(CpuState s, Ccr flag) => (s.CCR & (byte)flag) != 0 ? 1 : 0;

    // ------------------------------------------------------------------ registers and formatting

    private static int Acc(string mn, CpuState s) => mn.EndsWith('B') ? s.B : s.A;
    private static string AccName(string mn, string? what = null) => what != null ? what.Split(' ')[0] : mn.EndsWith('B') ? "B" : "A";

    private static int Reg16(string mn, CpuState s) => mn.EndsWith('X') ? s.X : s.Y;
    private static string Reg16Name(string mn) => mn.EndsWith('X') ? "X" : "Y";

    private static string H8(int v) => $"${v & 0xFF:X2}";
    private static string H16(int v) => $"${v & 0xFFFF:X4}";
    private static int S8(int v) => (sbyte)(byte)v;
    private static int S16(int v) => (short)(ushort)v;
    private static string Paren(int v) => v < 0 ? $"({v})" : v.ToString();
    private static string Bin8(int v) => Convert.ToString(v & 0xFF, 2).PadLeft(8, '0');
}
