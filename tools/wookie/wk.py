"""Drive Wookie (running under Wine on DISPLAY :77) with xdotool: load, assemble, run, read windows."""
import os, subprocess, time, shutil

S = os.environ.get("WOOKIE_WORK", os.path.expanduser("~/wookie-work"))   # holds wookie/ (wookie.exe, tests/) and wineprefix/
TESTS = f"{S}/wookie/tests"
ENV = dict(os.environ, DISPLAY=":77", WINEPREFIX=f"{S}/wineprefix", WINEDEBUG="-all")


def sh(cmd, check=False):
    try:
        return subprocess.run(cmd, shell=True, env=ENV, capture_output=True, text=True, check=check, timeout=30).stdout
    except subprocess.TimeoutExpired:
        return ""


def windows():
    """{title: (id, x, y, w, h)} of the top-level windows."""
    out = {}
    for line in sh("wmctrl -lG").splitlines():
        parts = line.split(None, 7)
        if len(parts) >= 8:
            wid, _, x, y, w, h, _, title = parts
            out[title] = (wid, int(x), int(y), int(w), int(h))
    return out


def find(prefix):
    for title, info in windows().items():
        if title == prefix:
            return info
    for title, info in windows().items():
        if title.startswith(prefix) or title.endswith(prefix):
            return info
    return None


def activate(info):
    sh(f"xdotool windowactivate --sync {int(info[0], 16)}")
    time.sleep(0.3)


def click(x, y):
    sh(f"xdotool mousemove {x} {y} click 1")
    time.sleep(0.4)


def key(k):
    sh(f"xdotool key {k}")
    time.sleep(0.3)


def screenshot(name, info=None):
    path = f"{S}/shots/{name}.png"
    os.makedirs(f"{S}/shots", exist_ok=True)
    if info is None:
        sh(f"import -window root '{path}'")
    else:
        _, x, y, w, h = info
        sh(f"import -window root -crop {w}x{h+24}+{x}+{max(0, y-24)} +repage '{path}'")
    return path


def main():
    return find("6811 Wookie")


def dismiss_dialogs(record):
    """Closes message boxes; returns their titles and text (copied with Ctrl+C, which Wine message boxes support)."""
    msgs = []
    known = ("6811 Wookie", "Source Code View", "List View", "MCU", "Variable Watch", "Memory", "Port ", "Display",
             "Register Watch", "Pin Scope", "Keypad", "Stack")
    for _ in range(5):
        dialog = None
        for title, info in windows().items():
            if not any(title.startswith(k) or title.endswith(k) for k in known):
                dialog = (title, info)
                break
        if dialog is None:
            break
        title, info = dialog
        activate(info)
        sh("printf '' | xclip -selection clipboard -i >/dev/null 2>&1")
        key("ctrl+c")
        text = sh("timeout 3 xclip -selection clipboard -o 2>/dev/null")
        if record:
            screenshot(f"dialog_{len(msgs)}", info)
        msgs.append((title, text.strip()))
        key("Return")
        time.sleep(0.5)
    return msgs


def load(filename):
    d = None
    for attempt in range(4):
        m = main()
        activate(m)
        click(700, 900)                 # empty area of the main window
        key("ctrl+l")
        time.sleep(1.5)
        d = find("Open")
        if d is not None:
            break
        dismiss_dialogs(record=False)
    if d is None:
        raise RuntimeError("no Open dialog")
    activate(d)
    path = "Z:" + f"{TESTS}/{filename}".replace("/", "\\")
    sh(f"xdotool type --delay 5 '{path}'")
    key("Return")
    time.sleep(1.5)


def assemble():
    for f in ("~tmp.lst", "~tmp.s19"):
        p = f"{TESTS}/{f}"
        if os.path.exists(p):
            os.remove(p)
    v = find("Source Code View")
    activate(v)
    _, x, y, w, h = v
    click(x + w // 2, y + h - 27)          # Assemble button, bottom center
    time.sleep(2)
    msgs = dismiss_dialogs(record=False)
    lst = open(f"{TESTS}/~tmp.lst", encoding="latin-1").read() if os.path.exists(f"{TESTS}/~tmp.lst") else None
    s19 = open(f"{TESTS}/~tmp.s19", encoding="latin-1").read() if os.path.exists(f"{TESTS}/~tmp.s19") else None
    return lst, s19, msgs


def assemble_only(filename):
    load(filename)
    v = find("Source Code View")
    activate(v)
    _, x, y, w, h = v
    click(x + w // 2, y + h - 27)
    time.sleep(2.5)


def run(seconds=3, stop=True):
    """Starts the simulator with F10, waits, and stops it with F10 if it is still running (no dialog)."""
    m = main()
    activate(m)
    click(700, 900)
    key("F10")
    time.sleep(seconds)
    dialogs = []
    for title, info in windows().items():
        if title == "HCWookie" or title in ("Error", "Warning") or title.startswith("Wookie"):
            dialogs.append((title, info))
    if not dialogs and stop:
        activate(main())
        click(700, 900)
        key("F10")
        time.sleep(1)
    return dialogs


def close_dialogs(tag, answer="No"):
    shots = []
    for i in range(4):
        d = None
        for title, info in windows().items():
            if title == "HCWookie" or title in ("Error", "Warning") or title.startswith("Wookie"):
                d = (title, info)
        if not d:
            break
        activate(d[1])
        shots.append(screenshot(f"{tag}_dialog{i}", d[1]))
        key("n" if answer == "No" else "Return")
        time.sleep(0.8)
    return shots


MODE_Y = {"Briefcase": 48, "RugBootstrap": 66, "RugExpanded": 84, "FullMemory": 102}


def set_mode(mode):
    activate(main())
    click(187, 30)
    time.sleep(0.8)
    click(230, MODE_Y[mode])
    time.sleep(1.5)
    close_dialogs("mode")


def tidy():
    """Moves the small tool windows away from Wookie's menu bar and buttons."""
    spots = {"Keypad": (720, 560), "4 Character Display": (900, 560), "Pin Scope (beta version)": (1080, 560)}
    for title, (x, y) in spots.items():
        w = find(title)
        if w and (w[1] < 700):
            sh(f"wmctrl -r '{title}' -e 0,{x},{y},-1,-1")
            time.sleep(0.3)


def start_stop():
    tidy()
    activate(main())
    click(58, 30)
    time.sleep(0.6)
    click(100, 48)
    time.sleep(0.5)


def step():
    tidy()
    activate(main())
    click(58, 30)
    time.sleep(0.6)
    click(100, 66)
    time.sleep(0.6)


def reset():
    tidy()
    activate(main())
    click(124, 116)
    time.sleep(1)


def has_dialog():
    return any(t == "HCWookie" or t in ("Error", "Warning") or t.startswith("Wookie") for t in windows())


def open_panels():
    activate(main())
    if find("MCU") is None:
        click(52, 76); time.sleep(1)
    activate(main())
    if find("Variable Watch") is None:
        click(56, 143); time.sleep(1)


def panels_shot(tag):
    """One image with the MCU and Variable Watch windows side by side."""
    parts = []
    for name in ("MCU", "Variable Watch"):
        w = find(name)
        if w:
            activate(w)
            parts.append(screenshot(f"{tag}_{name.replace(' ', '')}", w))
    out = f"{S}/shots/{tag}_panels.png"
    if parts:
        sh("convert " + " ".join(f"'{p}'" for p in parts) + f" +append '{out}'")
    return out


def run_case(filename, mode="FullMemory", seconds=4, before_stop=None):
    """Assemble, run, stop; returns (dialog screenshots, panels screenshot)."""
    set_mode(mode)
    assemble_only(filename)
    close_dialogs(filename[:-4] + "_asm")
    reset()
    start_stop()
    time.sleep(seconds)
    if before_stop:
        before_stop()
    if not has_dialog():
        start_stop()
        time.sleep(1)
    tag = filename[:-4]
    shots = close_dialogs(tag)
    open_panels()
    return shots, panels_shot(tag)


def memory_shot(tag, address):
    """Opens the Memory window, jumps to an address, and screenshots it."""
    w = None
    for _ in range(4):
        w = find("Memory")
        if w is not None:
            break
        activate(main())
        click(56, 116)
        time.sleep(2)
    if w is None:
        raise RuntimeError("Memory window did not open")
    activate(w)
    _, x, y, ww, hh = w
    click(x + ww - 335, y + hh - 30)        # Jump to Address box
    sh(f"xdotool mousemove {x + ww - 335} {y + hh - 30} click --repeat 2 --delay 80 1")   # select the old text
    time.sleep(0.4)
    sh(f"xdotool type --delay 80 '{address}'")
    key("Tab")                              # (Return would press the window's default button, Close)
    time.sleep(1)
    w = find("Memory")
    path = f"{S}/shots/{tag}_mem_{address}.png"
    _, x, y, ww, hh = w
    sh(f"import -window root -crop {ww}x{hh}+{x}+{y} +repage '{path}'")
    return path


def restart():
    """Quits and relaunches Wookie (fresh simulator state)."""
    sh("wineserver -k")
    time.sleep(2)
    subprocess.Popen(f"cd '{S}/wookie' && nohup wine wookie.exe > '{S}/wine.log' 2>&1 &", shell=True, env=ENV)
    for _ in range(60):
        time.sleep(1)
        if main() is not None:
            break
    time.sleep(3)
    close_dialogs("startup")


def port_led(port, bit):
    """Screen position of a port LED (port windows as Wookie opens them)."""
    w = find(f"Port {port}")
    _, x, y, ww, hh = w
    return w, (x + 30 + (7 - bit) * 30, y + 59)


def click_led(port, bit):
    w, (x, y) = port_led(port, bit)
    activate(w)
    click(x, y)


def open_ports(*ports):
    pos = {"A": (236, 62), "B": (236, 89), "C": (236, 116), "D": (236, 143), "E": (236, 170)}
    for p in ports:
        if find(f"Port {p}") is None:
            activate(main()); click(*pos[p]); time.sleep(1.2)


def window_shot(title, tag):
    w = find(title)
    activate(w)
    return screenshot(tag, w)


def read_memory(address, count, tag="mem"):
    """Reads count bytes starting at address from Wookie's Memory window, 1232 bytes per screenshot. Each page is
    read twice, from jumps one row apart, and the overlapping rows must agree (a mistyped jump or a stale repaint
    would not)."""
    import memread
    w = find("Memory")
    if w is None:
        memory_shot(tag, "0000")
    sh("wmctrl -r 'Memory' -e 0,960,0,640,1180")
    time.sleep(1)
    out = []
    start = address & 0xFFF0
    end = address + count
    while start < end:
        rows = None
        for attempt in range(6):
            first = memread.read(memory_shot(tag, f"{start:04X}"))
            if start >= 16:
                other = memread.read(memory_shot(tag, f"{start - 16:04X}"))
                same = first[:-1] == other[1:]
            else:
                other = memread.read(memory_shot(tag, f"{start + 16:04X}"))
                same = first[1:] == other[:-1]
            if same:
                rows = first[:-1]
                break
            print(f"read_memory: page {start:04X} read differently; retrying", flush=True)
        if rows is None:
            raise RuntimeError(f"page {start:04X} could not be read consistently")
        for r in rows:
            out.extend(r)
        start += 16 * len(rows)
    skip = address & 0xF
    return out[skip:skip + count]
