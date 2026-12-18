# HC11Sim

A cross-platform 68HC11 assembler and simulator compatible with Wookie 2.3.6.
Written in C# (.NET 10, supported by Microsoft through November 2028) with the Avalonia UI framework (version 12). One code base runs as:

- a **web page** (any modern browser: iPad, Android, Chromebook, Mac, Windows), with nothing to install;
- a **desktop app** for Windows and macOS (and Linux);
- an **Android app** for phones and tablets.

The app includes an instruction reference (Help tab) and an exercise checker driven by exercise files (Check Exercise tab).
A developer command-line tool (`src/HC11Sim.Cli`) assembles and runs programs for testing; it is not needed to use
the app.

HC11Sim was written in collaboration with the generative AI model Claude Opus 5.5 (Anthropic). The About box says the
same.

## Layout

| Path | Contents |
|:--|:--|
| `src/HC11Sim.Core/` | Opcode table, assembler, CPU, simulator (memory map, Wookie run-time checks, breakpoints), instruction help, exercise checker (`Checking/`). No dependencies. |
| `src/HC11Sim.App/` | Shared user interface (Avalonia): editor, List View, Help, Check Exercise, CPU, Variable Watch, Stack, and Memory panels |
| `src/HC11Sim.Desktop/` | Desktop app (Windows, macOS, Linux) |
| `src/HC11Sim.Browser/` | Browser app (WebAssembly) |
| `src/HC11Sim.Cli/` | Developer command-line tool: `asm`, `run`, and the `difftest` harness (not needed to use the app) |
| `exercises/` | An example exercise file for the checker (`examples.json`) |
| `tests/HC11Sim.Tests/` | The test suite (xUnit; Visual Studio Test Explorer), with the results recorded from Wookie in `Golden/` |
| `tests/Programs/` | Example programs used by the tests and as the reference programs for `exercises/examples.json` |
| `tools/` | Opcode-table generator, the differential test against an independent emulator, the generators for the Wookie comparison programs (`goldens/`), and the scripts that ran Wookie (`wookie/`) |
| `wookie-tests/` | Programs run in Wookie to settle its behavior; `quirks/` shows each difference between Wookie and the Motorola manual |
| `WookieQuirks.md` | Every known difference between Wookie 2.3.6 and the Motorola manual, and what each behavior setting does |

## Using it

### Releases

GitHub Actions builds the Windows program, the Mac app, and the Android app on every push and puts them on the
repository's Releases page (see [RELEASING.md](RELEASING.md)).

### In a browser (iPad, Android, anything)

The browser version is a static website. Each release includes it as `HC11Sim-Browser.zip`, and the release build
puts it on GitHub Pages when that is set up (see RELEASING.md, "One-time setup"). To host
it elsewhere, copy the files in the zip to any web server and open `index.html`. The page must be served over HTTP; opening `index.html`
directly from the file system does not work. To try it on your own computer:

```
cd out/browser/wwwroot
python3 -m http.server 8000
```

Then open `http://localhost:8000`, or `http://<the computer's IP address>:8000` on a tablet on the same network.

Saving files: browsers that support a save dialog (Chrome, Edge) save normally. Safari does not let web pages
save files, so on an iPad, copy the source text out of the editor instead. Opening files works everywhere.

### Desktop app

Install the .NET 10 SDK (https://dotnet.microsoft.com/download; `global.json` asks for 10.0.100 or a later 10.0 SDK), then from this folder:

```
dotnet run --project src/HC11Sim.Desktop
```

To build the single-file apps yourself (GitHub Actions does this for releases), use the publish profiles in `src/HC11Sim.Desktop/Properties/PublishProfiles`
(Visual Studio: Publish; command line below). Both build on Windows, macOS, or Linux:

```
dotnet publish src/HC11Sim.Desktop -p:PublishProfile=Windows-x86             # Windows: publish/win-x86/HC11Sim.exe
dotnet publish src/HC11Sim.Desktop -p:PublishProfile=Mac-AppleSilicon-arm64  # Mac:     publish/osx-arm64/HC11Sim-mac.zip
dotnet publish src/HC11Sim.Android -p:PublishProfile=Android-apk            # Android: publish/android/*.apk (see below)
```

Each needs no .NET installed. The Windows build is one compressed, self-contained file (about 45 MB). `publish/` is
not committed (`.gitignore`).

**Version**: every build is numbered from the date and time it was built (the build computer's local time), set in
`Directory.Build.props`. The window title shows it as `2026-10-25 10:51`; the file's version is `2026.1025.1051`.

**Mac app**: the Mac profile builds `HC11Sim.app` (with its icon) and zips it as `publish/osx-arm64/HC11Sim-mac.zip`,
keeping the program's execute permission. macOS on Apple Silicon runs only signed programs, so the build signs the
app "ad hoc" (free, no Apple account) with rcodesign when it is installed:

1. Once, on the build computer: download `apple-codesign-0.29.0-x86_64-pc-windows-msvc.zip` from the
   [apple-platform-rs releases](https://github.com/indygreg/apple-platform-rs/releases) (the `apple-codesign`
   entries), unzip it, and put `rcodesign.exe` on the PATH, or pass its location:
   `-p:RcodesignCommand=C:\Tools\rcodesign.exe`. Without rcodesign, the build warns that the app is not signed.
2. On the Mac that runs it: double-click the zip, drag HC11Sim to Applications, and open it. macOS says
   it cannot check the app for malware; click **Done**, then open **System Settings > Privacy & Security**, scroll
   down, and click **Open Anyway** next to the HC11Sim message. This is needed once per version.
3. To check a build on your Mac: `codesign -dv --verbose=2 /Applications/HC11Sim.app` should report
   `Signature=adhoc` and `Identifier=app.hc11sim`.

With an Apple Developer ID (Apple Developer Program membership), the same app can be signed and notarized instead,
and it then opens with no warning.

**Opening .asm files from Explorer or Finder**: double-clicking an `.asm` file opens it in HC11Sim once HC11Sim is
the file type's default app. If the editor has changes that were not saved, HC11Sim asks before replacing them.

- Windows: each time HC11Sim starts, it adds itself to Explorer's **Open with** list for `.asm` files (for the
  current user; no administrator rights). Windows does not let a program make itself the default, so set it once:
  right-click an `.asm` file, choose **Open with > Choose another app**, select HC11Sim, and select **Always**. If
  `HC11Sim.exe` is moved, start it once from its new place. Each file opened this way opens in a new window.
- Mac: the app declares `.asm` files (as "68HC11 assembly source"), so it appears under **Open With** once it is in
  Applications and has been opened once. To make it the default, select an `.asm` file, choose **File > Get Info**,
  choose HC11Sim under **Open with**, and click **Change All**. A file opened from Finder while HC11Sim is running
  opens in the running window.
- Linux: `HC11Sim file.asm` opens the file; a file manager can use that command.

### Android app

`src/HC11Sim.Android` is the Android version of the same app (APK), targeting `net10.0-android`. GitHub Actions builds
it for each release. To build it yourself, on Windows or a Mac with the .NET Android workload:

1. Install the workload once: in the Visual Studio Installer, the ".NET Multi-platform App UI development" workload
   (it includes the Android SDK and Java), or `dotnet workload install android` followed by
   `dotnet build src/HC11Sim.Android -t:InstallAndroidDependencies -p:AcceptAndroidSDKLicenses=True`.
2. Create the signing keystore once, in the HC11Sim folder (keytool comes with Java):
   `keytool -genkeypair -v -keystore hc11sim-release.keystore -alias hc11sim -keyalg RSA -keysize 2048 -validity 10000`.
   Every later version must be signed with this same keystore, or phones refuse to install it over the earlier one.
   Back it up; `.gitignore` keeps it out of git.
3. Build: set the keystore password in the environment, then publish.
   Windows: `set HC11SIM_KEYSTORE_PASSWORD=...` then
   `dotnet publish src/HC11Sim.Android -p:PublishProfile=Android-apk`. The signed APK is in `publish/android`.
4. Install on a phone or tablet: copy the APK to it (a download link, email, or USB), open it, and allow installing
   apps from that source when Android asks.

The version code (which Android uses to tell newer versions) is the build date and time as YYDDDHHMM.

**Phones and small tablets**: on a screen narrower than 900 pixels or shorter than 600 (a phone, or a tablet in
portrait), the side panels move into a **Simulator** tab next to Source and List View, and the toolbar becomes one row
that scrolls sideways. The same layout applies to the browser version on a phone.

### Rebuilding the browser version

```
dotnet workload install wasm-tools        # once
dotnet publish src/HC11Sim.Browser -c Release -o out/browser
```

The site is in `out/browser/wwwroot`.

It must be served by a web server: opening `index.html` directly (a `file://` address) shows only the loading page,
because browsers do not let such a page load the app's WebAssembly files.

### Tests and command line

The test suite (`tests/HC11Sim.Tests`) is a standard xUnit project, so Visual Studio shows it in **Test Explorer**
(Test > Test Explorer, then Run All Tests). From a command prompt in the repository folder:

```
dotnet test --project tests/HC11Sim.Tests                                      # the whole test suite
dotnet run --project src/HC11Sim.Cli -- run tests/Programs/largest.asm        # assemble and run
dotnet run --project src/HC11Sim.Cli -- asm myprog.asm --strict                # writes myprog.lst and myprog.s19
```

**Publishing runs the tests first.** Publishing HC11Sim.Desktop, HC11Sim.Android, or HC11Sim.Browser (Visual
Studio's Publish button or `dotnet publish`) runs the whole test suite before building, and stops with the error
"HC11Sim tests failed, so nothing was published" if any test fails (`Directory.Build.targets`). Test Explorer then
shows which tests failed and why. To publish anyway, for example to try a change on a phone, add
`-p:RunTestsBeforePublish=false` to the command, or `<RunTestsBeforePublish>false</RunTestsBeforePublish>` to the
publish profile while you try it.

What the tests cover:

| Tests | What they check |
|:--|:--|
| Wookie assembler golden | HC11Sim assembles about 70 programs exactly as Wookie 2.3.6 did: the same address and bytes on every line and the same S-records, or, for a program with mistakes, a message on every line where Wookie gave one. The programs cover every instruction in every addressing mode, number formats, expressions, directives, branch ranges, and common mistakes |
| Wookie instruction golden | About 3,900 one-instruction test cases (every instruction and addressing mode in the Motorola reference guide, with edge values and random values) give the same registers, condition codes, memory, stack bytes, and E-clock cycles as in Wookie |
| Wookie program golden | The example programs in `tests/Programs` end with the same registers and memory as in Wookie |
| Wookie probe golden | About 45 small programs that test interrupts (RTI, TOF, OC2, SWI, WAI) and their timing, Briefcase-mode interrupt vectors, the timer, A/D, and COP registers, and Wookie's stack checks end with the same registers, memory, and messages as in Wookie |
| Wookie quirk | The programs in `wookie-tests/quirks` show each place where Wookie disagrees with the Motorola manual, with notes. Each one is checked in both behaviors (below) |
| Feature tests | Individual features: the assembler, the run-time errors, breakpoints, I/O ports, the timer, the display, processor modes, the exercise checker |

The Wookie results were recorded once by running the programs in Wookie (`tools/goldens/README.md` says how) and
are stored in `tests/HC11Sim.Tests/Golden`; running the tests does not need Wookie.

Releases are built by GitHub Actions: each push to `main` runs the tests, builds the Windows, Mac, Android, and
browser versions, and publishes them on the Releases page. [RELEASING.md](RELEASING.md) describes the process for
maintainers.

Avalonia's build tools send anonymous build telemetry. To turn it off, set the environment variable
`AVALONIA_TELEMETRY_OPTOUT=1` before building.

## Which 68HC11

HC11Sim does not simulate one particular 68HC11 part:

- The instruction set is the M68HC11 CPU's, which is the same on every 68HC11 part.
- The control registers at $1000-$103F follow the MC68HC11A8 layout in the M68HC11 Reference Manual (M68HC11RM
  Rev. 6.1). For example, port A bit 3 is output only, as on the A8; E-series parts can also make it an input.
- The memory map comes from the processor mode (Full Memory, Briefcase, Rug Warrior Bootstrap, or Rug Warrior
  Expanded), as in Wookie, not from a part's RAM, ROM, and EEPROM sizes. There is no EEPROM or ROM programming.
- The SCI, SPI, and A/D registers store values only, as in Wookie.
- Times are given for a 2 MHz E clock (an 8 MHz crystal).

About (toolbar) gives the same summary.

## The screen

Toolbar: New, Open, Recent (the 8 files opened or saved most recently; desktop version), Save, Save As, Save LST,
**Assemble**, **Step**, **Back**, **Run/Stop**, **Reset**, **Settings**, and About (the version, and which 68HC11
HC11Sim simulates).

**Settings** holds the choices that are usually set once: the processor mode (Full Memory, Briefcase, Rug Warrior
Bootstrap, or Rug Warrior Expanded), the Run speed, **Strict Motorola syntax**, the code text size (Smaller text and Larger text; also F1 and F2), the **Tab width** (2 to 16 spaces; 8, as in Wookie, by default), **Show tabs**, and a button that restores the default panel layout. Escape, Close, or a click outside the
page closes it.

**Panels**: the window is columns of panels. The **Program** panel holds the Source, List View, Help, and Check
Exercise tabs; the others are CPU, Variable Watch, Stack, Memory, Control Registers, I/O Ports, Pin Scope, Memory Map,
and Number Converter. At first there are three columns: CPU, Variable Watch, and Stack on the left; Program in the
middle; the rest on the right. Click a panel's title to collapse or expand it. In the title, ▲ and ▼ move the panel up
or down, and ◀ and ▶ move it to the column on that side, at the same height. Moving a panel past the outermost column
adds a column, and a column with no panels disappears, so the number of columns is up to you. The Program panel's
column takes the width the other columns leave; drag the dividers between columns to resize them, and the divider
below the Program panel when other panels share its column. When the columns do not fit the window, the other columns
are narrowed in proportion until the window is wider again. On a phone-sized screen all panels are in one column.
HC11Sim keeps the layout. The CPU panel's title shows the processor mode.

The Register/Variable breakpoint and IRQ and XIRQ (held low until pressed again) are at the top of the List View. Wookie sets breakpoints only in its List View (its
Source Code View has none), and HC11Sim does the same.

HC11Sim remembers the window's place and size, the processor mode, the behavior, strict syntax, the code font size,
the tab width, Show tabs, Cycles, the run speed, the register and Variable Watch bases, decimal memory, the panel layout (columns, order, widths, the Program panel's height, and which
panels are expanded), and the recent files between runs (Wookie's Window, Load/Save Settings, done automatically). They are kept in
`settings.json` in the application-data folder (on Windows, `%APPDATA%\HC11Sim`); deleting that file restores the
defaults.

Keyboard shortcuts, as in Wookie:

| Key | Action |
|:--|:--|
| F10 | Start/Stop (also F5) |
| Space or F11 | Step (Space only when the cursor is not in a text box) |
| Shift+F11 | Step Back (HC11Sim only) |
| F1, F2 | Smaller and larger code text (also the A- and A+ buttons, and Ctrl+minus and Ctrl+plus) |
| Ctrl+N | New |
| Ctrl+L | Open |
| Ctrl+S | Save (to the file opened or saved last; asks for a file the first time) |
| Ctrl+A | Save As, when the cursor is not in a text box (in a text box, Ctrl+A selects all); also Ctrl+Shift+S |
| Ctrl+P or Ctrl+T | Save LST (Wookie prints; HC11Sim saves the listing, which any editor can print) |
| Ctrl+X | Exit (desktop version, when the cursor is not in a text box; in a text box, Ctrl+X cuts) |
| F7 | Assemble (HC11Sim only) |

On a Mac, Cmd works in place of Ctrl.

- **Source editor**: line numbers (the same numbers the assembler's messages use), and colors that show how the
  assembler reads each line: labels (column 1) blue, instructions purple, directives teal, operands brown, comments
  green, and an unknown mnemonic red. A moment after each change the text is assembled in the background (nothing is
  loaded), so a column mistake shows while typing: an instruction typed in column 1 is blue like a label, a space
  inside an operand turns the rest of the line comment-green, and `INCA A` shows the A as a comment. Lines with an
  error have a red background, lines with a warning amber, the word the message is about is underlined, and pointing
  at the line shows the message. Pointing at an instruction or directive shows its Help entry. Tabs stay tabs and
  line up at every 8 columns, as in Wookie (the Tab width in Settings changes this for the Source editor and the List View;
  the file and the .LST file keep the tabs as written); Enter keeps the indentation of the line above. **Show tabs** (Settings)
  draws each tab as → and each space as ·, to find a space where a tab belongs.
- **Back** (Shift+F11): steps back one instruction, undoing its changes to the registers, memory, the stack, the
  ports, and the timer, up to 10,000 instructions (also after Run stops at a breakpoint or an error). Stepping back
  past a click on an input LED returns that input to its level at the time. Editing a register, memory, or a
  variable starts the history again.
- **Last** (under the List View): after each Step, what the instruction did and why its condition codes came out as
  they did, or why a branch was or was not taken, for example "CMPA: A − M = $7F − $80 = $FF ... signed 127 −
  (−128) = 255, outside −128 to 127. N = 1 (bit 7 of $FF), Z = 0 (the values differ), V = 1 (signed overflow), C = 1
  (borrow: unsigned, the first value is smaller)." With Wookie behavior (see "Wookie behavior and Motorola spec"),
  where a flag differs from the Motorola rule, the explanation says so. It covers the arithmetic, compare, logic, load and store, shift,
  increment and decrement, multiply and divide, branch, and bit instructions.
- **Source / List View**: after assembling, the List View shows the listing, highlights the next instruction, and
  shows errors in red. Double-click or double-tap an instruction to set or delete a breakpoint (shown as BKPT); as in Wookie, HC11Sim asks
  Yes or No first. **Cycles** (under the List View) shows each instruction's E-clock cycles after its bytes (`4~`):
  the counts in the Motorola reference guide (Wookie's differ for a few instructions; WookieQuirks.md, W13). The saved .lst file
  keeps Wookie's format.
- **Run speed** (Settings): full speed, or 1,000, 100, 10, or 2 instructions per second. At 100 per second or
  slower the List View follows the program; at 10 per second or slower the Last line explains each instruction.
- **M68HC11 CPU**: every register is editable (type a value, then Tab). The CCR bits are toggle buttons. **Base**
  shows the registers in hex, decimal, or binary, in turn (one column in binary, so 16 bits fit); a leading `$` or `%`
  enters hex or binary in any base.
- **Variable Watch**: labeled RMB lines first, then FCB and FDB lines in source order, as in Wookie. RMB rows are
  Wookie's: RMB 1 is a 1-byte row; RMB n (n >= 2) is n/2 2-byte rows named LABEL, LABEL2, LABEL4, ..., plus a 1-byte
  row if n is odd. FCB and FDB tables get one row per element: `TABLE FCB 23,7,91` gives 1-byte rows TABLE, TABLE+1,
  and TABLE+2, and `W FDB $1234,7` gives 2-byte rows W and W+2. A table shows at most 8 rows; Add watches any other
  address. An unlabeled FCB or FDB line that directly follows another continues its table (TABLE+3, ...); any other
  unlabeled line is named by its address ("$B100"). Unlabeled RMB lines and FCC, ZMB, BSZ, and FILL lines are not
  listed. (Wookie shows a list such as `FCB 23,7,91` as one row holding its first byte, and splits a list only where a
  comma is followed by a space, pairing FCB bytes into 2-byte rows; see "Differences from Wookie".) As in Wookie: **Base** (labeled with the current base) shows the values in hex, decimal, or binary
  (`%00000001 00101100`), in turn; a value is changed by typing over it (Wookie's Modify; a leading `$` or `%` enters
  hex or binary in any base); **Delete** removes a row; and **Add** watches a byte or a word at any address, with an
  optional name. Assembling again rebuilds the list from the program, as Wookie does.
- **Stack**: from SP+1 to the stack base, each byte labeled with its source (A, B, XH, XL, RetH, RetL, CCR, ...). The
  values follow the registers' base (hex, decimal, or binary).
- **Memory**: 256 bytes at a time. X = no memory mapped, faded = never written, red = changed by the last step or run.
  **Decimal** shows the bytes in decimal (the addresses and column headings stay in hex; Set then takes a decimal
  value). **Show ASCII** adds each row as characters ($20-$7E; other bytes as `.`), as in Wookie. **Clear** sets every
  byte of memory to $00 without loading the program's code and data again (Reset loads them); the registers and the
  I/O registers ($1000-$103F) keep their values, and Back cannot undo it.
- **I/O Ports**: ports A to E as rows of LEDs. Each bit shows O (output) or I (input); click an input
  bit to toggle the level applied to it. Active High/Active Low changes whether a lit LED means 1 or 0. Port C has a
  **STRA** button that applies one active edge to the strobe A input, and shows PORTCL and STAF.
- **Display** (Briefcase mode): four characters. A write to PORTB shows that character at the position given by
  port C bits 1-0, where 0 is the rightmost character. **Segments** (the default) draws them on a 14-segment display,
  as Wookie does: uppercase letters, digits, and punctuation ($20-$5F) show; lowercase letters and control codes show
  nothing; bit 7 is ignored. With Segments off, the display shows plain ASCII characters. "Incorrect PIOC Setup"
  appears unless PIOC bits HNDS, OIN, PLS, and INVB are 0 (PIOC $00 or $02), as in Wookie; the reset value $03 shows
  it. While it shows, a write to PORTB is ignored: the character is lost, not shown later when PIOC is corrected.
- **Keypad** (Briefcase mode): a 16-key keypad on port C, as in Wookie's Keypad window. Keys 0-F are in four rows:
  0-3, 4-7, 8-B, C-F. Key k joins row pin PC(k / 4) to column pin PC(4 + k mod 4). With DDRC = $0F, the columns
  PC7-PC4 read 1, except that while a key is held, its column reads 0 when the program drives its row low. A key is
  down only while the mouse button holds it, and a press does not set STAF or latch PORTCL. With any other DDRC value
  the keypad does nothing, and "DDRC is not set properly!" appears, as in Wookie. While the keypad drives PC7-PC4,
  their input LEDs cannot be clicked.
- **Pin Scope**: up to four port pins as waveforms over the last 100 to 250,000 E-clock cycles, with frequency, duty
  cycle, and period from the last complete period, at an E clock of 2 MHz. Wookie's Pin Scope shows one pin, chosen
  with Attach (port A-D, pin 0-7), with a window-size slider from 0 to 250,000 clocks and the period in seconds; for
  a loop that toggles a port C pin every 9 E cycles, both report 111111.111 Hz and 50.00% duty.
- **Memory Map**: the current processor mode's regions (RAM, the control registers, the vectors, and the addresses
  with no memory) and, after Assemble, where the program's code, data, and RMB variables are; a block where the mode
  has no memory is red.
- **Number Converter**: a number written as the assembler writes it (`$7F`, `%01111111`, `@177`, `'A`, `127`, `-1`)
  in hex, unsigned decimal, signed 8-bit and 16-bit decimal, binary, and ASCII.
- **Control Registers**: all of $1000-$103F by name, in hex and binary. Type a new value in a register's hex box to
  change it (Wookie's Register Watch, Modify).

### I/O behavior

$1000-$103F are the 68HC11 control registers, following chapters 7 (Parallel Input/Output) and 10 (Main Timer and
Real-Time Interrupt) of the M68HC11 Reference Manual (M68HC11RM Rev. 6.1):

- Port A ($1000): bits 0-2 input only, bits 3-6 output only, bit 7 bidirectional with its direction in PACTL bit 7
  (DDRA7). This is the MC68HC11A8 arrangement the Reference Manual describes; on E-series parts bit 3 is also
  bidirectional (DDRA3 in PACTL), which is not modeled.
- Port B ($1004) output only; port C ($1003) bidirectional under DDRC ($1007); port D ($1008) six bits under DDRD
  ($1009); port E ($100A) input only.
- Reading a port returns the output latch for output bits and the applied input level for input bits
  (with DDRC = $F0, writing $60 and applying 1 to pins 0 and 1 reads back $63). A write to port A, C, or D stores only the bits that are
  outputs at the time of the write, as in Wookie. A pin switched from output to input keeps the level it had, as
  in Wookie (its input LED then shows that level until clicked): with DDRC = $0F, writing $F5 after $3C reads $35.
- PIOC reads $03 after reset. STAF is read-only. (In Wookie, a write to PIOC can set STAF, which then reads back but
  requests no interrupt; WookieQuirks.md, W22.)
- PORTCL reads the port C pins until an STRA edge has latched a value.
- Strobe A: an active STRA edge (rising when PIOC EGA = 1, the reset value) copies the port C pins into PORTCL
  ($1005) and sets STAF. Reading PIOC while STAF = 1, then reading PORTCL, clears STAF. STAF with STAI = 1 requests
  an IRQ interrupt, which uses the IRQ vector at $FFF2.
- TCNT ($100E) counts E-clock cycles from reset, including the instruction that reads it, plus 2 (Wookie gives the
  same values), divided by the TMSK2 prescaler (1, 4, 8, or 16).
- TOF sets when TCNT passes $FFFF; RTIF sets every 8192 E cycles times 1, 2, 4, or 8 (PACTL RTR1-RTR0); OC1F-OC4F
  and I4/O5F set when TCNT reaches TOC1-TOC5; an edge on PA2, PA1, or PA0 chosen in TCTL2 copies TCNT into TIC1-TIC3
  and sets IC1F-IC3F. Each requests its interrupt when enabled in TMSK1 or TMSK2, in the Reference Manual's priority
  order, below IRQ. Writing 1 to a TFLG1 or TFLG2 bit clears it. As in Wookie, output compares do not change the
  port A pins.
- TOC1-TOC4 and TI4/O5 reset to $FFFF, SPCR to $04, SCSR to $C0, INIT to $01, and CONFIG to $0C.
- Pulse accumulator (PACTL PAEN set): in event mode PACNT counts PA7 edges (falling when PEDGE = 0, rising when
  PEDGE = 1) and each sets PAIF; in gated mode PACNT counts every 64 E cycles while PA7 is high (PEDGE = 0) or low
  (PEDGE = 1), and the gate's closing sets PAIF. PACNT passing $FF sets PAOVF. Both request interrupts when enabled
  in TMSK2. Wookie counted PA7 edges the same way.
- The SCI, SPI, A/D, and remaining registers store values but have no behavior. Wookie does not simulate the SCI, SPI,
  or A/D either (writing SCDR, SPDR, or ADCTL there changes no flag).

In every mode but Briefcase, ports B and C are the external bus, as in the 68HC11's expanded mode and in Wookie:
PORTB, PORTC, and PORTCL read 0, even right after a write, and the display does not change. DDRC and PIOC still read
back what was written, and the other registers work as in Briefcase mode (Golden/probes/P_ports_*).

### Processor modes

| Mode | Memory | Program starts at |
|:--|:--|:--|
| Full Memory | all 64 KB | the first instruction |
| Briefcase | $0000-$01FF, $1000-$103F, $C000-$FFFF | the first instruction |
| Rug Warrior Bootstrap | $0000-$01FF, $1000-$103F, $8000-$FFFF | $0000 |
| Rug Warrior Expanded | $0000-$01FF, $1000-$103F, $8000-$FFFF | the first instruction |

The Rug Warrior modes are for the Rug Warrior robot board, a 68HC11 with 32 KB of external RAM at $8000-$FFFF. In
Bootstrap mode, as in the 68HC11's special bootstrap mode (where a program loaded into internal RAM runs from $0000),
the program starts at $0000, so it must be placed there. The memory maps and start addresses are the ones Wookie
uses.

Loading a program presets the vectors as Wookie does. In every mode, $FFFE holds the program's start address
($C000 in Rug Warrior Bootstrap mode). In Briefcase mode, each interrupt vector from $FFDA to $FFF6 points to a 3-byte
pseudo-vector in RAM ($00CA-$00F4), where a program puts a JMP to its routine. In Rug Warrior Bootstrap mode, as in the
68HC11's bootstrap mode, the CPU reads its vectors from $BFC0-$BFFF, and $BFDA-$BFF6 point to the same pseudo-vectors.
In Full Memory and Rug Warrior Expanded modes the interrupt vectors are not set (WookieQuirks.md, "Interrupt vectors
in each mode").

### Illegal opcodes

An illegal opcode, including a fetch from memory the program never wrote, follows the Reference Manual (section 5.6.2)
when the program has set the illegal opcode vector at $FFF8: the registers are stacked with the address of the illegal
opcode as the return address, I is set, and execution continues at the vector. When the vector is not set, the
simulation stops with "Illegal opcode fetched at xxxx" and PC on the illegal opcode. Wookie always stops with the
message and does not use the vector.

## Help

- **Help tab**: "Using HC11Sim", a guide to the app (getting started, writing a program, addressing modes, assembler messages, Step,
  Back, Run, and Reset, breakpoints, the run-time errors, the panels, processor modes and the memory map, I/O,
  interrupts, the differences from Wookie, the Number Converter, cycles and timing, files, shortcuts, and the
  exercise checker); the assembler directives (ORG, EQU, FCB, FDB, FCC, RMB, BSZ, ZMB, FILL, END, OPT, PAGE, NAM, TTL,
  SPC); then every 68HC11 instruction with its operation, flag effects, and each addressing mode's syntax, opcode,
  bytes, and cycles; search by name or by words ("stack", "branch if", "directive"). All text is written for this
  project from the Freescale reference documents.
- **Explain** (under the List View): opens the Help entry for the next instruction while stepping.
- **Assembler messages** say what is wrong and, where it can tell, what to do. Each message appears under its line
  in the List View, and the first error is also in the status bar; double-clicking a message selects its line in
  the Source tab. Examples:
  - a mistyped mnemonic or directive: `LDDA` gives "Did you mean LDAA?", `ORGG` gives "Did you mean ORG?";
  - a mnemonic in column 1: "LDAA is in column 1, so it is read as a label ...; start the line with a tab";
  - an undefined label that differs from a defined one in case or by a typo: "Did you mean ONES? Labels are
    case-sensitive";
  - a duplicate label names the line that defined it first.
- **Warnings** for programs Wookie assembles without comment but that probably do not do what was meant: a space
  that ends the operand early (`LDAA # 5`, `LDAA COUNT + 1`), code or data that overwrites earlier bytes (two ORG
  lines that overlap), a value that does not fit in 16 bits, division by zero, a negative RMB/BSZ/ZMB/FILL count,
  and bytes that pass $FFFF.

## Exercise checker

The **Check Exercise** tab checks a program against an exercise described in a **exercise file** (JSON) and reports what passes.
It does not grade: there are no points or scores. Every result says that passing the checks does not mean an exercise is
complete or correct, and shows the exercise file's `notChecked` text (what the exercise requires that the file does not
check). No exercise is built into HC11Sim; the program supplies general checks, and each exercise file turns on the ones it
needs.

The Check Exercise tab has three parts:

- **Check my program**: checks the program in the Source tab against the chosen exercise. Each check shows pass or
  not passed, the details, and the exercise file's hint for a check that did not pass. Each test case shows expected and
  actual values.
- **Exercise file**: an editor for the open exercise file next to the full format reference. **New exercise** puts a starter exercise
  in the editor, **Apply** uses the edited text, and **Save exercise file...** saves it. Anyone can add test cases
  here.
- **Check many programs**: checks a .zip of programs (every .asm file inside; for example, all submissions downloaded
  from a learning management system) or several .asm files, and lists checks passed, cases passed, and the checks not passed for each program. Select a program to see
  its full report. An optional reference solution supplies the expected outputs for cases without expected values
  (random cases); the random seed (default 1) gives every program the same random values. When a file name has the
  form `name_..._file.asm`, the part before the first `_` is shown as the submitter's name. **Save results
  (.csv)...** and **Save all reports (.zip)...** save the results.

### Complete and shared exercise files

An exercise file can check more than its author wants to share (for example hidden test cases). Keep a complete file
for checking and give others a separate, shorter file.

### Loading an exercise file

1. **Open exercise file...** on the Check Exercise tab. The app remembers the file for the next start (the browser version
   keeps it in the browser's local storage; the desktop version in the user's application-data folder).
2. Browser version: a file named `exercises.json` next to `index.html` on the web site that hosts the app loads at start.
   Put an exercise file there, so users do not need to open anything.
3. Desktop version: a file named `exercises.json` next to the program loads at start.

An exercise's `detect` pattern selects it automatically, for example from a header line "* Largest value".

### Files in `exercises/`

- `examples.json`: two example exercises, "Largest value in a table" and "Count the one bits with a subroutine",
  that use most fields. Their reference programs are `tests/Programs/largest.asm` and `tests/Programs/bitcount.asm`.

### General checks

Each runs only when the exercise file sets its field. The format reference in the app (and `ExerciseFileFormat.cs`)
describes every field.

| Check | Exercise file fields | How it is decided |
|:--|:--|:--|
| Assembler errors and warnings | (always) | any message from the assembler |
| Results | `outputs`, `cases` | each test case is run to STOP and the outputs (registers such as `@A`, `@D`, `@CCR`, or memory at labels) are compared with the expected values |
| Simulator errors | `cases` | any run-time error, or no STOP, in a results test case |
| Inputs changed | `inputs` | the input bytes after STOP differ from before |
| Stack balanced | `stackBalanced` | SP back at its LDS value at STOP |
| Header fields | `header.fields` | each field's regular expression must match a line of the leading comment block |
| Description, pseudocode | `header.requireDescription`, `requirePseudocode`, headings, minimum words or lines | text under the heading in the header |
| Pseudocode constructs | `header.forbiddenInPseudocode` | regular expressions that must not match a pseudocode line |
| Comments | `minCommentPercent`, `countGroupComments` | share of instructions with a comment; with `countGroupComments`, a comment on the adjacent instruction line also counts |
| Branch labels | `branchLabelPattern` | every branch or JMP target must match; JSR and BSR targets are exempt |
| Forbidden or required instructions | `forbiddenMnemonics`, `requiredMnemonics` | mnemonics used in the program |
| STOP count | `maxStop` | at least one and at most this many |
| Hard-coded addresses | `noHardcodedAddresses` | a number as a direct or extended operand (`LDAA $B000`), or a number of $0100 or more loaded into X or Y |
| Required lines | `requiredLines` | regular expressions that must match a line (for example a template's data section) |
| Subroutine | `subroutine` | number of RTS in the subroutine section; reads or writes of main-program labels by subroutine instructions; writes outside the stack (`noStaticVariables`); INS and DES outside the subroutine |

A misspelled field name in an exercise file is reported as an error, so a typo does not silently turn a check off.

## Strict Motorola syntax

No single official assembler syntax exists for the 68HC11: Motorola's Reference Manual defines mnemonics and
operand forms, and each assembler chose its own field rules. The **Strict Motorola syntax** switch (and `--strict`
on the command line) adds two checks:

1. Only mnemonics from the Motorola 68HC11 instruction set. The alternate mnemonics (CMPD, CMPX, CMPY, LDA,
   LDB, STA, STB) are errors that name the official mnemonic.
2. No spaces inside an operand field, because the Motorola AS11 assembler separates fields with whitespace.
   `FCB 0, 1, 5` is an error; write `FCB 0,1,5`.

With the switch off, HC11Sim also accepts those alternate mnemonics and spaces after the commas in FCB and FDB
lists (`FCB 3, 9, 27`).

## Where the behavior comes from

- **Opcodes, lengths, cycles, and flag effects** are generated (`tools/gen_opcodes.py`) from Table 1 of the
  Freescale *M68HC11E Series Programming Reference Guide* (M68HC11ERG Rev. 2.1).
- **Assembler syntax** follows the *Motorola Freeware 8-Bit Cross Assemblers User's Manual* (AS11): fields
  separated by whitespace, `*` comment lines, case-sensitive labels, `$` `%` `@` `'` constants, space-separated
  bit-instruction operands, and the directives BSZ, EQU, FCB, FCC, FDB, FILL, ORG, RMB, and ZMB, plus END as Wookie accepts it. Where Wookie 2.3.6 behaves differently, HC11Sim follows Wookie (see "Checked by
  running Wookie" below).
- **Alternate mnemonics**: LDA, LDB, STA, STB, CMPD, CMPX, CMPY, ORA, ORB, LDAD, and STAD, the set Wookie 2.3.6
  accepts.
- **Messages**: messages Wookie shows use Wookie's wording ("Unrecognized Mnemonic", "Symbol undefined",
  "Phasing Error" for a label defined twice, "DID NOT ASSEMBLE!!!", "Errors encountered", and the five run-time
  errors). All other messages are HC11Sim's own wording.
- **Simulator behavior** (processor modes, run-time errors, Stack window labels, breakpoints, port windows, IRQ)
  follows what Wookie 2.3.6 did with test programs.
- Nothing was taken from the Wookie program file, and no code from Wookie, AS11, or any other simulator is used.
  Wookie was used only as a black box: test programs were assembled and run in it, and its listings, S-records,
  windows, and messages were compared with HC11Sim's.

## Verification

- `tests/HC11Sim.Tests`: the Wookie golden and quirk tests described under "Tests and command line", plus feature
  tests. The feature tests cover every table entry round-tripped through the assembler, flag effects checked against
  the Freescale table for every opcode from 200 random states each, the example programs, strict mode, each Wookie
  run-time error, and the exercise checker: each example reference program passes every check of its exercise, and
  faulty variants made from them (MUL, a wrong branch label, a changed input, a hard-coded address, two STOPs, a
  missing header field, goto in the pseudocode, a changed data line, a signed compare, a missing CMPA, an assembler
  error, a subroutine reading main-program data, a subroutine writing a variable, an 8-bit index with ABX, a byte
  left on the stack, two RTS, INS and DES in the main program, no JSR) each fail the intended check. Checking many
  programs is tested on a .zip (names, a Latin-1 file, the CSV, and the reports .zip).
- `tools/difftest.py`: runs every opcode from random states through this CPU and through the independent
  Python emulator `m68hc11` (PyPI, Apache-2.0) and compares registers, flags, memory writes, and cycles.
  In 12,200 cases there were 4 kinds of disagreement, and in each the Freescale Reference Manual
  (M68HC11RM Rev. 6.1) supports this implementation:
  LDY/STY extended take 6 cycles; RTI cannot set the X bit; FDIV overflow gives quotient $FFFF.
- The browser build and the Linux desktop build were run. The Windows and macOS builds compile but have not been run.

## Wookie behavior and Motorola spec

Wookie 2.3.6 disagrees with the Motorola reference manual in a few places: some condition-code results (TAB, TBA,
EOR, the right shifts, BCLR, SBC), DAA on values that are not BCD sums, ASR n,Y, some cycle counts, 16-bit reads of
TCNT, the timer flags after reset, its stack checks, and how it reads two kinds of source lines. HC11Sim has two
behaviors:

- **Motorola spec** (the default): the results the Motorola manual gives.
- **Wookie behavior**: the same results as Wookie, so a program gives the same answer in HC11Sim as in Wookie.

The app uses Motorola spec and does not offer the choice: the Behavior setting is hidden, and a Behavior saved by an
earlier version is ignored. To offer it again in Settings, make `BehaviorChoiceVisible` in
`src/HC11Sim.App/ViewModels/MainViewModel.cs` return true. On the command line, `--wookie` selects Wookie behavior.
The Wookie golden tests run with Wookie behavior, and the quirk tests run each program with both.

`WookieQuirks.md` lists every difference, and `wookie-tests/quirks` has a short program with notes for each one that
shows it in Wookie.

## Differences from Wookie

Deliberate:

- Where Wookie disagrees with the Motorola manual, HC11Sim follows the manual (see "Wookie behavior and Motorola
  spec" and WookieQuirks.md). For example, MUL takes 10 cycles (Wookie: 11), TAB and TBA clear N and Z when the value
  calls for it, and TFLG1 and TFLG2 are $00 after reset.
- Variable Watch shows every element of an FCB or FDB table (up to 8 rows), one byte or one word per row. Wookie
  splits a list only where a comma is followed by a space, so `TABLE FCB 23,7,91,42,64` is one row holding $17, and
  `FCB 23, 7, 91` becomes 2-byte rows that combine separate bytes ($1707, $5B). RMB rows are the same as Wookie's.
- Panels are arranged in columns in one window instead of separate floating windows, so the layout works on a tablet
  and can be rearranged; HC11Sim saves the layout and the other settings automatically instead of with Wookie's
  Window menu.
- Variable Watch values are edited in place instead of in Wookie's Modify dialog, and each row has its own Delete
  button.
- The Memory panel fades bytes that have never been written, to make "Reading from uninitialized memory" errors
  easier to understand.
- HC11Sim warns about expressions that Wookie evaluates silently in a surprising way (`3*4` is 3, `(2+3)*4` is 0,
  `0x1F` is 0) and about immediate or direct values that do not fit; in strict mode these are errors. It also warns
  about the other mistakes listed under "Help" above, and adds suggestions to Wookie's error messages.
- Bit-instruction operands separated by commas (`BSET $10,$80`) are an error, with a message that says to use
  spaces. Wookie reads the line as an indexed instruction with a different mask. With Wookie behavior, HC11Sim
  produces Wookie's bytes and a warning instead, unless strict syntax is on (WookieQuirks.md).
- An illegal opcode takes the illegal opcode trap when the program sets its vector (see "Illegal opcodes"); Wookie
  ignores the vector. Without the vector, PC stays on the opcode; Wookie moves PC past it.
- Messages Wookie does not have use HC11Sim's own wording.
- The 14-segment characters are HC11Sim's own drawings. Wookie shows `&` for `@` and `@` for `&`; HC11Sim shows each
  as itself.
- **Reset** reloads the program into memory (restoring FCB data the program may have changed) and resets the CPU.
- **Where the program starts**: Reset sets PC from the reset vector at $FFFE-$FFFF, as the 68HC11 does at power-on
  or reset, and so does Assemble. After Assemble, Wookie (and HC11Sim's Wookie behavior) sets PC to the first
  instruction in the source (the first line that is not a directive such as ORG, FCB, or RMB). Loading presets $FFFE
  to the first instruction, so the two agree unless the program sets the reset vector itself (ORG $FFFE / FDB START).
  See WookieQuirks.md. In Rug Warrior Bootstrap mode the program starts at $0000.
- In Briefcase mode, program bytes at unmapped addresses are not loaded, and the status bar says so.

Wookie behavior not reproduced (rare cases):

- Wookie adds an empty listing line when a carriage return and line feed straddle a 4,096-byte block of the source
  file, so its listing line numbers are one higher from there on. The addresses and bytes are the same.
- Wookie does not end a line at a carriage return by itself (some editors leave CR CR LF line ends); it reads the
  next line as part of that one. HC11Sim ends a line at each carriage return.
- In Rug Warrior Bootstrap mode, Wookie's XIRQ vector ($BFF4) holds $F16C instead of $00F1, and the bytes of
  $BF00-$BFFF it does not set hold leftover text that reads without an error (WookieQuirks.md).

Not implemented: output-compare pin actions (Wookie does not change the pins either), and printing (HC11Sim saves the
source and the listing, which any editor can print).

## Checked by running Wookie

Wookie 2.3.6 was run under Wine with about 200 test programs (the Wookie golden tests and the probes), and HC11Sim
was changed to match it:

- **Listing and S-records**: the same listing layout (29-column prefix, source kept as typed, symbol table,
  "DID NOT ASSEMBLE!!!" and "N Error(s) encountered"), CRLF line ends, and S1 records of 32 bytes followed by
  `S9030000FC`. On 68 assembler test files, HC11Sim's addresses, bytes, and S-records agree with Wookie's, and
  HC11Sim reports a message on every line where Wookie reports one (the Wookie assembler golden tests).
- **Instructions**: about 3,900 one-instruction test cases plus 22 programs that run an instruction on all 256
  operand values give the same registers, flags, memory, and cycles as Wookie (the Wookie instruction golden tests).
- **Comments**: a `*` or `;` where the mnemonic would start (after a tab, spaces, or a label) begins a comment; a label
  before it is defined at the address of the next instruction (golden tests P15 and P16).
- **Expressions**: + - / % & | ^ evaluated left to right, with a leading unary minus. Evaluation stops at `*`, `(`,
  `<`, `>`, or `~`, and a missing operand counts as 0 (`LDAA` assembles as `96 00`).
- **Directives**: END does not stop assembly; NAM, TTL, SPC, and OPT are ignored; an FCB value over 255 is an
  error; an EQU with a forward reference is an error.
- **PAGE** starts a new listing page: the PAGE line is replaced by a form feed, the file name, 35 spaces, and
  `page   2` (3, ...); a label on the PAGE line is defined.
- **Errors in the program**: a branch out of range assembles as `$FE`; an index offset outside 0-255 is an error; a
  label on a line with an unrecognized mnemonic is not defined.
- **Registers at reset**: A, B, X, Y, SP = 0, CCR = $50 (X and I set), PC = the program start.
- **STOP**: the simulation halts with PC on the STOP instruction.
- **Run-time errors** read "Instruction at c002: Reading from uninitialized memory at b000." The faulting
  instruction completes (an uninitialized byte reads as 0) and PC moves past it.
- **Keypad**: rows, columns, the DDRC rule, and momentary keys (wookie-tests/T16b_keypad_rows.asm).
- **I/O**: the port, timer, display, and Full Memory behavior described under "I/O behavior" above.
- **Variable Watch** buttons (Add, Modify, Delete, Base), **Register Watch** Modify, the **pulse accumulator** (PA7
  edges counted in PACNT), and the RTI interrupt rate (64 RTI interrupts in 8 timer overflows, as the manual gives).
- **Variable Watch** rows (HC11Sim keeps Wookie's RMB rows; its FCB and FDB rows differ on purpose), the **Rug Warrior** memory maps and start addresses, the display's character set, and the
  Memory window's Show ASCII column.

## License

HC11Sim is released under the MIT License; see [LICENSE](LICENSE). It was written in collaboration with the generative
AI model Claude Opus 5.5 (Anthropic). Under current U.S. Copyright Office guidance, material generated by AI without
sufficient human authorship may not be protected by copyright; the MIT License grants permission under whatever
rights exist. HC11Sim is not affiliated with or endorsed by the authors of Wookie, or by Motorola, Freescale, or NXP.

## Third-party components

[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) has the full license texts, which the app also shows on the Help tab
("Licenses").

- Avalonia UI (MIT), AvaloniaEdit (MIT; the Source editor), CommunityToolkit.Mvvm (MIT), SkiaSharp and HarfBuzzSharp
  (MIT), .NET runtime (MIT).
- Inter font, the user interface font (SIL Open Font License 1.1).
- DejaVu Sans Mono font (Bitstream Vera license; see `src/HC11Sim.App/Assets/Fonts/DejaVu-LICENSE.txt`),
  bundled so the code font is the same on every platform.
