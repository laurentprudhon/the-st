using System.Collections.Immutable;
using System.Text.Json;
using TheST.Emulator.Host;

namespace TheST.Emulator.Seam;

/// <summary>The text messages of the seam (`design/host-layer.md` §2) — the four members and their answers.</summary>
public enum SeamType
{
    /// <summary>page → server: the page's own facts at connect — its audio rate, the extensions the socket negotiated.</summary>
    Hello,

    /// <summary>server → page: the format, the period and the raster the machine is on.</summary>
    Welcome,

    /// <summary>page → server: keyboard, pointer and joystick events, each with the instant the page sent it.</summary>
    Post,

    /// <summary>server → page: how many of a `post`'s events were taken.</summary>
    PostAck,

    /// <summary>page → server: one projection, by kind.</summary>
    Projection,

    /// <summary>server → page: that projection's JSON shape.</summary>
    ProjectionAnswer,

    /// <summary>page → server: one command, by name.</summary>
    Command,

    /// <summary>server → page: whether the command ran, and what it answered.</summary>
    CommandAnswer,

    /// <summary>server → page: the sounds the drives' mechanics made in this frame (#233's follow-up).</summary>
    DriveSound,

    /// <summary>page → server: one chunk of a disk image's bytes, as base64 (#234).</summary>
    Upload,

    /// <summary>server → page: how many bytes the spool holds, and the entry the last chunk became.</summary>
    UploadAck,

    /// <summary>server → page: a request the seam could not read.</summary>
    Error
}

/// <summary>
/// One posted input event, as the page sends it (`design/input-path.md` §6 owns what it means).
/// <para><b>One shape, five kinds</b> (<c>design/host-layer.md</c> §2.1): <c>key-down</c> and <c>key-up</c>
/// carry the character the host produced, the block its key sits in and the modifiers held — and the
/// host key's own machine <c>position</c> (#685, optional: absent from a V1 recording, where the
/// character's code point is the key's identity); <c>pointer</c> carries the motion in host pixels and
/// the two button levels; <c>stick</c> carries the pad's four switches, its trigger as one mask, and
/// **which socket it is in** (<c>port</c>, 0 or 1 — #311: the machine reads both); <c>blur</c> carries
/// nothing. <c>at</c> is the page's own number and is kept for the log — the machine stamps every event
/// with its own drained instant (ADR 0017 §4, <c>design/input-path.md</c> §7).</para>
/// </summary>
public readonly record struct SeamEvent(
    string Kind,
    string? Character,
    int Block,
    double At,
    int Button,
    int Held = 0,
    int Dx = 0,
    int Dy = 0,
    int Levels = 0,
    int Port = 1,
    int Position = -1);

/// <summary>
/// One drive sound to play, as the seam carries it (#233's follow-up): which socket, which of the six, and
/// how many tracks a seek covered — the page's sample table is keyed by the kind, the drive decides the
/// voice, and the distance is what makes a one-track step a click and a fourteen-track seek a rattle.
/// </summary>
public readonly record struct DriveSound(int Drive, string Kind, int Tracks);

/// <summary>
/// <para>One text message of the seam. It is one record with nullable members rather than a class per
/// verb, because the codec is the thing under test: H4 records a session and decodes it, and a shape
/// per verb would move the failure into the type system where the wire cannot see it.</para>
///
/// <para><b>One teachable rule: the seam carries answers as JSON text, never as typed values.</b>
/// <see cref="Value"/> is the projection's own JSON — already serialized and opaque to the transport —
/// so a new panel adds a shape and never touches this file (ADR 0020 §3's falsifier).</para>
/// </summary>
public sealed record SeamText(
    SeamType Type,
    int Id = 0,
    string? Kind = null,
    string? Name = null,
    string? Argument = null,
    bool Ok = false,
    string? Error = null,
    string? Value = null,
    string? Extensions = null,
    int AudioRate = 0,
    int Width = 0,
    int Height = 0,
    ImmutableArray<SeamEvent> Events = default,
    int Accepted = 0,
    int Acted = 0,
    int Ignored = 0,
    string? Version = null,
    string? Format = null,
    double FramePeriodMs = 0,
    string? Monitor = null,
    string? Raster = null,
    int Offset = 0,
    int Total = 0,
    string? Data = null,
    int Received = 0,
    bool Complete = false,
    string? Hash = null,
    long Bytes = 0,
    ImmutableArray<DriveSound> Sounds = default)
{
    /// <summary>The type's own name on the wire.</summary>
    public static string NameOf(SeamType type) => type switch
    {
        SeamType.Hello => "hello",
        SeamType.Welcome => "welcome",
        SeamType.Post => "post",
        SeamType.PostAck => "post-ack",
        SeamType.Projection => "projection",
        SeamType.ProjectionAnswer => "projection-answer",
        SeamType.Command => "command",
        SeamType.CommandAnswer => "command-answer",
        SeamType.Upload => "upload",
        SeamType.UploadAck => "upload-ack",
        SeamType.DriveSound => "drive-sound",
        SeamType.Error => "error",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "no wire name")
    };

    /// <summary>The type a wire name names, or <see langword="null"/> for a name this seam does not know.</summary>
    public static SeamType? TypeOf(string name) => name switch
    {
        "hello" => SeamType.Hello,
        "welcome" => SeamType.Welcome,
        "post" => SeamType.Post,
        "post-ack" => SeamType.PostAck,
        "projection" => SeamType.Projection,
        "projection-answer" => SeamType.ProjectionAnswer,
        "command" => SeamType.Command,
        "command-answer" => SeamType.CommandAnswer,
        "upload" => SeamType.Upload,
        "upload-ack" => SeamType.UploadAck,
        "drive-sound" => SeamType.DriveSound,
        "error" => SeamType.Error,
        _ => null
    };
}

/// <summary>
/// <para>The seam's text codec: one <see cref="SeamText"/> to one UTF-8 JSON object and back, with only
/// the members its type carries written (`design/host-layer.md` §2).</para>
///
/// <para>It is <see cref="JsonDocument"/> and <see cref="Utf8JsonWriter"/>, both of the BCL — no web
/// stack, no serializer attributes — so the WASM shell, which has no server in it, can read and write
/// the same messages (ADR 0020 §4).</para>
/// </summary>
public static class SeamCodec
{
    /// <summary>The message as the text frame's payload.</summary>
    public static string Encode(SeamText message)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", SeamText.NameOf(message.Type));

            switch (message.Type)
            {
                case SeamType.Hello:
                    writer.WriteNumber("id", message.Id);
                    writer.WriteNumber("audioRate", message.AudioRate);
                    writer.WriteNumber("width", message.Width);
                    writer.WriteNumber("height", message.Height);
                    writer.WriteString("extensions", message.Extensions);
                    break;

                case SeamType.Welcome:
                    writer.WriteString("version", message.Version);
                    writer.WriteString("format", message.Format);
                    writer.WriteNumber("framePeriodMs", message.FramePeriodMs);
                    writer.WriteString("monitor", message.Monitor);
                    writer.WriteString("raster", message.Raster);
                    break;

                case SeamType.Post:
                    writer.WriteNumber("id", message.Id);
                    writer.WriteStartArray("events");
                    foreach (SeamEvent posted in message.Events.IsDefault ? [] : message.Events)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("kind", posted.Kind);
                        if (posted.Character is { } character)
                        {
                            writer.WriteString("character", character);
                        }

                        if (posted.Position >= 0)
                        {
                            writer.WriteNumber("position", posted.Position);
                        }

                        writer.WriteNumber("block", posted.Block);
                        writer.WriteNumber("at", posted.At);
                        writer.WriteNumber("button", posted.Button);
                        writer.WriteNumber("held", posted.Held);
                        writer.WriteNumber("dx", posted.Dx);
                        writer.WriteNumber("dy", posted.Dy);
                        writer.WriteNumber("levels", posted.Levels);
                        writer.WriteNumber("port", posted.Port);
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                    break;

                case SeamType.PostAck:
                    writer.WriteNumber("id", message.Id);
                    writer.WriteNumber("accepted", message.Accepted);
                    writer.WriteNumber("acted", message.Acted);
                    writer.WriteNumber("ignored", message.Ignored);
                    break;

                case SeamType.Projection:
                case SeamType.ProjectionAnswer:
                    writer.WriteNumber("id", message.Id);
                    writer.WriteString("kind", message.Kind);
                    // A projection that takes an argument (debug-mem's window) carries it; a request
                    // without one encodes exactly as before (#431).
                    if (message.Type == SeamType.Projection && message.Argument is { } projectionArgument)
                    {
                        writer.WriteString("arg", projectionArgument);
                    }

                    if (message.Type == SeamType.ProjectionAnswer)
                    {
                        if (message.Error is { } refusal)
                        {
                            writer.WriteString("error", refusal);
                        }

                        writer.WritePropertyName("value");
                        if (message.Value is { } value)
                        {
                            using var document = JsonDocument.Parse(value);
                            document.RootElement.WriteTo(writer);
                        }
                        else
                        {
                            writer.WriteNullValue();
                        }
                    }

                    break;

                case SeamType.Command:
                    writer.WriteNumber("id", message.Id);
                    writer.WriteString("name", message.Name);
                    if (message.Argument is { } argument)
                    {
                        writer.WriteString("arg", argument);
                    }

                    break;

                case SeamType.CommandAnswer:
                    writer.WriteNumber("id", message.Id);
                    writer.WriteString("name", message.Name);
                    writer.WriteBoolean("ok", message.Ok);
                    if (message.Error is { } error)
                    {
                        writer.WriteString("error", error);
                    }

                    if (message.Value is { } answer)
                    {
                        writer.WritePropertyName("value");
                        using var document = JsonDocument.Parse(answer);
                        document.RootElement.WriteTo(writer);
                    }

                    break;

                case SeamType.Upload:
                    writer.WriteNumber("id", message.Id);
                    writer.WriteString("name", message.Name);
                    writer.WriteNumber("offset", message.Offset);
                    writer.WriteNumber("total", message.Total);
                    writer.WriteString("data", message.Data);
                    break;

                case SeamType.UploadAck:
                    writer.WriteNumber("id", message.Id);
                    writer.WriteNumber("received", message.Received);
                    writer.WriteBoolean("complete", message.Complete);
                    if (message.Error is { } uploadError)
                    {
                        writer.WriteString("error", uploadError);
                    }

                    if (message.Hash is { } hash)
                    {
                        writer.WriteStartObject("entry");
                        writer.WriteString("hash", hash);
                        writer.WriteNumber("bytes", message.Bytes);
                        writer.WriteString("format", message.Format);
                        writer.WriteString("name", message.Name);
                        writer.WriteEndObject();
                    }

                    break;

                case SeamType.DriveSound:
                    writer.WriteStartArray("sounds");
                    foreach (DriveSound sound in message.Sounds.IsDefault ? [] : message.Sounds)
                    {
                        writer.WriteStartObject();
                        writer.WriteNumber("drive", sound.Drive);
                        writer.WriteString("kind", sound.Kind);
                        writer.WriteNumber("tracks", sound.Tracks);
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                    break;

                case SeamType.Error:
                    writer.WriteString("error", message.Error);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(message), message.Type, "no wire shape");
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// The message <paramref name="json"/> carries, or a <see cref="FormatException"/> naming what the
    /// reader could not take. An unknown <c>type</c> is an error, not a silent drop: a page and a server
    /// that disagree about the protocol must say so.
    /// </summary>
    public static SeamText Decode(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("a seam message is a JSON object");
        }

        string name = root.TryGetProperty("type", out JsonElement typeElement) && typeElement.ValueKind == JsonValueKind.String
            ? typeElement.GetString()!
            : throw new FormatException("a seam message carries a 'type'");
        SeamType type = SeamText.TypeOf(name)
            ?? throw new FormatException($"unknown seam message '{name}'");

        return type switch
        {
            SeamType.Hello => new SeamText(
                type,
                Id: Int(root, "id"),
                AudioRate: Int(root, "audioRate"),
                Width: Int(root, "width"),
                Height: Int(root, "height"),
                Extensions: Text(root, "extensions")),

            SeamType.Welcome => new SeamText(
                type,
                Version: Text(root, "version"),
                Format: Text(root, "format"),
                FramePeriodMs: Number(root, "framePeriodMs"),
                Monitor: Text(root, "monitor"),
                Raster: Text(root, "raster")),

            SeamType.Post => DecodePost(root),

            SeamType.PostAck => new SeamText(
                type,
                Id: Int(root, "id"),
                Accepted: Int(root, "accepted"),
                Acted: Int(root, "acted"),
                Ignored: Int(root, "ignored")),

            SeamType.Projection => new SeamText(
                type, Id: Int(root, "id"), Kind: Text(root, "kind"), Argument: Text(root, "arg")),

            SeamType.ProjectionAnswer => new SeamText(
                type,
                Id: Int(root, "id"),
                Kind: Text(root, "kind"),
                Error: Text(root, "error"),
                Value: root.TryGetProperty("value", out JsonElement answer) ? answer.GetRawText() : null),

            SeamType.Command => new SeamText(
                type,
                Id: Int(root, "id"),
                Name: Text(root, "name"),
                Argument: Text(root, "arg")),

            SeamType.CommandAnswer => new SeamText(
                type,
                Id: Int(root, "id"),
                Name: Text(root, "name"),
                Ok: root.TryGetProperty("ok", out JsonElement ok) && ok.ValueKind == JsonValueKind.True,
                Error: Text(root, "error"),
                Value: root.TryGetProperty("value", out JsonElement value) && value.ValueKind != JsonValueKind.Null
                    ? value.GetRawText()
                    : null),

            SeamType.Upload => new SeamText(
                type,
                Id: Int(root, "id"),
                Name: Text(root, "name"),
                Offset: Int(root, "offset"),
                Total: Int(root, "total"),
                Data: Text(root, "data")),

            SeamType.UploadAck => DecodeUploadAck(root),

            SeamType.DriveSound => DecodeDriveSounds(root),

            SeamType.Error => new SeamText(type, Error: Text(root, "error")),

            _ => throw new FormatException($"no shape for '{name}'")
        };
    }

    static SeamText DecodeUploadAck(JsonElement root)
    {
        string? hash = null, format = null, name = null;
        long bytes = 0;
        if (root.TryGetProperty("entry", out JsonElement entry) && entry.ValueKind == JsonValueKind.Object)
        {
            hash = Text(entry, "hash");
            format = Text(entry, "format");
            name = Text(entry, "name");
            bytes = entry.TryGetProperty("bytes", out JsonElement size) && size.ValueKind == JsonValueKind.Number
                ? size.GetInt64()
                : 0;
        }

        return new SeamText(
            SeamType.UploadAck,
            Id: Int(root, "id"),
            Received: Int(root, "received"),
            Complete: root.TryGetProperty("complete", out JsonElement complete) && complete.ValueKind == JsonValueKind.True,
            Error: Text(root, "error"),
            Hash: hash,
            Bytes: bytes,
            Format: format,
            Name: name);
    }

    static SeamText DecodeDriveSounds(JsonElement root)
    {
        var sounds = ImmutableArray.CreateBuilder<DriveSound>();
        if (root.TryGetProperty("sounds", out JsonElement array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in array.EnumerateArray())
            {
                sounds.Add(new DriveSound(
                    Drive: Int(item, "drive"),
                    Kind: Text(item, "kind") ?? "?",
                    Tracks: Int(item, "tracks")));
            }
        }

        return new SeamText(SeamType.DriveSound, Sounds: sounds.ToImmutable());
    }

    static SeamText DecodePost(JsonElement root)
    {
        var events = ImmutableArray.CreateBuilder<SeamEvent>();
        if (root.TryGetProperty("events", out JsonElement array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in array.EnumerateArray())
            {
                events.Add(new SeamEvent(
                    Kind: Text(item, "kind") ?? "?",
                    Character: Text(item, "character"),
                    Block: Int(item, "block"),
                    At: Number(item, "at"),
                    Button: Int(item, "button"),
                    Held: Int(item, "held"),
                    Dx: Int(item, "dx"),
                    Dy: Int(item, "dy"),
                    Levels: Int(item, "levels"),
                    // #311: the socket the pad is in. Absent names port 1 — the one socket this seam
                    // carried before the page learned to send it, so an old recording replays unmoved.
                    Port: item.TryGetProperty("port", out JsonElement port) && port.ValueKind == JsonValueKind.Number
                        ? port.GetInt32()
                        : 1,
                    // #685: the host key's own machine position. Absent in a V1 recording, where the
                    // character's code point is the only identity the wire carries (the Port default's
                    // precedent: an old post replays as it did).
                    Position: item.TryGetProperty("position", out JsonElement position) && position.ValueKind == JsonValueKind.Number
                        ? position.GetInt32()
                        : -1));
            }
        }

        return new SeamText(SeamType.Post, Id: Int(root, "id"), Events: events.ToImmutable());
    }

    static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    static int Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : 0;

    static double Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : 0;
}

/// <summary>One message on a transport: a text frame's payload or a binary one's.</summary>
public readonly record struct WireMessage(bool Binary, byte[] Bytes)
{
    /// <summary>A text message, encoded.</summary>
    public static WireMessage Text(SeamText message) =>
        new(false, System.Text.Encoding.UTF8.GetBytes(SeamCodec.Encode(message)));

    /// <summary>A binary frame message, encoded.</summary>
    public static WireMessage Frame(FrameMessage message) => new(true, message.Encode());

    /// <summary>The text this message carries — only for a text frame.</summary>
    public string TextOrThrow() => Binary
        ? throw new InvalidOperationException("a binary message is not text")
        : System.Text.Encoding.UTF8.GetString(Bytes);
}

/// <summary>
/// <para>A recorded session, with no socket in it: the seam's H4 witness (`design/validation.md` §5a). Each
/// message is a kind byte (<c>T</c> or <c>B</c>), a little-endian 32-bit length, and the payload — so one
/// file carries a whole session's text and binary half, and decoding it is the same code the shells run.</para>
///
/// <para>This is not the transport. `permessage-deflate` is the socket's (§3); a transcript is what two
/// runs of one session are compared by.</para>
/// </summary>
public static class SeamTranscript
{
    const byte TextKind = (byte)'T';
    const byte BinaryKind = (byte)'B';

    /// <summary>The session as bytes.</summary>
    public static byte[] Record(IEnumerable<WireMessage> messages)
    {
        var bytes = new List<byte>(256);
        Span<byte> length = stackalloc byte[4];
        foreach (WireMessage message in messages)
        {
            bytes.Add(message.Binary ? BinaryKind : TextKind);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(length, (uint)message.Bytes.Length);
            bytes.AddRange(length.ToArray());
            bytes.AddRange(message.Bytes);
        }

        return [.. bytes];
    }

    /// <summary>The messages <paramref name="transcript"/> carries, in order.</summary>
    public static ImmutableArray<WireMessage> Decode(ReadOnlySpan<byte> transcript)
    {
        var messages = ImmutableArray.CreateBuilder<WireMessage>();
        int at = 0;
        while (at < transcript.Length)
        {
            byte kind = transcript[at];
            if (kind != TextKind && kind != BinaryKind)
            {
                throw new InvalidDataException($"transcript byte {at} is neither 'T' nor 'B' ({kind})");
            }

            if (at + 5 > transcript.Length)
            {
                throw new InvalidDataException($"transcript ends inside a length at byte {at}");
            }

            int length = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(transcript[(at + 1)..]);
            int from = at + 5;
            if (from + length > transcript.Length)
            {
                throw new InvalidDataException(
                    $"transcript message at {at} claims {length} bytes, {transcript.Length - from} remain");
            }

            messages.Add(new WireMessage(kind == BinaryKind, transcript.Slice(from, length).ToArray()));
            at = from + length;
        }

        return messages.ToImmutable();
    }
}
