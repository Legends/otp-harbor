using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;

namespace TOTP.Infrastructure.Sync;

/// <summary>One service port bound only to the eligible, currently available LAN addresses.</summary>
internal sealed class SyncListeners : IDisposable
{
    private readonly List<TcpListener> _listeners = [];
    public int Port { get; private set; }
    public IReadOnlyList<IPAddress> Addresses => _listeners.Select(listener => ((IPEndPoint)listener.LocalEndpoint).Address).ToArray();

    public void Start(IEnumerable<IPAddress> addresses, ILogger logger, CancellationToken token)
    {
        foreach (var address in addresses)
        {
            token.ThrowIfCancellationRequested();
            var listener = new TcpListener(address, Port);
            try
            {
                listener.Start(1);
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                _listeners.Add(listener);
            }
            catch (SocketException ex)
            {
                listener.Stop();
                logger.LogWarning("Device sync could not listen on one adapter. failure_type={FailureType}",
                    ex.GetType().Name);
            }
        }
    }

    public async Task<TcpClient> AcceptAsync(CancellationToken token)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pending = _listeners.Select(listener => listener.AcceptTcpClientAsync(lifetime.Token).AsTask()).ToList();
        try
        {
            while (true)
            {
                var accepted = await Task.WhenAny(pending);
                pending.Remove(accepted);
                try { return await accepted; }
                catch (SocketException) when (pending.Count > 0) { token.ThrowIfCancellationRequested(); }
            }
        }
        finally
        {
            lifetime.Cancel();
            foreach (var candidate in pending)
            {
                try { (await candidate).Dispose(); }
                catch (Exception ex) when (ex is OperationCanceledException or SocketException) { }
            }
        }
    }

    public void Dispose()
    {
        foreach (var listener in _listeners) listener.Stop();
        _listeners.Clear();
    }
}
