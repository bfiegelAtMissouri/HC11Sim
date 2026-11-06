# Scripts that run Wookie

These scripts recorded the Wookie results in `tests/HC11Sim.Tests/Golden`. They are needed only to record new
results; the tests themselves do not use Wookie. They ran on Linux with Wine, Xvfb, openbox, xdotool, wmctrl,
ImageMagick (`import`), and Python 3 with Pillow and NumPy.

Setup:

1. Set `WOOKIE_WORK` to a folder (default `~/wookie-work`) holding `wookie/wookie.exe`, an empty `wookie/tests/`
   folder, and a Wine prefix in `wineprefix/`.
2. Start a virtual display: `Xvfb :77 -screen 0 1600x1200x24 &` and `DISPLAY=:77 openbox &`.
3. Build the command-line tool: `dotnet publish src/HC11Sim.Cli -c Release -o out/cli`.

| Script | What it does |
|:--|:--|
| `wk.py` | Starts Wookie and drives it: choose the processor mode, load and assemble a file, run, close message boxes, take screenshots, and read memory (`read_memory`) |
| `memread.py` | Reads hex bytes from a screenshot of the Memory window, by comparing each cell with images of all 256 values (`memglyphs.pkl`, made by `calibrate` from a program that stores $00-$FF) |
| `mcuread.py` | Reads the registers from a screenshot of the MCU window (`mcuglyphs.pkl`) |
| `batch_asm.py NAME.asm ...` | Assembles files in Wookie and keeps its `.lst` and `.s19` |
| `golden_run.py NAME ROWS [SECONDS] [START]` | Runs a program and saves ROWS x 16 + 1 bytes from START (hex) |
| `program_run.py FILE.asm [MODE] [SECONDS]` | Runs a program and writes `Golden/programs/NAME.asm` and `NAME.wookie` with the registers and all memory the program uses |
| `probe_mem.py NAME MODE SECONDS START:COUNT ...` | Runs a program in a freshly started Wookie and prints its message boxes, registers, and the memory ranges asked for (used for `Golden/probes`) |
| `to_golden.py` | Writes `.wookie` files from `golden_run.py` results |
| `compare.py` | Compares Wookie's listings with HC11Sim's (used before the golden tests existed) |
| `verify_quirks.py NAME ...` | Runs programs from `wookie-tests/quirks` in Wookie and checks their `*@ wookie` and `*@ both` expectations (registers and memory; message boxes are saved as screenshots to look at) |

The Memory window must be tall (the scripts resize it) and must not cover Wookie's toolbar. If Xvfb stops during a
long batch, restart it and rerun the remaining programs.
