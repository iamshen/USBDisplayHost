using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Windows.Components;

public sealed class LocalDisplayBridge(ComponentData data) : IDisposable
{
    public const string Endpoint = "http://127.0.0.1:48736/v1/events";
    public const int MaximumBytes = 64 * 1024;
    private readonly object sync = new();
    private readonly Dictionary<string, (string Source, string Channel)> grants = new(StringComparer.Ordinal);
    private HttpListener? listener;
    private bool disposed;

    public string[] Sources(string channel)
    {
        lock (sync) { return grants.Values.Where(g => g.Channel == channel).Select(g => g.Source).Order().ToArray(); }
    }

    public bool Authorized(string source, string channel)
    {
        lock (sync) { return grants.ContainsValue((source, channel)); }
    }

    public string Authorize(string source, string channel)
    {
        if (source.StartsWith("builtin.", StringComparison.Ordinal) || !ComponentKey.ValidAlias(source) || !Enum.GetValues<ThemeElementKind>().Any(k => ComponentKey.ChannelFor(k) == channel))
        { throw new ArgumentException("请检查来源代号与通道。"); }
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (listener is null)
            {
                var server = new HttpListener();
                server.Prefixes.Add("http://127.0.0.1:48736/v1/");
                try { server.Start(); }
                catch { server.Close(); throw; }
                listener = server;
                _ = Task.Run(() => ListenAsync(server));
            }
            RemoveGrant(source, channel);
            string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            grants.Add(token, (source, channel));
            return token;
        }
    }

    private void RemoveGrant(string source, string channel)
    {
        foreach (var token in grants.Where(pair => pair.Value == (source, channel)).Select(pair => pair.Key).ToArray())
        { grants.Remove(token); }
        data.Revoke(source, channel);
    }

    public void Revoke(string source, string channel)
    {
        lock (sync)
        {
            RemoveGrant(source, channel);
            if (grants.Count == 0) { listener?.Close(); listener = null; }
        }
    }

    private async Task ListenAsync(HttpListener server)
    {
        try
        {
            while (server.IsListening)
            {
                var context = await server.GetContextAsync().ConfigureAwait(false);
                try
                {
                    using var response = context.Response;
                    response.StatusCode = await AcceptAsync(context.Request).ConfigureAwait(false);
                    response.ContentLength64 = 0;
                    response.KeepAlive = false;
                }
                catch (Exception error) when (error is HttpListenerException or IOException or ObjectDisposedException)
                { context.Response.Abort(); }
            }
        }
        catch (Exception error) when (error is HttpListenerException or ObjectDisposedException) { }
        finally
        {
            lock (sync)
            {
                if (ReferenceEquals(listener, server)) { Close(); }
            }
        }
    }

    private async Task<int> AcceptAsync(HttpListenerRequest request)
    {
        if (!IPAddress.IsLoopback(request.RemoteEndPoint.Address) || request.HttpMethod != "POST"
            || request.RawUrl != "/v1/events" || request.Headers["Origin"] is not null
            || request.Headers["Host"] != "127.0.0.1:48736") { return 403; }
        if (request.ContentLength64 is <= 0 or > MaximumBytes) { return 413; }
        if (request.Headers["Authorization"] is not { Length: 71 } authorization
            || !authorization.StartsWith("Bearer ", StringComparison.Ordinal)) { return 401; }
        string token = authorization[7..];
        lock (sync) { if (!grants.ContainsKey(token)) { return 403; } }
        byte[] bytes = new byte[request.ContentLength64];
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await request.InputStream.ReadExactlyAsync(bytes, timeout.Token).AsTask().WaitAsync(timeout.Token).ConfigureAwait(false);
            lock (sync)
            {
                if (!grants.TryGetValue(token, out var grant)) { return 403; }
                var snapshot = ComponentEvent.Parse(grant.Source, grant.Channel, bytes);
                return snapshot is null ? 400 : data.Publish(snapshot) ? 204 : 422;
            }
        }
        catch (OperationCanceledException) { return 408; }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or EndOfStreamException)
        { return 400; }
    }

    private void Close()
    {
        foreach (var grant in grants.Values) { data.Revoke(grant.Source, grant.Channel); }
        grants.Clear();
        listener?.Close();
        listener = null;
    }

    public void Dispose()
    {
        lock (sync) { disposed = true; Close(); }
    }
}
