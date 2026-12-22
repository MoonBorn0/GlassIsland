using System.Net;
using System.Net.Sockets;
using System.Text;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class PhoneDropTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    readonly PhoneDrop _drop;
    readonly HttpClient _http = new(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(3) };

    public PhoneDropTests() => _drop = new(_folder, IPAddress.Loopback);

    public void Dispose()
    {
        _http.Dispose();
        _drop.Dispose();
        Directory.Delete(_folder, true);
    }

    Uri Address => _drop.Address!;
    async Task<int> Upload(string name, params byte[] bytes)
    {
        using var body = new ByteArrayContent(bytes);
        using var result = await _http.PostAsync(new Uri(Address, "upload?name=" + Uri.EscapeDataString(name)), body);
        return (int)result.StatusCode;
    }

    [Theory]
    [InlineData("çığ Şİ.png", "çığ Şİ.png")]
    [InlineData("📷.jpg", "📷.jpg")]
    [InlineData(@"..\..\x.exe", "x.exe")]
    [InlineData("/etc/passwd", "passwd")]
    [InlineData("C:evil.txt", "Cevil.txt")]
    public async Task SavesBytes(string name, string expected)
    {
        string? received = null;
        _drop.Received += path => received = path;
        _drop.Start();
        var bytes = new byte[150000];
        Random.Shared.NextBytes(bytes);
        Assert.Equal(200, await Upload(name, bytes));
        Assert.Equal(Path.Combine(_folder, expected), received);
        Assert.Equal(bytes, File.ReadAllBytes(received!));
        if (OperatingSystem.IsWindows())
            Assert.Equal("[ZoneTransfer]\r\nZoneId=3\r\n", File.ReadAllText(received + ":Zone.Identifier"));
    }

    [Fact]
    public async Task ConcurrentNamesNeverOverwrite()
    {
        _drop.Start();
        var results = await Task.WhenAll(Upload("ad.txt", 1), Upload("ad.txt", 2));
        Assert.All(results, status => Assert.Equal(200, status));
        Assert.Equal(new byte[] { 1, 2 }, Directory.GetFiles(_folder).SelectMany(File.ReadAllBytes).Order());
        Assert.Equal(Path.Combine(_folder, "ad (3).txt"), SafeFileName.Unique(_folder, "ad.txt"));
    }

    [Fact]
    public async Task ChecksRequestAndResponseHeaders()
    {
        _drop.Start();
        using var page = await _http.GetAsync(Address);
        Assert.True(page.IsSuccessStatusCode);
        Assert.True(page.Headers.CacheControl!.NoStore);
        Assert.Contains("frame-ancestors 'none'", page.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("Dosya seç", await page.Content.ReadAsStringAsync());
        foreach (string reason in new[] { "token", "host", "origin", "path" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, reason switch
            {
                "token" => new Uri(Address, "/wrong/"),
                "path" => new Uri(Address, "extra"),
                _ => Address,
            });
            if (reason == "host") request.Headers.Host = "example.invalid";
            if (reason == "origin") request.Headers.Add("Origin", "http://example.invalid");
            using var response = await _http.SendAsync(request);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        }
    }

    [Fact]
    public async Task RejectsInvalidRequestsBeforeCreatingFiles()
    {
        _drop.Start();
        foreach (var (name, headers, status) in new[]
        {
            ("x", "", 411),
            ("x", "Transfer-Encoding: chunked\r\nContent-Length: 0\r\n", 411),
            ("x", "Content-Length: 0\r\nContent-Length: 1\r\n", 404),
            ("x", "Host: example.invalid\r\nContent-Length: 0\r\n", 404),
            ("%FF", "Content-Length: 0\r\n", 404),
            ("%0", "Content-Length: 0\r\n", 404),
        })
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, Address.Port);
            string request = $"POST {Address.AbsolutePath}upload?name={name} HTTP/1.1\r\nHost: {Address.Authority}\r\n{headers}\r\n";
            var stream = client.GetStream();
            await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
            using var reader = new StreamReader(stream);
            Assert.StartsWith($"HTTP/1.1 {status} ", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(2)));
        }
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task EnforcesLimitsPerStart()
    {
        _drop.MaxFile = 1;
        _drop.MaxFiles = 1;
        _drop.Start();
        Assert.Equal(413, await Upload("big", 1, 2));
        Assert.Empty(Directory.GetFiles(_folder));
        Assert.Equal(200, await Upload("empty"));
        Assert.True(await Upload("extra", 1) >= 400);
        Assert.Single(Directory.GetFiles(_folder));
        _drop.Stop();
        _drop.Start();
        Assert.Equal(200, await Upload("next", 1));
    }

    async Task<TcpClient> Partial()
    {
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, Address.Port);
        string header = $"POST {Address.AbsolutePath}upload?name=x HTTP/1.1\r\nHost: {Address.Authority}\r\nContent-Length: 9\r\nExpect: 100-continue\r\n\r\n";
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header));
        var reply = new byte[25];
        await stream.ReadExactlyAsync(reply).AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("HTTP/1.1 100 Continue\r\n\r\n", Encoding.ASCII.GetString(reply));
        await stream.WriteAsync(new byte[] { 1 });
        return client;
    }

    [Fact]
    public async Task DeletesShortBody()
    {
        _drop.Start();
        using var client = await Partial();
        var stream = client.GetStream();
        client.Client.Shutdown(SocketShutdown.Send);
        await stream.CopyToAsync(Stream.Null).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task StopCleansAndRestartChangesToken()
    {
        Assert.False(_drop.Running);
        _drop.Start();
        var first = Address;
        using var client = await Partial();
        _drop.Stop();
        Assert.Empty(Directory.GetFiles(_folder));
        using var probe = new TcpClient();
        await Assert.ThrowsAsync<SocketException>(() => probe.ConnectAsync(IPAddress.Loopback, first.Port));
        _drop.Start();
        Assert.NotEqual(first.AbsolutePath, Address.AbsolutePath);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Expires(bool uploading)
    {
        _drop.IdleLimit = TimeSpan.FromMilliseconds(400);
        _drop.HardLimit = TimeSpan.FromMilliseconds(1100);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _drop.Changed += () => { if (!_drop.Running) stopped.TrySetResult(); };
        _drop.Start();
        using var client = uploading ? await Partial() : null;
        await Task.Delay(650);
        Assert.Equal(uploading, _drop.Running);
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Empty(Directory.GetFiles(_folder));
    }
}
