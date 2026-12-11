using System.Collections.Immutable;
using TheST.Emulator.Host;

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

    public SeamSession(MachineHost host, ProjectionSource projections, CommandSet commands)
    {
        _host = host;
        _projections = projections;
        _commands = commands;
    }

    /// <summary>Whether the page has said hello — the geometry is answered from its own drawing area.</summary>
    public bool Greeted { get; private set; }

    /// <summary>The extensions the page's socket reported at hello, or the empty string.</summary>
    public string Extensions { get; private set; } = "";

    /// <summary>The audio rate the page's context runs at — 44 100 or 48 000, #233's input (§7).</summary>
    public int AudioRate { get; private set; }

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
            _ => [WireMessage.Text(new SeamText(SeamType.Error, Error: $"'{SeamText.NameOf(request.Type)}' is the server's, not the page's"))]
        };
    }

    ImmutableArray<WireMessage> Hello(SeamText hello)
    {
        Greeted = true;
        Extensions = hello.Extensions ?? "";
        AudioRate = hello.AudioRate;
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
    /// The page's input, taken and counted. #232 wires the events into `Controllers.Post`; until it lands
    /// the seam accepts them and says how many, so the page's own path is measured from its first day.
    /// </summary>
    ImmutableArray<WireMessage> Post(SeamText post) =>
        [WireMessage.Text(new SeamText(SeamType.PostAck, Id: post.Id, Accepted: post.Events.IsDefault ? 0 : post.Events.Length))];

    ImmutableArray<WireMessage> Projection(SeamText request)
    {
        string kind = request.Kind ?? "";
        string? value = _projections.Answer(kind);
        if (value is null)
        {
            return
            [
                WireMessage.Text(new SeamText(
                    SeamType.ProjectionAnswer, Id: request.Id, Kind: kind,
                    Error: $"'{kind}' is not a projection this seam answers"))
            ];
        }

        return [WireMessage.Text(new SeamText(SeamType.ProjectionAnswer, Id: request.Id, Kind: kind, Value: value))];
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
