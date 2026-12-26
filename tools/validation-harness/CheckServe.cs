using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TheST.Emulator.Seam;

namespace TheST.Harness;

/// <summary>
/// <c>check-serve</c> — #287: the shell's door. N pages open and close mid-publish, and the frames keep
/// advancing.
///
/// <para>
/// <b>Why a process and not a bench.</b> #269's guards live in the shell's own loop (<c>Program.cs</c>: a
/// page that has gone must cost one notification, never the loop), and nothing above the socket can prove
/// them: the harness's <c>check-host-loop</c> drives the mailbox in-process, where a disposed page's
/// semaphore is a local. This row starts the real shell — its Kestrel, its token, its run loop — and walks
/// the storm the owner hit: pages that connect, take one frame, and vanish without a close handshake.
/// </para>
///
/// <para>
/// <b>What it asserts.</b> The shell prints its page's address; a page is greeted and the machine is
/// running; twenty pages are opened and aborted mid-publish; a page that arrives afterwards is greeted
/// again, and its <c>status</c> projection shows the frame counter has advanced past where it was — the
/// loop never died. The static files still answer, which is what a page needs to come back at all.
/// </para>
/// </summary>
internal static class ServeChecks
{
    const string HostDll = "src/TheST.Host/bin/Debug/net11.0/TheST.Host.dll";

    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";

    /// <summary>The storm: #269's reproduction had N pages open and close while the loop published.</summary>
    const int StormClients = 20;

    static int _failures;

    internal static int Run(string[] args)
    {
        _failures = 0;
        string image = args.Length > 0 ? args[0] : DefaultImage;

        Console.WriteLine("check-serve — #287: N pages open and close mid-publish, and the frames keep advancing");
        Console.WriteLine();

        if (!File.Exists(HostDll))
        {
            Console.Error.WriteLine($"check-serve: no shell at {HostDll} — build the solution first");
            return 1;
        }

        int port = FreePort();
        using var shell = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                ArgumentList = { HostDll, "--port", port.ToString(CultureInfo.InvariantCulture), "--image", image },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            }
        };

        try
        {
            shell.Start();
            string? token = WaitForToken(shell, TimeSpan.FromSeconds(60));

            Check(token is not null,
                "the shell starts and prints the page's address, token and all",
                token is null ? "no `token=` line on its stdout in 60 s" : $"127.0.0.1:{port}, token {token[..Math.Min(8, token.Length)]}…");

            if (token is null)
            {
                return Report();
            }

            string uri = $"ws://127.0.0.1:{port}/seam?token={token}";

            // ---- 1. one page: greeted, and the machine is running --------------------------------
            using (var first = new Page(uri))
            {
                bool greeted = first.Greet(TimeSpan.FromSeconds(30));
                long framesBefore = greeted ? first.FramesAfter(TimeSpan.FromSeconds(20)) : -1;

                Check(greeted,
                    "a page connects and is greeted — the shell answers a stranger before it publishes",
                    greeted ? $"welcome, format {first.Format}, {first.FramePeriodMs:F3} ms a frame" : "no welcome in 30 s");

                Check(framesBefore > 0,
                    "and the machine is running under it — the frame counter is the shell's own",
                    $"frames = {framesBefore.ToString(CultureInfo.InvariantCulture)}");
            }

            // ---- 2. the storm: N pages, opened and dropped without a close -----------------------
            long framesBeforeStorm = Measure(uri);
            int opened = 0;
            for (int index = 0; index < StormClients; index++)
            {
                var page = new Page(uri);
                if (page.Greet(TimeSpan.FromSeconds(20)))
                {
                    opened++;
                    page.TakeOneFrame(TimeSpan.FromSeconds(5));   // a publish in flight when the socket dies
                }

                page.Abort();                   // no CloseAsync: the socket dies under the loop, as a tab does
            }

            Check(opened == StormClients,
                $"twenty pages open and drop mid-publish — the socket dies under the loop, never a close handshake",
                $"{opened} of {StormClients} greeted before the drop");

            Check(!shell.HasExited,
                "the shell is still the same process after the storm — no restart, no crash",
                shell.HasExited ? $"exit code {shell.ExitCode}" : $"pid {shell.Id}");

            // ---- 3. the page that comes back ------------------------------------------------------
            long framesAfterStorm = Measure(uri);

            Check(framesAfterStorm > framesBeforeStorm,
                "the loop never died — a page that arrives after the storm sees the frame counter past where it was",
                $"frames {framesBeforeStorm.ToString(CultureInfo.InvariantCulture)} → {framesAfterStorm.ToString(CultureInfo.InvariantCulture)}");

            Check(framesAfterStorm - framesBeforeStorm < 100_000,
                "and the counter advanced by frames, not by a restart's own count",
                $"{framesAfterStorm - framesBeforeStorm} frame(s) between the two reads");

            // ---- 4. the files a page needs to come back -------------------------------------------
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            using HttpResponseMessage file = http.GetAsync($"index.html?token={token}").GetAwaiter().GetResult();
            string body = file.Content.ReadAsStringAsync().GetAwaiter().GetResult();

            Check(file.IsSuccessStatusCode && body.Contains("<canvas", StringComparison.Ordinal),
                "and the page's own files still answer — the way back in",
                $"index.html {(int)file.StatusCode}, {body.Length} bytes");

            // ---- 5. the page's version (#420): a hashed, cache-busted page and its Cache-Control ---------
            Match version = Regex.Match(body, "<meta name=\"the-st-ui\" content=\"([0-9a-f]{12})\">");
            string hash = version.Success ? version.Groups[1].Value : string.Empty;

            Check(version.Success
                  && body.Contains($"href=\"style.css?v={hash}\"", StringComparison.Ordinal)
                  && body.Contains($"src=\"main.js?v={hash}\"", StringComparison.Ordinal),
                "the HTML names the page's version (#420), and its stylesheet and script carry it as ?v=",
                version.Success ? $"the-st-ui {hash}" : "no <meta name=\"the-st-ui\"> in the served HTML");

            Check(file.Headers.CacheControl?.NoCache == true,
                "index.html answers no-cache — a plain reload always revalidates and sees a new build",
                $"Cache-Control: {file.Headers.CacheControl?.ToString() ?? "absent"}");

            using HttpResponseMessage script = http.GetAsync($"main.js?v={hash}&token={token}").GetAwaiter().GetResult();
            Check(version.Success && script.IsSuccessStatusCode
                  && script.Headers.CacheControl?.Public == true
                  && script.Headers.CacheControl?.MaxAge == TimeSpan.FromDays(365)
                  && script.Headers.CacheControl?.Extensions.Any(extension => extension.Name == "immutable") == true,
                "a versioned script is immutable for a year — the URL changes with the bytes",
                $"main.js {(int)script.StatusCode}, Cache-Control: {script.Headers.CacheControl?.ToString() ?? "absent"}");

            using HttpResponseMessage bare = http.GetAsync($"main.js?token={token}").GetAwaiter().GetResult();
            Check(bare.IsSuccessStatusCode && bare.Headers.CacheControl?.NoCache == true,
                "an unversioned script is no-cache — nothing can be kept past a revalidation by accident",
                $"main.js {(int)bare.StatusCode}, Cache-Control: {bare.Headers.CacheControl?.ToString() ?? "absent"}");

            // ---- 6. the store's TOS image (#334): uploaded through the page's own chunks, listed in the
            //         operating-system selector, never a row of the drive selectors, refused by disk-insert --
            using var tos = ServeTosImage(image);
            Check(tos.Token is not null,
                "a second shell starts on a fixture store and accept-list — the TOS half is a directory, not a flag",
                tos.Token is null ? "no `token=` line on its stdout in 60 s" : $"127.0.0.1:{tos.Port}");

            if (tos.Token is not null)
            {
                using var page = new Page($"ws://127.0.0.1:{tos.Port}/seam?token={tos.Token}");
                bool ready = page.Greet(TimeSpan.FromSeconds(30));
                Check(ready, "its page is greeted", ready ? "welcome" : "no welcome in 30 s");

                string? before = ready ? page.Projection("images") : null;
                var beforeUk = before is null
                    ? (Available: true, Language: (string?)null, Reason: (string?)"no images projection")
                    : EntryNamed(before, "tos162-uk");
                Check(before is not null && !beforeUk.Available
                      && (beforeUk.Reason ?? "").Contains("no TOS 1.62 image is in the store", StringComparison.Ordinal),
                    "an empty store lists TOS 1.62 unavailable, and the reason says the store is where one goes",
                    beforeUk.Reason ?? "available");

                SeamText? uploaded = ready ? UploadWholeTos(page, tos.Synthetic) : null;
                Check(uploaded is { Complete: true, Format: "tos" } && uploaded.Hash is not null && uploaded.Name == "tos162uk.rom",
                    "the TOS image uploads through the same `upload` chunks a disk takes, and is spooled as `tos`",
                    uploaded is null ? "no completed upload-ack" : $"{uploaded.Name}, {uploaded.Format}, {uploaded.Bytes} B");

                string? after = ready ? page.Projection("images") : null;
                var afterUk = after is null
                    ? (Available: false, Language: (string?)null, Reason: (string?)"no images projection")
                    : EntryNamed(after, "tos162-uk");
                Check(after is not null && afterUk.Available && afterUk.Language == "United Kingdom",
                    "the same shell's `images` projection now lists it in the TOS 1.62 UK slot — no restart in between",
                    afterUk.Available ? $"available, language '{afterUk.Language}'" : afterUk.Reason ?? "unavailable");

                string? store = ready ? page.Projection("store") : null;
                Check(store is not null && JsonDocument.Parse(store).RootElement.GetProperty("entries").GetArrayLength() == 0,
                    "the `store` projection has no row for it — the drive selectors list disks only",
                    store is null ? "no store projection" : $"{JsonDocument.Parse(store).RootElement.GetProperty("entries").GetArrayLength()} row(s)");

                string? handle = uploaded?.Hash is null ? null : $"{uploaded.Hash}.{uploaded.Format}";
                SeamText? refused = ready && handle is not null ? page.Command("disk-insert", $"0:{handle}") : null;
                Check(refused is not null && refused.Ok == false
                      && (refused.Error ?? "").Contains("TOS 1.62 image, not a disk", StringComparison.Ordinal),
                    "`disk-insert` refuses the store's TOS image by name",
                    refused?.Error ?? "no answer");

                // The selector's verb takes it while the machine is off, and the identity cells follow the bytes.
                SeamText? off = ready ? page.Command("power", "off") : null;
                SeamText? chosen = ready && off is { Ok: true } ? page.Command("boot-image", "tos162-uk") : null;
                string? identity = ready ? page.Projection("machine-identity") : null;
                using JsonDocument identityDoc = identity is null ? JsonDocument.Parse("{}") : JsonDocument.Parse(identity);
                JsonElement root = identityDoc.RootElement;
                Check(chosen is { Ok: true }
                      && root.TryGetProperty("os", out JsonElement identityOs) && identityOs.GetString() == "TOS"
                      && root.TryGetProperty("osVersion", out JsonElement identityVersion) && identityVersion.GetString() == "1.62",
                    "`boot-image tos162-uk` takes the stored image, and the identity cells say TOS 1.62",
                    chosen is null ? "no command answer" : chosen.Error ?? $"{root.GetProperty("os").GetString()} {root.GetProperty("osVersion").GetString()} · {root.GetProperty("language").GetString()}");
            }

            Console.WriteLine();
        }
        finally
        {
            try
            {
                if (!shell.HasExited)
                {
                    shell.Kill(entireProcessTree: true);
                    shell.WaitForExit(5_000);
                }
            }
            catch (InvalidOperationException)
            {
                // already gone
            }
        }

        return Report();
    }

    static int Report()
    {
        Console.WriteLine(_failures == 0
            ? "serve PASS — greeted, stormed with twenty dropped pages, the frames still advancing"
            : $"serve FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    /// <summary>Reads the shell's stdout until the line carrying the page's token, then stops reading.</summary>
    static string? WaitForToken(Process shell, TimeSpan within)
    {
        var deadline = DateTime.UtcNow + within;
        while (DateTime.UtcNow < deadline)
        {
            string? line = shell.StandardOutput.ReadLine();
            if (line is null)
            {
                if (shell.HasExited)
                {
                    return null;
                }

                continue;
            }

            Match match = Regex.Match(line, @"token=([A-Za-z0-9_\-]+)", RegexOptions.CultureInvariant);
            if (match.Success)
            {
                return match.Groups[1].Value;
            }
        }

        return null;
    }

    /// <summary>The frame counter, read through the seam by a page that connects, asks and leaves.</summary>
    static long Measure(string uri)
    {
        using var page = new Page(uri);
        if (!page.Greet(TimeSpan.FromSeconds(20)))
        {
            return -1;
        }

        return page.Frames();
    }

    static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    // ---- the store's TOS image (#334) -----------------------------------------------------------------

    /// <summary>
    /// A second shell whose working directory carries a fixture accept-list (`roms/tos-hashes.json`)
    /// and an empty store: it is the live witness that a TOS 1.62 image uploaded through the page's own
    /// upload lands in the operating-system selector, never in a drive's list, without a restart.
    /// </summary>
    static TosShell ServeTosImage(string image)
    {
        string root = Path.Combine(Path.GetTempPath(), "the-st-serve-tos-" + Environment.ProcessId);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(Path.Combine(root, "roms"));
        Directory.CreateDirectory(Path.Combine(root, "store"));

        byte[] synthetic = SyntheticTos();
        string digest = Convert.ToHexString(SHA256.HashData(synthetic)).ToLowerInvariant();
        File.WriteAllText(Path.Combine(root, "roms", "tos-hashes.json"),
            "{\"accepted\": {\"1.62-uk-synthetic\": {\"sha256\": \"" + digest
            + "\", \"language\": \"United Kingdom\", \"provenance\": \"synthetic\"}}}");

        int port = FreePort();
        var shell = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                ArgumentList =
                {
                    Path.GetFullPath(HostDll), "--port", port.ToString(CultureInfo.InvariantCulture),
                    "--image", Path.GetFullPath(image),
                    "--store", Path.Combine(root, "store"),
                    "--layouts", Path.GetFullPath("research/keyboard-layouts.json"),
                    "--keyboard-rows", Path.GetFullPath("research/keyboard-rows.json"),
                }
            }
        };

        shell.Start();
        string? token = WaitForToken(shell, TimeSpan.FromSeconds(60));

        if (token is not null)
        {
            // The token line is printed before Kestrel listens, so wait for the port to accept a connection
            // before a page tries to greet it — a refused connect is not a retried one.
            DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    using var probe = new TcpClient();
                    probe.Connect(IPAddress.Loopback, port);
                    break;
                }
                catch (SocketException)
                {
                    Thread.Sleep(50);
                }
            }
        }

        return new TosShell(shell, root, port, token, synthetic);
    }

    /// <summary>A synthetic TOS 1.62 image: header, PAL country code, and a pattern past the header.</summary>
    static byte[] SyntheticTos()
    {
        var bytes = new byte[262_144];
        bytes[0] = 0x60; bytes[1] = 0x2E; bytes[2] = 0x01; bytes[3] = 0x62;
        bytes[0x1D] = 1;
        for (int at = 0x40; at < bytes.Length; at++)
        {
            bytes[at] = (byte)((at * 31) ^ (at >> 8));
        }

        return bytes;
    }

    /// <summary>Uploads a file the way the page does — 48 KiB of base64 a chunk — and answers the last ack.</summary>
    static SeamText? UploadWholeTos(Page page, byte[] image)
    {
        const int Chunk = 48 * 1024;
        SeamText? last = null;
        int id = 1;
        for (int offset = 0; offset < image.Length; offset += Chunk)
        {
            int count = Math.Min(Chunk, image.Length - offset);
            SeamText? ack = page.Upload(id, "tos162uk.rom", offset, image.Length, image.AsSpan(offset, count).ToArray());
            if (ack is null || ack.Error is not null)
            {
                return ack;
            }

            if (ack.Complete)
            {
                last = ack;
            }
        }

        return last;
    }

    /// <summary>The named entry's `available`, `language` and `reason` out of an `images` projection.</summary>
    static (bool Available, string? Language, string? Reason) EntryNamed(string json, string id)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        foreach (JsonElement entry in document.RootElement.GetProperty("images").EnumerateArray())
        {
            if (entry.GetProperty("id").GetString() == id)
            {
                return (entry.GetProperty("available").GetBoolean(),
                    entry.TryGetProperty("language", out JsonElement language) ? language.GetString() : null,
                    entry.TryGetProperty("reason", out JsonElement reason) ? reason.GetString() : null);
            }
        }

        return (false, null, "no such entry");
    }

    /// <summary>The fixture shell of the TOS leg: its process, its working directory, its port and its image.</summary>
    sealed class TosShell : IDisposable
    {
        readonly Process _shell;
        readonly string _root;

        internal TosShell(Process shell, string root, int port, string? token, byte[] synthetic)
        {
            _shell = shell;
            _root = root;
            Port = port;
            Token = token;
            Synthetic = synthetic;
        }

        internal int Port { get; }

        internal string? Token { get; }

        internal byte[] Synthetic { get; }

        public void Dispose()
        {
            try
            {
                if (!_shell.HasExited)
                {
                    _shell.Kill(entireProcessTree: true);
                    _shell.WaitForExit(5_000);
                }
            }
            catch (InvalidOperationException)
            {
                // already gone
            }

            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // a fixture left behind is the temp directory's problem
            }
        }
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }

    /// <summary>One page: the socket, the greeting, and the two questions this row needs to ask it.</summary>
    sealed class Page : IDisposable
    {
        readonly ClientWebSocket _socket = new();
        readonly string _uri;

        internal Page(string uri) => _uri = uri;

        internal string? Format { get; private set; }

        internal double FramePeriodMs { get; private set; }

        /// <summary>Connects and sends `hello`, then waits for `welcome` — the page's own first two messages.</summary>
        internal bool Greet(TimeSpan within)
        {
            try
            {
                using var deadline = new CancellationTokenSource(within);
                _socket.ConnectAsync(new Uri(_uri), deadline.Token).GetAwaiter().GetResult();
                Send(SeamCodec.Encode(new SeamText(SeamType.Hello, Id: 1, Extensions: string.Empty, AudioRate: 48_000)), deadline.Token);

                while (true)
                {
                    string? text = ReceiveText(deadline.Token);
                    if (text is null)
                    {
                        return false;
                    }

                    SeamText answer = SeamCodec.Decode(text);
                    if (answer.Type != SeamType.Welcome)
                    {
                        continue;
                    }

                    Format = answer.Format;
                    FramePeriodMs = answer.FramePeriodMs;
                    return true;
                }
            }
            catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or InvalidOperationException or ObjectDisposedException)
            {
                return false;
            }
        }

        /// <summary>
        /// The frame counter, polled until the machine has published something: the shell powers its
        /// machine up on the page's arrival, so the first answer can honestly be zero.
        /// </summary>
        internal long FramesAfter(TimeSpan within)
        {
            DateTime deadline = DateTime.UtcNow + within;
            long frames = 0;
            while (DateTime.UtcNow < deadline)
            {
                frames = Frames();
                if (frames > 0)
                {
                    return frames;
                }

                Thread.Sleep(100);
            }

            return frames;
        }

        /// <summary>Asks the `status` projection and reads the machine's own frame counter out of it.</summary>
        internal long Frames()
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                Send(SeamCodec.Encode(new SeamText(SeamType.Projection, Id: 2, Kind: "status")), deadline.Token);

                while (true)
                {
                    string? text = ReceiveText(deadline.Token);
                    if (text is null)
                    {
                        return -1;
                    }

                    SeamText answer = SeamCodec.Decode(text);
                    if (answer.Type != SeamType.ProjectionAnswer || answer.Kind != "status" || answer.Value is null)
                    {
                        continue;
                    }

                    using JsonDocument document = JsonDocument.Parse(answer.Value);
                    return document.RootElement.GetProperty("frames").GetInt64();
                }
            }
            catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or JsonException or KeyNotFoundException or ObjectDisposedException)
            {
                return -1;
            }
        }

        /// <summary>A binary frame is a publish: taking one is what makes the drop land mid-publish.</summary>
        internal void TakeOneFrame(TimeSpan within)
        {
            using var deadline = new CancellationTokenSource(within);
            var buffer = new byte[64 * 1024];
            try
            {
                _socket.ReceiveAsync(buffer, deadline.Token).GetAwaiter().GetResult();
            }
            catch (Exception exception) when (exception is WebSocketException or OperationCanceledException)
            {
                // the next frame will do; the row is about the loop, not this socket
            }
        }

        /// <summary>Asks one projection and returns its value's JSON, or null when the socket gave none.</summary>
        internal string? Projection(string kind)
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                Send(SeamCodec.Encode(new SeamText(SeamType.Projection, Id: 3, Kind: kind)), deadline.Token);

                while (true)
                {
                    string? text = ReceiveText(deadline.Token);
                    if (text is null)
                    {
                        return null;
                    }

                    SeamText answer = SeamCodec.Decode(text);
                    if (answer.Type == SeamType.ProjectionAnswer && answer.Kind == kind)
                    {
                        return answer.Value;
                    }
                }
            }
            catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or JsonException or ObjectDisposedException)
            {
                return null;
            }
        }

        /// <summary>Sends one verb and answers its `command-answer` (ok, or the refusal's sentence).</summary>
        internal SeamText? Command(string name, string? argument)
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                Send(SeamCodec.Encode(new SeamText(SeamType.Command, Id: 4, Name: name, Argument: argument)), deadline.Token);

                while (true)
                {
                    string? text = ReceiveText(deadline.Token);
                    if (text is null)
                    {
                        return null;
                    }

                    SeamText answer = SeamCodec.Decode(text);
                    if (answer.Type == SeamType.CommandAnswer)
                    {
                        return answer;
                    }
                }
            }
            catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or JsonException or ObjectDisposedException)
            {
                return null;
            }
        }

        /// <summary>One upload chunk, as the page sends it, answered by its `upload-ack`.</summary>
        internal SeamText? Upload(int id, string name, int offset, int total, byte[] chunk)
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                Send(SeamCodec.Encode(new SeamText(
                    SeamType.Upload,
                    Id: id,
                    Name: name,
                    Offset: offset,
                    Total: total,
                    Data: Convert.ToBase64String(chunk))), deadline.Token);

                while (true)
                {
                    string? text = ReceiveText(deadline.Token);
                    if (text is null)
                    {
                        return null;
                    }

                    SeamText answer = SeamCodec.Decode(text);
                    if (answer.Type == SeamType.UploadAck)
                    {
                        return answer;
                    }
                }
            }
            catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or JsonException or ObjectDisposedException)
            {
                return null;
            }
        }

        internal void Abort()
        {
            try
            {
                _socket.Abort();
            }
            catch (ObjectDisposedException)
            {
                // already gone
            }

            _socket.Dispose();
        }

        public void Dispose()
        {
            Abort();
        }

        void Send(string text, CancellationToken token)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            _socket.SendAsync(bytes, WebSocketMessageType.Text, true, token).GetAwaiter().GetResult();
        }

        /// <summary>
        /// The next text message, with every binary frame in between stepped over: the shell publishes
        /// frames continuously, so a page that reads one message and gives up would see a picture and never
        /// its greeting.
        /// </summary>
        string? ReceiveText(CancellationToken token)
        {
            var buffer = new byte[256 * 1024];
            while (true)
            {
                using var message = new MemoryStream();
                while (true)
                {
                    WebSocketReceiveResult result = _socket.ReceiveAsync(buffer, token).GetAwaiter().GetResult();
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        return null;
                    }

                    message.Write(buffer, 0, result.Count);
                    if (result.EndOfMessage)
                    {
                        if (result.MessageType == WebSocketMessageType.Text)
                        {
                            return Encoding.UTF8.GetString(message.ToArray());
                        }

                        break;   // a frame: read on for the text this row is waiting for
                    }
                }
            }
        }
    }
}
