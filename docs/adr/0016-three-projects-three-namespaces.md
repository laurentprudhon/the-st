# Three projects, three namespaces: the Machine, the Emulator and the Windows host

The product is three projects, three directories and three namespaces, and the dependency runs one
way: **`TheST.WindowsHost` → `TheST.Emulator` → `TheST.Machine`**. The Machine is the original hardware
simulation and knows nothing of a file, a path, a window, a device or a clock. The Emulator is every
platform-agnostic host concern — the run loop, the image loader, the input model, the debugger, the
disassembler, the memory explorer, the screenshot/video/sound capture — behind ports the host
implements. The Windows host is the Windows-only shell: the UI, the keyboard and joystick mapping, the
file dialogs and host disk management, the sound device. The rule is one sentence: **a line of code
belongs to the lowest layer that can own it; the Windows host may not contain a line the Emulator
could own.**

**Status**: accepted (2026-11-28), on the owner's instruction during the disk-path session. His words,
as written:

> "separate the TheST.Machine simulation, the TheST.Emulator, and TheST.WindowsHost in three
> different namespaces and directories. TheST.Machine is the original hardware simulation, as
> accurate as possible. TheST.Emulator is the emulator interface : a bridge to the host OS world,
> disk images, debug and test functions, utilities to observe the internal behavior, dissasseembler
> and memory explorer, screen/video/sound capture ... TheST.WindowsHost is the windows implementation
> of the UI, the keyword and joystick mapping, the host disk management, the sound output. It should
> stay as small as possible, with as much platform agnostic code in TheST.Emulator."

The three projects did not exist when this ADR was accepted: `src/TheST.Machine/` did,
`tools/validation-harness/` did, and this ADR fixed the shape before the first host project was
written. See
[`design/walking-skeleton.md`](../../design/walking-skeleton.md) §3 (the skeleton's two projects, now
corrected), [`design/validation.md`](../../design/validation.md) §2, and the host window's ticket
[#12](https://github.com/laurentprudhon/the-st/issues/12). The disk build map
[#120](https://github.com/laurentprudhon/the-st/issues/120) is the first effort that will use the
boundary in anger: its loader and its image store are Emulator code, its drive and media are Machine
code, and its file dialogs are the Windows host's.

> **Correction, 2026-11-28 (#126): the Emulator exists, and the view model opened it.** `src/TheST.Emulator/`
> landed with the drive view — the projection from `DriveView` to §6's geometry, in `TheST.Emulator.View`
> — because the renderer is host-side and §2 names the drive view as an Emulator type, while §6's
> "the Emulator is added when the first host concern is written (the #120 loader is the natural first)"
> would have left the disk map's only free ticket waiting on [#123](https://github.com/laurentprudhon/the-st/issues/123),
> which is itself blocked by the loader design [#67](https://github.com/laurentprudhon/the-st/issues/67).
> The owner ruled on 2026-11-28 that the project is created now, holding the view model alone; the
> loader, the run loop and the input model join it as their tickets land. `scripts/check-layers.sh`
> and its `validate.sh` row landed with it, as §5 asks of the first host project, and the
> `validation-harness` now references the Emulator as the tool that tests it (§1's exception).

## Context

- **The machine is already pure, and that purity is the gate's foundation.** `src/TheST.Machine/`
  compiles `net11.0` with no project reference, no Avalonia, no host clock, no console output; its
  determinism is measured by the digest (G1/G2) and by the headless `tools/validation-harness/`. Every
  host fact that leaks into it is a way for a run to differ between machines, and the corpus's exact
  clock comparison (MAME `317 500 / 317 500`) is the witness.
- **The host concerns are real, and they are not Windows concerns.** The TOS image, the disk images,
  the sidecar, the capture, the disassembler and the memory explorer are the same code on any OS; only
  the window, the keyboard and joystick, the file dialogs and the sound device are Windows. The
  split has to be made before the host code is written, or the platform-specific code accretes into
  the emulation and the port becomes a rewrite.
- **The disk path makes the boundary concrete.** The three lights the user named map exactly onto the
  disk's three layers (`design/disk-drive-model.md` §1): the WD1772 and the drive/media are the
  Machine; the image loader, the block stream, the write-back and the `.wpt` are the Emulator; the
  file dialog, the recent-files list and the host path/permission UX are the Windows host. A disk
  loaded through a hidden global path would be the leak this ADR exists to prevent.
- **The skeleton's "two projects" is a stage, not the product.** `design/walking-skeleton.md` §3
  says "one solution `TheST.sln` at the root, two projects" — that is the walking skeleton's build,
  and it stays: the third and fourth projects are added when the host work starts, not retrofitted
  into the skeleton's commits.
- **The prior art is the same split under other names.** Hatari, Steem SSE and NeoST keep the machine's
  chips and the SDL/GUI front-end in separate files and classes; the split is the common shape. The
  user's requirement — *"as small as possible"* — is the cheap version of that lesson: the smaller
  the host, the fewer places a platform difference can change an emulated instant.
- **There is no test framework and no NuGet package** (the skeleton's ruling, ADR 0010's offline CI).
  The Emulator's tests therefore are console projects, like the harness; the Windows host's tests are
  the manual look (M1, #12) and the mapping tests, not a hosted pipeline.

## Decision

### 1. The three projects, and their names

| project | directory | root namespace | target | references | owns |
|---|---|---|---|---|---|
| **TheST.Machine** | `src/TheST.Machine/` | `TheST.Machine` | `net11.0` | none | the original hardware simulation: the scheduler, the five verbs, the eight chips, the stores, the machine's time |
| **TheST.Emulator** | `src/TheST.Emulator/` | `TheST.Emulator` | `net11.0` | `TheST.Machine` | every platform-agnostic host concern: the run loop and pacer, the TOS/disk image loaders, the media store and write-back, the input model, the debugger, the disassembler, the memory explorer, the capture, the snapshot/view model |
| **TheST.WindowsHost** | `src/TheST.WindowsHost/` | `TheST.WindowsHost` | `net11.0-windows` (the UI toolkit's exact Windows TFM) | `TheST.Emulator` | the Windows implementation: the UI, the keyboard and joystick mapping, the file dialogs and host disk management, the sound device, the window |

The directory name, the assembly name and the root namespace are the same string, and the first
segment of every type's namespace is the layer. There is no `TheST` namespace that holds types of more
than one layer; a sub-namespace is the layer plus an area (`TheST.Machine.Chips`,
`TheST.Emulator.Media`, `TheST.WindowsHost.Input`), never a second product name.

> **Amended — 2026-12-10 ([#12](https://github.com/laurentprudhon/the-st/issues/12), ADR 0020).** The third
> project is not `TheST.WindowsHost` and it is not Windows-only. It is **`TheST.Host`** (`src/TheST.Host/`,
> `net11.0`, the Web SDK): the CLI, the port, the WebSocket and the page's files — nothing else. A fourth
> project, **`TheST.Web`** (`src/TheST.Web/`, `browser-wasm`, the WebAssembly SDK), carries the compile-time
> shim that exposes the same Emulator interface to the page; and the page itself is **`ui/`**, a directory of
> static files, not a project. The rule that survives verbatim is §2's: *a line of code belongs to the lowest
> layer that can own it* — which is now also the reason **the server owns no emulation** and the browser shell
> owns no state: *a shell may own only what its platform makes possible — a socket, a port, a process, the page's
> files.* The owner's instruction to keep the host *"as small as possible"* is satisfied structurally: the
> machine's lifecycle, the run loop, the projections, the resampler and the media store are all Emulator code.

The tools are **not** product layers and stay where they are:

| tool | directory | namespace | references | why it may reference what it does |
|---|---|---|---|---|
| validation-harness | `tools/validation-harness/` | `TheST.Harness` | `TheST.Machine` | it is the machine's own gate, headless by construction (G1–G8) |
| cpu-dissection | `tools/cpu-dissection/` | `TheST.Dissect` | links the CPU's sources | it prices the compilation the machine ships |
| suspension-bench | `tools/suspension-bench/` | `TheST.SuspensionBench` | none | it measures the runtime, not the machine |

A tool may reference the layer it tests or links; no product project may reference a tool.

### 2. The dependency graph, and the no-edge-up rule

```
TheST.WindowsHost ──▶ TheST.Emulator ──▶ TheST.Machine
```

- **`TheST.Machine` has no project reference at all.** It uses the BCL's pure types only: no
  `System.IO`, no `System.Threading`, no `System.Diagnostics.Stopwatch`, no `DateTime`, no
  unseeded `Random`, no `Environment`, no `Microsoft.Win32`, no `System.Drawing`, no UI framework, no
  P/Invoke. `System.Diagnostics.Debug` (assertions) and `System.Buffers`/`Numerics` are fine. A file,
  a path, a stream, a thread, a wall clock, a window, a device or a dialog in `TheST.Machine` is a
  defect, not a convenience.
- **`TheST.Emulator` is the only product project that references `TheST.Machine`** (the harness is a
  tool and references it by §1's exception). It builds and runs on any OS the BCL supports: `net11.0`, no `-windows` TFM, no Windows API, no UI toolkit. `System.IO`,
  `System.Threading`, `System.Diagnostics`, `System.Text`, `System.Numerics` and cross-platform
  libraries are fine; `Microsoft.Win32`, `System.Windows.Forms`, `System.Drawing.Common`, WinUI,
  WPF, Avalonia and P/Invoke to a Windows DLL are not.
- **`TheST.WindowsHost` is the only project with a Windows target and the only project that may use a
  Windows API or a UI toolkit.** It references `TheST.Emulator` and the BCL; it may not reference
  `TheST.Machine`, and it may not contain a `using TheST.Machine` — the Emulator's public surface is
  the only vocabulary the host reads, so a Machine type in a host signature is a leak to wrap, not a
  shortcut.
- **The host reads the Emulator's types, not the Machine's.** The Emulator wraps the machine's
  snapshot, frame, drive view and state in its own public types (`EmulatorSnapshot`, `Frame`,
  `DriveView`, …). The wrapper is the platform-agnostic layer's job and is where a future macOS or
  Linux host gets its vocabulary for free.

### 3. What each layer owns — the seam table

| concern | Machine | Emulator | Windows host |
|---|---|---|---|
| the simulation, the scheduler, the chips, the stores | **owns** | uses | — |
| machine time and the tick grid | **owns** | paces it through a clock port | the OS clock/thread |
| the TOS image bytes | a store it is handed | **loads**, verifies, hands over | the file dialog |
| the disk drive and media (spindle, head, track map) | **owns** | uses | — |
| disk image formats, the block stream, write-back, `.wpt` | — | **owns** | the file dialog, the host path, read-only/permissions |
| the screen buffer | **owns** (Video) | frames and capture | the window, the bitmap, scaling |
| sound generation (PSG, DMA) **and mix** | **owns** | resamples, captures | the audio device |
| keyboard/joystick | the IKBD/MFP paths | the ST input model and the event queue | the physical mapping (Win32 keys, XInput/DirectInput) |
| debug, disassembler, memory explorer | its own state and snapshot | **owns** the tools | the panels |
| capture (screenshot/video/sound) | — | **owns** the pipeline and the files | the save dialog |
| the window and the UI | — | the view model | **owns** the controls |

> **Amendment — 2026-12-02 (ticket #26).** The sound row moves the **mix** from the Emulator to the
> Machine: Sound commits the final stereo block, PSG/DMA and the LMC1992's volume/bass/treble applied,
> and the Emulator only resamples and captures (ADR 0018, `design/sound-path.md`). The host still owns
> the audio device. Every other row stands.

Two worked examples make the table testable:

- **The disk.** The WD1772 and the drive/media are `TheST.Machine` (`design/disk-drive-model.md` §1);
  the `.stx`/`.st`/`.msa`/`.dim` readers, the block stream, the write-back store and the `.wpt`
  sidecar are `TheST.Emulator` (the #120 map's loader ticket); the Open/Save dialogs, the
  recent-files list and the host's read-only reporting are `TheST.WindowsHost`. The Machine never sees
  a path; the Emulator never sees a dialog; the host never parses a sector.
- **The screen.** Video writes two virtual screens in `TheST.Machine` (ADR 0012); the Emulator
  publishes a frame and the capture pipeline; the Windows host blits the frame into its window and
  never reaches into `Video`.

### 4. The host ports

The Emulator exposes a small set of ports the host implements, one per platform concern, and the
host's job is to implement them:

- a **clock/wait** port (`IClock`/`IWait`) — the harness supplies a virtual one; the Windows host a
  real one; the Machine never sees either.
- a **frame** port (`IFrameSink`/`IScreenSource`) — the Windows host draws the Emulator's frame.
- an **audio** port (`IAudioSink`/`IAudioSource`) — the Windows host's device pulls the Emulator's mix.
- an **input** port (`IInputSource`/`IInputSink`) — the Windows host maps physical keys and axes to the
  Emulator's logical events; the Emulator owns the ST key matrix and the IKBD/MFP event model.
- a **storage** port (`IFileHost`) — the Windows host's dialogs, paths, permissions and recent files;
  the Emulator owns the bytes and the formats.
- a **dispatcher/thread** port (`IUiDispatcher`) — the Windows host's UI thread; the Emulator's session
  runs the machine on its own thread.
- a **capture sink** (`ICaptureSink`) — the Emulator writes the capture; the Windows host chooses the
  file.

The exact interface names are the Emulator's to fix; the concerns are this ADR's. A port that would let
the host read a Machine type directly is the wrong port.

### 5. The build and the gate

- `TheST.Machine` and `TheST.Emulator` target `net11.0` and build on Linux. The Linux CI builds them,
  runs the harness (the Machine's gate) and the Emulator's headless tests; it does not build the
  Windows host.
- `TheST.WindowsHost` targets `net11.0-windows` and is built and tested on Windows. Its thinness is
  the reason the Linux CI can ignore it: the emulation, the disk formats, the debug and the capture
  are all already tested headless.
- A new **`scripts/check-layers.sh`** (or an equivalent subcommand) is added with the first host
  project and run before the gate. It asserts the project graph (`WindowsHost → Emulator → Machine`,
  no edge up), the TFMs (only the Windows host is `-windows`), the banned usings in the Machine and
  the Emulator, and the `using TheST.Machine` ban in the host. It is a build invariant, not a ninth
  gate row: G1–G8 keep their meaning.

### 6. The migration

- `src/TheST.Machine/` and `tools/validation-harness/` are unchanged; the skeleton's §3 build order,
  its commits and its gate rows stand.
- `src/TheST.Emulator/` and `src/TheST.WindowsHost/` are added — the Emulator when the first host
  concern is written (the #120 loader is the natural first), the Windows host when #12's window
  starts. The `TheST.sln` gains them then, and the `check-layers` script lands with the first one.
- `design/walking-skeleton.md` §3's "two projects" gains a dated correction saying it is the
  skeleton's build, not the product's end state (this ADR); the `design/validation.md` §2 harness
  contract is unchanged.

## Invariants

1. The project graph is `WindowsHost → Emulator → Machine`; no project references upward.
2. The Machine uses the BCL's pure types only — no file, path, stream, thread, wall clock, window,
   device, dialog, environment or unseeded random.
3. The Emulator builds and runs on Linux with the BCL and cross-platform libraries only.
4. The Windows host contains no emulation, image-format, debug, capture-encoding or timing logic; a
   class the Emulator could own is a defect in the host.
5. The tools may reference the layer they test; they are not product layers.

## Consequences

- **The Machine stays the machine.** Its determinism, its headless gate, its corpus comparison and
  its portability are not traded for a convenient `File.Open` or a `DispatcherTimer`.
- **The Emulator is reusable.** A macOS or Linux host implements the same ports and reuses the
  loader, the debug tools, the capture, the input model and the view model unchanged; the Windows
  host is the first implementation, not the only possible one.
- **The Windows host is small.** It owns the UI, the physical mapping, the dialogs and the device;
  the "as small as possible" requirement is measured by the review and by the check that no Emulator
  concern has a second copy there.
- **The disk build map gets its layering for free.** #123's loader, #126's view model and #127's
  tests are Emulator code; the Machine's #121/#122 are untouched by the host; the Windows host only
  chooses files and draws.
- **The cost is the ports and the wrappers.** The Emulator's public surface is one more API to
  design; the frame/drive/state wrappers are real code; the `check-layers` script is a new build
  step; the UI toolkit, the audio API and the file dialogs are still to be chosen.
- **The Linux CI deliberately does not build the Windows host.** The host's correctness is M1 (the
  owner's eyes, #12) and the mapping tests; the emulation's correctness is the headless gate. A
  host bug that does not change an emulated instant is a UI bug by definition.
- **The vocabulary enters the glossary**: *Machine*, *Emulator*, *Windows host*, *host port*,
  *the three layers*.

## Alternatives considered

- **One project, one namespace.** The skeleton's `TheST.Machine` grows a host layer. Rejected: every
  host dependency becomes a way for a run to differ; the headless gate loses its purity; the disk
  loader and the capture become untestable on Linux.
- **Two projects: the Machine and a Windows app that contains the Emulator.** Rejected: the
  platform-agnostic loader, debug, capture and input are duplicated into a Windows-only app; a
  headless host or a second OS is a rewrite; the app grows without bound.
- **The Windows host references the Machine directly.** Rejected: the UI bypasses the Emulator's
  vocabulary; a Machine change breaks the UI; the view model and the debug/capture APIs are not
  reusable; the host sees the simulation's internals.
- **The Emulator targets Windows.** Rejected: it is the platform-agnostic layer by definition; a
  `-windows` TFM would make the Linux CI and any second host impossible.
- **The Emulator as a static library with no ports.** Rejected: the host has to implement its clock,
  audio, input and storage somewhere; hiding them in the Emulator is the same coupling with a worse
  name.

## What this does not decide

- The UI toolkit (WinUI 3, WPF, Avalonia, …), the exact `TheST.WindowsHost` TFM, and the audio API
  (WASAPI, winmm, …).
- The exact names and shapes of the host ports and the Emulator's public API; the frame/drive/state
  wrappers; the threading/dispatcher model.
- The Emulator's capture codec and file formats; the screenshot/video/sound encoders.
- The window's layout, the debug panels' UI, the joystick mapping tables; #12 owns the window.
- The build order and the tickets for the Emulator and the host projects; #120's loader is the first
  Emulator concern, and #12 is the first host concern.
- A macOS or Linux host; this ADR makes it possible, it does not schedule it.

## What would reopen this

- **A host feature that cannot be expressed through an Emulator port.** Add the port; the ADR stands.
  If the port would need the host to read Machine state directly, the snapshot/view API is missing,
  not the layer.
- **A UI toolkit that cannot consume the Emulator's frames or view types.** Change the Emulator's
  frame/view types, not the dependency graph; if the toolkit demands a Machine type, wrap it.
- **A performance requirement that the host's per-frame copy is too slow.** Move the copy into the
  Emulator's frame port (or a shared buffer); a host reference to the Machine is still the wrong fix.
- **A second platform.** A new host project implements the same ports; the Emulator is unchanged; that
  is the layer's payoff, not a reopen.
- **A cross-platform library that fails to build on Linux.** The Emulator's dependency is not
  platform-agnostic after all; replace it, and treat the failure as the rule firing.
