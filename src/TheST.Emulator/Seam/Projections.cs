using System.Buffers;
using System.Collections.Immutable;
using System.Text.Json;
using TheST.Emulator.Host;
using TheST.Emulator.Input;
using TheST.Emulator.View;

namespace TheST.Emulator.Seam;

/// <summary>What the machine is, for the status bar and the identity panel (`design/host-layer.md` §8).</summary>
public sealed record MachineIdentity(string Emulator, string Model, string Image)
{
    /// <summary>The colour tube's name, as the identity and the geometry report it.</summary>
    public static string MonitorName(FrameMonitor monitor) => monitor == FrameMonitor.Mono ? "mono" : "colour";

    /// <summary>The raster's name, on the wire and in every projection.</summary>
    public static string RasterName(FrameRaster raster) => raster == FrameRaster.Mono ? "mono" : "colour";
}

/// <summary>
/// <para>The pulled half of the seam: every panel is a pure function of one machine instant, its own JSON
/// shape, its own headless check (ADR 0020 §3). V1's five are <c>design/host-layer.md</c> §2's:
/// <c>screen-geometry</c>, <c>drive-views</c>, <c>status</c>, <c>keyboard-table</c> and
/// <c>machine-identity</c>.</para>
///
/// <para><b>One teachable rule: a projection never mutates the machine and never reads a clock.</b> It is
/// asked at an instant (`FrameSnapshot`, `MachineTime`) and answers from that instant — calling it twice
/// answers twice the same, and an answer never depends on how often it is called.</para>
/// </summary>
public sealed class ProjectionSource
{
    readonly MachineHost _host;

    public ProjectionSource(MachineHost host, MachineIdentity identity)
    {
        _host = host;
        Identity = identity;
        AvailableWidth = 1280;
        AvailableHeight = 720;
    }

    /// <summary>The emulator's three names — the status bar's left-hand cells.</summary>
    public MachineIdentity Identity { get; }

    /// <summary>The page's drawing area, in device pixels — the geometry's "available space" (§5.3).</summary>
    public int AvailableWidth { get; set; }

    /// <summary>The page's drawing area's height.</summary>
    public int AvailableHeight { get; set; }

    /// <summary>The image's keyboard table, once #232's shell wires it; <see langword="null"/> until then.</summary>
    public KeyResolver? Keyboard { get; set; }

    /// <summary>The kinds this seam answers, in the order the page asks for them.</summary>
    public static ImmutableArray<string> Kinds { get; } =
        ["screen-geometry", "machine-identity", "status", "drive-views", "keyboard-table"];

    /// <summary>
    /// The projection's JSON, or <see langword="null"/> when the kind is not one this seam knows — the
    /// caller answers an error naming the kind.
    /// </summary>
    public string? Answer(string kind) => kind switch
    {
        "screen-geometry" => ScreenGeometryJson(),
        "machine-identity" => IdentityJson(),
        "status" => StatusJson(),
        "drive-views" => DriveViewsJson(),
        "keyboard-table" => KeyboardJson(),
        _ => null
    };

    /// <summary>§5 as JSON: the crop, the window, the repeat, the zoom and the space they were chosen in.</summary>
    public string ScreenGeometryJson()
    {
        ScreenWindow window = ScreenGeometry.For(
            _host.Raster, _host.Monitor, AvailableWidth, AvailableHeight);

        return Write(writer =>
        {
            writer.WriteString("raster", MachineIdentity.RasterName(window.Raster));
            writer.WriteString("monitor", MachineIdentity.MonitorName(window.Monitor));
            writer.WriteNumber("rowRepeat", window.RowRepeat);
            writer.WriteNumber("sourceColumns", window.SourceColumns);
            writer.WriteNumber("sourceRows", window.SourceRows);

            writer.WriteStartObject("source");
            writer.WriteNumber("x", window.SourceX);
            writer.WriteNumber("y", window.SourceY);
            writer.WriteNumber("width", window.SourceWidth);
            writer.WriteNumber("height", window.SourceHeight);
            writer.WriteEndObject();

            writer.WriteStartObject("window");
            writer.WriteNumber("x", window.WindowX);
            writer.WriteNumber("y", window.WindowY);
            writer.WriteNumber("width", window.WindowWidth);
            writer.WriteNumber("height", window.WindowHeight);
            writer.WriteEndObject();

            writer.WriteStartObject("border");
            writer.WriteNumber("x", window.BorderX);
            writer.WriteNumber("y", window.BorderY);
            writer.WriteEndObject();

            writer.WriteNumber("zoom", window.Zoom);

            writer.WriteStartObject("device");
            writer.WriteNumber("width", window.DeviceWidth);
            writer.WriteNumber("height", window.DeviceHeight);
            writer.WriteEndObject();

            writer.WriteStartObject("available");
            writer.WriteNumber("width", window.AvailableWidth);
            writer.WriteNumber("height", window.AvailableHeight);
            writer.WriteNumber("slackX", window.SlackX);
            writer.WriteNumber("slackY", window.SlackY);
            writer.WriteEndObject();
        });
    }

    /// <summary>The emulator, the model, the image and the tube — the page's static cells.</summary>
    public string IdentityJson() => Write(writer =>
    {
        writer.WriteString("emulator", Identity.Emulator);
        writer.WriteString("model", Identity.Model);
        writer.WriteString("image", Identity.Image);
        writer.WriteString("monitor", MachineIdentity.MonitorName(_host.Monitor));
        writer.WriteString("format", RgbaFormat.Name);
        writer.WriteNumber("framePeriodMs", Math.Round(_host.FramePeriodMs, 4));
    });

    /// <summary>
    /// §4's live numbers: power, pause, the backend's own frame time against the period, the mailbox's two
    /// counters and the machine's clock. Every number is the host's measurement, never the page's.
    /// </summary>
    public string StatusJson()
    {
        FrameSnapshot? snapshot = _host.Snapshot;
        return Write(writer =>
        {
            writer.WriteString("power", _host.IsPoweredOn ? "on" : "off");
            writer.WriteBoolean("paused", _host.IsPaused);
            writer.WriteString("monitor", MachineIdentity.MonitorName(_host.Monitor));
            writer.WriteString("raster", MachineIdentity.RasterName(_host.Raster));
            writer.WriteNumber("framePeriodMs", Math.Round(_host.FramePeriodMs, 4));
            writer.WriteNumber("frameMs", Math.Round(snapshot is null ? 0 : LastFrameMs ?? 0, 3));
            writer.WriteNumber("machineTime", _host.MachineTime);
            writer.WriteNumber("frames", _host.FramesRun);
            writer.WriteNumber("instructions", _host.Instructions);
            writer.WriteNumber("published", _host.Mailbox.Published);
            writer.WriteNumber("dropped", _host.Mailbox.Replaced);
            writer.WriteNumber("pictureFrame", snapshot?.Picture?.Frames ?? 0);
            writer.WriteString("format", RgbaFormat.Name);
            writer.WriteString("version", Identity.Emulator);
        });
    }

    /// <summary>
    /// V1's two drive selectors (`design/host-layer.md` §6, §8): each drive's activity and the image in it.
    /// The face, the strip and the badges are the V2 panel's (`design/host-layer.md` §11) and come from the
    /// same <see cref="DriveViewProjection"/> when that panel lands (#234).
    /// </summary>
    public string DriveViewsJson()
    {
        var machine = _host.Machine;
        return Write(writer =>
        {
            writer.WriteStartArray("drives");
            for (int index = 0; index < 2; index++)
            {
                writer.WriteStartObject();
                writer.WriteNumber("index", index);
                if (machine is null)
                {
                    writer.WriteBoolean("present", false);
                    writer.WriteString("activity", "off");
                    writer.WriteEndObject();
                    continue;
                }

                DriveView view = DriveViewProjection.Of(machine.Disk.Drive(index).View(machine.Engine.MachineTime));
                writer.WriteBoolean("present", view.Sample.Present);
                writer.WriteBoolean("writeProtected", view.Sample.WriteProtected);
                writer.WriteBoolean("motorOn", view.Sample.MotorOn);
                writer.WriteNumber("track", view.Sample.Track);
                writer.WriteNumber("side", view.Sample.Side);
                writer.WriteNumber("rpm", view.Sample.Rpm);
                writer.WriteString("activity", view.Sample.Activity.ToString().ToLowerInvariant());
                writer.WriteNumber("sectors", view.Face.SectorCount);
                writer.WriteBoolean("blank", view.Media.Blank);
                writer.WriteNumber("mediaVersion", (long)view.Media.Version);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>
    /// The loaded image's own table, rendered as the owner asked: one row per character the host can type,
    /// the position its image puts it at, and whether the entry needs Shift (`design/host-layer.md` §6).
    /// The order is the character's, so the page can draw the keys in the table's own columns.
    /// </summary>
    public string KeyboardJson()
    {
        KeyResolver? resolver = Keyboard;
        return Write(writer =>
        {
            writer.WriteString("format", "the-st/keyboard-table/1");
            if (resolver is null)
            {
                writer.WriteNull("layout");
                writer.WriteStartArray("rows");
                writer.WriteEndArray();
                return;
            }

            writer.WriteString("layout", resolver.Layout.Id);
            writer.WriteStartArray("rows");
            Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];
            for (int character = 0x20; character <= 0x7E; character++)
            {
                if (resolver.Resolve(new KeyStroke(character, KeyBlock.Main, 0, HeldModifiers.None), targets) == 0)
                {
                    continue;
                }

                writer.WriteStartObject();
                writer.WriteString("character", ((char)character).ToString());
                writer.WriteNumber("position", targets[0].Position);
                writer.WriteBoolean("shift", targets[0].NeedsShift);
                writer.WriteString("source", targets[0].Source.ToString().ToLowerInvariant());
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>The frame time the last tick measured — the status bar's own number (§4).</summary>
    public double? LastFrameMs { get; set; }

    static string Write(Action<Utf8JsonWriter> body)
    {
        var buffer = new ArrayBufferWriter<byte>(512);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
