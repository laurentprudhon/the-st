// ============================================================================================
// TheST.Host — the emulator as a .NET 11 command-line program serving the page (ADR 0020).
//
// What lives here and nowhere else: the token, the port, the static files, the WebSocket, and the timers
// that pace the two loops. What does not: the machine host, the run loop's policy, the projections' shapes
// and the command set — all of them are the Emulator's (`design/host-layer.md` §1), which is what lets the
// WASM shell implement the same seam over exports instead of a socket.
//
// Two loops, both started at boot:
//   * the machine's — `MachineHost.Tick()` once per `FramePeriodMs` (20.032 colour, 14.028 mono) on
//     absolute `Stopwatch` deadlines (`MachineLoopAsync`, #416: a `PeriodicTimer` added each tick's
//     own work to the period and ran the 48 kHz stream 0.7 % slow), the only clock in the program;
//   * the client's — per connection, the frame pump and the request loop.
//
// The token is the only gate (§1: the listener is on 0.0.0.0:8080, and the command set can write files).
// A request without it is refused before it reaches a verb; the first one that carries it gets a cookie so
// the page's own file fetches do not have to repeat it.
// ============================================================================================

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Globalization;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Emulator.Audio;
using TheST.Emulator.Host;
using TheST.Emulator.Input;
using TheST.Emulator.Media;
using TheST.Emulator.Seam;
using TheST.Emulator.View;

namespace TheST.Host;

internal static class Program
{
    /// <summary>The cookie the first authorised request earns.</summary>
    const string TokenCookie = "the-st-token";

    /// <summary>The header a script may use instead of the cookie or the query.</summary>
    const string TokenHeader = "X-TheST-Token";

    internal static async Task<int> Main(string[] args)
    {
        Options options;
        try
        {
            options = Options.Parse(args);
        }
        catch (ArgumentException failure)
        {
            Console.Error.WriteLine($"the-st: {failure.Message}");
            return Options.Usage();
        }

        if (options.Help)
        {
            return Options.Usage();
        }

        byte[] rom;
        try
        {
            rom = File.ReadAllBytes(options.Image);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"the-st: cannot read the boot image '{options.Image}': {failure.Message}");
            Console.Error.WriteLine("        (roms/emutos-1.4/etos256uk.img is the tree's own — ADR 0010)");
            return 1;
        }

        string version = "the-st 0.1";
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

        // The spool (#234): a directory beside the binary — never under ui/, which the static middleware
        // serves whole, and never a page's business. --store chooses another one.
        string store = options.Store is { } chosen
            ? Path.GetFullPath(chosen)
            : Path.Combine(AppContext.BaseDirectory, "store");

        using var host = new MachineHost();
        var spool = new SpoolStore(store);

        // The four start-up images (#295), before the projections: the identity cells name the current
        // entry, so the catalogue is what the status bar reads rather than a second guess beside it.
        // The store is the TOS 1.62 half's primary source (#334): an image uploaded in the page is
        // recognised by its signature and listed in the selector; `--tos-dir` stays beside it.
        BootImageCatalogue bootImages = BootImageCatalogue.Describe(options.Image, options.TosDirectory, spool: spool);
        (string Os, string Version, string Language) described = bootImages.Current is { } startImage
            ? (startImage.Os, startImage.Version, startImage.Language)
            : BootImageCatalogue.DescribeFile(options.Image);

        var projections = new ProjectionSource(
            host,
            new MachineIdentity(version, "1040 STE", bootImages.Current?.File ?? Path.GetFileName(options.Image))
            {
                Os = described.Os,
                OsVersion = described.Version,
                Language = described.Language
            });
        var commands = new CommandSet(host, projections, rom, spool, bootImages);

        // **The keyboard table is the image's, and the shell is the one that may read it** (#308, ADR
        // 0017 §3.2): loaded here, and re-picked below whenever `boot-image` changes the operating
        // system — an AZERTY image leaves a QWERTY panel until the shell looks again. The Emulator never
        // reads a file, so this is the shell's own job and `layouts` outlives the one `if`.
        KeyboardLayouts? layouts = null;
        if (options.Layouts is { } layoutsPath && File.Exists(layoutsPath))
        {
            try
            {
                layouts = KeyboardLayouts.Load(layoutsPath);
                projections.Keyboard = new KeyResolver(layouts, layouts.LayoutOf(Path.GetFileName(options.Image)).Id);
            }
            catch (Exception failure) when (failure is IOException or FormatException or InvalidOperationException)
            {
                Console.Error.WriteLine($"the-st: the keyboard table did not load ({failure.Message}); the panel will be empty");
            }
        }

        // The keyboard's places (#264). Separate from the table above because they are separate facts:
        // the table is the image's characters, the grid is the keyboard's 95 slots — and a shell with the
        // table and no grid draws no panel rather than a second keyboard's shape.
        if (options.Rows is { } rowsPath && File.Exists(rowsPath))
        {
            try
            {
                projections.KeyboardGridData = KeyboardGrid.Load(rowsPath);
            }
            catch (Exception failure) when (failure is IOException or FormatException or InvalidOperationException)
            {
                Console.Error.WriteLine($"the-st: the keyboard grid did not load ({failure.Message}); the panel will be empty");
            }
        }

        // **The panel follows the operating system** (#308): the seam says the image moved, and the shell
        // — the only layer that may read `research/keyboard-layouts.json` — re-picks the table. An image no
        // table names keeps the panel it had, which is the honest answer and not a blank keyboard.
        void RepickKeyboard()
        {
            if (layouts is null || bootImages.Current is not { } chosen)
            {
                return;
            }

            try
            {
                projections.Keyboard = new KeyResolver(layouts, layouts.LayoutOf(Path.GetFileName(chosen.File)).Id);
            }
            catch (KeyNotFoundException)
            {
                // no table for that image: the panel keeps the one it drew
            }
        }

        // **The EmuTOS reversible C project follows the image the same way** (#447): the shipped,
        // embedded project is the reversible C of one image (its manifest carries that ROM's SHA-256);
        // the debugger resolves a PC through it only while the machine boots bytes with that hash.
        // Another language's image (or TOS 1.62) answers emutos: null rather than the wrong line.
        EmutosProject? shippedEmutos = EmutosShipped.ShippedProject;
        if (EmutosShipped.LoadError is { } emutosError)
        {
            Console.Error.WriteLine($"the-st: the EmuTOS reversible C project did not load ({emutosError}); debug-emutos will answer loaded: false");
        }

        void RepickEmutos(byte[]? imageBytes)
        {
            projections.Emutos = shippedEmutos is not null && imageBytes is not null &&
                                 shippedEmutos.SourceSha256 == Convert.ToHexString(SHA256.HashData(imageBytes)).ToLowerInvariant()
                ? shippedEmutos
                : null;
        }

        RepickEmutos(rom);
        commands.BootImageChanged += () =>
        {
            RepickKeyboard();
            RepickEmutos(bootImages.Current?.Bytes);
        };

        host.PowerOn(rom, options.Monitor);

        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = [],
            ContentRootPath = AppContext.BaseDirectory
        });

        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(log => log.SingleLine = true);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.UseUrls($"http://0.0.0.0:{options.Port.ToString(CultureInfo.InvariantCulture)}");

        var app = builder.Build();

        string uiRoot = Path.Combine(AppContext.BaseDirectory, "ui");
        if (!Directory.Exists(uiRoot))
        {
            Console.Error.WriteLine($"the-st: the page is missing — no ui/ beside {AppContext.BaseDirectory}");
            return 1;
        }

        var clients = new ConcurrentDictionary<Guid, Client>();

        // **The page carries its own version, and it is its bytes** (#420). A shell that served `main.js`
        // and its worklet with no Cache-Control let a browser reuse yesterday's script after a rebuild (the
        // owner's Edge could not refresh the old page). Every file under `ui/` is hashed together into twelve
        // hex digits: the HTML — served `no-cache`, so a reload always revalidates — names the version in
        // `<meta name="the-st-ui">` and in its `style.css?v=` / `main.js?v=` links, and the page appends the
        // same `?v=` to its worklet, its `drive-sound.js` import and the four drive WAVs. A versioned file
        // answers `immutable` (its URL changes with its bytes); anything unversioned answers `no-cache`.
        string uiVersion = UiVersion(uiRoot);
        string indexHtml = File.ReadAllText(Path.Combine(uiRoot, "index.html"))
            .Replace("<head>", $"<head>\n  <meta name=\"the-st-ui\" content=\"{uiVersion}\">", StringComparison.Ordinal)
            .Replace("href=\"style.css\"", $"href=\"style.css?v={uiVersion}\"", StringComparison.Ordinal)
            .Replace("src=\"main.js\"", $"src=\"main.js?v={uiVersion}\"", StringComparison.Ordinal);

        // ---- the token's gate and the page's files -------------------------------------------------
        app.Use(async (context, next) =>
        {
            string? offered = context.Request.Query["token"];
            if (string.IsNullOrEmpty(offered))
            {
                offered = context.Request.Cookies[TokenCookie];
            }

            if (string.IsNullOrEmpty(offered))
            {
                offered = context.Request.Headers[TokenHeader];
            }

            if (!string.Equals(offered, token, StringComparison.Ordinal))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync("the-st: this address needs the token the server printed.\n");
                return;
            }

            if (string.Equals(context.Request.Query["token"], token, StringComparison.Ordinal)
                && !string.Equals(context.Request.Cookies[TokenCookie], token, StringComparison.Ordinal))
            {
                context.Response.Cookies.Append(TokenCookie, token, new CookieOptions
                {
                    HttpOnly = true,
                    SameSite = SameSiteMode.Strict,
                    Path = "/"
                });
            }

            await next();
        });

        // The page itself: always revalidated, never a cached copy of an older build's HTML (#420).
        app.Use(async (context, next) =>
        {
            bool root = context.Request.Path.Equals("/", StringComparison.Ordinal)
                || context.Request.Path.Equals("/index.html", StringComparison.OrdinalIgnoreCase);
            if (root && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)))
            {
                context.Response.ContentType = "text/html; charset=utf-8";
                context.Response.Headers.CacheControl = "no-cache";
                context.Response.ContentLength = Encoding.UTF8.GetByteCount(indexHtml);
                if (HttpMethods.IsGet(context.Request.Method))
                {
                    await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(indexHtml));
                }

                return;
            }

            await next();
        });

        app.UseDefaultFiles(new DefaultFilesOptions
        {
            FileProvider = new PhysicalFileProvider(uiRoot)
        });
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(uiRoot),
            ServeUnknownFileTypes = true,
            OnPrepareResponse = response =>
            {
                bool versioned = string.Equals(
                    response.Context.Request.Query["v"], uiVersion, StringComparison.Ordinal);
                response.Context.Response.Headers.CacheControl = versioned
                    ? "public, max-age=31536000, immutable"
                    : "no-cache";
            }
        });

        // ---- the seam --------------------------------------------------------------------------------
        app.UseWebSockets();

        app.Map("/seam", async context =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync("the seam is a WebSocket.\n");
                return;
            }

            var id = Guid.NewGuid();

            // **One session per connection** (#233, `design/host-layer.md` §4). The greeting, the
            // socket's extensions, the pointer's carried fractions and the audio rate are the page's
            // own facts, and a rate belongs to one page's `AudioContext`: two pages at 44 100 and
            // 48 000 sharing one session would share one resampler's step.
            var session = new SeamSession(host, projections, commands, spool);
            var client = new Client(id, context, token, session);
            if (!clients.TryAdd(id, client))
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return;
            }

            try
            {
                await RunClientAsync(client, host, session, commands);
            }
            finally
            {
                clients.TryRemove(id, out _);
                client.Dispose();
            }
        });

        // ---- the machine's own loop -----------------------------------------------------------------
        using var stopping = new CancellationTokenSource();
        Task loop = RunMachineLoopAsync(host, projections, clients, stopping.Token);

        Console.WriteLine($"{version} — `#231`: the machine is on, the page is served, and the token is the only gate");
        Console.WriteLine($"  image     {options.Image}");
        Console.WriteLine(bootImages.Current is null
            ? "  images    the boot image is not one of the four the page's selector offers (#295)"
            : $"  images    {string.Join(", ", bootImages.Images.Select(image => image.Available ? image.Id : $"{image.Id} (unavailable)"))}");
        Console.WriteLine($"  store     {spool.Directory} ({spool.Entries.Length} entr{(spool.Entries.Length == 1 ? "y" : "ies")})");
        Console.WriteLine($"  monitor   {MachineIdentity.MonitorName(host.Monitor)} " +
                          $"({host.FrameTicks} ticks, {host.FramePeriodMs:F3} ms a frame)");
        Console.WriteLine($"  token     {token}");
        foreach (string address in Addresses(options.Port, token))
        {
            Console.WriteLine($"  open      {address}");
        }

        Console.WriteLine();
        Console.WriteLine("  the token gates every request; a browser without it is told so in one line.");

        await app.StartAsync();
        await app.WaitForShutdownAsync();
        stopping.Cancel();
        try
        {
            await loop;
        }
        catch (OperationCanceledException)
        {
            // the process is stopping; the loop's cancellation is the shutdown
        }

        return 0;
    }

    // ---- the loops ----------------------------------------------------------------------------------

    /// <summary>
    /// The machine's loop, and the promise that it never stops. A fault here is a dead machine with a live
    /// socket: the commands keep answering, `status` keeps saying `running`, and no frame will ever be
    /// published again — the page can only read that as a black screen (#269). So the loop task is
    /// <b>supervised</b>: a fault is printed with its stack, and the loop starts again. A <i>return</i> is
    /// not a fault — it is a period change asking for a new timer — and it restarts at once.
    /// </summary>
    static async Task RunMachineLoopAsync(
        MachineHost host, ProjectionSource projections, ConcurrentDictionary<Guid, Client> clients, CancellationToken token)
    {
        int restarts = 0;

        while (!token.IsCancellationRequested)
        {
            try
            {
                await MachineLoopAsync(host, projections, clients, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception failure)
            {
                restarts++;
                Console.WriteLine(
                    $"  machine   the loop faulted ({failure.GetType().Name}: {failure.Message}) — restart {restarts}");
                Console.WriteLine(failure.StackTrace);

                try
                {
                    await Task.Delay(250, token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>
    /// <para><b>One tick a frame at the machine's own period (ADR 0020 §5), on absolute deadlines.</b>
    /// The deadline is the grid — start + n periods in <see cref="Stopwatch"/> time — never "a period
    /// after the work of the last tick". A `PeriodicTimer` schedules the next period when the loop
    /// asks again, so the tick's own 2–7 ms of work was added to every period: measured 49.594 frames
    /// a second against the colour raster's 49.92 and 47 627 samples a second against the device's
    /// 48 000 (#416) — a stream the page's ring could never keep. A tick that lands late makes the
    /// next wait short (the grid still holds); a tick more than a whole frame late re-anchors instead
    /// of firing a burst.</para>
    ///
    /// <para>The loop is re-made when the monitor changes the period — `command(monitor)` restarts
    /// the machine, and the pace follows the raster.</para>
    /// </summary>
    static async Task MachineLoopAsync(
        MachineHost host, ProjectionSource projections, ConcurrentDictionary<Guid, Client> clients, CancellationToken token)
    {
        double period = host.FramePeriodMs;
        long step = (long)Math.Round(period * Stopwatch.Frequency / 1000.0);
        long next = Stopwatch.GetTimestamp() + step;
        try
        {
            while (!token.IsCancellationRequested)
            {
                double waitMs = (next - Stopwatch.GetTimestamp()) * 1000.0 / Stopwatch.Frequency;
                if (waitMs > 0)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(waitMs), token);
                }

                // `Task.Delay` has a millisecond's granularity on some runtimes and may return a little
                // early; the last millimetre of the wait is spun, not slept again (a second Delay would
                // cost another millisecond and pull the grid).
                while (Stopwatch.GetTimestamp() < next)
                {
                    Thread.SpinWait(40);
                }

                long now = Stopwatch.GetTimestamp();
                if (now - next > step)
                {
                    next = now; // more than a frame late: re-anchor, never burst
                }

                if (Math.Abs(host.FramePeriodMs - period) > 0.001)
                {
                    return; // the raster moved; the loop restarts with the new period
                }

                next += step;

                bool published;
                try
                {
                    published = host.Tick();
                }
                catch (Exception failure)
                {
                    // A machine defect must be seen, not a silent loop: the console is the shell's only
                    // witness, and a dead loop with a live socket reads as a frozen page.
                    Console.WriteLine($"  machine   the tick at frame {host.FramesRun} threw: {failure.GetType().Name}: {failure.Message}");
                    Console.WriteLine(failure.StackTrace);
                    continue;
                }

                if (published)
                {
                    projections.LastFrameMs = host.LastFrameMs;

                    // **A page's failure is the page's** (#269): the client that closed while this tick was
                    // enumerating must not take the machine with it, so each notification stands on its own.
                    foreach (Client client in clients.Values)
                    {
                        try
                        {
                            client.FrameReady();
                        }
                        catch (Exception failure)
                        {
                            Console.WriteLine($"  page      a notification threw ({failure.GetType().Name}); the page is gone, the machine is not");
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
    }

    static async Task RunClientAsync(Client client, MachineHost host, SeamSession session, CommandSet commands)
    {
        await client.AcceptAsync();
        if (client.Socket is null)
        {
            return;
        }

        // The pump sends what the machine publishes; the request loop answers what the page asks. Both
        // write to one socket, so both take the send lock.
        Task pump = PumpAsync(client, host, session, commands);
        var buffer = new byte[64 * 1024];
        var text = new MemoryStream();

        try
        {
            while (client.Socket.State == WebSocketState.Open)
            {
                System.Net.WebSockets.ValueWebSocketReceiveResult result =
                    await client.Socket.ReceiveAsync(buffer.AsMemory(), client.Cancellation);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                int count = result.Count;
                if (result.MessageType == WebSocketMessageType.Binary)
                {
                    // The seam has no page → server binary message; it is answered, not interpreted.
                    await client.SendTextAsync(SeamCodec.Encode(new SeamText(
                        SeamType.Error, Error: $"the seam has no binary page → server message ({count} bytes)")));
                    continue;
                }

                text.Write(buffer, 0, count);
                if (!result.EndOfMessage)
                {
                    continue;
                }

                string json = Encoding.UTF8.GetString(text.ToArray());
                text.SetLength(0);

                foreach (WireMessage answer in session.Receive(new WireMessage(false, Encoding.UTF8.GetBytes(json))))
                {
                    await client.SendTextAsync(answer.TextOrThrow());
                }

                if (!client.Greeted && session.Greeted)
                {
                    client.Greeted = true;
                    string extensions = session.Extensions;
                    if (!extensions.Contains("permessage-deflate", StringComparison.OrdinalIgnoreCase))
                    {
                        // §3's claim is the socket's: assert it instead of believing it (the ticket's trap 4).
                        Console.WriteLine($"  wire      no permessage-deflate: the page reported '{extensions}' — " +
                                          "every frame crosses uncompressed, three times the size");
                    }
                    else
                    {
                        Console.WriteLine($"  wire      permessage-deflate negotiated ('{extensions}'), audio {session.AudioRate} Hz");
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the client went away
        }
        catch (WebSocketException)
        {
            // the socket died; the machine does not notice, which is the mailbox's whole point
        }
        catch (Exception failure)
        {
            Console.WriteLine($"  socket    the client's loop threw: {failure.GetType().Name}: {failure.Message}");
        }
        finally
        {
            client.Stop();
            try
            {
                await pump;
            }
            catch (OperationCanceledException)
            {
                // the pump's own cancellation
            }
        }
    }

    /// <summary>
    /// <para>The frame pump — one page's half of the run loop: it takes the newest frame from the mailbox,
    /// resamples that frame's block at <b>this page's</b> rate, applies the master gain and sends the
    /// picture and the PCM as one message.</para>
    ///
    /// <para><b>One resampler per connection, built at the hello's rate</b> (`design/host-layer.md` §4,
    /// §7). The page's rate is a fact about its <c>AudioContext</c>, so it arrives with the hello and can
    /// arrive twice — the first is a guess (`48 000`), the second the context's own after the first
    /// gesture — and a new rate re-creates the resampler: "a reconnect costs one click". Nothing here
    /// waits for the socket, for the ring or for the machine: no PCM is better than a stalled picture,
    /// and the machine never waits for either.</para>
    ///
    /// <para><b>The gain is fed from the seam's own writer.</b> <c>CommandSet.Volume</c> is set by the
    /// <c>volume</c> verb and read here once a frame, so the slider has one owner and the page never
    /// scales a sample (ADR 0018 §2).</para>
    /// </summary>
    static async Task PumpAsync(Client client, MachineHost host, SeamSession session, CommandSet commands)
    {
        // #407 re-base: the tube face is the picture now — the largest is the colour tube's
        // 1024 × 758 × 4 bytes (3 104 768), where the old 840 × 284 raster fitted 1 536 KiB.
        byte[] buffer = new byte[MonitorGeometry.Colour.FaceWidth * MonitorGeometry.Colour.FaceHeight * RgbaFormat.BytesPerPixel];
        short[] block = new short[8_192 * BlockResampler.ChannelCount];
        short[] pcm = new short[2_048 * BlockResampler.ChannelCount];
        var encoder = new FrameWireEncoder();
        BlockResampler? resampler = null;
        var driveSounds = new DriveSoundDetector();
        DriveSoundEvent[] fromA = new DriveSoundEvent[3];
        DriveSoundEvent[] fromB = new DriveSoundEvent[3];
        long resampled = 0;
        try
        {
            while (!client.Cancellation.IsCancellationRequested)
            {
                await client.WaitForFrameAsync();
                if (!host.Mailbox.TryTake(buffer, block, out FrameSurface surface))
                {
                    continue;
                }

                int rate = session.AudioRate;
                if (rate > 0 && (resampler is null || resampler.HostRate != rate))
                {
                    resampler = new BlockResampler(rate);
                    resampled = 0;
                    Console.WriteLine($"  sound     the page is at {rate} Hz — the resampler is this connection's");
                }

                ReadOnlySpan<short> frame = default;
                if (resampler is not null && surface.BlockEntries > 0)
                {
                    resampler.Gain = commands.Volume / 100f;
                    resampler.Push(
                        surface.FirstTick, block.AsSpan(0, surface.BlockSamples), surface.BlockEntries);

                    int taken = resampler.Take(pcm);
                    frame = pcm.AsSpan(0, taken * BlockResampler.ChannelCount);
                    resampled += taken;
                }

                // **A hello is the page asking to be treated as new** (#315): a page that could not paint a
                // message says hello again and the next message carries the whole raster, instead of the two
                // sides disagreeing about a base for ever. The encoder is this connection's, so the resync
                // is one connection's — a second page keeps its own.
                if (session.TakeResync())
                {
                    encoder.Resync();
                }

                FrameMessage? message = encoder.Begin(
                    surface, buffer.AsSpan(0, surface.PixelBytes), frame, full: !encoder.HasSent);
                if (message is null)
                {
                    continue;
                }

                await client.SendFrameAsync(message.Encode(), client.Cancellation);
                encoder.Commit(surface, buffer.AsSpan(0, surface.PixelBytes));

                // **The drives' mechanics, as sounds** (#233's follow-up). The detector holds this
                // connection's last frame, so two pages never share one last state; the message is text
                // because the binary one has one job (§3.1), and it is sent after the frame so the page
                // plays the click with the picture it belongs to.
                int a = driveSounds.Observe(0, surface.Drive0, fromA);
                int b = driveSounds.Observe(1, surface.Drive1, fromB);

                if (a + b > 0)
                {
                    var sounds = System.Collections.Immutable.ImmutableArray.CreateBuilder<DriveSound>(a + b);
                    foreach (DriveSoundEvent sound in fromA.AsSpan(0, a))
                    {
                        sounds.Add(new DriveSound(sound.Drive, sound.Name, sound.Tracks));
                    }

                    foreach (DriveSoundEvent sound in fromB.AsSpan(0, b))
                    {
                        sounds.Add(new DriveSound(sound.Drive, sound.Name, sound.Tracks));
                    }

                    await client.SendTextAsync(SeamCodec.Encode(new SeamText(
                        SeamType.DriveSound, Sounds: sounds.ToImmutable())));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the client's own cancellation
        }
        catch (Exception failure)
        {
            Console.WriteLine($"  pump      the frame pump threw: {failure.GetType().Name}: {failure.Message}");
        }
        finally
        {
            if (resampler is not null)
            {
                // A slow page is a counted event on the server's side too: the resampler names the drop
                // it made, and the worklet's own underruns are the other end of the same cause.
                Console.WriteLine(
                    $"  sound     the page's resampler: {resampled:N0} sample(s) sent, " +
                    $"{resampler.Drops:N0} drop(s), {resampler.DroppedSamples:N0} sample(s) dropped");
            }
        }
    }

    // ---- the addresses ------------------------------------------------------------------------------

    /// <summary>The URL the token was printed with, on every address this host answers on.</summary>
    static IEnumerable<string> Addresses(int port, string token)
    {
        var addresses = new List<string> { $"http://127.0.0.1:{port}/?token={token}" };
        foreach (System.Net.NetworkInformation.NetworkInterface network in
                 System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
        {
            if (network.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up)
            {
                continue;
            }

            foreach (System.Net.NetworkInformation.UnicastIPAddressInformation unicast in
                     network.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    continue;
                }

                string ip = unicast.Address.ToString();
                if (ip.StartsWith("127.", StringComparison.Ordinal))
                {
                    continue;
                }

                addresses.Add($"http://{ip}:{port}/?token={token}");
            }
        }

        return addresses;
    }

    /// <summary>
    /// The page's version (#420): a SHA-256 content hash over every file under <c>ui/</c>, taken in
    /// relative-path order, cut to twelve hex digits. The whole directory is hashed — a changed WAV or
    /// worklet moves the version too — and the served HTML and the page's own fetches carry it as
    /// <c>?v=</c>, so a browser could keep every file for a year without ever pairing an old script with a
    /// new page.
    /// </summary>
    static string UiVersion(string root)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                     .OrderBy(file => Path.GetRelativePath(root, file).Replace('\\', '/'), StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(root, path).Replace('\\', '/');
            hash.AppendData(Encoding.UTF8.GetBytes(name));
            hash.AppendData([0]);
            hash.AppendData(File.ReadAllBytes(path));
            hash.AppendData([0]);
        }

        return Convert.ToHexString(hash.GetHashAndReset())[..12].ToLowerInvariant();
    }
}

/// <summary>One page: its socket, its seam session, its frame signal and the lock both writers take.</summary>
internal sealed class Client : IDisposable
{
    readonly HttpContext _context;
    readonly string _token;
    readonly SemaphoreSlim _send = new(1, 1);
    readonly SemaphoreSlim _frame = new(0, 1);
    readonly CancellationTokenSource _stopping = new();

    internal Client(Guid id, HttpContext context, string token, SeamSession session)
    {
        Id = id;
        _context = context;
        _token = token;
        Session = session;
    }

    internal Guid Id { get; }

    /// <summary>
    /// This page's own seam — one per connection (#233): its greeting, its socket's extensions, its
    /// pointer fractions and its audio rate. The machine, the projections and the command set are the
    /// process's; the page's facts are not.
    /// </summary>
    internal SeamSession Session { get; }

    internal WebSocket? Socket { get; private set; }
    internal bool Greeted { get; set; }
    internal CancellationToken Cancellation => _stopping.Token;

    /// <summary>
    /// Accepts with `permessage-deflate` — RFC 7692 with context takeover, the browser's own decoder
    /// (§3). The token is read once more here, because a socket can be opened without the page's files.
    /// </summary>
    internal async Task AcceptAsync()
    {
        if (!string.Equals(_context.Request.Query["token"], _token, StringComparison.Ordinal)
            && !string.Equals(_context.Request.Cookies["the-st-token"], _token, StringComparison.Ordinal))
        {
            _context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        // `DangerousEnableCompression` is ASP.NET Core's switch for RFC 7692 `permessage-deflate`; the
        // context takeover both ways is the default and is what §3 relies on (the page holds no decoder).
        var accept = new WebSocketAcceptContext
        {
            DangerousEnableCompression = true,
            ServerMaxWindowBits = 15
        };

        Socket = await _context.WebSockets.AcceptWebSocketAsync(accept);
    }

    internal void FrameReady()
    {
        // **A page that has gone is not the machine's business** (#269): `_frame` is disposed with the
        // client, and the loop can still be holding a reference it enumerated a moment earlier — a closed
        // page must cost one notification, never the loop.
        try
        {
            if (_frame.CurrentCount != 0)
            {
                return;
            }

            _frame.Release();
        }
        catch (SemaphoreFullException)
        {
            // a signal is already pending; one is enough
        }
        catch (ObjectDisposedException)
        {
            // the page closed between the loop's enumeration and this call
        }
    }

    internal Task WaitForFrameAsync() => _frame.WaitAsync(Cancellation);

    internal async Task SendTextAsync(string json)
    {
        if (Socket is null)
        {
            return;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(json);
        await _send.WaitAsync(Cancellation);
        try
        {
            await Socket.SendAsync(bytes, WebSocketMessageType.Text, true, Cancellation);
        }
        finally
        {
            _send.Release();
        }
    }

    internal async Task SendFrameAsync(byte[] bytes, CancellationToken token)
    {
        if (Socket is null)
        {
            return;
        }

        await _send.WaitAsync(token);
        try
        {
            await Socket.SendAsync(bytes, WebSocketMessageType.Binary, true, token);
        }
        finally
        {
            _send.Release();
        }
    }

    internal void Stop() => _stopping.Cancel();

    public void Dispose()
    {
        _stopping.Cancel();
        Socket?.Dispose();
        _send.Dispose();
        _frame.Dispose();
        _stopping.Dispose();
    }
}

/// <summary>The command line (`design/host-layer.md` §1): the port, the image, the tube, the table, the page.</summary>
internal sealed record Options(
    int Port,
    string Image,
    FrameMonitor Monitor,
    string? Layouts,
    string? Rows,
    string? Store,
    string? TosDirectory,
    bool Help)
{
    internal static Options Parse(string[] args)
    {
        int port = 8080;
        string image = "roms/emutos-1.4/etos256uk.img";
        var monitor = FrameMonitor.Colour;
        string? layouts = "research/keyboard-layouts.json";
        string? rows = "research/keyboard-rows.json";
        string? store = null;
        string? tosDirectory = null;
        bool help = false;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--port":
                    port = int.Parse(Next(args, ref index), CultureInfo.InvariantCulture);
                    break;
                case "--image":
                    image = Next(args, ref index);
                    break;
                case "--monitor":
                    monitor = Next(args, ref index) switch
                    {
                        "colour" or "color" => FrameMonitor.Colour,
                        "mono" => FrameMonitor.Mono,
                        var other => throw new ArgumentException($"'{other}' is neither 'colour' nor 'mono'")
                    };
                    break;
                case "--layouts":
                    layouts = Next(args, ref index);
                    break;
                case "--keyboard-rows":
                    rows = Next(args, ref index);
                    break;
                case "--store":
                    store = Next(args, ref index);
                    break;
                case "--tos-dir":
                    tosDirectory = Next(args, ref index);
                    break;
                case "-h":
                case "--help":
                    help = true;
                    break;
                default:
                    throw new ArgumentException($"unknown option '{args[index]}'");
            }
        }

        return new Options(port, image, monitor, layouts, rows, store, tosDirectory, help);
    }

    static string Next(string[] args, ref int index)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"'{args[index]}' needs a value");
        }

        return args[++index];
    }

    internal static int Usage()
    {
        Console.WriteLine(
            """
            the-st — the emulator, its page, and the token that gates it (#231, ADR 0020)

            usage: the-st [--port 8080] [--image PATH] [--monitor colour|mono]
                          [--layouts PATH] [--keyboard-rows PATH] [--store DIR]
                          [--tos-dir DIR]

              --port      the port to listen on, on 0.0.0.0 (default 8080)
              --image     the boot image (default roms/emutos-1.4/etos256uk.img, ADR 0010)
              --monitor   the tube plugged in: colour (SC1224) or mono (SM124)
              --layouts   the keyboard tables, for the page's keyboard panel
                          (default research/keyboard-layouts.json)
              --keyboard-rows  the keyboard's physical grid, the panel's rows and widths
                          (default research/keyboard-rows.json, #264)
              --store     the spool the page's disk images live in — a directory beside
                          the binary by default, never under ui/ (#234)
              --tos-dir   an extra directory of the owner's own TOS 1.62 images, verified
                          against roms/tos-hashes.json and offered in the page's
                          operating-system selector beside the ones uploaded into the store
                          (#295, #334, ADR 0010 §4). Without either, the two TOS entries
                          are listed and explained, never hidden

            The server prints one URL per address with a random token. A request without the token is
            refused before it reaches any verb; the first one that carries it earns a cookie.
            """);
        return 1;
    }
}

