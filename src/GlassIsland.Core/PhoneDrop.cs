using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace GlassIsland.Core;

public sealed class PhoneDrop : IDisposable
{
    readonly string _folder;
    readonly IPAddress _address;
    readonly TimeProvider _time;
    readonly object _gate = new();
    readonly Dictionary<TcpClient, FileStream?> _clients = new();
    TcpListener? _listener;
    ITimer? _timer;
    Uri? _url;
    DateTimeOffset _idle, _hard;
    int _completed, _active;

    public PhoneDrop(string folder, IPAddress address, TimeProvider? time = null)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork || address.Equals(IPAddress.Any))
            throw new ArgumentException(Lang.T("Tek bir IPv4 adresi gerekli."), nameof(address));
        _folder = Path.GetFullPath(folder);
        _address = address;
        _time = time ?? TimeProvider.System;
    }

    public long MaxFile { get; set; } = 1L << 30;
    public TimeSpan IdleLimit { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan HardLimit { get; set; } = TimeSpan.FromMinutes(20);
    public int MaxConnections { get; set; } = 6;
    public int MaxFiles { get; set; } = 100;
    public bool Running { get { lock (_gate) return _listener != null; } }
    public Uri? Address { get { lock (_gate) return _url; } }
    public DateTimeOffset StopsAt { get { lock (_gate) return _active > 0 || _hard < _idle ? _hard : _idle; } }
    public event Action<string>? Received;
    public event Action? Changed;

    public static IPAddress? FindLanAddress()
    {
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces()
            .Where(a => a.OperationalStatus == OperationalStatus.Up &&
                a.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .OrderByDescending(a => a.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet))
        {
            var properties = adapter.GetIPProperties();
            if (!properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork
                && !g.Address.Equals(IPAddress.Any))) continue;
            foreach (var item in properties.UnicastAddresses)
                if (item.Address.GetAddressBytes() is [10, _, _, _] or [172, >= 16 and <= 31, _, _] or [192, 168, _, _])
                    return item.Address;
        }
        return null;
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_listener != null) return;
            Directory.CreateDirectory(_folder);
            DeleteLeftovers();
            var listener = new TcpListener(_address, 0);
            try
            {
                listener.Start();
                string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                _url = new Uri($"http://{listener.LocalEndpoint}/{token}/");
                _listener = listener;
                _completed = _active = 0;
                var now = _time.GetUtcNow();
                _idle = now + IdleLimit;
                _hard = now + HardLimit;
                _timer = _time.CreateTimer(_ => Expire(listener), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                Schedule();
                _ = Accept(listener, _url);
            }
            catch
            {
                listener.Stop();
                StopLocked();
                throw;
            }
        }
        Changed?.Invoke();
    }

    void Schedule()
    {
        var delay = StopsAt - _time.GetUtcNow();
        _timer?.Change(delay > TimeSpan.Zero ? delay : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    void Expire(TcpListener listener)
    {
        lock (_gate)
        {
            if (_listener != listener) return;
            if (_time.GetUtcNow() < StopsAt) { Schedule(); return; }
            StopLocked();
        }
        Changed?.Invoke();
    }

    public void Dispose() => Stop();

    public void Stop()
    {
        lock (_gate)
        {
            if (_listener == null) return;
            StopLocked();
        }
        Changed?.Invoke();
    }

    void StopLocked()
    {
        _timer?.Dispose();
        _timer = null;
        _listener?.Stop();
        _listener = null;
        _url = null;
        foreach (var (client, file) in _clients)
        {
            client.Dispose();
            if (file != null) DeletePartial(file);
        }
        _clients.Clear();
    }

    // Uygulama aktarım sırasında çöktüyse kendi yarım dosyaları kalmıştır.
    void DeleteLeftovers()
    {
        foreach (var file in Directory.EnumerateFiles(_folder, "*.glassisland-part"))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out _)) continue;
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    static void DeletePartial(FileStream file)
    {
        try { lock (file) file.Dispose(); }
        catch (IOException) { }
        try { File.Delete(file.Name); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    async Task Accept(TcpListener listener, Uri url)
    {
        while (true)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync().ConfigureAwait(false); }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                lock (_gate)
                {
                    if (_listener != listener) return;
                    StopLocked();
                }
                Changed?.Invoke();
                return;
            }
            lock (_gate)
            {
                if (_listener != listener || _clients.Count >= MaxConnections)
                {
                    client.Dispose();
                    continue;
                }
                _clients.Add(client, null);
            }
            _ = Serve(client, url);
        }
    }

    async Task Serve(TcpClient client, Uri url)
    {
        try
        {
            var stream = client.GetStream();
            string nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
            int? status;
            try { status = await Request(client, stream, url).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status = 500; }
            await Reply(stream, status, nonce).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or InvalidOperationException) { }
        finally
        {
            lock (_gate) _clients.Remove(client);
            client.Dispose();
        }
    }

    static readonly UTF8Encoding StrictUtf8 = new(false, true);

    static string? DecodeName(string encoded)
    {
        byte[] bytes = new byte[encoded.Length];
        int count = 0;
        for (int i = 0; i < encoded.Length; i++)
        {
            char c = encoded[i];
            if (c <= ' ' || c is '#' or '&' or '?' or '\x7f') return null;
            if (c == '%')
            {
                if (i + 2 >= encoded.Length || !byte.TryParse(encoded.AsSpan(i + 1, 2),
                    NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte value)) return null;
                bytes[count++] = value;
                i += 2;
            }
            else bytes[count++] = (byte)c;
        }
        try { return StrictUtf8.GetString(bytes, 0, count); }
        catch (DecoderFallbackException) { return null; }
    }

    async Task<int?> Request(TcpClient client, NetworkStream stream, Uri url)
    {
        byte[] buffer = new byte[16384];
        int used = 0, end;
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15), _time))
        {
            do
            {
                if (used == buffer.Length) return 404;
                int count = await stream.ReadAsync(buffer.AsMemory(used), timeout.Token).ConfigureAwait(false);
                if (count == 0) return 404;
                int start = Math.Max(0, used - 3);
                used += count;
                end = buffer.AsSpan(start, used - start).IndexOf("\r\n\r\n"u8);
                if (end >= 0) end += start;
            } while (end < 0);
        }

        if (buffer.AsSpan(0, end).ContainsAnyInRange((byte)128, byte.MaxValue)) return 404;
        string[] lines = Encoding.ASCII.GetString(buffer, 0, end).Split("\r\n");
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon < 1 || line[..colon].Any(c => c <= ' ' || c == 127) || line.Contains('\r') || line.Contains('\n')
                || !headers.TryAdd(line[..colon], line[(colon + 1)..].Trim(' ', '\t'))) return 404;
        }
        if (headers.GetValueOrDefault("Host") != url.Authority ||
            (headers.TryGetValue("Origin", out string? origin) && origin != url.GetLeftPart(UriPartial.Authority))) return 404;

        var request = lines[0].Split(' ');
        if (request.Length != 3 || request[2] != "HTTP/1.1") return 404;
        string target = request[1];
        int length = url.AbsolutePath.Length;
        if (target.Length < length || !CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(target[..length]), Encoding.ASCII.GetBytes(url.AbsolutePath))) return 404;

        const string upload = "upload?name=";
        string route = target[length..];
        if (request[0] == "GET" && route.Length == 0) return null;
        if (request[0] != "POST" || !route.StartsWith(upload, StringComparison.Ordinal)) return 404;
        string? name = DecodeName(route[upload.Length..]);
        if (name == null) return 404;
        if (headers.ContainsKey("Transfer-Encoding") || !long.TryParse(headers.GetValueOrDefault("Content-Length"),
            NumberStyles.None, CultureInfo.InvariantCulture, out long size)) return 411;
        if (size > MaxFile) return 413;
        if (new DriveInfo(Path.GetPathRoot(_folder)!).AvailableFreeSpace < size) return 507;
        bool expect = string.Equals(headers.GetValueOrDefault("Expect"), "100-continue", StringComparison.OrdinalIgnoreCase);
        return await Upload(client, stream, name, size, expect,
            buffer.AsMemory(end + 4, used - end - 4)).ConfigureAwait(false);
    }

    async Task<int> Upload(TcpClient client, NetworkStream stream, string name, long remaining, bool expect, Memory<byte> first)
    {
        FileStream file;
        lock (_gate)
        {
            if (!_clients.ContainsKey(client) || _time.GetUtcNow() >= StopsAt) return 404;
            if (_completed + _active >= MaxFiles) return 429;
            string path = Path.Combine(_folder, $"{Guid.NewGuid():N}.glassisland-part");
            file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            _clients[client] = file;
            _active++;
            Schedule();
        }

        string? saved = null;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30), _time);
            if (expect) await stream.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), timeout.Token).ConfigureAwait(false);
            byte[] buffer = new byte[65536];
            var data = first[..(int)Math.Min(first.Length, remaining)];
            while (remaining > 0)
            {
                if (data.IsEmpty)
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(30));
                    int count = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), timeout.Token).ConfigureAwait(false);
                    if (count == 0) return 400;
                    data = buffer.AsMemory(0, count);
                }
                // Durdurma sırasında akış yazma işleminin ortasında kapatılmasın.
                lock (file) file.Write(data.Span);
                remaining -= data.Length;
                data = default;
            }
            lock (_gate)
            {
                if (!_clients.ContainsKey(client) || _time.GetUtcNow() >= _hard) return 404;
                file.Dispose();
                if (OperatingSystem.IsWindows())
                    File.WriteAllText(file.Name + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
                saved = SafeFileName.Move(file.Name, _folder, name);
                _clients[client] = null;
                _completed++;
                _idle = _time.GetUtcNow() + IdleLimit;
            }
        }
        finally
        {
            lock (_gate)
            {
                if (_clients.ContainsKey(client))
                {
                    if (saved == null) DeletePartial(file);
                    _clients[client] = null;
                    _active--;
                    Schedule();
                }
            }
        }
        Received?.Invoke(saved);
        Changed?.Invoke();
        return 200;
    }

    async Task Reply(NetworkStream stream, int? result, string nonce)
    {
        byte[] body = result == null ? Encoding.UTF8.GetBytes(Page(nonce)) : [];
        int status = result ?? 200;
        string reason = status switch
        {
            200 => "OK",
            400 => "Bad Request",
            404 => "Not Found",
            411 => "Length Required",
            413 => "Content Too Large",
            429 => "Too Many Requests",
            507 => "Insufficient Storage",
            _ => "Internal Server Error",
        };
        string header = $"HTTP/1.1 {status} {reason}\r\nConnection: close\r\n" +
            $"Content-Length: {body.Length}\r\nContent-Type: text/html; charset=utf-8\r\n" +
            "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: same-origin\r\n" +
            $"Content-Security-Policy: default-src 'none'; style-src 'nonce-{nonce}'; script-src 'nonce-{nonce}'; " +
            "connect-src 'self'; form-action 'none'; base-uri 'none'; frame-ancestors 'none'\r\n\r\n";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30), _time);
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header), timeout.Token).ConfigureAwait(false);
        if (body.Length > 0) await stream.WriteAsync(body, timeout.Token).ConfigureAwait(false);
    }

    static readonly JavaScriptEncoder Js = JavaScriptEncoder.Create(UnicodeRanges.All);
    const string Progress = "Math.floor(100 * e.loaded / e.total)";

    // Yönlendiren ilkesi "no-referrer" olsaydı bazı tarayıcılar Origin yerine "null" gönderirdi.
    string Page(string nonce) => $$"""
        <!doctype html>
        <html lang="{{Lang.Culture.TwoLetterISOLanguageName}}"><head><meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="referrer" content="same-origin">
        <title>{{Lang.T("Dosya gönder")}}</title>
        <style nonce="{{nonce}}">
        body { max-width: 32rem; margin: 3rem auto; padding: 0 1rem; font: 16px system-ui; color: #202124; background: #fff }
        @media (prefers-color-scheme: dark) { body { color: white; background: #161618 } }
        button { font: inherit; padding: .9rem; border: 0; border-radius: 12px; width: 100%; background: #1559ca; color: white }
        p { overflow-wrap: anywhere }
        </style></head><body>
        <button id="choose">{{Lang.T("Dosya seç")}}</button><input id="files" type="file" multiple hidden>
        <div id="list"></div>
        <script nonce="{{nonce}}">
        const choose = document.getElementById('choose'), files = document.getElementById('files');
        const errors = {400:'{{Js.Encode(Lang.T("Aktarım yarıda kaldı"))}}',404:'{{Js.Encode(Lang.T("Oturum kapandı"))}}',411:'{{Js.Encode(Lang.T("Boyut bilinmiyor"))}}',
            413:'{{Js.Encode(Lang.T("Dosya çok büyük"))}}',429:'{{Js.Encode(Lang.T("Dosya sınırına ulaşıldı"))}}',500:'{{Js.Encode(Lang.T("Kaydedilemedi"))}}',507:'{{Js.Encode(Lang.T("Yeterli alan yok"))}}'};
        choose.onclick = () => files.click();
        files.onchange = () => {
            const queue = Array.from(files.files);
            files.value = '';
            choose.disabled = true;
            function next() {
                const file = queue.shift();
                if (!file) { choose.disabled = false; return; }
                const row = document.createElement('p');
                document.getElementById('list').appendChild(row);
                const show = text => row.textContent = file.name + ' · ' + text;
                if (file.size > {{MaxFile}}) { show(errors[413]); next(); return; }
                show('{{Lang.Percent(0)}}');
                const xhr = new XMLHttpRequest();
                xhr.open('POST', 'upload?name=' + encodeURIComponent(file.name));
                xhr.upload.onprogress = e => {
                    if (e.lengthComputable && e.total) show({{(Lang.English ? Progress + " + '%'" : "'%' + " + Progress)}});
                };
                xhr.onloadend = () => {
                    show(xhr.status === 200 ? '{{Js.Encode(Lang.T("Gönderildi"))}}' : errors[xhr.status] || '{{Js.Encode(Lang.T("Bağlantı kesildi"))}}');
                    next();
                };
                xhr.send(file);
            }
            next();
        };
        </script></body></html>
        """;
}
