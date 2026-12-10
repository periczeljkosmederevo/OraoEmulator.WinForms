# OraoEmulator.WinForms

**OraoEmulator.WinForms** is an open-source emulator for the **PEL Varaždin ORAO**, the classic Yugoslav 6502-based home computer, built in **C# WinForms (.NET 10)**. It is designed both as a standalone desktop emulator and as the execution engine for future integration into **ORAO BASKET**.

---

### 🚀 Key Features

- **MOS 6502 CPU Core:** Custom `Cpu6502` implementation supporting standard 6502 instructions, addressing modes, stack operations, and cycle counting.
- **8 KB & 16 KB ROM Support:** Seamless handling of paired 8 KB EPROMs (`BAS12` + `CRT12`, `BAS13` + `CRT13` at `$C000` and `$E000`) as well as combined 16 KB ROM images (`ORAO13.ROM`) with ROM write-protection via `OraoMemoryMap`.
- **Flicker-Free 256×256 Video:** Fast `LockBits` 1-bpp rendering from Video RAM (`$6000–$7FFF`) onto a double-buffered `OraoScreenControl` with crisp `NearestNeighbor` pixel scaling.
- **Keyboard Matrix Mapping:** Full mapping of the ORAO keyboard matrix (`$83FE–$87FF`), including `Enter`, `Shift`, `Ctrl`, `Space`, `Backspace`, arrow keys, and `F1–F4` without UI focus stealing.
- **Dark UI & Single Settings Menu:** Minimal black interface with a **Podešavanja** dropdown for screen zoom (`1x`, `2x`, `3x`), ROM selection, and `Warm Reset` / `Cold Reset`.
- **ORAO BASKET Ready:** Exposes `LoadCodeToMemory(...)` for injecting assembled machine code or BASIC programs directly into RAM for instant testing.

---

### 🗂 Project Structure

- **`Emulation/`**: Core hardware emulation (`Cpu6502.cs`, `OraoMachine.cs`, `OraoMemoryMap.cs`, `OraoVideoRenderer.cs`)
- **`Controls/`**: Custom WinForms UI controls and dark menu renderer (`OraoScreenControl.cs`)
- **`EPROM/`**: Orao ROM images (`BAS12.ROM`, `BAS13.ROM`, `CRT12.ROM`, `CRT13.ROM`, `ORAO13.ROM`)
- **`MainForm.cs` / `Program.cs`**: Application entry point, main window loop, and keyboard/display wiring

---

### Getting Started

#### Prerequisites

- .NET 10.0 (supporting Windows Forms) with Visual Studio 2022/2026 or later.

#### Installation

- Clone the repository: [git clone](https://www.google.com/search?q=https://github.com/periczeljkosmederevo/OraoEmulator.WinForms.git)
- Open `OraoEmulator.WinForms.sln` in Visual Studio.
- Ensure the files inside `EPROM/` have **Copy to Output Directory** set to **Copy if newer**.
- Build and run the project.

---

### Usage

1. Launch the application — it starts in `3x` (`768×768`) mode and automatically loads `ORAO13.ROM` (or `BAS13.ROM` + `CRT13.ROM`) if present.
2. Open **Podešavanja** in the top bar to:
   - Switch **Ekran (Zoom)** between `1x (256×256)`, `2x (512×512)`, and `3x (768×768)`
   - Switch **Vrsta ROM-a** (`ORAO 13`, `ORAO 103`, `ORAO 102`, or load custom `.rom`/`.bin` files)
   - Trigger **Warm Reset** or **Cold Reset**

#### Programmatic Example

Here is how to initialize the machine, load a ROM, inject code into RAM, and step execution programmatically:

```csharp
using OraoEmulator.WinForms.Emulation;

var machine = new OraoMachine();

// 1. Load a 16 KB ROM (or pair of 8 KB BAS + CRT ROMs)
machine.LoadRom("EPROM/ORAO13.ROM");

// 2. Optionally inject machine code directly into RAM and jump to it
byte[] program = [0xA9, 0x41, 0x8D, 0x00, 0x60]; // LDA #$41; STA $6000
machine.LoadCodeToMemory(0x1000, program, jumpToPc: 0x1000);

// 3. Execute ~1 frame (20,000 cycles at ~1 MHz / 50 Hz)
machine.StepCycles(20_000);
```

---

### 🛣 Roadmap

- CPU refinements (BCD decimal mode, exact cycle timing, hardware interrupts)
- Sound (beeper) emulation
- Tape / program loading
- Direct integration into **ORAO BASKET** for live code and resource testing

---

### License

- This project is licensed under the [CC0-1.0 license (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) (see `LICENSE.txt` for details).
- Feel free to use, modify, and distribute the code without any restrictions.

---

### Support

For technical inquiries or administrative follow-ups, please contact:

- **Name:** Željko Perić
- **Email:** periczeljkosmederevo@yahoo.com
