# A device's oracle is a comparison point, not an authority

The CPU corpus has an owner-ruled source of truth (MAME's microcoded core), and that ruling is
specific to the CPU. Outside it, a vendored emulator is an **oracle for tests**, not an authority:
Hatari and Steem SSE are useful comparison points for a device (the FDC, the drive, the media), and
their code is readable, but their behaviour is T3 evidence — emulator-derived, not hardware.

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
