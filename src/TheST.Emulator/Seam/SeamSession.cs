using System.Collections.Immutable;
using TheST.Emulator.Host;
using TheST.Emulator.Input;
using TheST.Emulator.Media;

namespace TheST.Emulator.Seam;

/// <summary>
/// <para>The seam without a socket: one received message in, the answers out (`design/host-layer.md` §2).
/// Both shells drive this class — `TheST.Host` over the WebSocket, and the WASM shim over exported
/// functions — which is why it lives in the Emulator and why H4 can record a session and decode it
/// headlessly.</para>
///
/// <para><b>One teachable rule: the shell decides nothing.</b> A message's meaning, its answer's shape and
/// the machine's reaction are all here; the shell owns the socket, the token and the page's files (ADR 0020
/// §4). A shell that grew an <c>if</c> about a projection would be a second implementation of the seam.</para>
/// </summary>
public sealed class SeamSession
{
    readonly MachineHost _host;
    readonly ProjectionSource _projections;
    readonly CommandSet _commands;
    readonly SpoolStore? _spool;

    /// <summary>The pointer's carried fractions, one an axis — the session's, because they span events.</summary>
    readonly PointerAccumulator _pointer = new();

    /// <summary>The scale the carried fractions belong to; a zoom or mode change resets them.</summary>
    PointerScale? _pointerScale;

    /// <summary>
    /// One full pass of the machine's matrix scan — the chip's own column period over its fifteen
    /// columns. A stroke's bytes are offered one pass apart (#685): the scan reports simultaneous cell
    /// changes in its phase order (`design/input-path.md` §7's measurement), so a Shift break and the
    /// make it qualifies must not land on the same instant or the guest reads the character by luck.
    /// </summary>
    static readonly long SwitchSpacing =
        TheST.Machine.Chips.Controllers.ColumnTicks * TheST.Machine.Chips.Controllers.Columns;

    /// <summary>The next instant a switch of this session is offered, and the machine clock last seen.</summary>
    long _switchAt;
    long _switchSeen;

    public SeamSession(MachineHost host, ProjectionSource projections, CommandSet commands, SpoolStore? spool = null)
    {
        _host = host;
        _projections = projections;
        _commands = commands;
        _spool = spool ?? commands.Spool;
    }

    /// <summary>The machine, for the four acting paths below; null when the machine is off.</summary>
    TheST.Machine.Machine Machine => _host.Machine!;

    /// <summary>Whether the page has said hello — the geometry is answered from its own drawing area.</summary>
    public bool Greeted { get; private set; }

    /// <summary>The extensions the page's socket reported at hello, or the empty string.</summary>
    public string Extensions { get; private set; } = "";

    /// <summary>The audio rate the page's context runs at — 44 100 or 48 000, #233's input (§7).</summary>
    public int AudioRate { get; private set; }

    /// <summary>
    /// Whether a <c>hello</c> has arrived since the pump last looked (#315). **A hello is the page saying
    /// "treat me as new"**, and a new connection's first frame is a full raster — so a page that could not
    /// paint a message says hello again on the same socket and the next message carries the whole picture,
    /// instead of the page sitting one frame behind for ever. One flag, cleared by the reader: the pump
    /// asks once per hello, and the page's own <c>askResync</c> holds back a second request while one is
    /// outstanding, so a systematic fault cannot turn into a loop of full rasters.
    /// </summary>
    public bool TakeResync()
    {
        return Interlocked.Exchange(ref _resync, 0) == 1;
    }

    int _resync;

    /// <summary>
    /// The answers one received message earns. A binary message earns none (the seam has no page → server
    /// frame), and an unreadable text message earns one <see cref="SeamType.Error"/> naming what failed.
    /// </summary>
    public ImmutableArray<WireMessage> Receive(WireMessage message)
    {
        if (message.Binary)
        {
            return [WireMessage.Text(new SeamText(SeamType.Error, Error: "the seam has no binary page → server message"))];
        }

        SeamText request;
        try
        {
            request = SeamCodec.Decode(message.TextOrThrow());
        }
        catch (Exception failure) when (failure is FormatException or System.Text.Json.JsonException)
        {
            return [WireMessage.Text(new SeamText(SeamType.Error, Error: failure.Message))];
        }

        return request.Type switch
        {
            SeamType.Hello => Hello(request),
            SeamType.Post => Post(request),
            SeamType.Projection => Projection(request),
            SeamType.Command => Command(request),
            SeamType.Upload => Upload(request),
            _ => [WireMessage.Text(new SeamText(SeamType.Error, Error: $"'{SeamText.NameOf(request.Type)}' is the server's, not the page's"))]
        };
    }

    ImmutableArray<WireMessage> Hello(SeamText hello)
    {
        Greeted = true;
        Extensions = hello.Extensions ?? "";
        AudioRate = hello.AudioRate;

        // A hello is also the page's request for a full raster (#315): the pump reads this flag before it
        // encodes, so a page that could not paint a message gets the whole picture on the next frame.
        Interlocked.Exchange(ref _resync, 1);

        if (hello.Width > 0)
        {
            _projections.AvailableWidth = hello.Width;
        }

        if (hello.Height > 0)
        {
            _projections.AvailableHeight = hello.Height;
        }

        return
        [
            WireMessage.Text(new SeamText(
                SeamType.Welcome,
                Version: _projections.Identity.Emulator,
                Format: RgbaFormat.Name,
                FramePeriodMs: Math.Round(_host.FramePeriodMs, 4),
                Monitor: MachineIdentity.MonitorName(_host.Monitor),
                Raster: MachineIdentity.RasterName(_host.Raster)))
        ];
    }

    /// <summary>
    /// <para>The page's input, taken and <b>acted on</b>: a character becomes the make and break bytes its
    /// image's table asks for (<see cref="KeyResolver"/>), the pointer's motion becomes counts at §5's
    /// per-mode scale with the fraction carried, the pad's switches become the chip's stick seam, and a
    /// lost focus releases every key the host is holding.</para>
    ///
    /// <para><b>One teachable rule: the seam is where a host gesture becomes a machine event, and the
    /// machine owns the instant.</b> Every call below is stamped with <see cref="MachineHost.MachineTime"/>
    /// — the machine's own drained clock — never with the page's <c>at</c>: a record that carries a host
    /// clock moves between two runs of the same session (ADR 0017 §4.5, `design/input-path.md` §7). The
    /// page's number is kept in the event and read by nobody.</para>
    ///
    /// <para>The answer names three counts, because "taken" and "reached the machine" are different
    /// claims: <c>accepted</c> is how many events the seam understood, <c>acted</c> how many changed the
    /// machine, <c>ignored</c> the rest — a key posted to a session with no image table, a pointer with no
    /// mouse plugged in, a pad whose socket the chip cannot report.</para>
    /// </summary>
    ImmutableArray<WireMessage> Post(SeamText post)
    {
        ImmutableArray<SeamEvent> events = post.Events.IsDefault ? [] : post.Events;
        int accepted = 0, acted = 0, ignored = 0;

        foreach (SeamEvent posted in events)
        {
            if (posted.Kind is not ("key-down" or "key-up" or "pointer" or "stick" or "blur"))
            {
                ignored++;
                continue;
            }

            accepted++;
            if (Act(posted))
            {
                acted++;
            }
            else
            {
                ignored++;
            }
        }

        return
        [
            WireMessage.Text(new SeamText(
                SeamType.PostAck,
                Id: post.Id,
                Accepted: accepted,
                Acted: acted,
                Ignored: ignored))
        ];
    }

    /// <summary>One event, as the machine sees it; answers whether it reached a part.</summary>
    bool Act(in SeamEvent posted)
    {
        if (_host.Machine is null)
        {
            return false;
        }

        return posted.Kind switch
        {
            "key-down" => Key(posted, down: true),
            "key-up" => Key(posted, down: false),
            "pointer" => Pointer(posted),
            "stick" => Stick(posted),
            "blur" => Blur(),
            _ => false
        };
    }

    /// <summary>
    /// <para>A keystroke: the character the host produced goes through the image's own table, and every
    /// byte the resolver answers is a machine switch — below <c>$80</c> a make, at or above it a break (the
    /// resolver's own polarity, `design/input-path.md` §6 step 5).</para>
    /// <para>
    /// The stroke carries the <b>host key's own position</b> (#685) — the page reads it from the keyboard
    /// table it draws — and the pending wrappers are keyed by it: a release matches the make of the same
    /// key even when the character the browser resolved changed with a modifier mid-stroke. A stroke with
    /// no character (a modifier, an arrow) goes by that position, Shift passing through untouched, so the
    /// machine's Shift tracks the host's own Shift key (ADR 0017 §3.3's closing paragraph). A V1
    /// <c>post</c> carries no position: the resolver then pairs by the character's code point, as it did.
    /// </para>
    /// </summary>
    bool Key(in SeamEvent posted, bool down)
    {
        KeyResolver? resolver = _projections.Keyboard;
        if (resolver is null)
        {
            return false;
        }

        int character = 0;
        if (posted.Character is { Length: > 0 } text)
        {
            try
            {
                character = char.ConvertToUtf32(text, 0);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        int position = posted.Position;
        if (character == 0 && position < 0)
        {
            return false;
        }

        var stroke = new KeyStroke(
            Character: character,
            Block: posted.Block == 1 ? KeyBlock.Keypad : KeyBlock.Main,
            Position: position,
            Held: (HeldModifiers)posted.Held);

        Span<byte> bytes = stackalloc byte[KeyResolver.MaxPressBytes];
        int count = down ? resolver.Press(stroke, bytes) : resolver.Release(stroke, bytes);
        if (count == 0)
        {
            return false;
        }

        PostSwitches(bytes, count);
        return true;
    }

    /// <summary>
    /// Offers the resolver's bytes to the machine's keyboard cells in their own order (#685): one scan
    /// pass apart (the chip's own column period × fifteen columns), so the scan cannot report a later
    /// switch of the stroke ahead of an earlier one; the cursor never runs behind the machine's drained
    /// clock and never goes backwards, so the chip's queue stays in arrival order.
    /// </summary>
    void PostSwitches(ReadOnlySpan<byte> bytes, int count)
    {
        long now = _host.MachineTime;
        if (now < _switchSeen)
        {
            _switchAt = now;   // a restarted machine's clock starts again at zero
        }

        _switchSeen = now;
        if (_switchAt < now)
        {
            _switchAt = now;
        }

        for (int index = 0; index < count; index++)
        {
            byte value = bytes[index];
            long instant = _switchAt;
            _switchAt += SwitchSpacing;
            if (value < 0x80)
            {
                Machine.Controllers.Press(value, instant);
            }
            else
            {
                Machine.Controllers.Release((byte)(value & 0x7F), instant);
            }
        }
    }

    /// <summary>
    /// The pointer: the page's motion is in <b>host pixels</b>, the machine's mouse counts an emulated
    /// pixel each, and §5's scale says how many host pixels one of those is on the Display rectangle at
    /// this mode, on this tube, at this zoom — low res 2Z × 2.4215Z, medium Z × 2.4215Z (colour),
    /// mono Z × 1.108Z (SM124). The remainder is carried per axis (ADR 0017 §3.4's amendment: at ×4 a
    /// quarter count is the normal case, and rounding it away makes slow motion disappear); a zoom or
    /// mode change starts the carry at zero, because a new scale is not a rounding debt
    /// (`PointerAccumulator.Reset`). Nothing is posted while the mouse is unplugged — port 0's stick
    /// has no encoder, and capture stops (§6, ADR 0017 §3.7's amendment).
    /// </summary>
    bool Pointer(in SeamEvent posted)
    {
        if (!_commands.MousePlugged)
        {
            return false;
        }

        ScreenWindow window = _projections.Window;
        PointerScale scale = PointerScale.Of(_host.Mode, window.Monitor, window.Zoom);
        if (_pointerScale != scale)
        {
            _pointer.Reset();
            _pointerScale = scale;
        }

        (int dx, int dy) = _pointer.Take(posted.Dx, posted.Dy, scale);
        Machine.Controllers.Move(
            dx, dy,
            left: (posted.Button & 0x02) != 0,
            right: (posted.Button & 0x01) != 0,
            instant: _host.MachineTime);
        return true;
    }

    /// <summary>
    /// <para>The pad: four switches and the trigger, as the socket the page names says (#311). The event
    /// carries its socket (<c>port</c>), and the chip's <c>Stick</c> takes a port — so the record a pad
    /// produces is the socket it is plugged into, <c>$FE</c> for port 0 and <c>$FF</c> for port 1.</para>
    /// <para>A socket the seam does not call <c>joystick</c> has no pad to report: the events are counted
    /// as ignored, never sent to a port that holds something else.</para>
    /// </summary>
    bool Stick(in SeamEvent posted)
    {
        if (posted.Port is not (0 or 1) || !_commands.HoldsPad(posted.Port))
        {
            return false;
        }

        Machine.Controllers.Stick(
            posted.Port,
            up: (posted.Levels & 0x01) != 0,
            down: (posted.Levels & 0x02) != 0,
            left: (posted.Levels & 0x04) != 0,
            right: (posted.Levels & 0x08) != 0,
            trigger: (posted.Levels & 0x80) != 0,
            instant: _host.MachineTime);
        return true;
    }

    /// <summary>
    /// The host lost focus: every key it has pressed gets its break and every wrapper its restore
    /// (<see cref="KeyResolver.ReleaseAll"/>), so nothing is left latched on the machine (ADR 0017 §3.3's
    /// last rule). The resolver is asked whatever the state, because the pending list is its own.
    /// </summary>
    bool Blur()
    {
        KeyResolver? resolver = _projections.Keyboard;
        if (resolver is null)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[KeyResolver.MaxReleaseAllBytes];
        int count = resolver.ReleaseAll(bytes);
        if (count > 0)
        {
            PostSwitches(bytes, count);
        }

        return count > 0;
    }

    ImmutableArray<WireMessage> Projection(SeamText request)
    {
        string kind = request.Kind ?? "";
        if (!_projections.TryAnswer(kind, request.Argument, out string? value, out string? error) || value is null)
        {
            return
            [
                WireMessage.Text(new SeamText(
                    SeamType.ProjectionAnswer, Id: request.Id, Kind: kind,
                    Error: error ?? $"'{kind}' is not a projection this seam answers"))
            ];
        }

        return [WireMessage.Text(new SeamText(SeamType.ProjectionAnswer, Id: request.Id, Kind: kind, Value: value))];
    }

    /// <summary>
    /// One chunk of an upload (`design/host-layer.md` §9, #234): the seam's one insert path, because the
    /// WASM build has no filesystem. The bytes are base64 in a text message — the seam has no page →
    /// server binary message, and breaking that rule to save a quarter of a 720 KiB transfer is the
    /// exception a later panel extends into a second protocol. Every answer is an <c>upload-ack</c>; a
    /// refusal is an ack carrying the sentence, never a dropped message.
    /// </summary>
    ImmutableArray<WireMessage> Upload(SeamText request)
    {
        if (_spool is null)
        {
            return
            [
                WireMessage.Text(new SeamText(
                    SeamType.UploadAck, Id: request.Id,
                    Error: "upload: this seam has no store"))
            ];
        }

        UploadAnswer answer = _spool.Accept(
            request.Id, request.Name, request.Offset, request.Total, request.Data);

        return
        [
            WireMessage.Text(new SeamText(
                SeamType.UploadAck,
                Id: answer.Id,
                Received: answer.Received,
                Complete: answer.Complete,
                Error: answer.Error,
                Hash: answer.Entry?.Id,
                Bytes: answer.Entry?.Bytes ?? 0,
                Format: answer.Entry?.Format,
                Name: answer.Entry?.Name))
        ];
    }

    ImmutableArray<WireMessage> Command(SeamText request)
    {
        string name = request.Name ?? "";
        CommandResult result = _commands.Run(name, request.Argument);
        return
        [
            WireMessage.Text(new SeamText(
                SeamType.CommandAnswer,
                Id: request.Id,
                Name: name,
                Ok: result.Ok,
                Value: result.Value,
                Error: result.Error))
        ];
    }
}
