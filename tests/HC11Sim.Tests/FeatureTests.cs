// Hand-written tests of individual features, one [Fact] each. The bodies are in FeatureTestBodies.cs and
// CheckerTestBodies.cs.
namespace HC11Sim.Tests;

public class FeatureTests
{
    [Fact(DisplayName = "Opcode table: 307 opcodes and 144 mnemonics (TEST excluded)")]
    public void OpcodeTableShape() => FeatureTestBodies.OpcodeTableShape();

    [Fact(DisplayName = "Assembler round-trip for every table entry")]
    public void AssembleEveryOpcode() => FeatureTestBodies.AssembleEveryOpcode();

    [Fact(DisplayName = "Assembler: List View rows and error rows as Wookie writes them")]
    public void ListingRows() => FeatureTestBodies.ListingRows();

    [Fact(DisplayName = "Help: the Licenses topic holds the MIT License and the third-party licenses")]
    public void LicensesTopic() => FeatureTestBodies.LicensesTopic();

    [Fact(DisplayName = "Behavior: Motorola spec is the default; Wookie behavior only when asked for")]
    public void SpecificationIsDefault() => FeatureTestBodies.SpecificationIsDefault();

    [Fact(DisplayName = "Simulator: start address: first instruction after Assemble (Wookie behavior), reset vector after Reset or with Motorola spec")]
    public void ResetVectorStart() => FeatureTestBodies.ResetVectorStart();

    [Fact(DisplayName = "Simulator: ClearMemory sets every byte to $00 and keeps the registers")]
    public void ClearMemory() => FeatureTestBodies.ClearMemory();

    [Fact(DisplayName = "List View: tabs expand to the chosen tab width; the .LST file keeps them")]
    public void ListingTabWidth() => FeatureTestBodies.ListingTabWidth();

    [Fact(DisplayName = "Assembler: documented aliases (CMPD, CMPX, LDA, STA); ORA and LDAD rejected")]
    public void Aliases() => FeatureTestBodies.Aliases();

    [Fact(DisplayName = "Assembler: forward reference assembles extended")]
    public void ForwardReferenceExtended() => FeatureTestBodies.ForwardReferenceExtended();

    [Fact(DisplayName = "Assembler: < and > force direct/extended")]
    public void ForceDirectExtended() => FeatureTestBodies.ForceDirectExtended();

    [Fact(DisplayName = "Assembler: number formats and left-to-right expressions")]
    public void Expressions() => FeatureTestBodies.Expressions();

    [Fact(DisplayName = "Assembler: bit operations with spaces and commas")]
    public void BitOps() => FeatureTestBodies.BitOps();

    [Fact(DisplayName = "Assembler: errors (mnemonic, undefined, duplicate, branch range, immediate)")]
    public void AssemblerErrors() => FeatureTestBodies.AssemblerErrors();

    [Fact(DisplayName = "Assembler: messages say what to fix (suggestions, spaces in operands, overlaps, ranges)")]
    public void AssemblerHelpfulMessages() => FeatureTestBodies.AssemblerHelpfulMessages();

    [Fact(DisplayName = "Step Back: undoes every instruction exactly (memory, stack, ports, timer)")]
    public void StepBackRestores() => FeatureTestBodies.StepBackRestores();

    [Fact(DisplayName = "Step explanations: arithmetic, flags, branches, and Wookie differences")]
    public void StepExplanations() => FeatureTestBodies.StepExplanations();

    [Fact(DisplayName = "Number Converter: hex, decimal, signed, binary, ASCII")]
    public void NumberConverterForms() => FeatureTestBodies.NumberConverterForms();

    [Fact(DisplayName = "Keypad: port C rows and columns, as recorded from Wookie")]
    public void KeypadOnPortC() => FeatureTestBodies.KeypadOnPortC();

    [Fact(DisplayName = "Memory Map: regions of each mode and the program's blocks")]
    public void MemoryMapBlocks() => FeatureTestBodies.MemoryMapBlocks();

    [Fact(DisplayName = "Help: Using HC11Sim topics")]
    public void AppGuideTopics() => FeatureTestBodies.AppGuideTopics();

    [Fact(DisplayName = "Source editor: columns colored as the assembler reads them")]
    public void SourceFieldsForColoring() => FeatureTestBodies.SourceFieldsForColoring();

    [Fact(DisplayName = "Assembler: FCB/FDB/FCC/RMB/EQU and variables")]
    public void DataDirectives() => FeatureTestBodies.DataDirectives();

    [Fact(DisplayName = "Assembler: S19 output and checksum")]
    public void S19() => FeatureTestBodies.S19();

    [Fact(DisplayName = "Assembler: strict Motorola syntax")]
    public void StrictSyntax() => FeatureTestBodies.StrictSyntax();

    [Fact(DisplayName = "Help: every mnemonic and alias has a reference entry; suggestions")]
    public void HelpCoverage() => FeatureTestBodies.HelpCoverage();

    [Fact(DisplayName = "CPU (Motorola spec behavior): flags obey the Freescale table for every opcode")]
    public void FlagMasks() => FeatureTestBodies.FlagMasks();

    [Fact(DisplayName = "CPU: arithmetic spot checks (ADD/SUB/DAA/MUL/IDIV/FDIV)")]
    public void ArithmeticSpotChecks() => FeatureTestBodies.ArithmeticSpotChecks();

    [Fact(DisplayName = "Run: example program largest.asm")]
    public void LargestProgram() => FeatureTestBodies.LargestProgram();

    [Fact(DisplayName = "Run: example program bitcount.asm (subroutine with a stack local)")]
    public void BitcountProgram() => FeatureTestBodies.BitcountProgram();

    [Fact(DisplayName = "Run: a subroutine that pulls too much ends in Stack underflow")]
    public void StackUnderflowProgram() => FeatureTestBodies.StackUnderflowProgram();

    [Fact(DisplayName = "Run errors: stack undefined")]
    public void StackUndefined() => FeatureTestBodies.StackUndefined();

    [Fact(DisplayName = "Run errors: uninitialized read")]
    public void UninitializedRead() => FeatureTestBodies.UninitializedRead();

    [Fact(DisplayName = "Run errors: unmapped memory in Briefcase mode")]
    public void UnmappedBriefcase() => FeatureTestBodies.UnmappedBriefcase();

    [Fact(DisplayName = "Run errors: illegal opcode outside program")]
    public void IllegalOpcode() => FeatureTestBodies.IllegalOpcode();

    [Fact(DisplayName = "Run: an instruction that faults finishes, then stops (as in Wookie)")]
    public void Rollback() => FeatureTestBodies.Rollback();

    [Fact(DisplayName = "Run: stack window labels")]
    public void StackLabels() => FeatureTestBodies.StackLabels();

    [Fact(DisplayName = "Run: instruction breakpoint stops after the instruction")]
    public void Breakpoints() => FeatureTestBodies.Breakpoints();

    [Fact(DisplayName = "Run: data breakpoint (register and variable)")]
    public void DataBreakpoints() => FeatureTestBodies.DataBreakpoints();

    [Fact(DisplayName = "Run: IRQ interrupt and RTI")]
    public void Interrupt() => FeatureTestBodies.Interrupt();

    [Fact(DisplayName = "I/O: port C with mixed directions (DDRC $0F, inputs 5 and 7 -> $A5)")]
    public void PortCMixed() => FeatureTestBodies.PortCMixed();

    [Fact(DisplayName = "I/O: Port A fixed directions and DDRA7")]
    public void PortADirections() => FeatureTestBodies.PortADirections();

    [Fact(DisplayName = "I/O: Full Memory mode keeps registers; ports B and C read 0")]
    public void FullMemoryNoIo() => FeatureTestBodies.FullMemoryNoIo();

    [Fact(DisplayName = "I/O: STRA latches PORTCL, sets STAF; PIOC then PORTCL read clears it")]
    public void StafPolling() => FeatureTestBodies.StafPolling();

    [Fact(DisplayName = "I/O: STAF with STAI raises IRQ")]
    public void StafInterrupt() => FeatureTestBodies.StafInterrupt();

    [Fact(DisplayName = "I/O: 4-character display from port B (ASCII) and port C (position 0 = rightmost)")]
    public void Display() => FeatureTestBodies.Display();

    [Fact(DisplayName = "Listing: PAGE starts a new page with Wookie's header")]
    public void PageHeader() => FeatureTestBodies.PageHeader();

    [Fact(DisplayName = "Modes: Rug Warrior Bootstrap and Expanded (Wookie probes)")]
    public void RugWarriorModes() => FeatureTestBodies.RugWarriorModes();

    [Fact(DisplayName = "I/O: timer flags, input capture, and timer interrupts (Wookie probes)")]
    public void Timer() => FeatureTestBodies.Timer();

    [Fact(DisplayName = "I/O: port C toggle loop and IRQ counter, Pin Scope 76.923 kHz")]
    public void PinToggleAndIrq() => FeatureTestBodies.PinToggleAndIrq();

    [Fact(DisplayName = "Checker: example exercise file loads; reference programs pass every check")]
    public void Checker_ReferencesPass() => CheckerTestBodies.ReferencesPass();

    [Fact(DisplayName = "Checker: an exercise in a file of its own (register outputs, required mnemonics)")]
    public void Checker_GeneralExercise() => CheckerTestBodies.GeneralExercise();

    [Fact(DisplayName = "Checker: faults in largest.asm (MUL, labels, inputs, hard-coded, STOP, header, pseudocode, data, results)")]
    public void Checker_LargestFaults() => CheckerTestBodies.LargestFaults();

    [Fact(DisplayName = "Checker: faults in bitcount.asm (main data, static variable, index, stack, moved, RTS, INS/DES, JSR)")]
    public void Checker_BitcountFaults() => CheckerTestBodies.BitcountFaults();

    [Fact(DisplayName = "Checker: test-case patching (set, rep, replace)")]
    public void Checker_Patching() => CheckerTestBodies.Patching();

    [Fact(DisplayName = "Checker: checking many programs from a .zip")]
    public void Checker_Batch() => CheckerTestBodies.Batch();

    [Fact(DisplayName = "Checker: misspelled fields rejected; starter exercise works")]
    public void Checker_FormatAndStarter() => CheckerTestBodies.FormatAndStarter();
}
