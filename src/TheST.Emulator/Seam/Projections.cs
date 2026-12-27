using System.Buffers;
using System.Collections.Immutable;
using System.Text.Json;
using TheST.Emulator.Host;
using TheST.Emulator.Input;
using TheST.Emulator.Media;
using TheST.Emulator.View;

namespace TheST.Emulator.Seam;

/// <summary>What the machine is, for the status bar and the identity panel (`design/host-layer.md` §8).</summary>
public sealed record MachineIdentity(string Emulator, string Model, string Image)
{
    /// <summary>
    /// The operating system the image carries, its version and its language — the three facts the status
    /// bar names instead of a file name (`#265`). The shell fills them (it is the one that may read a
    /// manifest); an image nobody described answers the shell's own fallback, never a guessed version.
    /// </summary>
    public string Os { get; init; } = "—";

    /// <summary>The image's version, as the packaging names it (`1.4`), or `—`.</summary>
    public string OsVersion { get; init; } = "—";

    /// <summary>The image's language (`English (UK)`), or `—`.</summary>
    public string Language { get; init; } = "—";
    /// <summary>The colour tube's name, as the identity and the geometry report it.</summary>
    public static string MonitorName(FrameMonitor monitor) => monitor == FrameMonitor.Mono ? "mono" : "colour";

    /// <summary>The raster's name, on the wire and in every projection.</summary>
    public static string RasterName(FrameRaster raster) => raster == FrameRaster.Mono ? "mono" : "colour";

    /// <summary>
    /// The processor's activity on the wire (#254) — the three answers of <see cref="CpuActivityRule"/>,
    /// spelled as the page's status cell reads them. One table, so a page can never see a fourth word.
    /// </summary>
    public static string ActivityName(TheST.Machine.CpuActivity activity) => activity switch
    {
        TheST.Machine.CpuActivity.Running => "running",
        TheST.Machine.CpuActivity.Stopped => "stopped",
        _ => "stuck",
    };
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
public sealed partial class ProjectionSource
{
    readonly MachineHost _host;

    public ProjectionSource(MachineHost host, MachineIdentity identity)
    {
        _host = host;
        Identity = identity;
        AvailableWidth = 1280;
        AvailableHeight = 720;
    }

    /// <summary>
    /// The emulator's three names — the status bar's left-hand cells. Replaceable since #295: the OS cells
    /// name the *chosen* image, and a start-up input changes across a power cycle (`Describe`).
    /// </summary>
    public MachineIdentity Identity { get; private set; }

    /// <summary>The page's drawing area, in device pixels — the geometry's "available space" (§5.3).</summary>
    public int AvailableWidth { get; set; }

    /// <summary>The page's drawing area's height.</summary>
    public int AvailableHeight { get; set; }

    /// <summary>The image's keyboard table, once #232's shell wires it; <see langword="null"/> until then.</summary>
    public KeyResolver? Keyboard { get; set; }

    /// <summary>
    /// The keyboard's physical grid (#264) — <c>research/keyboard-rows.json</c>, which the shell loads
    /// beside the layouts. <see langword="null"/> in a shell that has none, where <c>keyboard-table</c>
    /// answers `grid: null` and the page says so rather than inventing a keyboard's shape.
    /// </summary>
    public KeyboardGrid? KeyboardGridData { get; set; }

    /// <summary>
    /// The spool the disks arrive through (#234) — <see langword="null"/> in a shell with no filesystem,
    /// where <c>store</c> then answers an empty listing rather than refusing.
    /// </summary>
    public SpoolStore? Spool { get; set; }

    /// <summary>
    /// The four start-up images (#295) — <see langword="null"/> in a seam that has none, where the
    /// <c>images</c> projection answers an empty list and <c>boot-image</c> refuses by name rather than
    /// pretending.
    /// </summary>
    public BootImageCatalogue? BootImages { get; set; }

    /// <summary>
    /// The window §5 sizes for the page's drawing area at the machine's raster and tube — the one function
    /// `screen-geometry` answers and the one the pointer's scale divides by, so the two cannot disagree
    /// about the zoom.
    /// </summary>
    public ScreenWindow Window => ScreenGeometry.For(
        _host.Raster, _host.Monitor, AvailableWidth, AvailableHeight);

    /// <summary>
    /// The kinds this seam answers, in the order the page asks for them: the page's seven and the
    /// debugger's five (`design/analysis-toolchain.md` §8, the projections in <c>Seam/DebugProjections.cs</c>).
    /// </summary>
    public static ImmutableArray<string> Kinds { get; } =
    [
        "screen-geometry", "machine-identity", "status", "drive-views", "keyboard-table", "store", "images",
        "debug-state", "debug-cpu", "debug-mem", "debug-disk", "debug-input", "debug-emutos"
    ];

    /// <summary>
    /// The projection's JSON, or <see langword="null"/> when the kind is not one this seam knows — the
    /// caller answers an error naming the kind. A kind that takes an argument (<c>debug-mem</c>'s window)
    /// is asked through <see cref="TryAnswer"/>.
    /// </summary>
    public string? Answer(string kind) => TryAnswer(kind, null, out string? value, out _) ? value : null;

    /// <summary>
    /// One projection by kind and optional argument: answers whether the kind exists, its JSON, and the
    /// reason it refused (<c>design/analysis-toolchain.md</c> §8). A malformed argument is a named error,
    /// never a null shape.
    /// </summary>
    public bool TryAnswer(string kind, string? argument, out string? value, out string? error)
    {
        error = null;
        value = null;
        switch (kind)
        {
            case "screen-geometry":
                value = ScreenGeometryJson();
                return true;
            case "machine-identity":
                value = IdentityJson();
                return true;
            case "status":
                value = StatusJson();
                return true;
            case "drive-views":
                value = DriveViewsJson();
                return true;
            case "keyboard-table":
                value = KeyboardJson();
                return true;
            case "store":
                value = StoreJson();
                return true;
            case "images":
                value = ImagesJson();
                return true;
            case "debug-state":
                value = DebugStateJson();
                return true;
            case "debug-cpu":
                value = DebugCpuJson();
                return true;
            case "debug-mem":
                return TryDebugMemJson(argument, out value, out error);
            case "debug-disk":
                value = DebugDiskJson();
                return true;
            case "debug-input":
                value = DebugInputJson();
                return true;
            case "debug-emutos":
                return TryDebugEmutosJson(argument, out value, out error);
            default:
                error = $"'{kind}' is not a projection this seam answers";
                return false;
        }
    }

    /// <summary>§5 as JSON: the crop, the window, the repeat, the zoom and the space they were chosen in.</summary>
    public string ScreenGeometryJson()
    {
        ScreenWindow window = Window;

        return Write(writer =>
        {
            writer.WriteString("raster", MachineIdentity.RasterName(window.Raster));
            // the period is a function of the raster the window was built for (#279): the page draws the
            // frame cell's percentage against it, so the projection that says how to crop the picture must
            // say how long one of its frames lasts — the same function `check-geometry` grades.
            writer.WriteNumber("framePeriodMs", Math.Round(ScreenGeometry.FramePeriodMs(window.Raster), 4));
            writer.WriteString("mode", FrameModes.NameOf(_host.Mode));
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

            // §6.6: the monitor geometry table the host crops from, in face cells
            MonitorGeometryTable table = MonitorGeometry.Of(window.Monitor);
            WriteRect(writer, "display", table.Display);
            WriteRect(writer, "minimum", table.Minimum);
            WriteRect(writer, "standard", table.Standard);
            WriteRect(writer, "maximum", table.Maximum);

            // #603: the Display rectangle is the monitor's display size, so a face cell is not
            // square — the page draws the canvas non-uniformly at this ratio (mmPerColumn :
            // mmPerRow; colour 0.3375 × 0.33037, mono 0.328125 × 0.29332) and fits it in mm.
            writer.WriteStartObject("cell");
            writer.WriteNumber("mmPerColumn", table.MmPerColumn);
            writer.WriteNumber("mmPerRow", table.MmPerRow);
            writer.WriteNumber("aspect", table.CellAspect);
            writer.WriteEndObject();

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

    /// <summary>One face-cell rectangle of the monitor geometry table, on the wire as x, y, width, height.</summary>
    static void WriteRect(Utf8JsonWriter writer, string name, FaceRect rect)
    {
        writer.WriteStartObject(name);
        writer.WriteNumber("x", Math.Round(rect.X, 2));
        writer.WriteNumber("y", Math.Round(rect.Y, 2));
        writer.WriteNumber("width", Math.Round(rect.Width, 2));
        writer.WriteNumber("height", Math.Round(rect.Height, 2));
        writer.WriteEndObject();
    }

    /// <summary>The emulator, the model, the image and the tube — the page's static cells.</summary>
    public string IdentityJson() => Write(writer =>
    {
        writer.WriteString("emulator", Identity.Emulator);
        writer.WriteString("model", Identity.Model);
        writer.WriteString("image", Identity.Image);
        writer.WriteString("os", Identity.Os);
        writer.WriteString("osVersion", Identity.OsVersion);
        writer.WriteString("language", Identity.Language);
        writer.WriteString("monitor", MachineIdentity.MonitorName(_host.Monitor));
        writer.WriteString("format", RgbaFormat.Name);
        writer.WriteNumber("framePeriodMs", Math.Round(_host.FramePeriodMs, 4));
    });

    /// <summary>
    /// The four start-up images (#295): each entry's id, the OS it carries, its version and language, and —
    /// for a file the shell could not vouch for — `available: false` with the reason. One projection, so a
    /// panel re-reads the list instead of inventing one, and `current` is the id the next `power on` boots.
    /// The TOS 1.62 entries are the store's uploaded images (and `--tos-dir`'s), so the projection
    /// re-reads them at every ask (#334): an upload lands in the selector without a restart.
    /// </summary>
    public string ImagesJson() => Write(writer =>
    {
        BootImageCatalogue? catalogue = BootImages;
        catalogue?.Refresh();
        writer.WriteString("current", catalogue?.Current?.Id);

        writer.WriteStartArray("images");
        foreach (BootImage image in catalogue?.Images ?? [])
        {
            writer.WriteStartObject();
            writer.WriteString("id", image.Id);
            writer.WriteString("os", image.Os);
            writer.WriteString("version", image.Version);
            writer.WriteString("language", image.Language);
            writer.WriteBoolean("available", image.Available);
            writer.WriteString("reason", image.Reason);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    });

    /// <summary>
    /// Names the chosen image in the status bar (#295, #265): the OS cells follow the bytes the machine will
    /// boot, so a selector that changed only a label would be visible as a lie here rather than later.
    /// </summary>
    public void Describe(BootImage image)
    {
        Identity = new MachineIdentity(Identity.Emulator, Identity.Model, image.File)
        {
            Os = image.Os,
            OsVersion = image.Version,
            Language = image.Language
        };
    }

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
            writer.WriteString("mode", FrameModes.NameOf(_host.Mode));
            writer.WriteString("resolution", FrameModes.ResolutionOf(_host.Mode));
            writer.WriteNumber("framePeriodMs", Math.Round(_host.FramePeriodMs, 4));
            writer.WriteNumber("frameMs", Math.Round(snapshot is null ? 0 : LastFrameMs ?? 0, 3));
            writer.WriteNumber("machineTime", _host.MachineTime);
            writer.WriteNumber("frames", _host.FramesRun);
            writer.WriteNumber("instructions", _host.Instructions);
            // #254: what the part is doing, never what the picture counter is doing. The page used to read
            // `pictureFrame` climbing as "alive"; a guest that stopped is indistinguishable from an idle
            // one that way, and this is the field that ends the guess. #324: with the machine off there is
            // no part to answer — a projection answers only what exists, so the field is absent, never a
            // default word about a CPU nobody powered.
            if (_host.IsPoweredOn)
            {
                writer.WriteString("cpu", MachineIdentity.ActivityName(_host.Activity));
            }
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
                    // #310: the drives are the host's while the machine is off — a disk inserted before
                    // `power on` is in the socket and the next boot reads it. Everything the machine
                    // would answer (track, motor, sector) is its own instant, so a pending mount says
                    // only what the socket knows: present, protected, blank, and the media's version.
                    var pending = _host.MediaIn(index);
                    writer.WriteBoolean("present", pending is not null);
                    writer.WriteBoolean("pending", pending is not null);
                    writer.WriteBoolean("writeProtected", pending?.WriteProtected ?? false);
                    writer.WriteBoolean("motorOn", false);
                    writer.WriteNumber("track", 0);
                    writer.WriteNumber("sector", 0);
                    writer.WriteNumber("side", 0);
                    writer.WriteNumber("rpm", 0);
                    writer.WriteString("activity", "off");
                    writer.WriteString("latchedActivity", "off");
                    writer.WriteNumber("sectors", 0);
                    writer.WriteBoolean("blank", pending?.Blank ?? false);
                    writer.WriteNumber("mediaVersion", (long)(pending?.Version ?? 0));
                    writer.WriteEndObject();
                    continue;
                }

                DriveView view = DriveViewProjection.Of(machine.Disk.Drive(index).View(machine.Engine.MachineTime));
                writer.WriteBoolean("present", view.Sample.Present);
                writer.WriteBoolean("pending", false);
                writer.WriteBoolean("writeProtected", view.Sample.WriteProtected);
                writer.WriteBoolean("motorOn", view.Sample.MotorOn);
                writer.WriteNumber("track", view.Sample.Track);
                writer.WriteNumber("sector", view.Sample.SectorUnderHead);
                writer.WriteNumber("side", view.Sample.Side);
                writer.WriteNumber("rpm", view.Sample.Rpm);
                writer.WriteString("activity", view.Sample.Activity.ToString().ToLowerInvariant());
                writer.WriteString("latchedActivity", DriveViewProjection.LatchedActivity(view.Sample).ToString().ToLowerInvariant());
                writer.WriteNumber("sectors", view.Face.SectorCount);
                writer.WriteBoolean("blank", view.Media.Blank);
                writer.WriteNumber("mediaVersion", (long)view.Media.Version);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>
    /// The spool's listing (V1's two selectors' menu, `design/host-layer.md` §9): one row per file the
    /// store holds — its content hash, its display name, its size, its format, and which drive holds it
    /// — or, for a file the loader cannot read, the loader's own sentence in <c>error</c>.
    ///
    /// <para><b>One teachable rule: the store projection's input is the directory.</b> Every other
    /// projection answers from a machine instant; this one answers from the spool, so it re-reads the
    /// listing at the ask — no page and no shell caches what the store holds, and a write-back's new
    /// <c>.stx</c> appears because it is a file, not because a verb remembered to say so. It mutates no
    /// machine and reads no clock, and <b>no row carries a path</b>: the id is the handle (ADR 0016).</para>
    /// </summary>
    public string StoreJson()
    {
        SpoolStore? spool = Spool;
        spool?.Refresh();

        return Write(writer =>
        {
            writer.WriteString("format", "the-st/store/1");
            writer.WriteNumber("maxBytes", DiskImageLoader.MaxUploadBytes);
            writer.WriteNumber("chunkBytes", SpoolStore.ChunkBytes);
            writer.WriteStartObject("byFormat");
            writer.WriteNumber("st", DiskImageLoader.MaxSectorImageBytes);
            writer.WriteNumber("stx", DiskImageLoader.MaxStxBytes);
            writer.WriteNumber("msa", DiskImageLoader.MaxMsaBytes);
            writer.WriteNumber("dim", DiskImageLoader.MaxDimBytes);
            writer.WriteNumber("stt", DiskImageLoader.MaxSttBytes);
            writer.WriteNumber("tos", TosImage.MaxBytes);
            writer.WriteEndObject();
            writer.WriteStartArray("entries");
            foreach (SpoolEntry entry in spool?.Entries ?? ImmutableArray<SpoolEntry>.Empty)
            {
                // **A TOS 1.62 image is not a disk** (#334): its bytes live in the same store, uploaded
                // through the same chunks, but the operating-system selector lists it (`images`); the
                // drive selectors read this listing, so it is not one of their rows.
                if (entry.IsTos)
                {
                    continue;
                }

                writer.WriteStartObject();
                if (entry.Readable)
                {
                    writer.WriteString("id", entry.Id);
                    writer.WriteString("handle", entry.Handle);
                    writer.WriteString("format", entry.Format);
                }
                else
                {
                    writer.WriteNull("id");
                    writer.WriteNull("handle");
                    writer.WriteNull("format");
                }

                writer.WriteString("name", entry.Name);
                writer.WriteNumber("bytes", entry.Bytes);

                int held = HeldBy(entry);
                if (held >= 0)
                {
                    writer.WriteNumber("insertedIn", held);
                }
                else
                {
                    writer.WriteNull("insertedIn");
                }

                if (entry.Error is { } error)
                {
                    writer.WriteString("error", error);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>Which drive holds this entry, or −1 — the drive's store's own source is the answer.</summary>
    int HeldBy(SpoolEntry entry)
    {
        for (int drive = 0; drive < 2; drive++)
        {
            if (string.Equals(_host.StorePathOf(drive), entry.Path, StringComparison.Ordinal))
            {
                return drive;
            }
        }

        return -1;
    }

    /// <summary>
    /// <para>The loaded image's own table, drawn as the owner asked: **one column per position the
    /// image's table names**, each carrying the character its unshifted column prints and — where the
    /// shifted column prints a different one — that character too, as the same key's alternative
    /// (`design/input-path.md` §6's keyboard paragraph).</para>
    ///
    /// <para><b>One teachable rule: the grouping is the image's, not a list.</b> A pair is one
    /// <i>position</i> whose two columns carry two characters (<c>KeyboardLayout.CodeAt</c>); an
    /// alternative is that shifted character, which the resolver reaches through the Shift wrapper
    /// (<c>NeedsShift</c>). Nothing here names a key, so a French image or a rebuilt TOS gets its own
    /// grouping from its own table — which is the thing ADR 0017 §3.1 forbids a hard-coded pair list from
    /// doing. The counts (<c>positions</c>, <c>pairs</c>, <c>singles</c>, <c>alternatives</c>) are what
    /// `check-input-post` grades.</para>
    /// <para><b>And the places are the keyboard's</b> (#264, <c>the-st/keyboard-table/3</c>): the answer
    /// carries the physical grid beside the table (<see cref="WriteGrid"/>), because these rows are the
    /// matrix's order and not the keyboard's — the keypad's run is column-major and the function row,
    /// Help, Undo and the modifiers print nothing. The page draws the grid and hangs these characters on
    /// it; the table still says what each one prints.</para>
    /// </summary>
    public string KeyboardJson()
    {
        KeyResolver? resolver = Keyboard;
        return Write(writer =>
        {
            writer.WriteString("format", "the-st/keyboard-table/3");
            if (resolver is null)
            {
                writer.WriteNull("layout");
                writer.WriteNumber("positions", 0);
                writer.WriteNumber("pairs", 0);
                writer.WriteNumber("singles", 0);
                writer.WriteNumber("alternatives", 0);
                writer.WriteStartArray("rows");
                writer.WriteEndArray();
                WriteGrid(writer);
                return;
            }

            KeyboardLayout layout = resolver.Layout;

            // The image's own id, written **in the loaded branch too** (#251): the page names the layout it
            // is drawing in every tooltip, and the member was written only where there was no table, so
            // the tooltips of a loaded keyboard read `— undefined`. `null` stays the empty answer's, so a
            // page's `answer.value.layout` is never the string `"null"`.
            writer.WriteString("layout", layout.Id);
            int positions = 0, pairs = 0, singles = 0, alternatives = 0;
            var rows = new System.Buffers.ArrayBufferWriter<byte>(8192);
            using (var row = new Utf8JsonWriter(rows))
            {
                row.WriteStartArray();

                // The image's decoder indexes by scancode, and a scancode is a matrix position: this walk
                // is the table's own order, so the page draws the machine's keyboard and not ours.
                for (int position = 0; position < KeyboardLayout.Columns; position++)
                {
                    int plain = Character(layout, KeyColumn.Normal, position);
                    int shifted = Character(layout, KeyColumn.Shifted, position);
                    if (plain == 0 && shifted == 0)
                    {
                        continue;
                    }

                    positions++;
                    bool pair = shifted != 0 && shifted != plain;
                    if (pair)
                    {
                        pairs++;
                        alternatives++;
                    }
                    else
                    {
                        singles++;
                        shifted = 0;
                    }

                    row.WriteStartObject();
                    row.WriteNumber("position", position);
                    row.WriteString("block", KeyboardPositions.BlockOf(position) == KeyBlock.Keypad ? "keypad" : "main");
                    if (plain != 0)
                    {
                        row.WriteString("plain", Char(plain));
                    }
                    else
                    {
                        row.WriteNull("plain");
                    }

                    if (shifted != 0)
                    {
                        row.WriteString("shift", Char(shifted));
                    }
                    else
                    {
                        row.WriteNull("shift");
                    }

                    row.WriteEndObject();
                }

                row.WriteEndArray();
            }

            writer.WriteNumber("positions", positions);
            writer.WriteNumber("pairs", pairs);
            writer.WriteNumber("singles", singles);
            writer.WriteNumber("alternatives", alternatives);
            writer.WritePropertyName("rows");
            using (JsonDocument rowsDocument = JsonDocument.Parse(rows.WrittenMemory))
            {
                rowsDocument.RootElement.WriteTo(writer);
            }

            WriteGrid(writer);
        });
    }

    /// <summary>
    /// <para>The keyboard's **places**, beside its characters (#264): the physical grid of
    /// <c>research/keyboard-rows.json</c>, as <see cref="KeyboardGrid"/> parsed it — six rows of slots,
    /// each a matrix position with its width in key units, its offset from the keyboard's left edge and
    /// its kind.</para>
    /// <para><b>Why the answer carries both.</b> The rows above are the image's table walked in the
    /// matrix's own order, and that order is not the keyboard's: the keypad's run is column-major, and
    /// the function row, Help, Undo and the modifiers print nothing at all. So the page draws one grid
    /// and hangs the image's legends on it — a French image draws its own characters in the same
    /// slots, which is #264's second conclusion made mechanical.</para>
    /// <para>A shell with no grid file answers <c>grid: null</c>, and the page says so rather than
    /// drawing a second keyboard. The member is written in **both** branches, like
    /// <c>layout</c> (#251), so a reader never has to tell "no grid" from "not this format".</para>
    /// </summary>
    void WriteGrid(Utf8JsonWriter writer)
    {
        KeyboardGrid? grid = KeyboardGridData;
        if (grid is null)
        {
            writer.WriteNull("grid");
            return;
        }

        writer.WriteStartObject("grid");
        writer.WriteString("format", Input.KeyboardGrid.Schema);
        writer.WriteStartArray("rows");
        foreach (KeyboardGrid.GridRow row in grid.Rows)
        {
            writer.WriteStartObject();
            writer.WriteString("name", row.Name);
            writer.WriteStartArray("slots");
            foreach (KeyboardGrid.GridSlot slot in row.Slots)
            {
                writer.WriteStartObject();
                writer.WriteNumber("position", slot.Position);
                if (slot.Name is { } name)
                {
                    writer.WriteString("name", name);
                }

                writer.WriteNumber("left", slot.Left);
                writer.WriteNumber("width", slot.Width);
                writer.WriteString("class", slot.Class switch
                {
                    GridClass.Legend => "legend",
                    GridClass.Keypad => "keypad",
                    GridClass.Chrome => "chrome",
                    _ => "modifier"
                });
                if (slot.Height != 1)
                {
                    writer.WriteNumber("height", slot.Height);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>The code point a column prints at a position, or 0 where it prints nothing this set names.</summary>
    static int Character(KeyboardLayout layout, KeyColumn column, int position)
    {
        byte code = layout.CodeAt(column, position);
        if (code == 0)
        {
            return 0;
        }

        int character = layout.Charset.ToCharacter(code, out bool named);
        return named ? character : 0;
    }

    /// <summary>One code point as the JSON string the page draws — a control key keeps its own name.</summary>
    static string Char(int character) => character switch
    {
        0x0D => "\r",
        0x09 => "\t",
        0x08 => "\b",
        0x1B => "\u241B",
        _ => char.ConvertFromUtf32(character)
    };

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
