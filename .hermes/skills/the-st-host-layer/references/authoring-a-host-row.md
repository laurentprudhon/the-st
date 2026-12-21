# Adding a row to the harness — the host's share

The gate's rows are the only place a host claim is graded, and `scripts/validate.sh` counts them. A new row is
**four edits, and the count is what ties them together**; skipping one leaves a check nobody runs or a count
nobody trusts.

## The four edits

1. `tools/validation-harness/CheckXxx.cs` — `internal static class XxxChecks` with `internal static int Run(string[] args)`,
   a `static int _failures`, and one `Check(bool condition, string assertion, string measured)` per row. The
   printer's shape is load-bearing:
   ```csharp
   Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
   Console.WriteLine($"        {measured}");
   ```
   Three spaces, then `ok`, then two more: the gate's own line is `grep -c '   ok '`, so a printer with a
different indent silently reports zero assertions and every later count moves.
2. `tools/validation-harness/Program.cs` — a `case "check-xxx": return XxxChecks.Run(args[1..]);` (or `Run()`
   when it takes no arguments) **and** a line in the usage block beneath it. A check without its usage line is a
   row the next reader cannot find. **If the row's file is `#if DEBUG`, its `case` goes inside `#if DEBUG` too**:
   the Release build compiles `Program.cs` without the class, so an unguarded `case` fails the whole Release half
   with `CS0103: The name 'XxxChecks' does not exist in the current context` — the build row reds, and every
   Release row after it reads red as well, which looks like a broken instrument rather than one missing guard.
   The usage line stays unguarded: it is text.
3. `scripts/validate.sh` — a `step` naming the claim, then `if harness Debug check-xxx | tee "$stampdir/check-xxx.log"`,
   `ok "xxx: $(grep -c '   ok ' "$stampdir/check-xxx.log") assertions"`, `else bad "xxx — see …"`. `harness` takes
   `Debug` or `Release`; instruments that only exist in Debug (§ `#if DEBUG` sinks) refuse in Release by name.
4. The document that lists rows (`design/validation.md`'s host section, or the design section the row grades) and
   the brief's baseline block, so the next session's §0 knows the number to expect.

## What a row can watch, and at what granularity

- **`MachineHost` runs whole frames.** A per-column quantity cannot be observed on it: `Tick()` runs 313 lines of
  scan, so `Controllers.Pending(axis)` — the counts a `Move` queued — is **already zero** by the time the tick
  returns, and a row asserting it reads red on a correct machine. Assert the chip's **cumulative counter**
  (`CountsSpent`, `MouseRecords`, `PressedCells`, `UnknownKeys`) across the tick instead, and take the delta
  around the post. This is the general rule: *on a frame, read a counter; on a machine you step yourself, read the
  queue.*
- **A bare `TheST.Machine.Machine` + `engine.Run(until)` is for instant-level and register-level rows** — no ROM
  image, no boot. The minimal program is three pieces: the vectors in a zero ROM (`SSP` at `$00`, `PC` at `$04`
  pointing at `$0100`), the instructions (`MOVE.B`/`MOVE.W` with an immediate operand is opcode `0x13FC` /
  `0x33FC`, then the value, then the long address; `STOP` with the immediate `0x2700` is `0x4E72 0x2700`), and
  the code copied into `Machine.Ram.MachineBytes` at `$0100` before `Machine.Start()`. Writing a register this way
  proves the **bus path** — a test that writes the latch directly proves nothing about whether a decode reaches
  it, and the `ModeRegister`-style accessors exist so it does not have to.
- **A row whose subject is a host verb drives `MachineHost`, not a bare `Machine`.** `host.PowerOn(syntheticRom)`,
  copy the program into `host.Machine.Ram.MachineBytes` (the internal is visible to the harness), then
  `host.RunTicks(n)` — 4 s = `4 * 32_000_000` for a drive's write spin-up. The machine is the one the host
  itself created, so `Insert`/`Eject`/`Tick` and the store's flush are all exercised; a bare `Machine` +
  `engine.Run` bypasses precisely the layer the row is about. `PowerOn` asks nothing of the image but that
  `LoadRom` takes it, so the synthetic ROM above serves here unchanged.
- **Read the machine's state first, the file second.** A failing write row reads identically whether the medium
  never got the bytes or the store's diff lost them, so put a row on `media.GetTrack(track, side)`'s payload
  beside the row on the file's bytes: one line then names which half is wrong. That pair is how a wrong *side*
  was caught — a write row that only compared two RAM windows passed with the head on the other side of the disk.
- **One boot per row, not one per leg.** A Debug boot to the desktop is ~1.3 min (≈900 frames at ~0.5 s/frame
  under load, faster on an idle box), so every leg that needs no machine (pure tables, a projection on a fresh
  host, a codec round trip) goes **before** the boot, and the booted machine serves every leg after it. Legs that
  only need the machine to exist may run before the desktop arrives; legs that need the guest's own drivers
  (TOS's IKBD, the AES's desktop) start at the desktop's frame.
- **A witness patient enough to be a red herring is not one.** If a row needs a value the seam does not publish,
  the honest route is the machine's own memory through `InternalsVisibleTo` (see SKILL.md's rule), not a
  projection invented to expose it — a projection that exists only for a test is a second API to keep true.

## Style the gate's own rows use

- **One assertion a sentence the ticket makes**, its measured value on the next line with the numbers a reader
  would want (`counts spent 6 for 12 host pixels (÷ 2: 1.5 a move, carried)`), never a bare `expected X got Y`.
- **Name the wrong answer's shape** where it exists: "6 counts, not 4 and not 8" is what tells a future reader
  which two defects the row is standing between.
- **The row's last line is a verdict**: `xxx PASS — <the claim in one clause>` or `xxx FAIL — N assertion(s)`, and
  the exit code is 1 on any failure, so `validate.sh`'s `if` needs no parsing.
- **A row that cannot have its input says so and stays green.** An asset that is the owner's — a proprietary
  OS image, anything under a licence the repo does not carry — is never in the tree, so the row has two halves:
  it prints `   ok    skipped: <what is missing, and which row owns that half>`, still runs every leg that needs
  no asset, and the `validate.sh` step passes the flag only when the variable is set
  (`[ -n "${DIR:-}" ] && args="--dir $DIR"`, then `harness Debug check-xxx $args`). A row that *refuses* reds a
  correct tree; a row that silently narrows its assertions looks green while half the claim never ran.
- **Never move a neighbour's count.** A chip's rows are the chip's; if a host ticket moves `check-controllers`,
  a shape was touched that the ticket did not ask for. Quote the counts you must not move in the ticket record —
  the numbers are the contract.
