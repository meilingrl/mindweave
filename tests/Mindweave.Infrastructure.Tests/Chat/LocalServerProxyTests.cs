using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Mindweave.FakeMcpServer;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Health check P3-5. A model server on this machine is reached directly, whatever proxy the
/// environment names (requirements §10.11.2, item 5: "Answers from a model on this computer stay on this computer"; the
/// form allows plain http for such an address because the key never leaves the machine).
/// .NET reads the proxy variables once per process, so the app's own wiring runs in a child process (Mindweave.TestHost,
/// command use-local-model): it saves a connection with a key, fetches the model list, tests the connection and asks a
/// question. Two sockets listen on this machine: the model server, and a stand-in for the proxy that answers the way a
/// forwarding proxy would pass the server's answer on. Whatever reaches the second one has left for the proxy.
/// Health check P6-2 adds the rule's other two users, a tool server (use-local-tool-server) and an embedding model
/// (use-local-embedding).
/// </summary>
public sealed class LocalServerProxyTests : IDisposable
{
    private const string Key = "sk-local-test-key";
    private const string Question = "QUESTION-MARKER-P3-5";
    private const string EmbeddingText = "EMBEDDING-MARKER-P6-2";

    private static readonly string[] ProxyVariables = ["http_proxy", "HTTP_PROXY", "https_proxy", "HTTPS_PROXY", "all_proxy", "ALL_PROXY", "no_proxy", "NO_PROXY"];

    private readonly TempDataDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    /// <summary>The host as written in the address, the variable that names the proxy, and no_proxy.</summary>
    public static TheoryData<string, string, string?> Environments => new()
    {
        { "localhost", "http_proxy", null },
        { "localhost", "HTTP_PROXY", null },
        { "localhost", "ALL_PROXY", null },
        { "127.0.0.1", "http_proxy", "localhost" }, // no_proxy holds another spelling of this machine.
        { "[::1]", "http_proxy", "localhost,127.0.0.1,::1,.local" }, // The no_proxy of the owner's terminal on the Mac.
    };

    [Theory]
    [MemberData(nameof(Environments))]
    public async Task A_model_server_on_this_machine_is_reached_directly_whatever_proxy_the_environment_names(string host, string variable, string? noProxy)
    {
        using var server = new FakeServer(host == "[::1]" ? IPAddress.IPv6Loopback : IPAddress.Loopback);
        using var proxy = new FakeServer(IPAddress.Loopback);

        var output = await UseLocalModelAsync($"http://{host}:{server.Port}/v1", variable, $"http://127.0.0.1:{proxy.Port}", noProxy);

        Assert.Contains("answered OK", output, StringComparison.Ordinal); // The app saved the connection and got its answer.
        Assert.True(proxy.Requests.IsEmpty, $"The proxy received {proxy.Requests.Count} request(s) meant for the server on this machine:\n{Describe(proxy, Question)}");
        Assert.Contains(server.Requests, r => r.Contains(Question, StringComparison.Ordinal));
    }

    /// <summary>The control: with the host in no_proxy exactly as written, the same run passes, so the check above can pass.</summary>
    [Fact]
    public async Task With_the_host_named_in_no_proxy_the_requests_go_to_the_server()
    {
        using var server = new FakeServer(IPAddress.Loopback);
        using var proxy = new FakeServer(IPAddress.Loopback);

        var output = await UseLocalModelAsync($"http://localhost:{server.Port}/v1", "http_proxy", $"http://127.0.0.1:{proxy.Port}", "localhost");

        Assert.Contains("answered OK", output, StringComparison.Ordinal);
        Assert.True(proxy.Requests.IsEmpty, Describe(proxy, Question));
        Assert.Contains(server.Requests, r => r.StartsWith("GET /v1/models ", StringComparison.Ordinal) && r.Contains($"Authorization: Bearer {Key}", StringComparison.Ordinal));
        Assert.Contains(server.Requests, r => r.StartsWith("POST /v1/chat/completions ", StringComparison.Ordinal) && r.Contains(Question, StringComparison.Ordinal));
    }

    /// <summary>
    /// Health check P6-2: the other two users of the rule. A tool server at an address on this machine gets its secret header
    /// and its calls directly (command use-local-tool-server, the app's MCP connector).
    /// </summary>
    [Fact]
    public async Task A_tool_server_on_this_machine_is_reached_directly_with_its_header()
    {
        await using var server = new FakeHttpServer();
        using var proxy = new FakeServer(IPAddress.Loopback);

        var output = await RunHostAsync(["use-local-tool-server", _dir.Paths.DataDirectory, server.Url.AbsoluteUri, "X-Credential", Key], $"http://127.0.0.1:{proxy.Port}");

        // First: the stand-in proxy does not speak MCP, so a call sent through it fails and the output says only that.
        Assert.True(proxy.Requests.IsEmpty, $"The proxy received {proxy.Requests.Count} request(s) meant for the tool server on this machine:\n{Describe(proxy)}");
        Assert.Contains("called echo: OK", output, StringComparison.Ordinal);
        lock (server.Server.Headers)
        {
            Assert.Contains(server.Server.Headers, h => h.TryGetValue("X-Credential", out var value) && value == Key);
        }
    }

    /// <summary>Health check P6-2: the conversation text sent for search by meaning goes directly to an embedding model on this machine.</summary>
    [Fact]
    public async Task An_embedding_model_on_this_machine_is_reached_directly()
    {
        using var server = new FakeServer(IPAddress.Loopback);
        using var proxy = new FakeServer(IPAddress.Loopback);

        var output = await RunHostAsync(["use-local-embedding", _dir.Paths.DataDirectory, $"http://127.0.0.1:{server.Port}/v1"], $"http://127.0.0.1:{proxy.Port}");

        Assert.Contains("embedded 1", output, StringComparison.Ordinal);
        Assert.True(proxy.Requests.IsEmpty, $"The proxy received {proxy.Requests.Count} request(s) meant for the server on this machine:\n{Describe(proxy, EmbeddingText)}");
        Assert.Contains(server.Requests, r => r.StartsWith("POST /v1/embeddings ", StringComparison.Ordinal) && r.Contains(EmbeddingText, StringComparison.Ordinal));
    }

    /// <summary>Each request the proxy received: its first line, whether it carries the key anywhere, and whether it carries the text the test sent.</summary>
    private static string Describe(FakeServer proxy, string? sent = null) => string.Join('\n', proxy.Requests.Select(r =>
        $"  {r[..r.IndexOf('\r', StringComparison.Ordinal)]}"
        + $" | the key: {r.Contains(Key, StringComparison.Ordinal)}"
        + (sent is null ? string.Empty : $" | {sent}: {r.Contains(sent, StringComparison.Ordinal)}")));

    private Task<string> UseLocalModelAsync(string baseUrl, string variable, string proxyUrl, string? noProxy) =>
        RunHostAsync(["use-local-model", _dir.Paths.DataDirectory, baseUrl], proxyUrl, variable, noProxy);

    /// <summary>Runs the app's wiring in a child process whose only proxy settings are the ones given.</summary>
    private static async Task<string> RunHostAsync(string[] arguments, string proxyUrl, string variable = "http_proxy", string? noProxy = null)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Mindweave.TestHost.dll"));
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var name in ProxyVariables)
        {
            info.Environment.Remove(name);
        }

        info.Environment[variable] = proxyUrl;
        if (noProxy is not null)
        {
            info.Environment["no_proxy"] = noProxy;
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start test host.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(90));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            var errors = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            return $"{await output}{await errors}";
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    /// <summary>
    /// A socket that answers like an OpenAI-compatible server and keeps every request as it arrived, head and body. A
    /// request sent to a proxy differs only in its first line, which then holds the whole address.
    /// </summary>
    private sealed class FakeServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _stop = new();

        public FakeServer(IPAddress address)
        {
            _listener = new TcpListener(address, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = AcceptAsync();
        }

        public int Port { get; }

        public ConcurrentQueue<string> Requests { get; } = new();

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            _stop.Dispose();
        }

        private static bool Whole(string text)
        {
            var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (end < 0)
            {
                return false;
            }

            var head = text[..end];
            var body = text[(end + 4)..];
            if (head.Contains("Transfer-Encoding: chunked", StringComparison.OrdinalIgnoreCase))
            {
                return body.EndsWith("0\r\n\r\n", StringComparison.Ordinal);
            }

            var length = head.Split("\r\n").FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
            return length is null || Encoding.UTF8.GetByteCount(body) >= int.Parse(length["Content-Length:".Length..].Trim(), System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string Answer(string request)
        {
            var first = request[..request.IndexOf('\r', StringComparison.Ordinal)];
            if (first.Contains("/chat/completions", StringComparison.Ordinal))
            {
                return "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                    + "data: {\"choices\":[{\"delta\":{\"content\":\"OK\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
            }

            if (first.Contains("/embeddings ", StringComparison.Ordinal))
            {
                const string Vectors = "{\"data\":[{\"index\":0,\"embedding\":[0.5,0.5]}]}";
                return $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {Vectors.Length}\r\nConnection: close\r\n\r\n{Vectors}";
            }

            if (first.Contains("/v1/models ", StringComparison.Ordinal))
            {
                const string List = "{\"data\":[{\"id\":\"local-model\"}]}";
                return $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {List.Length}\r\nConnection: close\r\n\r\n{List}";
            }

            return "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        }

        private async Task AcceptAsync()
        {
            try
            {
                while (true)
                {
                    _ = ServeAsync(await _listener.AcceptTcpClientAsync(_stop.Token));
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
            }
        }

        private async Task ServeAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    var stream = client.GetStream();
                    using var received = new MemoryStream();
                    var buffer = new byte[8192];
                    string text;
                    do
                    {
                        var read = await stream.ReadAsync(buffer, _stop.Token);
                        if (read == 0)
                        {
                            return;
                        }

                        received.Write(buffer, 0, read);
                        text = Encoding.UTF8.GetString(received.ToArray());
                    }
                    while (!Whole(text));

                    Requests.Enqueue(text);
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(Answer(text)), _stop.Token);
                }
                catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
                {
                }
            }
        }
    }
}
