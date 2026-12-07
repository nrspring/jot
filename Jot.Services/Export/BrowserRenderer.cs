using System.Diagnostics;
using System.Globalization;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jot.Services.Export;

/// <summary>
/// Turns a web page into a PDF or a picture, using the Edge (or Chrome) already on the computer, run unseen and told what
/// to do over its DevTools protocol. A new copy with an empty profile is started each time and closed afterwards.
/// </summary>
public static class BrowserRenderer
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    /// <summary>The tallest picture the browser can take.</summary>
    private const int TallestPicture = 16000;

    public static Task<byte[]> ToPdfAsync(string html, CancellationToken ct = default) => RunAsync(html, async (page, token) =>
    {
        var metric = RegionInfo.CurrentRegion.IsMetric;
        var printed = await page.SendAsync("Page.printToPDF", new JsonObject
        {
            ["printBackground"] = true,
            ["preferCSSPageSize"] = true,
            ["paperWidth"] = metric ? 8.27 : 8.5,
            ["paperHeight"] = metric ? 11.69 : 11
        }, token);

        return Convert.FromBase64String((string)printed["data"]!);
    }, ct);

    /// <summary>A JPEG of the whole page, at twice its size so it stays sharp, or less when it is very long.</summary>
    public static Task<byte[]> ToPictureAsync(string html, CancellationToken ct = default) => RunAsync(html, async (page, token) =>
    {
        // Where the page's content is: a note is centred in the window, so it doesn't start at the left edge.
        var place = await page.EvaluateAsync("(() => { const r = document.querySelector('main').getBoundingClientRect(); return [Math.floor(r.left), Math.floor(r.top), Math.ceil(r.width), Math.ceil(r.height)]; })()", token);
        var left = (int)place![0]!;
        var top = (int)place[1]!;
        var width = Math.Max(1, (int)place[2]!);
        var height = Math.Max(1, (int)place[3]!);
        if (height > TallestPicture)
            throw new InvalidOperationException("This is too long for one picture. Select part of it, or save a PDF.");

        var scale = Math.Min(2.0, (double)TallestPicture / height);
        var picture = await page.SendAsync("Page.captureScreenshot", new JsonObject
        {
            ["format"] = "jpeg",
            ["quality"] = 95,
            ["captureBeyondViewport"] = true,
            ["clip"] = new JsonObject { ["x"] = left, ["y"] = top, ["width"] = width, ["height"] = height, ["scale"] = scale }
        }, token);

        return Convert.FromBase64String((string)picture["data"]!);
    }, ct);

    /// <summary>The browser to use, or null when there is none.</summary>
    public static string? FindBrowser()
    {
        IEnumerable<string> places;
        if (OperatingSystem.IsWindows())
        {
            var folders = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData }
                .Select(Environment.GetFolderPath)
                .ToList();
            places = new[] { @"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe" }
                .SelectMany(program => folders.Select(folder => Path.Combine(folder, program)));
        }
        else if (OperatingSystem.IsMacOS())
        {
            places = ["/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge", "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome", "/Applications/Chromium.app/Contents/MacOS/Chromium"];
        }
        else
        {
            places = ["/usr/bin/microsoft-edge", "/usr/bin/google-chrome", "/usr/bin/chromium", "/usr/bin/chromium-browser"];
        }

        return places.FirstOrDefault(File.Exists);
    }

    private static async Task<T> RunAsync<T>(string html, Func<Connection, CancellationToken, Task<T>> work, CancellationToken ct)
    {
        var program = FindBrowser() ?? throw new InvalidOperationException("Saving a PDF or picture needs Microsoft Edge or Google Chrome, and Jot found neither. Save as HTML instead.");
        var profile = Directory.CreateTempSubdirectory("jot-export-").FullName;
        Process? browser = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Patience);
        var token = timeout.Token;

        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var argument in new[] { "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--hide-scrollbars", "--remote-debugging-port=0", "--user-data-dir=" + profile, "about:blank" })
                start.ArgumentList.Add(argument);

            browser = Process.Start(start) ?? throw new InvalidOperationException("The browser didn't start.");

            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(await AddressAsync(profile, token), token);
            var connection = new Connection(socket);

            var target = await connection.SendAsync("Target.createTarget", new JsonObject { ["url"] = "about:blank" }, token);
            var attached = await connection.SendAsync("Target.attachToTarget", new JsonObject { ["targetId"] = (string)target["targetId"]!, ["flatten"] = true }, token);
            connection.Session = (string)attached["sessionId"]!;

            // Wide enough that the page decides its own width.
            await connection.SendAsync("Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = 1280, ["height"] = 800, ["deviceScaleFactor"] = 1, ["mobile"] = false }, token);
            var tree = await connection.SendAsync("Page.getFrameTree", [], token);
            await connection.SendAsync("Page.setDocumentContent", new JsonObject { ["frameId"] = (string)tree["frameTree"]!["frame"]!["id"]!, ["html"] = html }, token);
            await connection.EvaluateAsync("Promise.all([...document.images].map(i => i.decode().catch(() => {}))).then(() => document.fonts.ready).then(() => true)", token);

            return await work(connection, token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("The browser took too long.");
        }
        finally
        {
            await CloseAsync(browser, profile);
        }
    }

    /// <summary>The browser writes the port it chose into its profile once it is listening.</summary>
    private static async Task<Uri> AddressAsync(string profile, CancellationToken ct)
    {
        var file = Path.Combine(profile, "DevToolsActivePort");
        while (true)
        {
            try
            {
                if (File.Exists(file) && await File.ReadAllLinesAsync(file, ct) is [var port, var path, ..])
                    return new Uri($"ws://127.0.0.1:{port}{path}");
            }
            catch (IOException)
            {
                // Still being written.
            }

            await Task.Delay(50, ct);
        }
    }

    private static async Task CloseAsync(Process? browser, string profile)
    {
        try
        {
            if (browser is { HasExited: false })
            {
                browser.Kill(entireProcessTree: true);
                await browser.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            // Already gone, or going.
        }
        finally
        {
            browser?.Dispose();
        }

        // Its files can stay locked for a moment after it exits. What can't be removed is left to the system's temp clean-up.
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                Directory.Delete(profile, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(200);
            }
        }
    }

    /// <summary>One message at a time over the socket: a command goes out, and everything is read until its answer.</summary>
    private sealed class Connection(ClientWebSocket socket)
    {
        private int _id;

        public string? Session { get; set; }

        public async Task<JsonObject> SendAsync(string method, JsonObject parameters, CancellationToken ct)
        {
            var id = ++_id;
            var message = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters };
            if (Session is not null)
                message["sessionId"] = Session;

            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes<JsonNode>(message), WebSocketMessageType.Text, true, ct);

            var buffer = new byte[64 * 1024];
            using var received = new MemoryStream();
            while (true)
            {
                received.SetLength(0);
                ValueWebSocketReceiveResult part;
                do
                {
                    part = await socket.ReceiveAsync(buffer.AsMemory(), ct);
                    if (part.MessageType == WebSocketMessageType.Close)
                        throw new InvalidOperationException("The browser closed unexpectedly.");

                    received.Write(buffer, 0, part.Count);
                } while (!part.EndOfMessage);

                var reply = JsonNode.Parse(received.GetBuffer().AsSpan(0, (int)received.Length))!.AsObject();
                if ((int?)reply["id"] != id)
                    continue;

                if (reply["error"] is { } error)
                    throw new InvalidOperationException($"The browser couldn't do that: {(string?)error["message"]}");

                return reply["result"]!.AsObject();
            }
        }

        public async Task<JsonNode?> EvaluateAsync(string expression, CancellationToken ct)
        {
            var result = await SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = expression, ["awaitPromise"] = true, ["returnByValue"] = true }, ct);
            return result["result"]?["value"];
        }
    }
}
