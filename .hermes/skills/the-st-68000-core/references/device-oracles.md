# A device's oracle is a comparison point, not an authority

The CPU corpus has an owner-ruled source of truth (MAME's microcoded core), and that ruling is
specific to the CPU. Outside it, a vendored emulator is an **oracle for tests**, not an authority:
Hatari and Steem SSE are useful comparison points for a device (the FDC, the drive, the media), and
their code is readable, but their behaviour is T3 evidence — emulator-derived, not hardware.

**When the owner asks what the reference emulators do, the answer is three columns, not one**: our research
(what the silicon or the part's own document says, with its label), each oracle's reading (repository, file,
the line), and the consequence for our model. The oracles are what he is asking *against*; an answer built
from them alone is the one he sends back, and a design question — which side owns a timing, whether two
settings can both be honoured — is decided on the research with the oracles as corroboration or dissent.

Rules:

- **Compare, don't worship.** A unit test may assert the same case against the vendored emulator,
  but the assertion's justification is the primary source: the part's datasheet, the drive's service
  manual, ECMA-100/125, the measured image.
- **A divergence is a finding, not a failure of ours by default.** Name the mechanism, open the
  primary source, decide which of the two is wrong, and record the result where the next reader
  looks (the test's note, a dated block in the limitations or design note).
- **Never "fix" the model to match the oracle without the primary source agreeing**; that turns
  one emulator's bug into a spec.
- **A match with the oracle proves agreement with the oracle, not with the hardware.**
- The disk build map and the drive model carry this rule for the floppy path; the same discipline
  applies to any device whose tests use another emulator as a reference.

## Interrogating an oracle, when the question is a configuration

The hardest design questions are not "what is this constant" but "which side decides" — whether a
mode register or a host setting selects a timing, who owns a raster, what a pair of settings that
cannot both be honoured does. An emulator answers those, and it answers them in one place:

- **Read the condition, not the comment.** The branch that picks the timing shows what the model
treats as the machine's own input and what it treats as the host's: a test written against a mode
register means the raster follows the mode and the monitor setting is presentation only. Comments
nearby are the author thinking aloud and routinely disagree with the code under them — an emulator
that switches to its mono timing on a register bit can still carry a `/* no blank in mono mode ? */`
many lines away.
- **Check the oracle's own invariant before quoting its number.** These models encode a consistency
relation in a comment at the top of the timing block (clock = cycles-per-line × lines-per-frame ×
refresh). Recompute all three and see whether the number you are about to copy is the one the
invariant holds — an oracle can satisfy its own comment and still disagree with the part's published
rate, which is a finding worth recording rather than a number to adopt.
- **Derive the constant you are missing from the two the record already has.** A frame's line count
is its horizontal rate divided by its vertical rate (a line period implied by the bus clocks, the
vertical rate from the monitor's own documentation), and the quotient settles a choice between n
and n+1 that the emulator itself marks with a `?`. Print the division, both candidate durations and
their rates, and give the owner the two values — this is a definition question he rules on, not a
guess to bury in a commit.
- **An oracle's uncertainty is the record's uncertainty.** `/* could also be N ? */`, `FIXME: not
verified`, a hard-coded table with no citation: quote them beside the value rather than dropping
them, because a later session reading only your number will believe it was measured.
- **Say which tree you read, and download the tree when one file is not enough.** Grep the vendored emulator
  trees in the repository first; when the answer is not there, **fetch the project's tarball and grep it locally**
  rather than chasing raw URLs: `curl -sSL https://codeload.github.com/<org>/<repo>/tar.gz/main | tar xz`. Two
  address traps: Hatari's default branch is `main` — the tree API and `codeload` 404 on `master` while
  `raw.githubusercontent.com/.../master/...` still serves single files, so a "not found" is the branch, not the
  file; and Steem's tree is `steem-engine/steem-engine` (the `steem-ssr` / `steemsse` names resolve to nothing).
  Name the repository, the file and the symbol, and quote the line that carries the value.
- **An identifier you have not seen in the fetched text is invented, however right its number is.** A constant
  remembered as `ATARI_STF_CYCLES_PER_VBL_PAL` when the code actually says `CyclesPerVBL = 313*512` puts a
  citation in a record that a reader will search for and never find. Quote the expression the grep returned;
  when only the value is recoverable, cite the study's derivation and say that it is one.

## Interrogating an oracle about a stream's time

Ask four independent questions of any sample or event stream — audio, DMA, a raster — because a model can match
on one and differ on the others, and the answers decide what our own seam must be:

1. **What rate does the host consume at?** A *host* constant (`nAudioFrequency = 44100`, Steem's
   `sound_freq INIT(50066)`), not necessarily the part's own rate.
2. **What clock generates the samples?** The argument the generator is called with says it: `Sound_Update(CPU_Clock)`
   is the CPU clock, `dma_sound_freq * scanline_time_in_cpu_cycles…` is per line, a `SAMPLES_PER_FRAME` count is
   per frame. This is the answer that decides whether audio follows the raster.
3. **What is the refill grain, and what happens when the host cannot keep up?** Per VBL, per line, per N samples —
   and the drop policy beside it (Hatari's "your system is too slow, some sound samples were not correctly
   emulated" plus a write-index resync).
4. **Where is input sampled?** A cyclic machine-time interrupt (Hatari's `150000` CPU cycles ≈ 18.75 ms), a
   line-granular agenda (Steem's HBLs), or host frame boundaries. Never infer an audio/input coupling: in both
   models there is none, and input enters in machine time.

A rate family both models share and we do not (`6 258 / 12 517 / 25 033 / 50 066` against our idealised 50 000)
is a named divergence with its own ADR, not a bug — quote it as such rather than "fixing" it to match.

## When the silicon recovers a detect pin, that input belongs to the machine

- **A detect line is a level the machine holds from before the chips launch, not a host display
preference.** A monitor's detect pin, a cartridge sense, a fitted-RAM strap: the port that reports it
computes from that level, and software reads it. Model it as a start-up input of the chip that owns the
pin (an `Attach`/constructor argument set once, ADR 0016's seam); the *host* keeps only what it shows.
The same physical line can feed both, but only one of them is the machine's, and a machine that owns it
cannot have it hardcoded.
- **If the recovered wiring XORs the pin into another signal before the port, the model's port XORs too.**
A gate between two nets that puts `A ⊕ B` on one input means the port reads the XOR of both levels. A model
that fixes one of them to a constant is not a simplification to leave in place: it makes the port read a
constant inverse of the truth, and every check written for it then describes the wrong machine.
- **An oracle that gates the wiring on an OS version is working around one OS, not the chip.** A
`if (tos_version >= …)` around a detect-bit update is that emulator accommodating software behaviour;
quote it as such. The rule to build to is the wiring, and a boot that differs must say which OS it ran.

## Two oracles agreeing is a second witness; their disagreement about a rate is theirs

- When two independent models state the same *geometry* from different directions — one as a
lines-per-frame constant, the other as blanking-above + visible lines + blanking-below — the agreement is
evidence about the part: quote it, and say which quantity each model states.
- When they disagree about a *rate* (one implies 71.29 Hz, another writes 71.43 beside a geometry that
implies something else), the disagreement is inside the oracles and does not touch the geometry. Record
both, derive the rate from your own line period, and let that be the number.

