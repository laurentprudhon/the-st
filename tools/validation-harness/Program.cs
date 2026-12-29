// ============================================================================================
// The validation harness — the instrument of design/validation.md §2, in its first stage.
//
// Commands in this stage (the rest of the set is #35's):
//   check-clocks   G4  — the clock arithmetic is ADR 0001's. Pure arithmetic, no emulation.
//   check-stores       Ram/Rom round-trip: the pins, machine byte order, lane isolation.
//   check-fdc          #121 — the WD1772 against a synthetic 9 × 614 track.
//   check-stx          #342/#343/#344 — the STX descriptor into the FDC: size, flags, fuzzy, duplicates.
//   check-drive        #122 — the drive and the media behind that same controller.
//   check-write        #124 — the controller's write path, through the real drive.
//   check-cadence      #128/#129 — the byte instants on a track that is not 6 250 bytes, drive's included.
//   check-view         #126 — the drive view's projection, in TheST.Emulator: the geometry, the seam,
//                      the seek, the window and the splice, NoDisk — §6's E5 rows as assertions.
//                      #161 — the frame snapshot: the screen and the block as one value, and the two
//                      grids it names (640 000 for the block, 313 × 2 048 for the picture).
//                      #186 — the fetch timeline: four lanes a group at group − 48 / − 32 / − 16 / 0,
//                      both stamps on every row, and the 21st group a prefetching line delivers.
//   check-resolver     #148 — character → position in the image's own table, over all 22 layouts:
//                      the bijection, the Caps column never searched, the block table, the two se
//                      layouts, 1.62-cz, the ASCII fallback list and the Shift wrapper. No engine.
//   check-scu-trace    #132 — the witness: a per-wake trace of the System Control Unit, a committed
//                      golden, the boot's hash chain, and a re-bless that prints its diff.
//   check-mfp-trace    #132 — the same instrument for Timers and events.
//   run            G1/G2 — the synthetic trace, ended by a byte-identical run.digest.
//
// The exit code is the verdict. Frames are never compared (validation.md §2) and sound is not in the
// gate. Nothing here boots an image: reading TOS is #34's.
// ============================================================================================

using System.Globalization;

namespace TheST.Harness;

internal static class Program
{
    internal static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            return Usage();
        }

        switch (args[0])
        {
            case "check-clocks":
                return ClockChecks.Run();

            case "check-conformance":
                return ConformanceChecks.Run(args[1..]);

            case "check-arbitration":
                return ArbitrationChecks.Run();

            case "check-bus":
#if DEBUG
                return BusChecks.Run();
#else
                Console.Error.WriteLine("check-bus: the check drives the machine's clock — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-reset":
#if DEBUG
                return ResetChecks.Run();
#else
                Console.Error.WriteLine("check-reset: the check drives the machine's clock — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

#if DEBUG
            case "check-boot-image":
                return BootImageChecks.Run(args[1..]);
#endif

            case "check-trace":
#if DEBUG
                return TraceChecks.Run();
#else
                Console.Error.WriteLine("check-trace: the check drives the machine's clock — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-host-reset":
#if DEBUG
                return HostResetChecks.Run(args[1..]);
#else
                Console.Error.WriteLine("check-host-reset: the check drives the machine's clock — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-blitter":
#if DEBUG
                return BlitterChecks.Run();
#else
                Console.Error.WriteLine("check-blitter: the check drives the machine's clock — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-stores":
                return StoreChecks.Run();

            case "check-mem-history":
                return MemHistoryChecks.Run();

            case "check-debugger":
                return DebuggerChecks.Run(args[1..]);

            case "check-volume":
                return VolumeChecks.Run();

            case "check-disasm":
                return DisasmChecks.Run();

            case "check-st-calls":
                return StCallsChecks.Run();

            case "check-probe":
                return ProbeChecks.Run();

            case "check-trace-diff":
                return TraceDiffChecks.Run();

            case "check-reversec":
                return ReverseCChecks.Run();

            case "check-lowering-table":
                return LoweringTableChecks.Run(args[1..]);

            case "check-emutos-step":
                return EmutosStepChecks.Run(args[1..]);

            case "check-emutos-reversible":
                return EmutosReversibleChecks.Run(args[1..]);

            case "check-machine-vocabulary":
                return MachineVocabularyChecks.Run();

            case "check-assets":
                return AssetsChecks.Run();

            case "check-input-map":
                return InputMapChecks.Run();

            case "check-input-inject":
                return InputInjectChecks.Run();

            case "check-citations":
                return CitationChecks.Run();

            case "check-guide":
                return GuideChecks.Run();

            case "check-guide-figures":
                return GuideFigureChecks.Run();

            case "check-rebuild":
                return RebuildChecks.Run();

            case "check-depack":
                return DepackChecks.Run();

            case "check-machine-api":
#if DEBUG
                return MachineApiChecks.Run();
#else
                Console.Error.WriteLine("check-machine-api: the check compares the Debug digest fold — Debug only (the digest is compiled out of Release, ADR 0008 §6)");
                return 1;
#endif

            case "check-window":
                return WindowChecks.Run();

            case "check-fdc":
                return FdcChecks.Run();

            case "check-stx":
                return StxChecks.Run();

            case "check-drive":
                return DriveChecks.Run();

            case "check-disk-mediach":
                return DiskMediachChecks.Run(args[1..]);

            case "probe-disk":
                return DiskProbe.Run(args[1..]);

            case "probe-frame":
                return FrameProbe.Run(args[1..]);

            case "check-write":
                return WriteChecks.Run();

            case "check-cadence":
                return CadenceChecks.Run();

            case "check-view":
                return ViewChecks.Run();

            case "check-input-view":
                return InputViewChecks.Run();

            case "check-resolver":
                return ResolverChecks.Run(args[1..]);

            case "check-disk":
                return DiskChecks.Run();

            case "check-loader":
                return LoaderChecks.Run();

            case "check-scu-registers":
                return RegisterChecks.Run();

            case "check-io-widths":
#if DEBUG
                return IoWidthChecks.Run();
#else
                Console.Error.WriteLine("check-io-widths: the check drives the bus through the engine — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-io-polls":
#if DEBUG
                return IoPollChecks.Run();
#else
                Console.Error.WriteLine("check-io-polls: the check drives the bus and the CPU through the machine — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-phases":
                return PhaseChecks.Run();

            case "check-address-path":
                return AddressPathChecks.Run();

            case "check-refresh-walk":
#if DEBUG
                return CounterChecks.RunRefreshWalk();
#else
                Console.Error.WriteLine("check-refresh-walk: the check runs the machine's clock — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-counters":
#if DEBUG
                return CounterChecks.RunCounters();
#else
                Console.Error.WriteLine("check-counters: the check runs the machine's clock — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-sound-boundary":
#if DEBUG
                return SoundChecks.Run();
#else
                Console.Error.WriteLine("check-sound-boundary: the check runs the machine's clock — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-ste-identity":
#if DEBUG
                return SteIdentityChecks.Run();
#else
                Console.Error.WriteLine("check-ste-identity: the check drives the bus and reads the decode's faults — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-sound-oracles":
#if DEBUG
                return SoundOracleChecks.Run();
#else
                Console.Error.WriteLine("check-sound-oracles: Debug only");
                return 1;
#endif

            case "check-sound":
#if DEBUG
                return PsgChecks.Run();
#else
                Console.Error.WriteLine("check-sound: the check drives the bus and reads the PSG's counters — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-sound-record":
#if DEBUG
                return SoundRecordChecks.Run();
#else
                Console.Error.WriteLine("check-sound-record: the check boots the machine through the engine — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-sound-render":
#if DEBUG
                return SoundRenderChecks.Run();
#else
                Console.Error.WriteLine("check-sound-render: the check boots the chip fixture through the engine — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-ipl":
#if DEBUG
                return CombinerChecks.Run();
#else
                Console.Error.WriteLine("check-ipl: the check runs the machine's clock — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-scu-trace":
#if DEBUG
                return ChipTraceChecks.Run(ChipTraceChecks.Kind.Scu, args[1..]);
#else
                Console.Error.WriteLine("check-scu-trace: the witness is a Debug instrument — the engine's wake sink is compiled out of Release (ADR 0008 §6)");
                return 1;
#endif

            case "check-mfp-trace":
#if DEBUG
                return ChipTraceChecks.Run(ChipTraceChecks.Kind.Mfp, args[1..]);
#else
                Console.Error.WriteLine("check-mfp-trace: the witness is a Debug instrument — the engine's wake sink is compiled out of Release (ADR 0008 §6)");
                return 1;
#endif

            case "check-gpip-channels":
#if DEBUG
                return MfpRowChecks.RunChannels();
#else
                Console.Error.WriteLine("check-gpip-channels: the check drives the bus through the engine — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-mfp-corners":
#if DEBUG
                return MfpRowChecks.RunCorners();
#else
                Console.Error.WriteLine("check-mfp-corners: the check drives the bus through the engine — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif


            case "check-timer-a":
#if DEBUG
                return MfpTimerAChecks.Run();
#else
                Console.Error.WriteLine("check-timer-a: the check drives the bus and the port's wires through the engine — Debug only");
                return 1;
#endif

            case "check-timers-interrupts":
#if DEBUG
                return TimersInterruptsChecks.Run();
#else
                Console.Error.WriteLine("check-timers-interrupts: the check drives the bus and the CPU through the engine — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-gpip-port":
#if DEBUG
                return MfpPortChecks.Run();
#else
                Console.Error.WriteLine("check-gpip-port: the check drives the bus and the port's wires through the engine — Debug only");
                return 1;
#endif

            case "check-acia":
#if DEBUG
                return AciaChecks.Run();
#else
                Console.Error.WriteLine("check-acia: the check drives a chip through the engine — Debug only");
                return 1;
#endif

            case "check-controllers":
#if DEBUG
                return ControllersChecks.Run();
#else
                Console.Error.WriteLine("check-controllers: the check drives chips through the engine — Debug only");
                return 1;
#endif

            case "check-controllers-cpu":
#if DEBUG
                return ControllersCpuChecks.Run();
#else
                Console.Error.WriteLine("check-controllers-cpu: the check drives the Controllers chip through the bus — Debug only");
                return 1;
#endif

            case "check-video":
#if DEBUG
                return VideoChecks.Run();
#else
                Console.Error.WriteLine("check-video: the check drives the bus and reads the screen — Debug only");
                return 1;
#endif

            case "check-beam":
#if DEBUG
                return BeamChecks.Run();
#else
                Console.Error.WriteLine("check-beam: the check drives the machine's clock — Debug only, with the rest of the harness's chip rows");
                return 1;
#endif

            case "check-video-oracles":
#if DEBUG
                return VideoOracleChecks.Run();
#else
                Console.Error.WriteLine("check-video-oracles: the check drives the bus through the engine — Debug only");
                return 1;
#endif

            case "check-palette":
#if DEBUG
                return PaletteChecks.Run(args.Length > 2 && args[1] == "--spectrum" ? args[2] : null);
#else
                Console.Error.WriteLine("check-palette: the check reads the painted picture — Debug only");
                return 1;
#endif

            case "check-picture":
#if DEBUG
                return PictureChecks.Run();
#else
                Console.Error.WriteLine("check-picture: the check reads the painted picture — Debug only");
                return 1;
#endif

            case "check-resampler":
                return ResamplerChecks.Run();

            case "check-audio":
                return AudioChecks.Run();

            case "check-drive-sound":
                return DriveSoundChecks.Run();

            case "check-serve":
                return ServeChecks.Run(args[1..]);

            case "check-host-loop":
                return HostLoopChecks.Run(args[1..]);

            case "check-frame-rgba":
                return FrameWireChecks.RunRgba();

            case "check-frame-rect":
                return FrameWireChecks.RunRects();

            case "check-geometry":
                return GeometryChecks.Run();

            case "check-seam":
                return SeamChecks.Run(args[1..]);

            case "check-seam-debug":
                return SeamDebugChecks.Run(args[1..]);

            case "check-input-post":
                return InputPostChecks.Run(args[1..]);

            case "check-spool":
                return SpoolChecks.Run();

            case "check-tone":
                return ToneChecks.Run(args[1..]);

            case "make-disk":
                return MakeDiskCommand.Run(args[1..]);

            case "image-report":
                return ImageReport.Run(args[1..]);

            case "run":
                return TraceRunCommand.Run(args[1..]);

            case "boot":
                return BootCommand.Run(args[1..]);

            case "check-play":
                return PlayChecks.Run(args[1..]);

            case "check-wordplus":
                return WordplusChecks.Run(args[1..]);

            case "check-pexec":
                return PexecChecks.Run(args[1..]);

            case "cpu-tests":
                return CpuTestsCommand.Run(args[1..]);

            case "decode-golden":
#if DEBUG
                return DecodeGoldenCommand.Run(args[1..]);
#else
                Console.Error.WriteLine("decode-golden: the dispatch record is a Debug instrument — the table is a Debug-only row");
                return 1;
#endif

            case "decode-vectors":
#if DEBUG
                return DecodeVectorsCommand.Run(args[1..]);
#else
                Console.Error.WriteLine("decode-vectors: the frame record is a Debug instrument — the row is Debug-only");
                return 1;
#endif

            case "cpu-surface":
                return SurfaceCommand.Run(args[1..]);

            case "diff":
                return DiffCommand.Run(args[1..]);

            case "-h":
            case "--help":
            case "help":
                return Usage();

            default:
                Console.Error.WriteLine($"validation-harness: unknown command '{args[0]}'");
                return Usage();
        }
    }

    internal static int Usage()
    {
        Console.WriteLine(
            """
            validation-harness — the walking skeleton's instrument (design/validation.md §2)

            usage: validation-harness <command> [options]

              check-clocks                       G4: the clock arithmetic (ADR 0001)
              check-arbitration                  #162: the core's BUS CONTROL machine — seven states,
                                                 seventeen transitions, the S0/S1 hold, the delayed
                                                 grant and the hook (ADR 0019 §4.1, Figure 5-18(a))
              check-bus                          #163: BR / BG / BGACK, the wired-OR resolvers and the
                                                 conflict lane, the relay's pass-through, the owner select
                                                 and the disk burst's six records
              check-reset                        #101: the /RESET line's two edges, the 496-tick hold, the
                                                 trailing fetch after the release, and the pin's level
              check-trace                        the trace exception's sampling instant: T is read at the
                                                 instruction's start, so a handler's RTE lets its target run
                                                 once, and the instruction that sets T is not itself traced
              check-boot-image [--image PATH] [--tos-dir DIR]   #295: the OS selector — the list,
                                                 the three refusals, the bytes in the ROM
              check-host-reset [--image PATH]    #239: the host's reset — the network's two edges 496
                                                 ticks apart, the CPU's re-entry at the vectors on the
                                                 release, the RAM kept, two pullers on one net, and the
                                                 seam's `warm` answer
              check-blitter                      #164: U101's engine — the register file, the 16 × 4
                                                 table (value and access count), the end masks, the skew
                                                 and FXSR/NFSR, the increments, the 64-access window
                                                 (63 with a CPU access in the latency), pause and resume,
                                                 a line's clocks, the full-screen timetable, the
                                                 interrupt's level and the handshake's six records
              check-stores                       Ram / Rom: the pins, machine byte order, lane isolation
              check-mem-history                  #426: RAM's one-previous-value history — SetAt, Previous,
                                                 PreviousSetAt, lane isolation, same-value stamp, Refresh
              check-machine-api                  #426: the machine pauses on a condition and shows — the
                                                 pause machinery, the live MachineView interfaces, every
                                                 Breaks factory (Debug only: reads the digest fold)
              check-window                       G7: a ring answers inside its window, and nothing outside
              check-fdc                          #121: the WD1772 — registers, Type I, the read path
              check-stx                          #342/#343/#344: STX descriptor fidelity at the FDC —
                                                 sizes 128/256/1024, flags, fuzzy pointers, duplicates
              check-drive                        #122: the drive and the media — spindle, carriage, write
              check-write                        #124: Write Sector, Write Track, the gate and the splice
              check-cadence                      #128/#129: the byte instants on a 6 283-byte track
              check-disk                         #125: U300 and U301 in the machine — the decode, the
                                                 drives, the interrupt, the burst and no-disk
              check-view                         #126: the drive view's projection against §6's E5 rows,
                                                 #161's frame snapshot — the picture and the block as
                                                 one value — and #186's fetch timeline: four lanes a
                                                 group at group − 48 / − 32 / − 16 / 0, fold marked
              check-input-view                   #152: the input views — the matrix, the ball's two
                                                 wheels, the stick's contacts and the state strip, drawn
                                                 from one Controllers.Sample, with the purity and mirror rows
              check-resolver [--data PATH]       #148: a character becomes a position in the image's own
                                                 table — the 22 layouts' bijection, the Caps column never
                                                 searched, the block (keypad 1 = $6D, main 1 = $02, $61
                                                 main), the two se layouts, 1.62-cz, the ASCII fallback
                                                 list and the Shift wrapper. Default data:
                                                 research/keyboard-layouts.json
              check-loader                       #123: the five image readers, the geometry table, the
                                                 layout, the mask and the write-back store
              check-scu-registers                #133: the System Control Unit's register block — the
                                                 read nets written down once, $FF8000–$FF8265 swept,
                                                 and no address answers that the design did not name
              check-io-widths                    #340/#348: the oracle table's widths and byte lanes
                                                 through the bus; the two-layer structural census, the
                                                 oracle-address registry, the divergence data file and
                                                 the table-driven rows for every remaining block
              check-io-polls                     #349: the polled-status suite — $FF8A3C BUSY/GPIP3,
                                                 $FF8604/$FF8606/GPIP5, MFP GPIP/IPR/IER/IMR/Timer A,
                                                 ACIA $FFFC00/04 TDRE/RDRF/IRQ, $FF8901/counter/SINT,
                                                 $FF8207/09 beam poll and the absent SCC
              check-phases                       #133: the eight phase outputs as values of the chip's
                                                 clock — RAS at phase 0, CAS at 2, DCYC one after
                                                 TIME1, the slot classes TIME0's two polarities
              check-address-path                 #134: sheet 23's table as one decode — five rows, the
                                                 contested slot, the complementary request terms, the
                                                 class as the phase, and the CAS-less refresh
              check-refresh-walk                 #134: the ten-stage walk on the 2 µs tap — the tap
                                                 order, 1 024 steps over 512 rows, the value the chip
                                                 keeps, and the record that is gone
              check-counters                     #134: the video counter's reload and its one word a
                                                 cycle, the read pair answering it, the sound
                                                 counter's counted zero
              check-ipl                          #135: the nine interrupt inputs and the three levels
                                                 the manual prints — the 74LS148's one code, and the
                                                 four nets that enter the package and own no lane
              check-sound-boundary               #135: the memo's four registers, the count == top
                                                 equality and its held condition, the mid-frame top
                                                 write, and SINT's 480 ns record pair
              check-ste-identity                 #291: the two `check_read_byte` probes TOS takes
                                                 (`$FF8901` answers, `$FF8941` faults), the identity
                                                 they decide (`has_microwire` 1), and every hole in
                                                 `$FF8900-$FF89FF` as a bus error
              check-sound-oracles                #sound as seen from the CPU: the table-driven
                                                 Steem/Hatari probe scripts and stateful scenarios,
                                                 with the divergences and oracle splits reported
              check-sound                        #157–#160: the YM2149 (the select and the sixteen
                                                 registers, the three tone counters, the noise LFSR,
                                                 the envelope's four shape bits, the ports and the
                                                 declared reset), the requester (the four-word FIFO,
                                                 the divider and the split), the Microwire link and
                                                 the LMC1992, and the block (the grid and the stamp,
                                                 the mix, the run grain). Every row is the datasheet's
                                                 or the design's arithmetic, recomputed in the check
              check-sound-record                 #516: the image's PSG output recorded to a WAV —
                                                 the header, the length and the channel rule, the
                                                 per-frame log reading Sound.BlockCount, the silent
                                                 control and the named refusals
              check-sound-render                #561: the channel table's 29 bookings rendered to clips —
                                                 the measured volume table against the machine's,
                                                 the synth against the machine's block, the 29 bookings
                                                 (9 + 17 + 3) non-silent and deterministic, the Timer A
                                                 ISR and its rate, the render verb and its refusals
              check-scu-trace [--re-bless] [--scripted-only | --boot-only] [--boot N]
                                                 #132: the witness — one line per System Control Unit
                                                 wake (a golden), and the boot's per-wake hash chain.
                                                 --re-bless rewrites the golden and prints its summary
              check-mfp-trace [--re-bless] [--scripted-only | --boot-only] [--boot N]
                                                 #132: the same instrument for Timers and events
              check-gpip-channels                #136: GPIP bit n → the IPRA/IPRB bit that moves
                                                 (the datasheet's map: 0–3, then 4→6, 5→7, 6→14,
                                                 7→15), one assertion per bit, through the bus
              check-mfp-corners                  #136: the armed data write, the DS latch, the falling
                                                 edge — the three corners the datasheet states and
                                                 the model used to get wrong
              check-timer-a                      #137: Timer A — the event counter on TAI's delayed edge
                                                 (128 ticks, the 74LS164), source 13, the vector, and
                                                 the I4 cross-talk that sets channel 6 with it
              check-timers-interrupts            #timers as seen from the CPU: registers, live counters,
                                                 stop/restart, all four timers, event edges, the pending/
                                                 enable gate, vector/EOI and real 68000 handlers
                                                 (diagnostic suite: red rows are recorded divergences)
              check-gpip-port                    #137: the eight lines as pins — the latch, the input
                                                 buffers, the read-multiplexer over DDR, the
                                                 read-modify-write, and the even lane that faults
              check-acia                         #145: the MC6850 as a part — the master reset's $02,
                                                 TDRE at 40 960 ticks, one-byte receive with OVRN,
                                                 IRQ as a level into GPIP4, the ÷16 second instance,
                                                 and the unprogrammed gate
              check-controllers-cpu              # the Controllers chip as the CPU sees it: every ACIA
                                                 register and IKBD byte through the bus, graded against
                                                 Steem, Hatari and the HD6301 ROM (conformance report,
                                                 red rows are the differences to adjudicate)
              check-controllers                  #146: the keyboard on the wire — the reset handshake,
                                                 the command sink and its two buffers, the 120-cell
                                                 matrix and its walk at 1 408 ticks, the clock;
                                                 #147: the pointer's quadrature pairs and its $F8
                                                 record, the stick's records and monitoring modes,
                                                 the reset window's two latches, the port block
              check-video                        #130: the Shifter's bound ($FF8264/65 store and read
                                                 back), a palette byte write's $0707 and its rotated
                                                 pixel, the border on all 284 rows, the 21st group a
                                                 scrolled line fetches, and the pixel counter's edges
              check-video-oracles                #video as seen from the CPU: the table-driven
                                                 Steem/Hatari probe scripts and stateful scenarios,
                                                 with the divergences and oracle splits reported
              check-picture                      #178: the painted picture is the screen — a known
                                                 four-plane pattern at two bases (both with A16 set),
                                                 every window column of Video.Frame compared to the
                                                 RAM bit it comes from, plane by plane
              check-palette                      #185: a pixel's colour is the palette at that pixel's
                                                 instant — a store inside a chunk (injected, and
                                                 through the bus), and a Spectrum 512 raster of 80
                                                 writes a line compared pixel by pixel
              check-resampler                    #184: the host seam — the committed block resampled
                                                 from 250 kHz to the device's rate with Hatari's
                                                 32.32 ratio, both rasters' counts, and a slow
                                                 host's overrun dropped, resynchronised and counted
              check-audio                        #233/#416: the page's ring — a jitter buffer of
                                                 three nominal frames plus a quantum (3 008 / 2 774
                                                 output samples) held at half fill by a ±0.1 % rate
                                                 servo, silence counted for a starved quantum, the
                                                 oldest dropped when a page falls behind, the PCM on
                                                 the frame message (version 2, beside the picture, a
                                                 still screen still carrying sound), the master gain
                                                 at 100, 50 and 0, and 3 000 frames that produce
                                                 and consume the same samples to one — a 1 kHz tone
                                                 that stays 1 kHz for a minute at both rates
              check-drive-sound                  #233's follow-up: the drives' mechanics as the page's
                                                 four sounds — a disk in and out, the spindle's two
                                                 edges, one click a track step and one rattle a seek
                                                 of more than one, silent when nothing moved
              check-host-loop [IMAGE]            #231: the run loop — one frame a tick at both periods
                                                 (20.032 / 14.028 ms), nothing while paused, and a
                                                 slow consumer's drop counted, never a stalled machine
              check-frame-rgba                   H1: 0RGB -> RGBA8, x17 a channel, alpha 255
              check-frame-rect                   H2: the rectangle diff against the last frame sent
              check-geometry                     H3: `ScreenGeometry` — 750 x 556 and 672 x 416
              check-seam                         H4: a recorded session decodes without a socket
              check-seam-debug                   #431: the seam's debug verbs and projections over a fake transport
              check-probe                        #472: the replay probe — the literal fixture's files and
                                                 envelope, media inserted at a frame, the call ring, the
                                                 Debug-only cycle watch and Release's named refusal, and
                                                 neutrality against a plain machine run
              check-trace-diff                   #472: analysis-cli trace-diff — a clean match, a one-
                                                 instruction divergence, the RAM class diff, the lag-4 scan
              check-input-post [IMAGE] [LAYOUTS] #232: the page's post as the machine's input — the
                                                 mode at $FF8260, `abc` in TOS's own ring, the
                                                 pointer's counts per mode, the two sockets, and the
                                                 break a lost focus sends
              check-rebuild                      #478 S5: the FAT12 volume writer (a same-size replace on
                                                 the file's chain, the diff census, the tail kept, the
                                                 fragmented chain, the refusals), the .st encoder and
                                                 analysis-cli rebuild over literal fixtures
              check-depack                       #479: the Medway packer decoder (six tokens, the refill
                                                 sentinel, the dead second seed) and analysis-cli
                                                 depack over a literal packed PRG and named refusals
              check-lowering-table [--write] [DOC]
                                                 #550: the reverse C instruction equivalence table —
                                                 every family, size and addressing mode, derived from
                                                 the decoder; --write rewrites the generated block of
                                                 DOC (default design/reverse-c-notation.md)
              check-spool                        #234: the spool's identity (a content hash), the
                                                 upload across the seam in 48 KiB base64 chunks and
                                                 its three refusals, `store` / `disk-insert` /
                                                 `disk-eject`, and a guest's sector written through
                                                 the FDC landing in the spool — with no answer
              check-tone IMAGE                   #252: the boot sector's $1234 door, the guest's PSG
                                                 writes read back off the chip, and the committed
                                                 block's square wave — the period, not the amplitude
                                                 carrying a host path
              make-disk PATH [--tracks N] [--sides N] [--sectors N]
                                                 #125: a fresh ST-format .st from the layout's own table —
                                                 the boot's drive with nothing to boot
              image-report [--tracks] PATH...     #123: what the loader makes of a real file — geometry,
                                                 the six flags, the sectors and a digest of each
              probe-disk [ROM] [STORE] [HANDLE] [MOUNT-FRAME] [FRAMES]
                                                 #303: the page's own path to a disk — a store entry
                                                 mounted through MachineHost, `host.Activity` and the
                                                 controller's counters every ten frames (an instrument,
                                                 not a gate row)
              probe-frame [ROM] [FRAME-TO-SWITCH] [FRAMES-AFTER] [quiet]
                                                 #315: the machine's committed frame and the page's
                                                 model of it at the same frame number, through the
                                                 wire's own rects, across a burst of pointer motion
                                                 (an instrument, not a gate row)
              boot [--frames N] [--inject] [--out DIR] [--image PATH] [--trace] [--frame-out PATH]
                   [--screen-out PATH] [--click X Y] [--click FRAME:X:Y[:d]] [--ring] [--keep-frames] [--type TEXT]
                   [--type-frame N] [--layouts PATH] [--floppy PATH] [--monitor colour|mono]
                   [--vdi-log PATH] [--watch SYM[,SYM]] [--peek ADDR:LEN]
                   [--scancode MAKE:DOWN:UP] [--stick PORT:LEVELS:DOWN:UP] [--window NAME:FROM:TO]
                   [--peek-at FRAME:ADDR:LEN] [--insert-at FRAME[:PATH]] [--pexec FRAME:PROGRAM]
                   [--tos PATH [--tos-policy PATH] [--tos-anchors PATH]]
                                                 the machine's own trace: EmuTOS to the GEM desktop;
                                                 --tos boots the owner's own TOS 1.62 instead (#294):
                                                 identity from `roms/tos-hashes.json`'s accept-list
                                                 (ADR 0010 §4), the readings from the image's own
                                                 linker-map anchors (`roms/tos-1.62-anchors.json`),
                                                 and an unknown hash is refused rather than booted.
                                                 --type types the host's characters at a fixed frame
                                                 boundary (the desktop + 20) and reads TOS's own ring
                                                 back — G9 (#149). The window ends 150 frames after the
                                                 desktop's *paint* (its own `_evnt_multi`, #182), not
                                                 after `_deskstart`, and the report counts the face the
                                                 AES wrote: the bar's ten rows and the desktop's area,
                                                 pixels neither palette 0 nor the pattern — #182.
                                                 --vdi-log/--watch/--peek are #182's instruments: the
                                                 VDI's own block at the routine (the caller's
                                                 CONTRL/INTIN/PTSIN), any `.sym` names watched at their
                                                 entry with the caller and the stack, and guest memory
                                                 at the end of the run as words beside their ASCII.
                                                 #65: `--scancode`/`--stick` post the `keys` verb's
                                                 raw schedule on the frame clock, `--window` reports a
                                                 frame mean over NAME:FROM:TO (reported, never gated),
                                                 and `--peek-at` reads RAM at a frame boundary.
                                                 #719: `--pexec FRAME:PROGRAM` starts a GEMDOS program
                                                 from the host with no desktop click — a Pexec stub in
                                                 a free `_vblqueue` slot (TOS's VBL handler jsr's it
                                                 in supervisor mode, bios/vectors.S:436-447); the run
                                                 state carries the stub and its slot.
              check-play [--floppy PATH]
                                                 #65: the play workload — the S4 start schedule on
                                                 the owner's disk image (ADR 0010 §4: never in the
                                                 tree, a documented skip without it), graded on the
                                                 guest's own state at frame boundaries and on the
                                                 four frame-price windows boot/title/briefing/play.
              check-wordplus [--floppy PATH]
                                                 #686's witness through #698's scripted pointer: the
                                                 desktop launches 1st Word Plus from the owner's
                                                 disk (a documented skip without it), `abc` is typed
                                                 in the editor, and the screen memory at _v_bas_ad
                                                 is read back — the typed cells hold ink and every
                                                 cell right of the cursor and below reads $00.
              check-pexec                        #719: boot --pexec FRAME:PROGRAM starts a GEMDOS PRG
                                                 through the VBL queue's door (no click): a literal
                                                 FAT12 fixture with a root PEXEC.PRG that writes a
                                                 marker, read back at $F000 with --peek.
              diff --a DIR --b DIR
                                                 compare two runs' digest streams: the first differing
                                                 batch, the instant it drained at, and each run's tail
                                                 (G1/G2's one-line diff)
              cpu-surface [--audit] [--families DIR]
                                                 #85: the chip's public surface against ADR 0015 §1;
                                                 --families grades Decode against a corpus's own names
                                                 — the default is the freeze (non-zero on a divergence),
                                                 --audit prints the same report and exits 0 while the
                                                 surface is still being converted
              check-conformance [--table PATH] [--show N]
                                                 T1 (#72): flamewing's exhaustive ABCD/SBCD/NBCD table
                                                 (tests/680x0/conformance/, vendored and sha256-pinned)
                                                 — 525 312 cases graded on the result and on all five
                                                 flags, against the die's own cell. The corpus is the
                                                 other half: it grades the instruction around the cell.
              cpu-tests [--corpus clk|mame] [--dir DIR] [--file NAME] [--limit N] [--show N]
                        [--quiet] [--out FILE] [--failures FILE] [--clocks FILE]
                        [--trace N | --reads FILE]
                                                 the 680x0 corpus against the core, one instruction at a
                                                 time. --corpus mame grades MAME's microcoded corpus (the
                                                 gate, scripts/fetch-m68000-tests.sh; pc = m_au, so the
                                                 opcode is at pc - 4), --corpus clk the denser CLK suite
                                                 (default dir: tests/680x0/v1, scripts/fetch-680x0-tests.sh).
                                                 --trace prints our cycle list beside record N's own
                                                 transactions, --reads writes every record's fetch
                                                 addresses beside the reference's (Debug only), --clocks
                                                 dumps one line per record for the per-family deltas
              decode-golden [--write] [--file PATH]
                                                 #89: the 65 536-word table — opcode, decoded family,
                                                 the dispatch path that claims it, the static trap —
                                                 against tests/680x0/decode-golden.txt. --write
                                                 regenerates the file (Debug only)
              decode-vectors [--supervisor] [--word N]
                                                 #154: the exception the *machine* takes, one step per
                                                 word, against Decode.Vector — the static answer and
                                                 the part's, compared per word rather than assumed
                                                 equal. --word reads one word and exits 0 (Debug only)
              run [--frames N] [--inject] [--out DIR]
                                                 the synthetic trace; writes run.digest, run.state and
                                                 run.report into DIR (default runs/<stamp>/)
                                                 --inject perturbs host scheduling only (G2)

            The exit code is the verdict.
            """);
        return 1;
    }

    internal static int Unknown(string option)
    {
        Console.Error.WriteLine($"validation-harness: unknown option '{option}'");
        return Usage();
    }

    internal static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
}