// ============================================================================================
// check-seam — H4 (`design/validation.md` §5a, `design/host-layer.md` §10, ADR 0020).
//
// A recorded session, decoded without a socket: the page says hello, asks for two projections, pauses,
// resumes, posts two events, and a frame goes out — then the whole session is recorded into a
// transcript, decoded, and every value compared with the one it was recorded from. Three things are
// under test and only one of them is a codec:
//
//   1. the text messages: one record, one JSON object, and the decode of the encode is the encode (a
//      page and a server cannot disagree about a field nobody round-trips);
//   2. the binary frame: version, geometry, both stamps, the rect list and the payload byte for byte;
//   3. the answers' values: the geometry's zoom, the status's period, the refusal's text — read out of
//      the decoded JSON, so the shape the page parses is the shape the server wrote.
//
// No socket, no timer, no page. `permessage-deflate` is the transport's and cannot be graded here; the
// shell asserts it at hello and this file says so (§3's own sentence: "assert it, don't believe it").
// ============================================================================================

using System.Collections.Immutable;
using System.Text.Json;
using TheST.Emulator.Host;
using TheST.Emulator.Seam;
using TheST.Emulator.View;
using TheST.Machine;

namespace TheST.Harness;

internal static class SeamChecks
{
    static int _failures;

    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";

    internal static int Run(string[] args)
    {
        _failures = 0;
        string image = args.Length > 0 ? args[0] : DefaultImage;
        if (!File.Exists(image))
        {
            Console.Error.WriteLine($"check-seam: no image at {image}");
            return 1;
        }

        byte[] rom = File.ReadAllBytes(image);
        using var host = new MachineHost();
        var projections = new ProjectionSource(host, new MachineIdentity("the-st 0.1", "1040 STE", Path.GetFileName(image)));
        var commands = new CommandSet(host, projections, rom);
        var session = new SeamSession(host, projections, commands);

        Console.WriteLine("check-seam — H4: a recorded session of commands, projections and a frame, decoded without a socket");
        Console.WriteLine();

        var recorded = new List<WireMessage>();
        var requests = new List<WireMessage>();

        void Send(SeamText message)
        {
            WireMessage wire = WireMessage.Text(message);
            requests.Add(wire);
            recorded.Add(wire);
            foreach (WireMessage answer in session.Receive(wire))
            {
                recorded.Add(answer);
            }
        }

        // #324: a projection answers only what exists. With no machine there is no part, so `status` has
        // no `cpu` key at all; once the machine is on, the three words below are the part's own.
        string offStatus = projections.StatusJson();
        using (JsonDocument offDocument = JsonDocument.Parse(offStatus))
        {
            JsonElement offRoot = offDocument.RootElement;
            bool absent = !offRoot.TryGetProperty("cpu", out JsonElement stray);
            Check(offRoot.GetProperty("power").GetString() == "off" && absent,
                "with no machine the status answer carries no cpu — there is no part to answer (#324)",
                absent ? "power off, cpu absent" : $"power off, cpu {stray.GetString()}");
        }

        host.PowerOn(rom, FrameMonitor.Colour);

        Send(new SeamText(SeamType.Hello, Id: 1, AudioRate: 48_000, Width: 1920, Height: 1080, Extensions: "permessage-deflate"));

        // **A hello is the page's resync request** (#315): the pump reads it before it encodes, so a page
        // that could not paint a message gets the whole raster on the next frame instead of staying a frame
        // behind for ever. The flag is the reader's: taken once, and empty until the next hello.
        Check(session.TakeResync() && !session.TakeResync(),
            "a hello asks for a resync once — the pump resyncs this connection's encoder and clears the flag",
            "the first hello requested it, the second read found nothing");

        Send(new SeamText(SeamType.Projection, Id: 2, Kind: "screen-geometry"));
        Send(new SeamText(SeamType.Projection, Id: 3, Kind: "status"));
        Send(new SeamText(SeamType.Command, Id: 4, Name: "pause"));
        Send(new SeamText(SeamType.Command, Id: 5, Name: "resume"));
        Send(new SeamText(SeamType.Projection, Id: 6, Kind: "no-such-panel"));
        Send(new SeamText(SeamType.Post, Id: 7, Events:
        [
            new SeamEvent("key-down", "a", 0, 12.5, 0),
            new SeamEvent("pointer", null, 0, 12.6, 1),
        ]));

        // A second hello, on the same socket, is the page asking again: the resize path and the audio
        // rate's arrival both send one, and so does a page that could not paint a message (#315).
        Send(new SeamText(SeamType.Hello, Id: 8, AudioRate: 48_000, Width: 1920, Height: 1080, Extensions: "permessage-deflate"));
        Check(session.TakeResync(),
            "a second hello on the same socket asks again — a page mid-session is treated as new, one frame later",
            "the second hello requested it, and the pump has not read it yet");

        // One frame, from the machine's own loop: the answer is a binary message and its payload is the
        // picture the client would draw.
        host.Tick();
        var buffer = new byte[4_194_304];
        var block = new short[8_192 * 2];
        if (!host.Mailbox.TryTake(buffer, block, out FrameSurface surface))
        {
            Check(false, "the machine commits a frame for the session", "the mailbox had nothing after a tick");
            End();
            return _failures == 0 ? 0 : 1;
        }

        var encoder = new FrameWireEncoder();
        FrameMessage? frame = encoder.Begin(
            surface, buffer.AsSpan(0, surface.PixelBytes), block.AsSpan(0, surface.BlockSamples), full: true);
        if (frame is null)
        {
            Check(false, "the frame encodes", "the encoder answered nothing for a full frame");
            End();
            return _failures == 0 ? 0 : 1;
        }

        recorded.Add(WireMessage.Frame(frame));
        encoder.Commit(surface, buffer.AsSpan(0, surface.PixelBytes));

        // ---- the transcript -------------------------------------------------------------------

        byte[] transcript = SeamTranscript.Record(recorded);
        ImmutableArray<WireMessage> decoded = SeamTranscript.Decode(transcript);

        Check(decoded.Length == recorded.Count,
            "the transcript decodes to the same number of messages it recorded",
            $"{decoded.Length} decoded, {recorded.Count} recorded, {transcript.Length} bytes");

        int text = 0, binary = 0, differed = 0;
        for (int index = 0; index < decoded.Length && index < recorded.Count; index++)
        {
            if (decoded[index].Binary != recorded[index].Binary
                || !decoded[index].Bytes.AsSpan().SequenceEqual(recorded[index].Bytes))
            {
                differed++;
            }

            if (decoded[index].Binary)
            {
                binary++;
            }
            else
            {
                text++;
            }
        }

        Check(differed == 0,
            "every message is byte-identical after the round trip — the transcript is lossless and ordered",
            $"{text} text, {binary} binary, {differed} differing");

        // ---- the text half: decode(encode(x)) is x ------------------------------------------

        int rerendered = 0, checkedText = 0;
        foreach (WireMessage message in decoded)
        {
            if (message.Binary)
            {
                continue;
            }

            SeamText parsed = SeamCodec.Decode(message.TextOrThrow());
            string again = SeamCodec.Encode(parsed);
            checkedText++;
            if (again != message.TextOrThrow())
            {
                rerendered++;
                Console.WriteLine($"        re-encode differs: {again}");
            }
        }

        Check(rerendered == 0,
            "every text message re-encodes to the bytes it came from — the codec has one shape per verb",
            $"{checkedText} text messages, {rerendered} disagreement(s)");

        // ---- the answers' own values --------------------------------------------------------

        string? geometry = AnswerValue(decoded, "projection-answer", "screen-geometry");
        if (geometry is null)
        {
            Check(false, "the screen-geometry answer is in the session", "no answer with that kind");
        }
        else
        {
            using JsonDocument document = JsonDocument.Parse(geometry);
            JsonElement root = document.RootElement;
            int zoom = root.GetProperty("zoom").GetInt32();
            int width = root.GetProperty("window").GetProperty("width").GetInt32();
            int height = root.GetProperty("window").GetProperty("height").GetInt32();
            int sourceWidth = root.GetProperty("source").GetProperty("width").GetInt32();
            // #408 re-base: the window is the colour tube's default crop of the 1024 × 758 face —
            // since #603 the SC1224's visible glass 240 × 180 mm = 711.1 × 544.8 face cells
            // (Display + 35.6 columns / 30.3 rows a side), rounded out to 712 × 545 cells at
            // (76, 122) — the source crop the same at repeat 1 (design §6.6)
            Check(width == 712 && height == 545 && sourceWidth == 712 && zoom == 1,
                "the page's 1920 × 1080 hello answers the colour default window at Z 1 — 712 × 545 (the SC1224 glass) from the 1024 × 758 face",
                $"{width} × {height}, source {sourceWidth}, Z {zoom}");
            // #279: the period rides the geometry, because the page's frame cell is a percentage of it and
            // the raster is what decides it — the answer used to omit the field, so the page's `?? 20.032`
            // fallback was always taken and the SM124's cell read 43 % high.
            double period = root.GetProperty("framePeriodMs").GetDouble();
            Check(root.GetProperty("rowRepeat").GetInt32() == 1
                  && root.GetProperty("raster").GetString() == "colour"
                  && Math.Abs(period - 20.032) < 0.001,
                "the answer names the raster, its repeat (1 — the tube face, no row doubling) and the raster's own period",
                $"{root.GetProperty("raster")} ×{root.GetProperty("rowRepeat")}, {period} ms a frame");
        }

        string? status = AnswerValue(decoded, "projection-answer", "status");
        if (status is null)
        {
            Check(false, "the status answer is in the session", "no answer with that kind");
        }
        else
        {
            using JsonDocument document = JsonDocument.Parse(status);
            JsonElement root = document.RootElement;
            Check(Math.Abs(root.GetProperty("framePeriodMs").GetDouble() - 20.032) < 0.001
                  && root.GetProperty("monitor").GetString() == "colour"
                  && root.GetProperty("power").GetString() == "on",
                "the status answer carries the backend's own period, the tube and the power state",
                $"{root.GetProperty("framePeriodMs")} ms, {root.GetProperty("monitor")}, {root.GetProperty("power")}");

            // #254: the part's own answer, on the wire. A session that has run no frame yet answers
            // `running` — a machine just powered on is in its reset sequence, and nothing has stopped it —
            // and the three words are the only ones this field can carry, because `ActivityName` has one
            // table and `CpuActivityRule` three arms.
            string? cpu = root.TryGetProperty("cpu", out JsonElement cpuElement) ? cpuElement.GetString() : null;
            Check(cpu is "running" or "stopped" or "stuck",
                "the status answer names what the CPU is doing — one of the machine's three answers, never a guess",
                $"{cpu ?? "absent"} (the field the page used to derive from `pictureFrame` climbing)");
        }

        // ---- the three answers, as one rule -------------------------------------------------
        // The rule is the *machine's* (CpuActivityRule): the counter first, the latches second. Graded here
        // beside the wire because the two halves are one claim — the page reads a word this rule can produce
        // — and because the state #278 reproduced is only distinguishable from an idle guest by this order:
        // its `STOP` latch was set, and only the counter could say it had retired nothing since.
        Console.WriteLine("the CPU's three answers — #254: the counter first, the latches second");

        Check(CpuActivityRule.Of(retiredSomething: true, stopped: true, halted: false) == CpuActivity.Stopped,
            "a guest that retired an instruction and is parked in STOP at the frame's end is `stopped` — the idle desktop",
            "1 instruction retired, STOP held: stopped");

        Check(CpuActivityRule.Of(retiredSomething: true, stopped: false, halted: true) == CpuActivity.Stopped,
            "the HALT pin reads `stopped` too, once the window shows the part alive — it is held, not mid-instruction",
            "1 instruction retired, HALT held: stopped");

        Check(CpuActivityRule.Of(retiredSomething: true, stopped: false, halted: false) == CpuActivity.Running,
            "one retired instruction and no latch is `running` — the counter alone can carry the answer",
            "1 instruction retired, no latch: running");

        Check(CpuActivityRule.Of(retiredSomething: false, stopped: false, halted: false) == CpuActivity.Stuck,
            "no instruction over the window and no latch is `stuck` — a part inside an access that never completed",
            "0 instructions, no latch: stuck");

        Check(CpuActivityRule.Of(retiredSomething: false, stopped: true, halted: false) == CpuActivity.Stuck,
            "a STOP latch does not excuse a window with no instruction — that is $e0080c before #278, exactly",
            "0 instructions, STOP held: stuck");

        Check(CpuActivityRule.Of(retiredSomething: false, stopped: false, halted: true) == CpuActivity.Stuck,
            "the HALT pin with nothing retired is `stuck` — the part has not executed since before the window",
            "0 instructions, HALT held: stuck");

        SeamText? refusal = FirstAnswer(decoded, "projection-answer", "no-such-panel");
        Check(refusal is { Error: not null },
            "a projection this seam does not answer is refused by name, never answered with a null shape",
            refusal?.Error ?? "no refusal");

        SeamText? paused = FindAnswer(decoded, 4);
        SeamText? resumed = FindAnswer(decoded, 5);
        Check(paused is { Type: SeamType.CommandAnswer, Ok: true, Name: "pause" }
              && resumed is { Type: SeamType.CommandAnswer, Ok: true, Name: "resume" },
            "both command answers keep their id and name — a page can match an answer to what it asked",
            $"{paused?.Name} {paused?.Ok}, {resumed?.Name} {resumed?.Ok}");

        SeamText? ack = FindAnswer(decoded, 7);
        Check(ack is { Type: SeamType.PostAck, Accepted: 2 },
            "the two posted events were taken and counted — the seam's input path is live from its first day",
            $"{ack?.Accepted} accepted");

        // ---- the binary half ----------------------------------------------------------------

        WireMessage? binaryMessage = decoded.FirstOrDefault(message => message.Binary);
        if (binaryMessage is not { Binary: true } binaryFrame)
        {
            Check(false, "the frame is in the session as a binary message", "no binary message");
        }
        else
        {
            FrameMessage read = FrameMessage.Decode(binaryFrame.Bytes);
            Check(read.Columns == surface.Columns && read.Rows == surface.Rows
                  && read.Frame == surface.Frame && read.FirstTick == surface.FirstTick
                  && read.Raster == surface.Raster,
                "the decoded frame names the same raster, geometry, frame and first tick",
                read.Describe());
            Check(read.Rects.SequenceEqual(frame.Rects) && read.Payload.AsSpan().SequenceEqual(frame.Payload),
                "the rect list and the payload survive byte for byte",
                $"{read.Rects.Length} rect(s), {read.Payload.Length} B");
            Check(read.Payload.Length == read.Columns * read.Rows * RgbaFormat.BytesPerPixel,
                "a full frame's payload is the whole raster in RGBA8 (§3: the picture crosses whole)",
                $"{read.Payload.Length} B for {read.Columns} × {read.Rows}");
        }

        // ---- the replay: the same requests, a fresh machine ---------------------------------

        using var replayHost = new MachineHost();
        var replayProjections = new ProjectionSource(
            replayHost, new MachineIdentity("the-st 0.1", "1040 STE", Path.GetFileName(image)));
        var replaySession = new SeamSession(replayHost, replayProjections, new CommandSet(replayHost, replayProjections, rom));
        replayHost.PowerOn(rom, FrameMonitor.Colour);

        string? replayGeometry = null;
        foreach (WireMessage request in requests)
        {
            if (request.Binary)
            {
                continue;
            }

            SeamText message = SeamCodec.Decode(request.TextOrThrow());
            if (message is { Type: SeamType.Projection, Kind: "screen-geometry" })
            {
                replayGeometry = SeamCodec.Decode(replaySession.Receive(request)[0].TextOrThrow()).Value;
            }
            else
            {
                replaySession.Receive(request);
            }
        }

        Check(replayGeometry == geometry,
            "the session replays on a fresh machine and answers the same geometry — a recorded session is a test",
            replayGeometry is null ? "no replay answer" : $"{replayGeometry.Length} chars, {(replayGeometry == geometry ? "equal" : "different")}");

        End();
        return _failures == 0 ? 0 : 1;
    }

    static void End()
    {
        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "seam PASS — the four members' messages, one binary frame, and a session that decodes without a socket"
            : $"seam FAIL — {_failures} assertion(s)");
    }

    static SeamText? FirstAnswer(ImmutableArray<WireMessage> messages, string type, string kind) =>
        messages
            .Where(message => !message.Binary)
            .Select(message => SeamCodec.Decode(message.TextOrThrow()))
            .FirstOrDefault(message => SeamText.NameOf(message.Type) == type && message.Kind == kind);

    static string? AnswerValue(ImmutableArray<WireMessage> messages, string type, string kind) =>
        FirstAnswer(messages, type, kind)?.Value;

    static SeamText? FindAnswer(ImmutableArray<WireMessage> messages, int id) =>
        messages
            .Where(message => !message.Binary)
            .Select(message => SeamCodec.Decode(message.TextOrThrow()))
            .FirstOrDefault(message => message.Id == id && message.Type is SeamType.CommandAnswer or SeamType.PostAck);

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");

        if (!condition)
        {
            _failures++;
        }
    }
}
