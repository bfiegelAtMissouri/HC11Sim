using System.Text;
using System.Text.RegularExpressions;
using HC11Sim.Core;
using HC11Sim.Core.Assembler;
using HC11Sim.Core.Simulation;

namespace HC11Sim.Tests;

/// <summary>
/// The programs in wookie-tests/quirks each show one place where Wookie 2.3.6 disagrees with the Motorola
/// documents. Each program's header explains what the manual says, what Wookie does, and how to see it in Wookie,
/// and ends with expected results in lines that start with "*@":
/// <code>
/// *@ wookie: stop Error Stack-related instruction fetched at c003, but stack undefined
/// *@ spec:   stop Stopped
/// *@ both:   register A 05
/// *@ wookie: memory 0080 12 34
/// *@ spec:   cycles 14
/// *@ spec:   assembles no
/// *@ mode Briefcase
/// </code>
/// "wookie" lines are checked with Behavior.Wookie (what Wookie 2.3.6 showed), "spec" lines with
/// Behavior.Specification (what the Motorola manual says), and "both" lines with each.
/// </summary>
public class WookieQuirkTests
{
    public static TheoryData<string> QuirkPrograms()
    {
        var data = new TheoryData<string>();
        if (Directory.Exists(QuirkFolder))
            foreach (var path in Directory.GetFiles(QuirkFolder, "*.asm").OrderBy(p => p, StringComparer.Ordinal))
                data.Add(Path.GetFileNameWithoutExtension(path));
        return data;
    }

    [Theory(DisplayName = "Wookie quirk, Wookie behavior")]
    [MemberData(nameof(QuirkPrograms))]
    public void WookieBehavior(string name) => Check(name, Behavior.Wookie);

    [Theory(DisplayName = "Wookie quirk, Motorola spec behavior")]
    [MemberData(nameof(QuirkPrograms))]
    public void SpecificationBehavior(string name) => Check(name, Behavior.Specification);

    private static void Check(string name, Behavior behavior)
    {
        string source = File.ReadAllText(Path.Combine(QuirkFolder, name + ".asm"), Encoding.Latin1);
        string which = behavior == Behavior.Wookie ? "wookie" : "spec";
        var mode = ProcessorMode.FullMemory;
        var expectations = new List<string>();
        foreach (Match m in Regex.Matches(source, @"^\*@\s*(\w+)(?::\s*(.*?))?\s*$", RegexOptions.Multiline))
        {
            if (m.Groups[1].Value == "mode") { mode = Enum.Parse<ProcessorMode>(m.Groups[2].Value.Trim()); continue; }
            var parts = m.Groups[1].Value;
            if (parts == which || parts == "both") expectations.Add(m.Groups[2].Value.Trim());
        }
        Assert.True(expectations.Count > 0, $"{name}: no *@ {which} expectations");

        var result = new Hc11Assembler { Behavior = behavior }.Assemble(source);
        if (expectations.Contains("assembles no"))
        {
            Assert.False(result.Success, $"{name} ({behavior}): expected the program not to assemble");
            return;
        }
        Assert.True(result.Success, $"{name} does not assemble: " + string.Join("; ", result.Messages.Select(x => $"line {x.LineNumber}: {x.Text}")));
        var sim = new Simulator { Mode = mode, Behavior = behavior };
        sim.Load(result);
        var reason = sim.Run(1_000_000);
        string stop = reason == StopReason.Error ? "Error " + sim.LastError : reason.ToString();

        var problems = new List<string>();
        foreach (var e in expectations)
        {
            var words = e.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (words[0])
            {
                case "stop":
                    string want = e["stop".Length..].Trim();
                    if (!string.Equals(stop.TrimEnd('.'), want.TrimEnd('.'), StringComparison.Ordinal))
                        problems.Add($"stop: expected \"{want}\", got \"{stop}\"");
                    break;
                case "register":
                {
                    int expected = Convert.ToInt32(words[2], 16);
                    int actual = words[1] switch
                    {
                        "A" => sim.Cpu.A, "B" => sim.Cpu.B, "D" => sim.Cpu.D, "X" => sim.Cpu.X, "Y" => sim.Cpu.Y,
                        "SP" => sim.Cpu.SP, "PC" => sim.Cpu.PC, "CCR" => sim.Cpu.CCR,
                        _ => throw new InvalidDataException("unknown register " + words[1]),
                    };
                    if (actual != expected) problems.Add($"{words[1]}: expected ${expected:X}, got ${actual:X}");
                    break;
                }
                case "memory":
                {
                    int address = Convert.ToInt32(words[1], 16);
                    for (int k = 2; k < words.Length; ++k)
                    {
                        byte expected = Convert.ToByte(words[k], 16), actual = sim.Memory[address + k - 2];
                        if (actual != expected) problems.Add($"${address + k - 2:X4}: expected ${expected:X2}, got ${actual:X2}");
                    }
                    break;
                }
                case "cycles":
                    if (sim.Cpu.Cycles != long.Parse(words[1])) problems.Add($"cycles: expected {words[1]}, got {sim.Cpu.Cycles}");
                    break;
                default:
                    throw new InvalidDataException($"{name}: unknown expectation \"{e}\"");
            }
        }
        Assert.True(problems.Count == 0, $"{name} ({behavior}):\n" + string.Join("\n", problems));
    }

    internal static readonly string QuirkFolder = FindQuirkFolder();

    private static string FindQuirkFolder()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "wookie-tests", "quirks"))) dir = Path.GetDirectoryName(dir);
        return dir == null ? "wookie-tests/quirks" : Path.Combine(dir, "wookie-tests", "quirks");
    }
}
