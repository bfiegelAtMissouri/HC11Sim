using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HC11Sim.Core.Assembler;
using HC11Sim.Core.Simulation;

namespace HC11Sim.Core.Checking;

public enum CheckStatus { Pass, Fail, NotChecked }

/// <summary>Outcome of one check. Hint is the exercise file's hint for this check, shown when it does not pass.</summary>
public sealed record CheckResult(string Id, string Title, CheckStatus Status, IReadOnlyList<string> Details, string? Hint);

/// <summary>Outcome of one test-case run; Group is the check the case belongs to.</summary>
public sealed record CaseResult(string Name, bool Passed, string Detail, string Group);

/// <summary>Everything the checker found for one program.</summary>
public sealed class ExerciseReport
{
    public string FileName { get; init; } = "";
    public string? AuthorName { get; set; }
    public string? AuthorId { get; set; }
    public bool Assembled { get; set; }
    public List<CheckResult> Checks { get; } = new();
    public List<CaseResult> Cases { get; } = new();

    public int CasesPassed => Cases.Count(c => c.Passed);
    public IEnumerable<CheckResult> Failed => Checks.Where(c => c.Status == CheckStatus.Fail);
}

/// <summary>
/// Checks a program against a <see cref="ExerciseSpec"/>: rules that can be read from the source, and test runs. With a reference solution, every test case (including random ones) is also run on the reference and
/// the outputs are compared; without one, only cases that list expected values are checked.
/// </summary>
public sealed class ExerciseChecker
{
    /// <summary>Shown with every result, so a pass is not read as "the exercise is done".</summary>
    public const string Disclaimer =
        "Passing these checks does not mean the exercise is complete or correct. The checker tests only what this exercise " +
        "file lists; the exercise's other requirements still apply.";

    private static readonly char[] OperandSeparators = [' ', '\t', ','];
    private static readonly Regex RandList = new(@"randlist\((\d+),(\d+),(\d+)\)", RegexOptions.IgnoreCase);
    private static readonly Regex Rand = new(@"rand\((\d+),(\d+)\)", RegexOptions.IgnoreCase);

    private readonly ExerciseSpec spec;
    private readonly string? referenceSource;
    private readonly Random random;

    public ExerciseChecker(ExerciseSpec spec, string? referenceSource = null, int seed = 1)
    {
        this.spec = spec;
        this.referenceSource = referenceSource;
        random = new Random(seed);
    }

    public ExerciseReport Check(string source, string fileName)
    {
        var report = new ExerciseReport { FileName = fileName };
        var asm = new Hc11Assembler().Assemble(source);
        report.Assembled = asm.Success;

        if (spec.Header != null) ReadHeaderIdentity(source, report);

        // ---- assembler
        var asmMessages = asm.Messages.Select(m => $"line {m.LineNumber}: {(m.Kind == MessageKind.Warning ? "warning: " : "")}{m.Text}").ToList();
        Add(report, CheckIds.AssemblerErrors, "Assembles without errors or warnings", asmMessages.Count == 0, asmMessages);

        // ---- header and comments
        if (spec.Header != null) CheckHeader(source, report);
        if (spec.MinCommentPercent > 0) CheckComments(asm, report);
        if (spec.BranchLabelPattern != null) CheckBranchLabels(asm, report);
        if (spec.ForbiddenMnemonics.Count > 0) CheckForbidden(asm, report);
        if (spec.RequiredMnemonics.Count > 0) CheckRequired(asm, report);
        if (spec.MaxStop > 0) CheckStopCount(asm, report);
        if (spec.NoHardcodedAddresses) CheckHardcoded(asm, report);
        if (spec.RequiredLines.Count > 0) CheckRequiredLines(source, report);
        if (spec.Subroutine != null) CheckSubroutineStatic(asm, report);

        // ---- runs
        if (asm.Success) RunCases(source, report);
        else
        {
            // No test case can run, so none produces a correct result.
            report.Checks.Add(new CheckResult(CheckIds.Results, Title(CheckIds.Results), CheckStatus.Fail,
                ["no test case could run: the program did not assemble"], HintFor(CheckIds.Results)));
            foreach (var id in new[] { CheckIds.SimulatorErrors, CheckIds.InputsChanged, CheckIds.StackBalanced,
                         CheckIds.MainDataInSubroutine, CheckIds.StaticVariables })
                if (Applies(id)) report.Checks.Add(new CheckResult(id, Title(id), CheckStatus.NotChecked, ["the program did not assemble"], HintFor(id)));
        }

        return report;
    }

    // ------------------------------------------------------------------ helpers

    private CheckText? TextFor(string id) => spec.Checks.TryGetValue(id, out var t) ? t : null;

    private string? HintFor(string id) => TextFor(id)?.Hint is { Length: > 0 } h ? h : null;

    private bool Applies(string id) => id switch
    {
        CheckIds.InputsChanged => spec.Inputs.Count > 0,
        CheckIds.StackBalanced => spec.StackBalanced,
        CheckIds.MainDataInSubroutine => spec.Subroutine is { MainDataLabels.Count: > 0 },
        CheckIds.StaticVariables => spec.Subroutine is { NoStaticVariables: true },
        _ => true,
    };

    /// <summary>The exercise file's title for a check when it gives one, otherwise the default title.</summary>
    private string Title(string id, string? fallback = null) =>
        TextFor(id)?.Title is { Length: > 0 } t ? t : fallback ?? DefaultTitle(id);

    private static string DefaultTitle(string id) => id switch
    {
        CheckIds.Results => "Correct results on the test cases",
        CheckIds.SimulatorErrors => "Runs to STOP without simulator errors",
        CheckIds.InputsChanged => "Input variables are not changed",
        CheckIds.StackBalanced => "No bytes left on the stack at STOP",
        CheckIds.MainDataInSubroutine => "Subroutine does not access main-program variables",
        CheckIds.StaticVariables => "Subroutine uses only stack (dynamic) variables",
        _ => id,
    };

    private void Add(ExerciseReport report, string id, string title, bool passed, IReadOnlyList<string> details) =>
        report.Checks.Add(new CheckResult(id, Title(id, title), passed ? CheckStatus.Pass : CheckStatus.Fail, details, HintFor(id)));

    private static readonly Regex HeaderLine = new(@"^\s*\*", RegexOptions.Compiled);
    private static readonly Regex Border = new(@"^\s*\*{5,}\s*$", RegexOptions.Compiled);

    /// <summary>The leading block of comment and blank lines, without the leading '*'.</summary>
    private static List<string> HeaderBlock(string source)
    {
        var lines = new List<string>();
        foreach (var raw in source.Replace("\r", "").Split('\n'))
        {
            if (raw.Trim().Length == 0) { lines.Add(""); continue; }
            if (!HeaderLine.IsMatch(raw)) break;
            lines.Add(Border.IsMatch(raw) ? "\u0001" : raw.TrimStart()[1..]);
        }
        return lines;
    }

    /// <summary>Reads the author's name and ID: the text after the first ':' on the lines matching those header fields.</summary>
    private void ReadHeaderIdentity(string source, ExerciseReport report)
    {
        var rule = spec.Header!;
        string? FieldText(string fieldName)
        {
            var field = rule.Fields.FirstOrDefault(f => f.Name.Equals(fieldName, StringComparison.OrdinalIgnoreCase));
            if (field == null) return null;
            var line = HeaderBlock(source).FirstOrDefault(l => Regex.IsMatch(l, field.Pattern, RegexOptions.IgnoreCase));
            int colon = line?.IndexOf(':') ?? -1;
            return colon < 0 ? null : line![(colon + 1)..].Trim() is { Length: > 0 } text ? text : null;
        }
        report.AuthorName = FieldText(rule.NameField);
        report.AuthorId = FieldText(rule.IdField);
    }

    // ------------------------------------------------------------------ header

    private void CheckHeader(string source, ExerciseReport report)
    {
        var rule = spec.Header!;
        var header = HeaderBlock(source);

        var missing = rule.Fields
            .Where(f => !header.Any(l => Regex.IsMatch(l, f.Pattern, RegexOptions.IgnoreCase)))
            .Select(f => $"missing or empty: {f.Name}")
            .ToList();
        if (rule.Fields.Count > 0)
            Add(report, CheckIds.Header, "Header has " + string.Join(", ", rule.Fields.Select(f => f.Name)), missing.Count == 0, missing);

        int descAt = header.FindIndex(l => Regex.IsMatch(l, rule.DescriptionHeading, RegexOptions.IgnoreCase));
        int pseudoAt = header.FindIndex(l => Regex.IsMatch(l, rule.PseudocodeHeading, RegexOptions.IgnoreCase));

        if (rule.RequireDescription)
        {
            string text = "";
            if (descAt >= 0)
            {
                int end = pseudoAt > descAt ? pseudoAt : header.Count;
                var parts = new List<string> { Regex.Replace(header[descAt], "^.*?(" + rule.DescriptionHeading + @")\s*:?", "", RegexOptions.IgnoreCase) };
                for (int i = descAt + 1; i < end && header[i] != "\u0001"; ++i) parts.Add(header[i]);
                text = string.Join(" ", parts).Trim();
            }
            int words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            Add(report, CheckIds.Description, "Header has a program description", words >= rule.MinDescriptionWords,
                descAt < 0 ? ["no description heading in the header"]
                : words < rule.MinDescriptionWords ? [$"the description has {words} word(s); at least {rule.MinDescriptionWords} required"] : []);
        }

        var pseudo = new List<string>();
        if (pseudoAt >= 0)
            for (int i = pseudoAt + 1; i < header.Count; ++i)
                if (header[i] != "\u0001" && header[i].Trim().Length > 0) pseudo.Add(header[i]);

        if (rule.RequirePseudocode)
            Add(report, CheckIds.Pseudocode, "Header has pseudocode", pseudo.Count >= rule.MinPseudocodeLines,
                pseudoAt < 0 ? ["no pseudocode heading in the header"]
                : pseudo.Count < rule.MinPseudocodeLines ? [$"the pseudocode has {pseudo.Count} line(s); at least {rule.MinPseudocodeLines} required"] : []);

        if (rule.ForbiddenInPseudocode.Count > 0 && pseudo.Count > 0)
        {
            var hits = new List<string>();
            foreach (var line in pseudo)
                foreach (var pattern in rule.ForbiddenInPseudocode)
                    if (Regex.IsMatch(line, pattern, RegexOptions.IgnoreCase)) hits.Add($"\"{line.Trim()}\"");
            Add(report, CheckIds.PseudocodeWords, "Pseudocode avoids the disallowed constructs", hits.Count == 0, hits);
        }
    }

    // ------------------------------------------------------------------ source rules

    private void CheckComments(AssemblyResult asm, ExerciseReport report)
    {
        var instr = asm.Lines.Where(l => l.IsInstruction).ToList();
        if (instr.Count == 0) return;
        var commentedLines = instr.Where(l => l.Comment.Length > 0).Select(l => l.LineNumber).ToHashSet();
        // A comment can describe a short group of instructions, so with CountGroupComments an instruction also counts when the instruction on the line just above or below it has a comment.
        bool Covered(AsmLine l) => commentedLines.Contains(l.LineNumber) ||
                                   (spec.CountGroupComments && (commentedLines.Contains(l.LineNumber - 1) || commentedLines.Contains(l.LineNumber + 1)));
        var bare = instr.Where(l => !Covered(l)).ToList();
        int own = (int)Math.Floor(100.0 * commentedLines.Count / instr.Count);
        int percent = (int)Math.Floor(100.0 * (instr.Count - bare.Count) / instr.Count);
        var details = new List<string>
        {
            spec.CountGroupComments
                ? $"{percent}% of {instr.Count} instructions have a comment on their line or an adjacent instruction line ({own}% on their own line); at least {spec.MinCommentPercent}% required"
                : $"{percent}% of {instr.Count} instructions have a comment; at least {spec.MinCommentPercent}% required",
        };
        details.AddRange(bare.Take(10).Select(l => $"line {l.LineNumber}: no comment: {l.Source.Trim()}"));
        Add(report, CheckIds.Comments, $"At least {spec.MinCommentPercent}% of instructions are commented", percent >= spec.MinCommentPercent, details);
    }

    private static string? TargetSymbol(AsmLine l)
    {
        if (l.Instruction == null) return null;
        string operand = l.OperandText.Trim();
        if (l.Instruction.Bit == BitOp.BitBranch)
        {
            var parts = operand.Split(OperandSeparators, StringSplitOptions.RemoveEmptyEntries);
            operand = parts.Length > 0 ? parts[^1] : "";
        }
        else if (l.Instruction.Mode != AddrMode.Relative && !l.Instruction.Mnemonic.Equals("JMP", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return Regex.IsMatch(operand, @"^[A-Za-z_.][A-Za-z0-9_.$]*$") ? operand : null;
    }

    private void CheckBranchLabels(AssemblyResult asm, ExerciseReport report)
    {
        var pattern = new Regex(spec.BranchLabelPattern!);
        var targets = asm.Lines.Select(TargetSymbol).Where(t => t != null).Select(t => t!).ToHashSet(StringComparer.Ordinal);
        var calls = asm.Lines
            .Where(l => l.Instruction != null && (l.Instruction.Mnemonic is "JSR" or "BSR"))
            .Select(l => l.OperandText.Trim())
            .ToHashSet(StringComparer.Ordinal);
        var bad = targets.Where(t => !calls.Contains(t) && !pattern.IsMatch(t)).OrderBy(t => t).ToList();
        Add(report, CheckIds.BranchLabels, "Branch and jump labels follow the naming rule", bad.Count == 0,
            bad.Select(b => $"label \"{b}\" does not follow the naming rule").ToList());
    }

    private void CheckForbidden(AssemblyResult asm, ExerciseReport report)
    {
        var hits = asm.Lines.Where(l => l.Instruction != null &&
                                        spec.ForbiddenMnemonics.Contains(l.Instruction.Mnemonic, StringComparer.OrdinalIgnoreCase))
            .Select(l => $"line {l.LineNumber}: {l.Source.Trim()}").ToList();
        Add(report, CheckIds.Forbidden, $"Does not use {string.Join(", ", spec.ForbiddenMnemonics)}", hits.Count == 0, hits);
    }

    private void CheckRequired(AssemblyResult asm, ExerciseReport report)
    {
        var used = asm.Lines.Where(l => l.Instruction != null).Select(l => l.Instruction!.Mnemonic).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = spec.RequiredMnemonics.Where(m => !used.Contains(m)).Select(m => $"no {m.ToUpperInvariant()} instruction").ToList();
        Add(report, CheckIds.Required, $"Uses {string.Join(", ", spec.RequiredMnemonics)}", missing.Count == 0, missing);
    }

    private void CheckStopCount(AssemblyResult asm, ExerciseReport report)
    {
        var stops = asm.Lines.Where(l => l.Instruction?.Mnemonic == "STOP").ToList();
        Add(report, CheckIds.MultipleStop, "Exactly one STOP", stops.Count >= 1 && stops.Count <= spec.MaxStop,
            stops.Count == 0 ? ["no STOP instruction"] : stops.Count > spec.MaxStop
                ? stops.Select(l => $"line {l.LineNumber}: STOP").ToList() : []);
    }

    private static readonly Regex Numeric = new(@"^[<>]?(\$[0-9A-Fa-f]+|%[01]+|@[0-7]+|\d+)$", RegexOptions.Compiled);

    private void CheckHardcoded(AssemblyResult asm, ExerciseReport report)
    {
        var hits = new List<string>();
        foreach (var l in asm.Lines.Where(l => l.Instruction != null))
        {
            var mode = l.Instruction!.Mode;
            if (mode == AddrMode.Immediate && l.Instruction.Mnemonic is "LDX" or "LDY" or "CPX" or "CPY")
            {
                // A 16-bit pointer register loaded with a number of $0100 or more is most likely a table address.
                string imm = l.OperandText.Trim().TrimStart('#');
                if (Numeric.IsMatch(imm) && ParseNumberOrZero(imm) >= 0x100) hits.Add($"line {l.LineNumber}: {l.Source.Trim()} (address loaded as a number)");
                continue;
            }
            if (mode is not (AddrMode.Direct or AddrMode.Extended)) continue;
            string operand = l.OperandText.Trim();
            if (l.Instruction.Bit != BitOp.None)
                operand = operand.Split(OperandSeparators, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            if (Numeric.IsMatch(operand)) hits.Add($"line {l.LineNumber}: {l.Source.Trim()}");
        }
        Add(report, CheckIds.HardcodedAddresses, "No hard-coded addresses in instructions (use labels)", hits.Count == 0, hits);
    }

    private void CheckRequiredLines(string source, ExerciseReport report)
    {
        var lines = source.Replace("\r", "").Split('\n');
        var missing = spec.RequiredLines.Where(r => !lines.Any(l => Regex.IsMatch(l, r.Pattern, RegexOptions.IgnoreCase)))
            .Select(r => $"missing or changed: {r.Description}").ToList();
        Add(report, CheckIds.DataSection, "Required lines are present (provided template)", missing.Count == 0, missing);
    }

    /// <summary>Addresses of the instructions in the subroutine section (from the subroutine ORG to the next ORG or END).</summary>
    private (int Lo, int Hi)? SubroutineRange(AssemblyResult asm)
    {
        var rule = spec.Subroutine!;
        int start = asm.Lines.FindIndex(l => Regex.IsMatch(l.Source, rule.OrgPattern, RegexOptions.IgnoreCase));
        if (start < 0) return null;
        int lo = int.MaxValue, hi = -1;
        for (int i = start + 1; i < asm.Lines.Count; ++i)
        {
            var l = asm.Lines[i];
            if (l.Mnemonic is { } m && (m.Equals("ORG", StringComparison.OrdinalIgnoreCase) || m.Equals("END", StringComparison.OrdinalIgnoreCase))) break;
            if (l.Address is int a && l.Bytes.Count > 0)
            {
                lo = Math.Min(lo, a);
                hi = Math.Max(hi, a + l.Bytes.Count - 1);
            }
        }
        return hi < 0 ? null : (lo, hi);
    }

    private void CheckSubroutineStatic(AssemblyResult asm, ExerciseReport report)
    {
        var rule = spec.Subroutine!;
        var range = SubroutineRange(asm);
        bool InSub(AsmLine l) => range is { } r && l.Address is int a && a >= r.Lo && a <= r.Hi;

        if (rule.MaxRts > 0)
        {
            var rts = asm.Lines.Where(l => l.Instruction?.Mnemonic == "RTS" && InSub(l)).ToList();
            Add(report, CheckIds.MultipleRts, "Subroutine has a single RTS", range != null && rts.Count == rule.MaxRts,
                range == null ? ["no subroutine section found (ORG for the subroutine missing?)"]
                : rts.Count == 0 ? ["no RTS in the subroutine"]
                : rts.Count > rule.MaxRts ? rts.Select(l => $"line {l.LineNumber}: RTS").ToList() : []);
        }
        if (rule.InsDesOnlyInSubroutine)
        {
            var hits = asm.Lines.Where(l => l.Instruction?.Mnemonic is "INS" or "DES" && !InSub(l))
                .Select(l => $"line {l.LineNumber}: {l.Source.Trim()}").ToList();
            Add(report, CheckIds.InsDesInMain, "INS and DES are used only in the subroutine", hits.Count == 0, hits);
        }
    }

    // ------------------------------------------------------------------ runs

    private sealed class RunOutcome
    {
        public AssemblyResult? Program;
        public string? AssemblyError;
        public StopReason Reason;
        public string? Error;
        public Simulator? Sim;
        public Dictionary<string, byte[]> Outputs = new();
        public List<string> InputChanges = new();
        public List<string> MainDataAccesses = new();
        public List<string> StaticWrites = new();
        public string? StackImbalance;
    }

    private void RunCases(string source, ExerciseReport report)
    {
        var simErrors = new List<string>();
        var inputChanges = new List<string>();
        var mainAccess = new List<string>();
        var staticWrites = new List<string>();
        var stack = new List<string>();
        var caseFailuresByGroup = new Dictionary<string, List<string>>();

        foreach (var tc in spec.Cases)
        {
            for (int rep = 0; rep < Math.Max(1, tc.Repeat); ++rep)
            {
                var values = tc.Set.ToDictionary(kv => kv.Key, kv => Expand(kv.Value));
                bool needsReference = tc.Expect.Count == 0;
                if (needsReference && referenceSource == null) continue;   // random or hidden case without a reference
                string name = tc.Repeat > 1 ? $"{tc.Name} #{rep + 1}" : tc.Name;
                if (values.Count > 0) name += " (" + string.Join(", ", values.Select(kv => $"{kv.Key} = {Shorten(kv.Value)}")) + ")";
                string group = tc.Group ?? CheckIds.Results;

                var outcome = RunOne(Patch(source, values, tc.Replace));
                if (outcome.AssemblyError != null)
                {
                    Fail(report, caseFailuresByGroup, name, group, $"could not set the test data: {outcome.AssemblyError}");
                    continue;
                }
                mainAccess.AddRange(outcome.MainDataAccesses.Take(3).Select(s => $"{name}: {s}"));
                staticWrites.AddRange(outcome.StaticWrites.Take(3).Select(s => $"{name}: {s}"));
                if (outcome.Reason != StopReason.Stopped)
                {
                    string why = outcome.Reason == StopReason.Error ? outcome.Error! : $"did not reach STOP within {spec.MaxInstructions:N0} instructions";
                    if (group == CheckIds.Results) simErrors.Add($"{name}: {why}");
                    Fail(report, caseFailuresByGroup, name, group, why);
                    continue;
                }

                inputChanges.AddRange(outcome.InputChanges.Select(s => $"{name}: {s}"));
                if (outcome.StackImbalance != null) stack.Add($"{name}: {outcome.StackImbalance}");

                Dictionary<string, byte[]> expected;
                if (!needsReference) expected = ExpectedFromSpec(tc, outcome);
                else
                {
                    var reference = RunOne(Patch(referenceSource!, values, tc.Replace));
                    if (reference.AssemblyError != null || reference.Reason != StopReason.Stopped)
                    {
                        report.Cases.Add(new CaseResult(name, true, "skipped: the reference solution did not run on this case (" +
                            (reference.AssemblyError ?? reference.Error ?? "no STOP") + ")", group));
                        continue;
                    }
                    expected = reference.Outputs;
                }

                var diffs = new List<string>();
                foreach (var (label, want) in expected)
                {
                    byte[] got;
                    if (RegisterBytes(outcome.Sim!, label) is { } regBytes) got = regBytes;
                    else if (outcome.Program!.Symbols.TryGetValue(label, out int at)) got = Snapshot(outcome.Sim!, (at, at + want.Length - 1));
                    else { diffs.Add($"{label}: label not found"); continue; }
                    if (!want.SequenceEqual(got)) diffs.Add(Difference(label, want, got));
                }
                if (diffs.Count == 0) report.Cases.Add(new CaseResult(name, true, "correct: " + string.Join("; ", expected.Select(kv => $"{kv.Key} = {ShortHex(kv.Value)}")), group));
                else Fail(report, caseFailuresByGroup, name, group, string.Join("; ", diffs));
            }
        }

        bool anyRun = report.Cases.Count > 0;
        if (!anyRun)
        {
            report.Checks.Add(new CheckResult(CheckIds.Results, Title(CheckIds.Results), CheckStatus.NotChecked,
                ["no test cases with expected values (a reference solution is needed for the others)"], HintFor(CheckIds.Results)));
            return;
        }

        var resultFails = caseFailuresByGroup.GetValueOrDefault(CheckIds.Results) ?? [];
        Add(report, CheckIds.Results, Title(CheckIds.Results), resultFails.Count == 0, resultFails);
        foreach (var (group, fails) in caseFailuresByGroup.Where(kv => kv.Key != CheckIds.Results))
            Add(report, group, group, false, fails);
        foreach (var group in spec.Cases.Select(c => c.Group).Where(r => r != null && r != CheckIds.Results).Distinct())
            if (!caseFailuresByGroup.ContainsKey(group!) && report.Cases.Any(c => c.Group == group))
                Add(report, group!, group!, true, []);

        Add(report, CheckIds.SimulatorErrors, Title(CheckIds.SimulatorErrors), simErrors.Count == 0, simErrors);
        if (Applies(CheckIds.InputsChanged)) Add(report, CheckIds.InputsChanged, Title(CheckIds.InputsChanged), inputChanges.Count == 0, inputChanges.Distinct().Take(10).ToList());
        if (Applies(CheckIds.StackBalanced)) Add(report, CheckIds.StackBalanced, Title(CheckIds.StackBalanced), stack.Count == 0, stack.Take(10).ToList());
        if (Applies(CheckIds.MainDataInSubroutine)) Add(report, CheckIds.MainDataInSubroutine, Title(CheckIds.MainDataInSubroutine), mainAccess.Count == 0, mainAccess.Take(10).ToList());
        if (Applies(CheckIds.StaticVariables)) Add(report, CheckIds.StaticVariables, Title(CheckIds.StaticVariables), staticWrites.Count == 0, staticWrites.Take(10).ToList());
    }

    private static void Fail(ExerciseReport report, Dictionary<string, List<string>> byGroup, string name, string group, string why)
    {
        report.Cases.Add(new CaseResult(name, false, why, group));
        if (!byGroup.TryGetValue(group, out var list)) byGroup[group] = list = new List<string>();
        list.Add($"{name}: {why}");
    }

    private Dictionary<string, byte[]> ExpectedFromSpec(TestCase tc, RunOutcome run)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (label, text) in tc.Expect)
        {
            int size = RegisterSize(label) ?? spec.Outputs.FirstOrDefault(o => o.Label == label)?.Bytes ?? 1;
            var bytes = new List<byte>();
            foreach (var item in ExpandRepeat(text).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                int v = ParseNumber(item);
                for (int k = size - 1; k >= 0; --k) bytes.Add((byte)(v >> (8 * k)));
            }
            result[label] = bytes.ToArray();
        }
        return result;
    }

    private RunOutcome RunOne(string source)
    {
        var outcome = new RunOutcome();
        var program = new Hc11Assembler().Assemble(source);
        outcome.Program = program;
        if (!program.Success)
        {
            var m = program.Messages.First(x => x.Kind == MessageKind.Error);
            outcome.AssemblyError = $"line {m.LineNumber}: {m.Text}";
            return outcome;
        }

        var sim = new Simulator
        {
            Mode = Enum.TryParse<ProcessorMode>(spec.Mode, ignoreCase: true, out var mode) ? mode : ProcessorMode.FullMemory,
        };
        sim.Load(program);
        outcome.Sim = sim;

        // Input bytes before the run.
        var inputs = spec.Inputs.Select(label => (label, range: LabelRange(program, label))).Where(x => x.range != null).ToList();
        var before = inputs.ToDictionary(x => x.label, x => Snapshot(sim, x.range!.Value));

        // Subroutine observers.
        var rule = spec.Subroutine;
        var subRange = rule != null ? SubroutineRange(program) : null;
        var mainRanges = rule == null ? [] : rule.MainDataLabels.Select(l => (l, r: LabelRange(program, l))).Where(x => x.r != null).ToList();
        if (rule != null && subRange is { } sr)
        {
            sim.AccessObserver = (pc, addr, write) =>
            {
                if (pc < sr.Lo || pc > sr.Hi) return;
                foreach (var (label, r) in mainRanges)
                    if (addr >= r!.Value.Lo && addr <= r.Value.Hi && outcome.MainDataAccesses.Count < 20)
                        outcome.MainDataAccesses.Add($"instruction at ${pc:X4} ({LineText(program, pc)}) {(write ? "writes" : "reads")} {label} at ${addr:X4}");
                if (rule.NoStaticVariables && write && sim.StackDefined && !(addr > sim.Cpu.SP && addr <= sim.StackBase)
                    && !(addr == sim.Cpu.SP) && outcome.StaticWrites.Count < 20)
                    outcome.StaticWrites.Add($"instruction at ${pc:X4} ({LineText(program, pc)}) writes ${addr:X4}, outside the stack");
            };
        }

        outcome.Reason = sim.Run(spec.MaxInstructions);
        if (outcome.Reason == StopReason.None) outcome.Reason = StopReason.NotLoaded; // ran out of instructions
        outcome.Error = sim.LastError;
        if (outcome.Reason != StopReason.Stopped) return outcome;

        foreach (var o in spec.Outputs)
        {
            if (RegisterBytes(sim, o.Label) is { } regBytes) { outcome.Outputs[o.Label] = regBytes; continue; }
            if (!program.Symbols.TryGetValue(o.Label, out int addr)) continue;
            int count = 1;
            if (o.CountFrom != null)
            {
                var line = program.Lines.FirstOrDefault(l => l.Label == o.CountFrom);
                count = Math.Max(0, (line?.Bytes.Count ?? 0) + o.CountOffset);
            }
            outcome.Outputs[o.Label] = Snapshot(sim, (addr, addr + o.Bytes * count - 1));
        }

        foreach (var (label, range) in inputs)
        {
            var after = Snapshot(sim, range!.Value);
            if (!after.SequenceEqual(before[label])) outcome.InputChanges.Add($"{label} changed from {Hex(before[label])} to {Hex(after)}");
        }

        if (spec.StackBalanced && sim.StackDefined && sim.Cpu.SP != sim.StackBase)
            outcome.StackImbalance = $"SP = ${sim.Cpu.SP:X4} at STOP, but the stack started at ${sim.StackBase:X4} ({sim.StackBase - sim.Cpu.SP} byte(s) left)";
        return outcome;
    }

    /// <summary>Size of a register output ("@A", "@B", "@CCR" one byte; "@D", "@X", "@Y", "@SP" two bytes), or null for a label.</summary>
    private static int? RegisterSize(string label) => label.ToUpperInvariant() switch
    {
        "@A" or "@B" or "@CCR" => 1,
        "@D" or "@X" or "@Y" or "@SP" => 2,
        _ => null,
    };

    /// <summary>A register's value at STOP, high byte first, for an output named "@A", "@D", "@X", and so on.</summary>
    private static byte[]? RegisterBytes(Simulator sim, string label)
    {
        var cpu = sim.Cpu;
        return label.ToUpperInvariant() switch
        {
            "@A" => [cpu.A],
            "@B" => [cpu.B],
            "@CCR" => [cpu.CCR],
            "@D" => [(byte)(cpu.D >> 8), (byte)cpu.D],
            "@X" => [(byte)(cpu.X >> 8), (byte)cpu.X],
            "@Y" => [(byte)(cpu.Y >> 8), (byte)cpu.Y],
            "@SP" => [(byte)(cpu.SP >> 8), (byte)cpu.SP],
            _ => null,
        };
    }

    private static string LineText(AssemblyResult program, int pc) =>
        program.LineOfAddress.TryGetValue(pc, out int n) ? $"line {n}: {program.Lines.First(l => l.LineNumber == n).Source.Trim()}" : "?";

    /// <summary>Address range of the bytes defined on a label's line (FCB/FDB/FCC bytes, or the RMB count).</summary>
    private static (int Lo, int Hi)? LabelRange(AssemblyResult program, string label)
    {
        var line = program.Lines.FirstOrDefault(l => l.Label == label);
        if (line?.Address is not int a) return null;
        int size = line.Bytes.Count;
        if (size == 0 && line.Mnemonic?.Equals("RMB", StringComparison.OrdinalIgnoreCase) == true)
        {
            var v = program.Variables.FirstOrDefault(x => x.Name == label);
            int next = program.Lines.Where(l => l.LineNumber > line.LineNumber && l.Address is int).Select(l => l.Address!.Value).FirstOrDefault(a);
            size = next > a ? next - a : v?.Size ?? 1;
        }
        return size == 0 ? null : (a, a + size - 1);
    }

    private static byte[] Snapshot(Simulator sim, (int Lo, int Hi) r)
    {
        var bytes = new byte[Math.Max(0, r.Hi - r.Lo + 1)];
        for (int i = 0; i < bytes.Length; ++i) bytes[i] = sim.Peek(r.Lo + i, out _);
        return bytes;
    }

    /// <summary>Describes a wrong output; for long outputs, only the first differing position.</summary>
    private static string Difference(string label, byte[] want, byte[] got)
    {
        if (want.Length <= 16) return $"{label}: expected {Hex(want)}, got {Hex(got)}";
        int i = 0;
        while (i < want.Length && want[i] == got[i]) ++i;
        int from = Math.Max(0, i - 2), count = Math.Min(8, want.Length - from);
        return $"{label}: first difference at byte {i} (address {label}+{i}): expected ...{Hex(want[from..(from + count)])}..., got ...{Hex(got[from..(from + count)])}...";
    }

    private static string Shorten(string list)
    {
        var items = list.Split(',');
        return items.Length <= 8 ? list : string.Join(",", items.Take(4)) + $",... ({items.Length} values)," + items[^1];
    }

    private static string ShortHex(byte[] bytes) => bytes.Length <= 16 ? Hex(bytes) : Hex(bytes[..8]) + $"... ({bytes.Length} bytes)";

    private static string Hex(byte[] bytes) => bytes.Length == 0 ? "(none)" : "$" + string.Concat(bytes.Select(b => b.ToString("X2")));

    private static int ParseNumberOrZero(string s)
    {
        s = s.TrimStart('<', '>');
        try { return s.StartsWith('@') ? Convert.ToInt32(s[1..], 8) : ParseNumber(s); }
        catch (FormatException) { return 0; }
        catch (OverflowException) { return 0; }
    }

    private static int ParseNumber(string s)
    {
        s = s.Trim();
        if (s.StartsWith('$')) return int.Parse(s[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (s.StartsWith('%')) return Convert.ToInt32(s[1..], 2);
        return int.Parse(s, CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ source patching

        private static readonly Regex Repeat = new(@"rep\((\d+),([^,()]+)\)", RegexOptions.IgnoreCase);

    /// <summary>Expands rep(count,value) into count copies of value.</summary>
    private static string ExpandRepeat(string value) =>
        Repeat.Replace(value, m => string.Join(",", Enumerable.Repeat(m.Groups[2].Value.Trim(), int.Parse(m.Groups[1].Value))));

    /// <summary>
    /// The program with each test case's data applied, in the order <see cref="Check"/> runs them (random values come
    /// from this checker's seed). Used to make the Wookie comparison tests.
    /// </summary>
    public IEnumerable<(string Name, string Source)> CaseSources(string source)
    {
        foreach (var tc in spec.Cases)
            for (int rep = 0; rep < Math.Max(1, tc.Repeat); ++rep)
            {
                var values = tc.Set.ToDictionary(kv => kv.Key, kv => Expand(kv.Value));
                yield return (tc.Repeat > 1 ? $"{tc.Name} #{rep + 1}" : tc.Name, Patch(source, values, tc.Replace));
            }
    }

    /// <summary>Expands rep(count,value), rand(lo,hi), and randlist(count,lo,hi) in a test value.</summary>
    private string Expand(string value)
    {
        value = ExpandRepeat(value);
        value = RandList.Replace(value, m =>
        {
            int n = int.Parse(m.Groups[1].Value), lo = int.Parse(m.Groups[2].Value), hi = int.Parse(m.Groups[3].Value);
            return string.Join(",", Enumerable.Range(0, n).Select(_ => random.Next(lo, hi + 1)));
        });
        return Rand.Replace(value, m => random.Next(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value) + 1).ToString());
    }

    private static readonly Regex DataLine = new(
        @"^(?<label>[A-Za-z_.][A-Za-z0-9_.$]*):?(?<ws1>[ \t]+)(?<dir>FCB|FDB|EQU|RMB|FCC)(?<ws2>[ \t]+)(?<op>[^ \t,]+(?:,[ \t]*[^ \t,]+)*)(?<rest>.*)$",
        RegexOptions.IgnoreCase);

    /// <summary>Applies a test case: new operands for labeled data lines, then regular-expression replacements.</summary>
    public static string Patch(string source, IReadOnlyDictionary<string, string> values, IEnumerable<Replacement> replacements)
    {
        var lines = source.Replace("\r", "").Split('\n');
        var reps = replacements.ToList();
        for (int i = 0; i < lines.Length; ++i)
        {
            var m = DataLine.Match(lines[i]);
            if (m.Success && values.TryGetValue(m.Groups["label"].Value, out var v))
                lines[i] = $"{m.Groups["label"].Value}{m.Groups["ws1"].Value}{m.Groups["dir"].Value}{m.Groups["ws2"].Value}{v}{m.Groups["rest"].Value}";
            foreach (var r in reps) lines[i] = Regex.Replace(lines[i], r.Find, r.With, RegexOptions.IgnoreCase);
            lines[i] = SplitLongDataLine(lines[i]);
        }
        return string.Join("\n", lines);
    }

    /// <summary>
    /// Writes a long FCB or FDB list (from rep(300,...) test data, for example) as several lines of 16 values, because
    /// Wookie reads at most 510 characters of a line (WookieQuirks.md, "Assembler").
    /// </summary>
    private static string SplitLongDataLine(string line)
    {
        if (line.Length <= 200) return line;
        var m = DataLine.Match(line);
        if (!m.Success) return line;
        string dir = m.Groups["dir"].Value;
        if (!dir.Equals("FCB", StringComparison.OrdinalIgnoreCase) && !dir.Equals("FDB", StringComparison.OrdinalIgnoreCase)) return line;
        var items = m.Groups["op"].Value.Split(',').Select(x => x.Trim()).ToList();
        var chunks = items.Chunk(16).Select(c => string.Join(",", c)).ToList();
        var sb = new StringBuilder();
        sb.Append($"{m.Groups["label"].Value}{m.Groups["ws1"].Value}{dir}{m.Groups["ws2"].Value}{chunks[0]}{m.Groups["rest"].Value}");
        foreach (var chunk in chunks.Skip(1)) sb.Append($"\n\t{dir}\t{chunk}");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ text report

    public static string Format(ExerciseReport r, ExerciseSpec spec)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{spec.Title}");
        sb.AppendLine($"File: {r.FileName}");
        if (r.AuthorName != null) sb.AppendLine($"Name: {r.AuthorName}");
        if (r.AuthorId != null) sb.AppendLine($"ID: {r.AuthorId}");
        sb.AppendLine();
        foreach (var c in r.Checks)
        {
            string mark = c.Status switch { CheckStatus.Pass => "PASS", CheckStatus.Fail => "FAIL", _ => "----" };
            sb.AppendLine($"{mark}  {c.Title}");
            if (c.Status == CheckStatus.Fail && c.Hint != null) sb.AppendLine($"        Hint: {c.Hint}");
            foreach (var d in c.Details.Take(12)) sb.AppendLine($"        {d}");
        }
        if (r.Cases.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"Test cases: {r.CasesPassed} of {r.Cases.Count} passed");
            foreach (var c in r.Cases) sb.AppendLine($"  {(c.Passed ? "pass" : "FAIL")}  {c.Name}: {c.Detail}");
        }
        sb.AppendLine();
        sb.AppendLine(Disclaimer);
        if (spec.NotChecked is { Length: > 0 } notChecked) sb.AppendLine("Not checked here: " + notChecked);
        return sb.ToString();
    }
}
