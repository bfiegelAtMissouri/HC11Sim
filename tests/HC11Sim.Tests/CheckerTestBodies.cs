using System.IO.Compression;
using System.Text;
using HC11Sim.Core.Checking;

/// <summary>
/// Checks the exercise checker with the example exercise file (exercises/examples.json): the reference programs in
/// tests/Programs pass every check, and faulty variants made from them fail the check meant to catch each fault.
/// </summary>
static class CheckerTestBodies
{
    static string Reference(string id) =>
        File.ReadAllText(Path.Combine(FeatureTestBodies.ProgramsDir, $"{id}.asm")).Replace("\r", "");

    static readonly ExerciseFile Examples = ExerciseSpec.LoadFile(File.ReadAllText(
        Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(FeatureTestBodies.ProgramsDir)))!, "exercises", "examples.json")));

    static ExerciseSpec Spec(string id) => Examples.Find(id);

    static void Check(bool condition, string what)
    {
        if (!condition) throw new Exception(what);
    }

    static ExerciseReport Run(string id, string source, bool withReference = true) =>
        new ExerciseChecker(Spec(id), withReference ? Reference(id) : null).Check(source, $"{id}.asm");

    static CheckStatus Status(ExerciseReport r, string id) =>
        r.Checks.FirstOrDefault(c => c.Id == id)?.Status ?? throw new Exception($"check {id} missing");

    static string Replace(string source, string find, string with)
    {
        Check(source.Contains(find), $"test setup: \"{find}\" not in the program");
        return source.Replace(find, with);
    }

    static void ExpectFail(ExerciseReport r, params string[] ids)
    {
        foreach (var id in ids) Check(Status(r, id) == CheckStatus.Fail, $"{id} should fail:\n{ExerciseChecker.Format(r, Spec(Path.GetFileNameWithoutExtension(r.FileName)))}");
    }

    public static void ReferencesPass()
    {
        Check(Examples.Title == "Example exercises", "set title");
        Check(Examples.Exercises.Select(e => e.Id).SequenceEqual(["largest", "bitcount"]), "exercise ids");
        foreach (var id in new[] { "largest", "bitcount" })
        {
            var spec = Spec(id);
            var r = Run(id, Reference(id));
            Check(r.Failed.Count() == 0, $"{id} reference:\n{ExerciseChecker.Format(r, spec)}");
            Check(r.Cases.Count > 5 && r.Cases.All(c => c.Passed), $"{id} cases:\n{ExerciseChecker.Format(r, spec)}");
            Check(r.AuthorName == "Ada Example", $"{id} author read from the header");
            // Without a reference, the random cases are skipped and the cases with expected values still run.
            var alone = Run(id, Reference(id), withReference: false);
            Check(alone.Failed.Count() == 0 && alone.Cases.Count < r.Cases.Count, $"{id} without reference");
        }
    }

    public static void LargestFaults()
    {
        string src = Reference("largest");

        var mul = Run("largest", Replace(src, "\tCLRA\t\t\tA holds the largest so far", "\tCLRA\t\t\tA holds the largest so far\n\tMUL"));
        ExpectFail(mul, CheckIds.Forbidden);

        var label = Run("largest", src.Replace("KEEP", "SKIP"));
        ExpectFail(label, CheckIds.BranchLabels);

        // Clearing a table value changes an input.
        var inputs = Run("largest", Replace(src, "\tSTAA\tBIGGEST\t\tstore the result", "\tSTAA\tBIGGEST\t\tstore the result\n\tCLR\tTABLE\t\tchange an input"));
        ExpectFail(inputs, CheckIds.InputsChanged);
        Check(Status(inputs, CheckIds.Results) == CheckStatus.Pass, "results still correct when an input changes");

        var hard = Run("largest", Replace(src, "\tSTAA\tBIGGEST\t\tstore the result", "\tSTAA\t$B005\t\tstore the result"));
        ExpectFail(hard, CheckIds.HardcodedAddresses);
        Check(Status(hard, CheckIds.Results) == CheckStatus.Pass, "hard-coded address still gives correct results");

        var stops = Run("largest", Replace(src, "\tBNE\tNEXT\t\tmore values?", "\tBEQ\tDONE\n\tBRA\tNEXT\nDONE\tSTAA\tBIGGEST\n\tSTOP"));
        ExpectFail(stops, CheckIds.MultipleStop);

        var header = Run("largest", Replace(src, "* Author: Ada Example", "* Author:"));
        ExpectFail(header, CheckIds.Header);

        var pseudo = Run("largest", Replace(src, "*     i = i + 1", "*     i = i + 1; goto top"));
        ExpectFail(pseudo, CheckIds.PseudocodeWords);

        var data = Run("largest", Replace(src, "TABLE\tFCB\t23,7,91,42,64", "TABLE\tFDB\t23,7"));
        ExpectFail(data, CheckIds.DataSection);

        // A signed compare takes $80 (-128) as smaller than $7F.
        var signed = Run("largest", Replace(src, "\tBHS\tKEEP", "\tBGE\tKEEP"));
        ExpectFail(signed, CheckIds.Results);
        Check(signed.Checks.First(c => c.Id == CheckIds.Results).Hint!.Contains("unsigned"), "hint shown for results");
        Check(signed.Cases.Any(c => c.Name.StartsWith("A") && c.Passed) && signed.Cases.Any(c => c.Name.StartsWith("E") && !c.Passed),
            "case A still passes; case E fails");

        // SUBA then ADDA leaves A and sets C as CMPA does, but the exercise requires CMPA.
        var noCmpa = Run("largest", Replace(src, "\tCMPA\t0,X\t\tis this value larger?", "\tSUBA\t0,X\n\tADDA\t0,X"));
        ExpectFail(noCmpa, CheckIds.Required);
        Check(Status(noCmpa, CheckIds.Results) == CheckStatus.Pass, "SUBA still gives correct results");

        var broken = Run("largest", Replace(src, "\tSTAA\tBIGGEST", "\tSTAZ\tBIGGEST"));
        Check(!broken.Assembled, "STAZ does not assemble");
        ExpectFail(broken, CheckIds.AssemblerErrors);
        Check(Status(broken, CheckIds.Results) == CheckStatus.Fail, "no results when assembly fails");
    }

    public static void BitcountFaults()
    {
        string src = Reference("bitcount");

        // The subroutine reads the value through the main program's pointer instead of the register.
        var pointer = Run("bitcount", Replace(src, "ONES\tPSHX\t\t\tkeep the caller's X", "ONES\tLDAA\t0,X\n\tPSHX\t\t\tkeep the caller's X"));
        ExpectFail(pointer, CheckIds.MainDataInSubroutine);

        // The subroutine writes to a variable instead of the stack.
        var stat = Run("bitcount", Replace(Replace(src, "BITS\tRMB\t5\t\tone count per value", "BITS\tRMB\t5\t\tone count per value\nLEFT\tRMB\t1"),
            "\tDEC\t0,X\t\tone bit fewer", "\tDEC\t0,X\t\tone bit fewer\n\tSTAA\tLEFT"));
        ExpectFail(stat, CheckIds.StaticVariables);

        // An 8-bit index added to the table addresses with ABX and ABY fails for more than 255 values.
        int from = src.IndexOf("\tLDX\t#VALS", StringComparison.Ordinal);
        int to = src.IndexOf("DONE\tSTOP", StringComparison.Ordinal) + "DONE\tSTOP".Length;
        var index = Run("bitcount", src[..from] + """
            	CLRB			index = 0
            LOOP	LDX	#VALS
            	ABX
            	LDAA	0,X
            	BEQ	DONE
            	PSHB			keep the index
            	JSR	ONES
            	TBA			count into A
            	PULB			index back
            	LDY	#BITS
            	ABY
            	STAA	0,Y
            	INCB
            	BRA	LOOP
            DONE	STOP
            """.Replace("\r", "") + src[to..]);
        Check(Status(index, CheckIds.Results) == CheckStatus.Pass, $"index version works for short tables:\n{ExerciseChecker.Format(index, Spec("bitcount"))}");
        ExpectFail(index, "long");

        // One byte left on the stack.
        var stack = Run("bitcount", Replace(src, "\tLDS\t#$01FF\t\tstack at the top of internal RAM", "\tLDS\t#$01FF\t\tstack at the top of internal RAM\n\tPSHA"));
        ExpectFail(stack, CheckIds.StackBalanced);

        var moved = Run("bitcount", Replace(src, "\tLDX\t#VALS\t\tX points at the values", "\tLDX\t#$B000\t\tX points at the values"));
        ExpectFail(moved, "moved", CheckIds.HardcodedAddresses);

        var rts = Run("bitcount", Replace(src, "\tCLRB\t\t\tB counts the ones", "\tCLRB\t\t\tB counts the ones\n\tTSTA\n\tBNE\tSHIFT\n\tINS\n\tPULX\n\tRTS"));
        ExpectFail(rts, CheckIds.MultipleRts);

        var insMain = Run("bitcount", Replace(src, "\tINY\t\t\tnext count", "\tINY\t\t\tnext count\n\tDES\n\tINS"));
        ExpectFail(insMain, CheckIds.InsDesInMain);

        // Without JSR (here a JMP there and a JMP back), the required-instruction check fails.
        var noJsr = Run("bitcount", src.Replace("\tJSR\tONES", "\tJMP\tONES\nBACK\tNOP").Replace("\tRTS", "\tJMP\tBACK"));
        ExpectFail(noJsr, CheckIds.Required);
    }

    /// <summary>An exercise in a file of its own: register outputs, required mnemonics, no header rules.</summary>
    public static void GeneralExercise()
    {
        var file = ExerciseSpec.LoadFile("""
            // A comment, as exercise files allow
            {
              "id": "add", "title": "Add X and Y into A",
              "requiredMnemonics": ["ADDA"], "forbiddenMnemonics": ["ABA"],
              "inputs": ["X1", "Y1"], "outputs": [{ "label": "@A" }, { "label": "SUM" }],
              "cases": [ { "name": "3+4", "set": { "X1": "3", "Y1": "4" }, "expect": { "@A": "7", "SUM": "7" } },
                         { "name": "carry", "set": { "X1": "$FF", "Y1": "2" }, "expect": { "@A": "1", "SUM": "1" } } ],
              "checks": { "results": { "hint": "check the carry" }, "requiredMnemonics": { "title": "Uses ADDA" } }
            }
            """);
        var spec = file.Find(null);
        Check(spec.Id == "add" && file.Title == "", "single-exercise file");
        string good = "\tORG $B000\nX1\tFCB 1\nY1\tFCB 2\nSUM\tRMB 1\n\tORG $C000\n\tLDAA X1\n\tADDA Y1\n\tSTAA SUM\n\tSTOP\n";
        var r = new ExerciseChecker(spec).Check(good, "good.asm");
        Check(r.Failed.Count() == 0 && r.Cases.Count == 2 && r.Cases.All(c => c.Passed), ExerciseChecker.Format(r, spec));
        Check(r.AuthorName == null && !r.Checks.Any(c => c.Id == CheckIds.Header), "no header rules");

        string bad = good.Replace("\tLDAA X1\n\tADDA Y1", "\tLDAA X1\n\tLDAB Y1\n\tABA");
        var b = new ExerciseChecker(spec).Check(bad, "bad.asm");
        Check(Status(b, CheckIds.Required) == CheckStatus.Fail && Status(b, CheckIds.Forbidden) == CheckStatus.Fail
              && Status(b, CheckIds.Results) == CheckStatus.Pass, ExerciseChecker.Format(b, spec));

        string wrong = good.Replace("\tSTAA SUM\n", "\tSTAA SUM\n\tINCA\n");
        var w = new ExerciseChecker(spec).Check(wrong, "wrong.asm");
        Check(Status(w, CheckIds.Results) == CheckStatus.Fail && w.Checks.First(c => c.Id == CheckIds.Results).Hint == "check the carry"
              && ExerciseChecker.Format(w, spec).Contains("Hint: check the carry") && ExerciseChecker.Format(w, spec).Contains(ExerciseChecker.Disclaimer)
              && w.Cases.All(c => c.Detail.Contains("@A: expected")), ExerciseChecker.Format(w, spec));

        bool threw = false;
        try { Examples.Find(null); } catch (ArgumentException) { threw = true; }
        Check(threw, "a file with several exercises needs an exercise id");
    }

    public static void Patching()
    {
        string src = "VALS\tFCB\t1,2,3\t comment\nLIMIT\tEQU\t$FF\n\tORG\t$B000\n\tLDS\t#$01FF\tinit";
        string patched = ExerciseChecker.Patch(src, new Dictionary<string, string> { ["VALS"] = "4,5", ["LIMIT"] = "$FE" },
            [new Replacement { Find = @"(\bLDS\s+#)[^\s;*]+", With = "${1}$$7FFF" }, new Replacement { Find = @"ORG(\s+)\$B000\b", With = "ORG${1}$$A000" }]);
        Check(patched == "VALS\tFCB\t4,5\t comment\nLIMIT\tEQU\t$FE\n\tORG\t$A000\n\tLDS\t#$7FFF\tinit", patched);
    }

    /// <summary>Checking many programs from a .zip: submitter names, Latin-1 files, the CSV, and the reports .zip.</summary>
    public static void Batch()
    {
        string src = Reference("largest");
        using var zipBytes = new MemoryStream();
        using (var zip = new ZipArchive(zipBytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, byte[] bytes) { using var e = zip.CreateEntry(name).Open(); e.Write(bytes); }
            Add("lovelaceada_123_456_largest.asm", Encoding.UTF8.GetBytes(src));
            Add("turingalan_LATE_234_567_largest.asm", Encoding.Latin1.GetBytes(src.Replace("Ada Example", "José Niño").Replace("KEEP", "SKIP")));
            Add("notes.txt", Encoding.UTF8.GetBytes("not a program"));
        }
        zipBytes.Position = 0;
        var subs = BatchChecker.ReadZip(zipBytes);
        Check(subs.Count == 2, "only .asm files are read");
        var spec = Spec("largest");
        Check(BatchChecker.ReferenceProblems(spec, src, 1).Count == 0, "reference passes");
        int progressCalls = 0;
        var results = BatchChecker.CheckAsync(spec, subs, src, progress: new Progress<int>(_ => ++progressCalls)).GetAwaiter().GetResult();
        Check(results.Count == 2, "two checked");
        var first = results[0];
        var second = results[1];
        Check(first.SubmitterName == "lovelaceada" && first.Report.Failed.Count() == 0, $"first: {first.SubmitterName}");
        Check(second.SubmitterName == "turingalan" && second.Report.AuthorName == "José Niño"
              && second.Report.Failed.Select(c => c.Id).SequenceEqual([CheckIds.BranchLabels]), $"second: {second.Report.AuthorName}");
        Check(second.Report.Cases.Count == 10, "random cases ran with the reference");

        string csv = BatchChecker.Csv(results);
        var rows = csv.TrimEnd().Split('\n');
        Check(rows.Length == 3 && rows[2].Contains("turingalan") && rows[2].Contains("FAIL") && !csv.Contains("score"), csv);

        using var reports = new ZipArchive(new MemoryStream(BatchChecker.ReportsZip(spec, results)));
        var names = reports.Entries.Select(e => e.FullName).OrderBy(n => n).ToList();
        Check(names.SequenceEqual(["reports/lovelaceada_123_456_largest.txt", "reports/turingalan_LATE_234_567_largest.txt", "results.csv"]),
            string.Join(", ", names));
    }

    /// <summary>A misspelled field is an error; the in-app starter exercise loads and works.</summary>
    public static void FormatAndStarter()
    {
        bool threw = false;
        try { ExerciseSpec.LoadFile("""{ "id": "x", "outputz": [] }"""); } catch (System.Text.Json.JsonException) { threw = true; }
        Check(threw, "misspelled field rejected");

        var starter = ExerciseSpec.LoadFile(ExerciseFileFormat.Starter).Find(null);
        string program = "\tORG $B000\nFIRST\tFCB 1\nSECOND\tFCB 1\nSUM\tRMB 1\n\tORG $C000\n\tLDAA FIRST\n\tADDA SECOND\n\tSTAA SUM\n\tSTOP\n";
        var r = new ExerciseChecker(starter).Check(program, "add.asm");
        Check(r.Cases.Count == 2 && r.Cases.All(c => c.Passed) && r.Failed.Count() == 0, ExerciseChecker.Format(r, starter));
        Check(ExerciseFileFormat.Reference.Contains("@CCR"), "reference covers the fields");
    }
}
