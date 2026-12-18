using System.Text.Json;
using HC11Sim.Core.Assembler;
using HC11Sim.Core.Cpu;
using HC11Sim.Core.Simulation;

// Developer tool. Most people use the HC11Sim app; checking programs against an exercise file is on its Check Exercise tab.
// hc11 asm  <file.asm> [--strict] [--wookie]          assemble; write <file>.lst and <file>.s19 next to the source
// hc11 run  <file.asm> [--strict] [--briefcase] [--wookie] [--max N] [--input C=03 ...] [--dump AAAA:N] [--used]
//                                            assemble and run until STOP, an error, or N instructions
// --wookie: give Wookie 2.3.6's results where Wookie and the Motorola documents disagree (WookieQuirks.md); without it,
//           follow the Motorola documents. --spec (the default) is accepted and changes nothing.
// --strict: strict Motorola syntax (official mnemonics only; no spaces inside an operand field)
// hc11 difftest                              read test cases (JSON lines) on stdin, write results on stdout
// hc11 labcases <exercises.json> <exercise id> <file.asm> <folder>   write the program once per test case of the exercise, with the
//                                            case's data applied (used to make the Wookie comparison tests)

return args.Length == 0 ? Usage() : args[0] switch
{
    "asm" when args.Length >= 2 => Asm(args[1], args.Contains("--strict"), args.Contains("--wookie")),
    "run" when args.Length >= 2 => Run(args[1], args.Skip(2).ToArray()),
    "difftest" => DiffTest(),
    "labcases" when args.Length == 5 => ExerciseCases(args[1], args[2], args[3], args[4]),
    _ => Usage(),
};

static int Usage()
{
    Console.Error.WriteLine("usage: hc11 asm <file.asm> [--strict] [--wookie]\n" +
                            "       hc11 run <file.asm> [--strict] [--briefcase] [--wookie] [--max N] [--input C=03 ...] [--dump AAAA:N] [--used]\n" +
                            "       hc11 difftest");
    return 2;
}

static int ExerciseCases(string exerciseFile, string exerciseId, string path, string folder)
{
    var spec = HC11Sim.Core.Checking.ExerciseSpec.LoadFile(File.ReadAllText(exerciseFile)).Find(exerciseId);
    var checker = new HC11Sim.Core.Checking.ExerciseChecker(spec);
    Directory.CreateDirectory(folder);
    int n = 0;
    foreach (var (name, source) in checker.CaseSources(File.ReadAllText(path)))
    {
        string file = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(path)}_{++n:D2}.asm");
        File.WriteAllText(file, $"* Test case {name}\r\n" + source.Replace("\r", "").Replace("\n", "\r\n"));
        Console.WriteLine($"{file}: {name}");
    }
    return 0;
}

static int Asm(string path, bool strict, bool wookie)
{
    var result = new Hc11Assembler { Strict = strict, Behavior = wookie ? HC11Sim.Core.Behavior.Wookie : HC11Sim.Core.Behavior.Specification }.Assemble(File.ReadAllText(path));
    string stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetFileNameWithoutExtension(path));
    File.WriteAllText(stem + ".lst", ListingWriter.Write(result, Path.GetFileName(path)));
    if (result.Success) File.WriteAllText(stem + ".s19", S19Writer.Write(result));
    foreach (var m in result.Messages)
        Console.WriteLine($"{path}:{m.LineNumber}: {(m.Kind == MessageKind.Error ? "error" : "warning")}: {m.Text}");
    Console.WriteLine(result.Success ? $"assembled ({result.Image.Count} bytes)" : $"DID NOT ASSEMBLE ({result.ErrorCount} errors)");
    return result.Success ? 0 : 1;
}

static int Run(string path, string[] opts)
{
    var result = new Hc11Assembler { Strict = opts.Contains("--strict"), Behavior = opts.Contains("--wookie") ? HC11Sim.Core.Behavior.Wookie : HC11Sim.Core.Behavior.Specification }.Assemble(File.ReadAllText(path));
    foreach (var m in result.Messages)
        Console.WriteLine($"{path}:{m.LineNumber}: {(m.Kind == MessageKind.Error ? "error" : "warning")}: {m.Text}");
    if (!result.Success) { Console.WriteLine("DID NOT ASSEMBLE"); return 1; }

    var sim = new Simulator();

    if (opts.Contains("--briefcase")) sim.Mode = ProcessorMode.Briefcase;
    if (opts.Contains("--wookie")) sim.Behavior = HC11Sim.Core.Behavior.Wookie;
    int max = 10_000_000;
    int i = Array.IndexOf(opts, "--max");
    if (i >= 0 && i + 1 < opts.Length) max = int.Parse(opts[i + 1]);
    sim.Load(result);
    // --input C=03 sets the levels applied to port C's input pins (Briefcase mode); repeatable.
    for (int k = 0; k < opts.Length - 1; ++k)
    {
        if (opts[k] != "--input") continue;
        var parts = opts[k + 1].Split('=');
        var port = Enum.Parse<PortId>(parts[0], ignoreCase: true);
        sim.Ports.ExternalInputs[(int)port] = Convert.ToByte(parts[1], 16);
    }
    // --trace FROM:TO prints each instruction that starts between those E-cycle counts (decimal).
    int ti = Array.IndexOf(opts, "--trace");
    StopReason reason;
    if (ti >= 0 && ti + 1 < opts.Length)
    {
        var range = opts[ti + 1].Split(':').Select(long.Parse).ToArray();
        reason = StopReason.None;
        for (int k = 0; k < max && reason == StopReason.None; ++k)
        {
            long before = sim.Cpu.Cycles;
            ushort pc = sim.Cpu.PC;
            reason = sim.Step();
            if (before >= range[0] && before <= range[1])
                Console.WriteLine($"trace {before,8} -> {sim.Cpu.Cycles,8}  PC={pc:X4}  {(sim.Program!.LineOfAddress.TryGetValue(pc, out int ln) ? sim.Program.Lines.First(l => l.LineNumber == ln).Source.Trim() : "(interrupt)")}");
        }
    }
    else reason = sim.Run(max);

    var c = sim.Cpu;
    Console.WriteLine($"stop: {reason}{(sim.LastError != null ? " - " + sim.LastError : "")}");
    Console.WriteLine($"A=${c.A:X2} B=${c.B:X2} D=${c.D:X4} X=${c.X:X4} Y=${c.Y:X4} SP=${c.SP:X4} PC=${c.PC:X4} CCR={Convert.ToString(c.CCR, 2).PadLeft(8, '0')} (SXHINZVC)");
    Console.WriteLine($"instructions={sim.InstructionCount} cycles={c.Cycles}");
    // --used prints the ranges of memory that hold a value (loaded or written), outside $1000-$103F.
    if (opts.Contains("--used"))
    {
        int? from = null;
        for (int a = 0; a <= 0x10000; ++a)
        {
            bool used = a < 0x10000 && sim.Memory.IsInitialized(a) && (a < 0x1000 || a > 0x103F);
            if (used && from == null) from = a;
            if (!used && from != null) { Console.WriteLine($"used {from:X4}-{a - 1:X4}"); from = null; }
        }
    }
    // --dump AAAA:N prints N bytes from hex address AAAA (repeatable).
    for (int k = 0; k < opts.Length - 1; ++k)
    {
        if (opts[k] != "--dump") continue;
        var parts = opts[k + 1].Split(':');
        int start = Convert.ToInt32(parts[0], 16), count = int.Parse(parts[1]);
        Console.WriteLine($"dump {start:X4} " + string.Concat(Enumerable.Range(start, count).Select(a => $"{sim.Memory[a]:X2}")));
    }
    foreach (var v in result.Variables)
    {
        var bytes = Enumerable.Range(0, Math.Max(v.Size, 1)).Select(k => sim.Memory.IsInitialized(v.Address + k) ? $"{sim.Memory[v.Address + k]:X2}" : "??");
        Console.WriteLine($"  {v.Name,-10} ${v.Address:X4} ${string.Concat(bytes)}");
    }
    return reason == StopReason.Error ? 3 : 0;
}

// ---------------------------------------------------------------------------------------------
// Differential test harness. Memory starts as a deterministic pattern derived from a seed, so the
// Python reference emulator can build the identical starting state without transferring 64 KB.
static int DiffTest()
{
    string? line;
    var opts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    while ((line = Console.ReadLine()) != null)
    {
        if (line.Length == 0) continue;
        var tc = JsonSerializer.Deserialize<TestCase>(line, opts)!;
        var bus = new PatternBus(tc.Seed);
        var code = Convert.FromHexString(tc.Code);
        for (int k = 0; k < code.Length; ++k) bus.Mem[(tc.Pc + k) & 0xFFFF] = code[k];
        var initial = (byte[])bus.Mem.Clone();

        var cpu = new Hc11Cpu(bus) { StopAlwaysHalts = false };
        cpu.A = (byte)tc.A; cpu.B = (byte)tc.B; cpu.X = (ushort)tc.X; cpu.Y = (ushort)tc.Y;
        cpu.SP = (ushort)tc.Sp; cpu.PC = (ushort)tc.Pc; cpu.CCR = (byte)tc.Ccr;
        string? error = null;
        try { cpu.Step(); }
        catch (SimulationException ex) { error = ex.Message; }

        var writes = new List<int[]>();
        for (int a = 0; a < 0x10000; ++a) if (bus.Mem[a] != initial[a]) writes.Add([a, bus.Mem[a]]);
        var outp = new TestResult(cpu.A, cpu.B, cpu.X, cpu.Y, cpu.SP, cpu.PC, cpu.CCR, (int)cpu.Cycles, error != null, writes);
        Console.WriteLine(JsonSerializer.Serialize(outp, opts));
    }
    return 0;
}

record TestCase(int Seed, int Pc, string Code, int A, int B, int X, int Y, int Sp, int Ccr);
record TestResult(int A, int B, int X, int Y, int Sp, int Pc, int Ccr, int Cycles, bool Illegal, List<int[]> Writes);

/// <summary>Plain 64 KB memory with no Wookie checks, filled with a seed-derived pattern.</summary>
sealed class PatternBus : IBus
{
    public readonly byte[] Mem = new byte[0x10000];

    public PatternBus(int seed)
    {
        // Same formula as tools/difftest.py.
        for (int a = 0; a < 0x10000; ++a) Mem[a] = (byte)(((a * 2654435761u) >> 13) ^ (uint)(seed * 40503) ^ (uint)(a >> 8));
    }

    public byte Fetch(ushort address) => Mem[address];
    public byte Read(ushort address) => Mem[address];
    public void Write(ushort address, byte value) => Mem[address] = value;
    public void Push(ushort address, byte value, string tag) => Mem[address] = value;
    public byte Pull(ushort address) => Mem[address];
    public void StackInstruction(ushort instructionAddress) { }
    public void StackPointerLoaded(ushort sp, bool setsBase) { }
    public void StackPointerAdjusted(ushort oldSp, ushort newSp) { }
}
