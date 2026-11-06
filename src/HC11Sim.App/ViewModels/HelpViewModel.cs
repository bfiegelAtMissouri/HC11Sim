using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using HC11Sim.Core;
using HC11Sim.Core.Help;

namespace HC11Sim.App.ViewModels;

/// <summary>One addressing mode of the selected instruction.</summary>
public sealed record ModeRow(string Mode, string Example, string Opcode, string Bytes, string Cycles);

/// <summary>One condition-code bit and how the selected instruction affects it.</summary>
public sealed record FlagEffect(string Name, string Symbol, string Meaning);

/// <summary>The searchable instruction reference on the Help tab.</summary>
public sealed partial class HelpViewModel : ObservableObject
{
    private static readonly string[] AllMnemonics = OpcodeTable.ByMnemonic.Keys
        .Where(m => !m.Equals("TEST", StringComparison.OrdinalIgnoreCase))
        .Select(m => m.ToUpperInvariant()).OrderBy(m => m, StringComparer.Ordinal).ToArray();

    public HelpViewModel()
    {
        Filter();
        ShowGuide(0);                                   // "Using HC11Sim: Getting started", at the top of the list
    }

    [ObservableProperty] private string query = "";
    [ObservableProperty] private int selectedIndex = -1;

    [ObservableProperty] private string title = "";
    [ObservableProperty] private string operation = "";
    [ObservableProperty] private string notes = "";
    [ObservableProperty] private string aliasText = "";

    /// <summary>False when a directive is shown; the addressing-mode and condition-code sections are then hidden.</summary>
    [ObservableProperty] private bool isInstruction = true;

    public ObservableCollection<string> Results { get; } = new();
    public ObservableCollection<ModeRow> Modes { get; } = new();
    public ObservableCollection<FlagEffect> Flags { get; } = new();

    public IEnumerable<SyntaxEntry> SyntaxEntries => InstructionHelp.Syntax.Select(s => new SyntaxEntry(s.Topic, s.Text));

    public IEnumerable<SyntaxEntry> ModeEntries =>
        InstructionHelp.AddressingModes.Select(m => new SyntaxEntry($"{m.Mode}   {m.Example}", m.Meaning));

    private readonly List<string> resultMnemonics = new();

    partial void OnQueryChanged(string value) => Filter();

    partial void OnSelectedIndexChanged(int value)
    {
        if (value >= 0 && value < resultMnemonics.Count) Show(resultMnemonics[value], updateSelection: false);
    }

    private void Filter()
    {
        string q = Query.Trim();
        Results.Clear();
        resultMnemonics.Clear();
        // "Using HC11Sim" first, then the directives, then the instructions.
        for (int k = 0; k < AppGuide.Topics.Length; ++k)
        {
            var t = AppGuide.Topics[k];
            bool match = q.Length == 0
                || t.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (q.Length >= 3 && t.Text.Contains(q, StringComparison.OrdinalIgnoreCase))
                || "guide".StartsWith(q, StringComparison.OrdinalIgnoreCase) && q.Length >= 3;
            if (!match) continue;
            resultMnemonics.Add(GuideKey(k));
            Results.Add($"{"Guide",-6} {t.Title}");
        }
        foreach (var d in InstructionHelp.Directives)
        {
            bool match = q.Length == 0
                || d.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase)
                || d.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || "directive".StartsWith(q, StringComparison.OrdinalIgnoreCase) && q.Length >= 3;
            if (!match) continue;
            resultMnemonics.Add(d.Name);
            Results.Add($"{d.Name,-6} {d.Title}");
        }
        foreach (var mn in AllMnemonics)
        {
            var doc = InstructionHelp.Docs[mn];
            bool match = q.Length == 0
                || mn.StartsWith(q, StringComparison.OrdinalIgnoreCase)
                || doc.Name.Contains(q, StringComparison.OrdinalIgnoreCase);
            if (!match) continue;
            resultMnemonics.Add(mn);
            Results.Add($"{mn,-6} {doc.Name}");
        }
        // A typed alias (CMPD) or a typo (STAZ) still finds the instruction.
        if (resultMnemonics.Count == 0 && q.Length >= 2)
        {
            string? target = OpcodeTable.Aliases.TryGetValue(q, out var official) ? official : InstructionHelp.Suggest(q);
            if (target != null && OpcodeTable.Aliases.TryGetValue(target, out var off2)) target = off2;
            if (target != null && InstructionHelp.Docs.TryGetValue(target, out var doc))
            {
                resultMnemonics.Add(target.ToUpperInvariant());
                Results.Add($"{target.ToUpperInvariant(),-6} {doc.Name}  (closest match for \"{q}\")");
            }
        }
    }

    /// <summary>Shows the reference entry for a mnemonic (an alias shows its official instruction).</summary>
    private static string GuideKey(int index) => $"guide:{index}";

    /// <summary>Shows a "Using HC11Sim" topic.</summary>
    public void ShowGuide(int index, bool updateSelection = true)
    {
        var t = AppGuide.Topics[Math.Clamp(index, 0, AppGuide.Topics.Length - 1)];
        IsInstruction = false;
        Title = $"Using HC11Sim: {t.Title}";
        Operation = "";
        Notes = t.Text;
        AliasText = "";
        Modes.Clear();
        Flags.Clear();
        if (updateSelection)
        {
            string key = GuideKey(index);
            int idx = resultMnemonics.IndexOf(key);
            if (idx < 0 && Query.Length > 0) { Query = ""; idx = resultMnemonics.IndexOf(key); }
            SelectedIndex = idx;
        }
    }

    public void Show(string mnemonic, bool updateSelection = true)
    {
        if (mnemonic.StartsWith("guide:", StringComparison.Ordinal) && int.TryParse(mnemonic[6..], out int topic))
        {
            ShowGuide(topic, updateSelection);
            return;
        }
        if (InstructionHelp.Directive(mnemonic) is { } directive)
        {
            ShowDirective(directive, updateSelection);
            return;
        }
        string mn = mnemonic.ToUpperInvariant();
        if (OpcodeTable.Aliases.TryGetValue(mn, out var official)) mn = official.ToUpperInvariant();
        var variants = OpcodeTable.Lookup(mn);
        if (variants == null || !InstructionHelp.Docs.TryGetValue(mn, out var doc)) return;

        IsInstruction = true;
        Title = $"{mn}: {doc.Name}";
        Operation = doc.Operation;
        Notes = doc.Notes;
        var aliases = OpcodeTable.Aliases.Where(kv => kv.Value.Equals(mn, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key.ToUpperInvariant()).ToList();
        AliasText = aliases.Count == 0 ? "" : $"Also written {string.Join(", ", aliases)} (not an official Motorola mnemonic).";

        Modes.Clear();
        foreach (var v in variants)
        {
            string opcode = v.HasPrebyte ? $"{v.Prebyte:X2} {v.Opcode:X2}" : $"{v.Opcode:X2}";
            Modes.Add(new ModeRow(ModeName(v.Mode), Example(mn, v), opcode, v.Bytes.ToString(),
                HC11Sim.Core.Cpu.Hc11Cpu.WookieCycles(v) is int w && w != v.Cycles ? $"{v.Cycles} (Wookie {w})" : v.Cycles.ToString()));
        }

        Flags.Clear();
        string names = "SXHINZVC";
        for (int i = 0; i < 8; ++i)
        {
            (string sym, string meaning) = variants[0].Flags[i] switch
            {
                '*' => ("↕", "set or cleared by the result"),
                '0' => ("0", "always cleared"),
                '1' => ("1", "always set"),
                'v' => ("↓", "can be cleared, cannot be set"),
                _ => ("–", "not changed"),
            };
            Flags.Add(new FlagEffect(names[i].ToString(), sym, meaning));
        }

        if (updateSelection)
        {
            int idx = resultMnemonics.IndexOf(mn);
            if (idx < 0 && Query.Length > 0) { Query = ""; idx = resultMnemonics.IndexOf(mn); }
            SelectedIndex = idx;
        }
    }

    private void ShowDirective(InstructionHelp.DirectiveDoc d, bool updateSelection)
    {
        IsInstruction = false;
        Title = $"{d.Name}: {d.Title} (directive)";
        Operation = d.Syntax;
        Notes = d.Notes + " A directive tells the assembler what to do; it is not a processor instruction.";
        AliasText = "";
        Modes.Clear();
        Flags.Clear();
        if (updateSelection)
        {
            int idx = resultMnemonics.IndexOf(d.Name);
            if (idx < 0 && Query.Length > 0) { Query = ""; idx = resultMnemonics.IndexOf(d.Name); }
            SelectedIndex = idx;
        }
    }

    /// <summary>One-line description used by the strip under the List View.</summary>
    public static string Describe(OpcodeInfo info)
    {
        string mn = info.Mnemonic.ToUpperInvariant();
        return InstructionHelp.Docs.TryGetValue(mn, out var doc) ? $"{mn}: {doc.Name}.  {doc.Operation}" : mn;
    }

    private static string ModeName(AddrMode m) => m switch
    {
        AddrMode.Inherent => "Inherent",
        AddrMode.Immediate => "Immediate",
        AddrMode.Direct => "Direct",
        AddrMode.Extended => "Extended",
        AddrMode.IndexedX => "Indexed X",
        AddrMode.IndexedY => "Indexed Y",
        AddrMode.Relative => "Relative",
        _ => m.ToString(),
    };

    private static string Example(string mn, OpcodeInfo v)
    {
        if (v.Bit == BitOp.Bit)
            return v.Mode switch { AddrMode.Direct => $"{mn} $10 $80", AddrMode.IndexedX => $"{mn} 0,X $80", _ => $"{mn} 0,Y $80" };
        if (v.Bit == BitOp.BitBranch)
            return v.Mode switch { AddrMode.Direct => $"{mn} $10 $80 THEN", AddrMode.IndexedX => $"{mn} 0,X $80 THEN", _ => $"{mn} 0,Y $80 THEN" };
        return v.Mode switch
        {
            AddrMode.Inherent => mn,
            AddrMode.Immediate => v.Immediate16 ? $"{mn} #$1234" : $"{mn} #$12",
            AddrMode.Direct => $"{mn} $10",
            AddrMode.Extended => $"{mn} $B000",
            AddrMode.IndexedX => $"{mn} 2,X",
            AddrMode.IndexedY => $"{mn} 2,Y",
            AddrMode.Relative => $"{mn} WHILE",
            _ => mn,
        };
    }
}

public sealed record SyntaxEntry(string Topic, string Text);
