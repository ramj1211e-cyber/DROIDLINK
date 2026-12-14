using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.Cryptography;

namespace DroidLink;

public static partial class Broker
{
    // One instance per accepted transport. The comparison label is public and grants nothing.
    // The object itself is never deserialized, stored on disk, or obtained from clientInfo.
    public sealed class Connection
    {
        internal Connection(CancellationToken closed)
        {
            Closed = closed;
            Label = RandomNumberGenerator.GetHexString(12).Insert(8, "-").Insert(4, "-");
        }
        public string Label { get; }
        public bool Active => !Closed.IsCancellationRequested;
        public CancellationToken Closed { get; }
    }

    /// <summary>One local stdio process, one live desktop pipe. Never replay a failed request.</summary>
    public sealed class Client : IDisposable
    {
        readonly string name;
        NamedPipeClientStream? pipe;
        internal Client(string name) => this.name = name;
        public Client() : this(Name) { }

        public async Task<Reply> Ask(Request request, CancellationToken ct)
        {
            try
            {
                if (pipe == null)
                {
                    pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.ConnectAsync(1600, ct);
                }
                await Write(pipe, request, ct);
                return await Read<Reply>(pipe, 68 * 1024 * 1024, ct);
            }
            catch (TimeoutException)
            {
                Dispose();
                return new(Error: "Open the matching DROIDLINK Desktop, then call devices.");
            }
            catch (IOException)
            {
                Dispose();
                ct.ThrowIfCancellationRequested();
                return new(Error: "Desktop connection closed. Do not retry an action. Check devices for a new connection.");
            }
            catch { Dispose(); throw; }
        }
        public void Dispose()
        {
            pipe?.Dispose();
            pipe = null;
        }
    }

    public sealed class Server
    {
        const int Capacity = 8;
        readonly string name;
        readonly ConcurrentDictionary<string, Connection> connected = new(StringComparer.Ordinal);
        readonly SemaphoreSlim operation = new(1, 1);
        public Server() => name = Name;
        // An isolated host and its test clients never connect to the user's desktop.
        public Server(Guid isolation) => name = $"{Name}.check.{isolation:N}";
        public Client CreateClient() => new(name);
        public Connection? Find(string label) =>
            connected.TryGetValue(label, out var peer) && peer.Active ? peer : null;

        NamedPipeServerStream Open(bool first) => new(name, PipeDirection.InOut, Capacity + 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly |
            (first ? PipeOptions.FirstPipeInstance : PipeOptions.None));

        public async Task Listen(Func<Connection, Request, CancellationToken, Task<Reply>> handle, CancellationToken ct)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var active = new List<Task>();
            var next = Open(true);
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    await next.WaitForConnectionAsync(stop.Token);
                    foreach (var task in active.Where(t => t.IsCompleted).ToArray())
                    {
                        active.Remove(task);
                        await task;
                    }
                    if (active.Count == Capacity)
                    {
                        next.Disconnect();
                        continue;
                    }
                    var current = next;
                    // Keep the first-instance reservation continuously held, including during turnover.
                    next = Open(false);
                    active.Add(Serve(current, handle, stop.Token));
                }
            }
            finally
            {
                next.Dispose();
                await stop.CancelAsync();
                await Task.WhenAll(active);
            }
        }

        async Task Serve(NamedPipeServerStream pipe, Func<Connection, Request, CancellationToken, Task<Reply>> handle,
            CancellationToken ct)
        {
            using var stream = pipe;
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var peer = new Connection(lifetime.Token);
            if (!connected.TryAdd(peer.Label, peer)) return;
            var firstByte = new byte[1];
            Task<int> Next() => stream.ReadAsync(firstByte.AsMemory(), lifetime.Token).AsTask();
            Task<int>? pending = null;
            try
            {
                pending = Next();
                while (true)
                {
                    lifetime.CancelAfter(TimeSpan.FromMinutes(15));
                    if (await pending != 1) return;
                    lifetime.CancelAfter(Timeout.InfiniteTimeSpan);
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(90));
                    var request = await Read<Request>(stream, 8192, deadline.Token, firstByte[0]);
                    // Monitor EOF while an action or local review is pending. No queued or pipelined actions.
                    pending = Next();
                    if (pending.IsCompleted) return;
                    Reply reply;
                    if (!operation.Wait(0))
                        reply = new(Error: "Another desktop request is pending.");
                    else
                    {
                        try
                        {
                            var action = handle(peer, request, deadline.Token);
                            if (await Task.WhenAny(action, pending) == pending)
                                await deadline.CancelAsync();
                            reply = await action;
                            deadline.Token.ThrowIfCancellationRequested();
                        }
                        finally { operation.Release(); }
                    }
                    if (request is { Tool: "devices", Step: null } && reply.Error != null)
                        reply = reply with { Error = reply.Error + " MCP connection: " + peer.Label };
                    await Write(stream, reply, deadline.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or System.Text.Json.JsonException or LinkException)
            {
                // A disconnected or malformed peer must not terminate the listener.
            }
            finally
            {
                connected.TryRemove(peer.Label, out _);
                await lifetime.CancelAsync();
                if (pending != null)
                    try { await pending; } catch (Exception e) when (e is IOException or OperationCanceledException) { }
            }
        }
    }
}
