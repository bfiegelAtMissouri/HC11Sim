namespace HC11Sim.Core.Assembler;

/// <summary>What a part of a source line is, as the assembler read it.</summary>
public enum FieldKind
{
    /// <summary>A word in column 1.</summary>
    Label,
    /// <summary>A 68HC11 instruction mnemonic (or an accepted alias such as LDA).</summary>
    Instruction,
    /// <summary>An assembler directive (ORG, EQU, FCB, ...).</summary>
    Directive,
    /// <summary>A word in the mnemonic column that is neither an instruction nor a directive.</summary>
    Unknown,
    Operand,
    /// <summary>Text after the operand; also everything after an instruction that takes no operand.</summary>
    Comment,
    /// <summary>A whole line that is a comment (* or ; in column 1).</summary>
    CommentLine,
}

/// <summary>
/// One part of a source line: where it starts in the line, how long it is, what it is, and the assembler message
/// about it, if the message is about this part (for example "Unrecognized Mnemonic" on the mnemonic).
/// </summary>
public readonly record struct SourceField(int Start, int Length, FieldKind Kind, AsmMessage? Problem = null);

/// <summary>
/// Splits an assembled line into its columns the way the assembler read it, for syntax coloring. The fields come
/// from what the assembler recorded for the line (<see cref="AsmLine.Label"/>, <see cref="AsmLine.Mnemonic"/>,
/// <see cref="AsmLine.OperandText"/>), so the coloring shows exactly how the line was read: a word in column 1 is a
/// label, the operand ends at the first space, and an instruction with no operand turns the rest into a comment.
/// </summary>
public static class SourceFields
{
    public static List<SourceField> Of(AsmLine line)
    {
        var fields = new List<SourceField>();
        string s = line.Source;
        if (s.Trim().Length == 0) return fields;
        if (s[0] is '*' or ';')
        {
            fields.Add(new SourceField(0, s.Length, FieldKind.CommentLine));
            return fields;
        }

        AsmMessage? Message(params string[] starts) =>
            line.Messages.FirstOrDefault(m => starts.Any(t => m.Text.StartsWith(t, StringComparison.Ordinal)));

        int i = 0;
        if (!char.IsWhiteSpace(s[0]))
        {
            while (i < s.Length && !char.IsWhiteSpace(s[i])) ++i;
            var labelProblem = Message("Invalid label", "Phasing Error")
                               ?? line.Messages.FirstOrDefault(m => m.Text.Contains("is in column 1", StringComparison.Ordinal));
            fields.Add(new SourceField(0, i, FieldKind.Label, labelProblem));
        }
        while (i < s.Length && char.IsWhiteSpace(s[i])) ++i;
        if (i >= s.Length) return fields;
        if (s[i] is '*' or ';')
        {
            // A comment where the mnemonic would start (the assembler reads it as Wookie does).
            fields.Add(new SourceField(i, s.Length - i, fields.Count == 0 ? FieldKind.CommentLine : FieldKind.Comment));
            return fields;
        }

        int mnemonicStart = i;
        while (i < s.Length && !char.IsWhiteSpace(s[i])) ++i;
        string mnemonic = s[mnemonicStart..i];
        FieldKind kind = OpcodeTable.Lookup(mnemonic) != null ? FieldKind.Instruction
                       : Hc11Assembler.IsDirectiveName(mnemonic) ? FieldKind.Directive
                       : FieldKind.Unknown;
        fields.Add(new SourceField(mnemonicStart, i - mnemonicStart, kind,
            kind == FieldKind.Unknown ? Message("Unrecognized Mnemonic") : Message("Not a Motorola 68HC11 mnemonic")));

        while (i < s.Length && char.IsWhiteSpace(s[i])) ++i;
        int operandStart = i;
        string operand = line.OperandText;
        int operandLength = operand.Length > 0 && string.CompareOrdinal(s, operandStart, operand, 0, operand.Length) == 0
            ? operand.Length : 0;
        int c = operandStart + operandLength;
        while (c < s.Length && char.IsWhiteSpace(s[c])) ++c;
        AsmMessage? commentProblem = c < s.Length ? Message("The operand ends at the space", "Nothing follows #") : null;
        if (operandLength > 0)
        {
            // The other messages on the line are about the operand (an undefined symbol, a value out of range, ...).
            var attached = fields.Select(f => f.Problem).Append(commentProblem).ToList();
            var operandProblem = line.Messages.OrderBy(m => m.Kind == MessageKind.Error ? 0 : 1)
                .FirstOrDefault(m => !attached.Contains(m) && !m.Text.Contains("is in column 1", StringComparison.Ordinal));
            fields.Add(new SourceField(operandStart, operandLength, FieldKind.Operand, operandProblem));
        }
        if (c < s.Length)
            fields.Add(new SourceField(c, s.Length - c, FieldKind.Comment, commentProblem));
        return fields;
    }
}
