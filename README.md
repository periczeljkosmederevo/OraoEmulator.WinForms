# OraoEmulator.WinForms

**OraoEmulator.WinForms** is an open-source emulator for the **PEL Varaždin ORAO**, the classic Yugoslav 6502-based home computer, built in **C# WinForms (.NET 10)** with zero external NuGet dependencies. It is designed both as a standalone desktop emulator and as a reusable `UserControl` (`OraoEmulatorControl`) for direct integration into **ORAO BASKET**.

### 🚀 Key Features

* **MOS 6502 CPU Core:** Custom `Cpu6502` implementation supporting standard 6502 instructions, addressing modes, stack operations, and cycle-accurate branch timing.
* **8 KB & 16 KB ROM Support:** Seamless handling of paired 8 KB EPROMs (`BAS12` + `CRT12` for ORAO 102, `BAS13` + `CRT13` for ORAO 103 at `$C000` and `$E000`) as well as combined 16 KB ROM images (`ORAO13.ROM`) with ROM write-protection via `OraoMemoryMap`.
* **Flicker-Free 256×256 Video & Phosphor Presets:** Fast `LockBits` 1-bpp rendering from Video RAM (`$6000–$7FFF`) onto a double-buffered `OraoScreenControl` with crisp `NearestNeighbor` pixel scaling, `Auto` fit or `1x`/`2x`/`3x` zoom, and classic monochrome presets (**White**, **Green phosphor**, **Amber**, **Cyan**, or custom `ColorDialog`).
* **1-Bit Beeper Audio:** Real-time 44.1 kHz 16-bit mono PCM speaker synthesis (`$8800–$8FFF`) via Windows `winmm.dll` (`waveOut`), featuring cycle-level duty-cycle integration, a DC-blocker filter, and automatic scaling for >1 MHz CPU speeds.
* **Virtual Cassette Deck & Instant TAP Loader:**
  * **Kasetofon (TAP):** Bit-accurate cassette port (`$87FF`) emulation (`OraoTapeDeck`) with `Play`, `Stop`, `Rewind`, live progress bar, auto-stop, and optional **Turbo** loading.
  * **Brzo učitaj TAP u RAM:** Instant `.tap` parsing (`OraoTapLoader`) for both BASIC (`'B'`) programs (via `$E500` auto-type) and multi-segment Object Code (`'O'`) with automatic `LNK`/vector start detection.
* **Variable CPU Speed & Smart Key Repeat:** Run at `100% (1 MHz)`, `200% (2 MHz)`, `500% (5 MHz)`, `1000% (10 MHz)`, or **Max** speed, with `ThrottleKeyRepeat` preventing runaway keystrokes above 1 MHz.
* **Keyboard Matrix Mapping:** Full mapping of the ORAO keyboard matrix (`$83FE–$87FB`), including `Enter`, `Shift`, `Ctrl`, `Space`, `Backspace`, arrow keys, and `F1–F4` without UI focus stealing.
* **ORAO BASKET Ready:** Reusable `OraoEmulatorControl` exposing `RunBasicCode(...)`, `RunMachineCode(...)`, `SetPaused(...)`, and `OraoMachine.LoadCodeToMemory(...)` / `EnqueueAutoType(...)`.

### 🗂 Project Structure

* **`OraoEmulator.WinForms.slnx` / `OraoEmulator.WinForms.csproj`**: .NET 10 Windows Forms solution and project configuration (`net10.0-windows`, `AllowUnsafeBlocks`).
* **`Program.cs` & `MainForm.cs`**: Application entry point and thin dark-themed desktop host window wrapping `OraoEmulatorControl`.
* **`Controls/`**:
  * `OraoEmulatorControl.cs`: Self-contained emulator `UserControl` with the **Podešavanja** menu, tape status bar, frame loop, and integration API.
  * `OraoScreenControl.cs`: Double-buffered `NearestNeighbor` display control, `NonSelectableButton`, and `DarkMenuRenderer`.
* **`Emulation/`**:
  * `Cpu6502.cs`: 6502 microprocessor core.
  * `OraoMachine.cs`: System bus, keyboard matrix, `$E500` auto-type injector, and hardware orchestration.
  * `OraoMemoryMap.cs`: 64 KB address space (`24 KB` RAM, `8 KB` VRAM, `16 KB` I/O, `16 KB` write-protected ROM).
  * `OraoVideoRenderer.cs`: `LockBits` 1-bpp monochrome framebuffer renderer.
  * `OraoAudio.cs`: Native `waveOut` 1-bit beeper synthesizer.
* **`IO/`**:
  * `OraoTapeDeck.cs`: Virtual cassette deck (`$87FF` bit-stream timing).
  * `OraoTapLoader.cs`: `.tap` parser for BASIC and multi-segment machine code files.
* **`EPROM/`**: Orao ROM images (`BAS12.ROM`, `BAS13.ROM`, `CRT12.ROM`, `CRT13.ROM`, `ORAO13.ROM`).
* **`Documentation/`**: Original Yugoslav ORAO 102 / 103 hardware and BASIC manuals (PDF).

### Getting Started

#### Prerequisites

* .NET 10.0 SDK (Windows Desktop / WinForms) with Visual Studio 2022/2026 or later.

#### Installation

1. Clone the repository:
   ```bash
   git clone https://github.com/periczeljkosmederevo/OraoEmulator.WinForms.git
   ```
2. Open `OraoEmulator.WinForms.slnx` in Visual Studio.
3. Ensure the ROM files inside `EPROM/` have **Copy to Output Directory** set to **Always** (or **Copy if newer**).
4. Build and run the project (`F5`).

### Usage

1. Launch the application — it opens at `3x` (`768×768`) scale and automatically loads `ORAO13.ROM` (or `BAS13.ROM` + `CRT13.ROM` / `BAS12.ROM` + `CRT12.ROM`) if present.
2. Open **Podešavanja** in the top bar to:
   * **Ekran (Zoom):** Switch between `Auto (Prilagodi tabu)`, `1x (256×256)`, `2x (512×512)`, and `3x (768×768)`.
   * **Boja ekrana:** Choose **White**, **Green**, **Amber**, **Cyan**, or a custom color.
   * **Brzina CPU:** Switch between `100% (1 MHz)`, `200%`, `500%`, `1000%`, or `Maksimalno`.
   * **Vrsta ROM-a:** Select `ORAO 13`, `ORAO 103`, `ORAO 102`, or load custom `.rom`/`.bin` files.
   * **Brzo učitaj TAP u RAM...:** Immediately inject a `.tap` BASIC or machine-code program.
   * **Kasetofon (TAP):** Insert a `.tap` cassette and control `Play`, `Stop`, `Rewind`, and `Turbo učitavanje`.
   * **Zvuk (Beeper):** Toggle 1-bit speaker audio on or off.
   * **Warm Reset / Cold Reset:** Reset CPU registers or clear RAM and reboot.

#### Programmatic / Integration Example

Here is how to initialize `OraoMachine`, load a ROM, inject machine code into RAM, and step execution programmatically:

```csharp
using OraoEmulator.WinForms.Emulation;

using var machine = new OraoMachine();

// 1. Load a 16 KB ROM (or pair of 8 KB BAS + CRT ROMs)
machine.LoadRom("EPROM/ORAO13.ROM");

// 2. Inject machine code directly into RAM and jump to it
byte[] program = [0xA9, 0x41, 0x8D, 0x00, 0x60]; // LDA #$41; STA $6000
machine.LoadCodeToMemory(0x1000, program, jumpToPc: 0x1000);

// 3. Execute ~1 frame (20,000 cycles at 1 MHz / 50 Hz)
machine.StepCycles(20_000);
```

When embedding the emulator inside another WinForms host (such as **ORAO BASKET**), add `OraoEmulatorControl` (`Dock = DockStyle.Fill`) and call `RunBasicCode(...)` or `RunMachineCode(...)`.

### 🛣 Roadmap

* CPU refinements (BCD decimal mode, exact per-instruction cycle timing, NMI/IRQ hardware interrupts)
* Complete in-tab integration inside **ORAO BASKET** for one-click BASIC and Assembler testing

### License

* This project is licensed under the [CC0-1.0 license (Public Domain)](https://creativecommons.org/publicdomain/zero/1.0/) (see `LICENSE.txt` for details).
* Feel free to use, modify, and distribute the code without any restrictions.

### Support

For technical inquiries or administrative follow-ups, please contact:

* **Name:** Željko Perić
* **Email:** periczeljkosmederevo@yahoo.com
