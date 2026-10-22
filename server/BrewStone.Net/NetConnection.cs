using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Threading.Channels;

namespace BrewStone.Net;

/// <summary>
/// One TCP connection carrying <see cref="NetMessage"/>s: each message is a 4-byte big-endian
/// length followed by that many bytes of JSON. Sending never blocks (messages are queued
/// and written by a background task); received messages wait in <see cref="TryReceive"/>
/// or are handed to <see cref="Received"/>.
/// </summary>
public sealed class NetConnection : IDisposable
{
    /// <summary>Largest message accepted; a game view is a few dozen KB at most.</summary>
    public const int MaxMessageSize = 8 * 1024 * 1024;

    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly Channel<byte[]> _outbox = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    private readonly ConcurrentQueue<NetMessage> _inbox = new();
    private readonly CancellationTokenSource _stop = new();
    private int _closed;

    public NetConnection(TcpClient client)
    {
        _client = client;
        _client.NoDelay = true;
        _stream = client.GetStream();
        RemoteAddress = client.Client.RemoteEndPoint?.ToString() ?? "?";
    }

    public string RemoteAddress { get; }

    public bool IsOpen => Volatile.Read(ref _closed) == 0;

    /// <summary>Why the connection closed (null while open or after a normal close).</summary>
    public string? CloseReason { get; private set; }

    /// <summary>
    /// If set, received messages go here (called on the reading task) instead of the inbox.
    /// Set it before <see cref="Start"/>.
    /// </summary>
    public Action<NetConnection, NetMessage>? Received { get; set; }

    /// <summary>Raised once when the connection closes, for any reason.</summary>
    public event Action<NetConnection>? Closed;

    public static async Task<NetConnection> ConnectAsync(string host, int port, CancellationToken cancellation = default)
    {
        var client = new TcpClient();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await client.ConnectAsync(host, port, timeout.Token);
        }
        catch
        {
            client.Dispose();
            throw;
        }

        return new NetConnection(client);
    }

    /// <summary>Starts reading and writing in the background.</summary>
    public void Start()
    {
        _ = Task.Run(ReadLoop);
        _ = Task.Run(WriteLoop);
    }

    public void Send(NetMessage message)
    {
        if (IsOpen)
            _outbox.Writer.TryWrite(NetJson.Serialize(message));
    }

    public bool TryReceive(out NetMessage message) => _inbox.TryDequeue(out message!);

    /// <summary>Sends what's queued (best effort, briefly), then closes.</summary>
    public void Close(string? reason = null)
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
            return;

        CloseReason = reason;
        _outbox.Writer.TryComplete();
        _ = Task.Run(async () =>
        {
            await Task.Delay(300);
            _stop.Cancel();
            _client.Dispose();
        });
        Closed?.Invoke(this);
    }

    public void Dispose() => Close();

    private async Task ReadLoop()
    {
        var header = new byte[4];
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                await _stream.ReadExactlyAsync(header, _stop.Token);
                var length = BinaryPrimitives.ReadInt32BigEndian(header);
                if (length <= 0 || length > MaxMessageSize)
                    throw new InvalidDataException($"Bad message size {length}.");

                var body = new byte[length];
                await _stream.ReadExactlyAsync(body, _stop.Token);
                var message = NetJson.Deserialize(body);

                if (Received is { } handler)
                    handler(this, message);
                else
                    _inbox.Enqueue(message);
            }
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or OperationCanceledException or ObjectDisposedException
                                       or SocketException)
        {
            Close(IsOpen ? "Соединение разорвано." : CloseReason);
        }
        catch (Exception e)
        {
            Close($"Ошибка протокола: {e.Message}");
        }
    }

    private async Task WriteLoop()
    {
        var header = new byte[4];
        try
        {
            await foreach (var body in _outbox.Reader.ReadAllAsync())
            {
                BinaryPrimitives.WriteInt32BigEndian(header, body.Length);
                await _stream.WriteAsync(header, _stop.Token);
                await _stream.WriteAsync(body, _stop.Token);
            }

            await _stream.FlushAsync(_stop.Token);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or SocketException)
        {
            Close(IsOpen ? "Соединение разорвано." : CloseReason);
        }
    }
}
