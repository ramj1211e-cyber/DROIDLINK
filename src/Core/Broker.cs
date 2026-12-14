using System.IO.Pipes;
using System.Text;
using System.Buffers.Binary;

namespace DroidLink;

public record Request(string Tool, Step? Step = null);
public record Reply(Outcome? Result = null, string? Error = null);
public static class Broker
{
    const string Name = "DroidLink.Console.v1";
    static async Task<T> Read<T>(Stream stream, int max, CancellationToken ct)
    {
        byte[] prefix = new byte[4];
        await stream.ReadExactlyAsync(prefix, ct);
        int size = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (size < 1 || size > max)
            throw new LinkException("Invalid local message length.");
        byte[] data = new byte[size];
        await stream.ReadExactlyAsync(data, ct);
        return Wire.Read<T>(Encoding.UTF8.GetString(data));
    }
    static async Task Write<T>(Stream stream, T value, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(Wire.Encode(value));
        byte[] prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length);
        await stream.WriteAsync(prefix, ct);
        await stream.WriteAsync(bytes, ct);
        await stream.FlushAsync(ct);
    }
    public static async Task<Reply> Ask(Request request, CancellationToken ct)
    {
        using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            await pipe.ConnectAsync(1600, ct);
        }
        catch (TimeoutException) { return new(Error: "Open DROIDLINK Desktop and enable agent access."); }
        await Write(pipe, request, ct);
        return await Read<Reply>(pipe, 68 * 1024 * 1024, ct);
    }
    public static async Task Listen(Func<Request, CancellationToken, Task<Reply>> handle, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            using var pipe = new NamedPipeServerStream(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);
            await pipe.WaitForConnectionAsync(ct);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(90));
            try
            {
                var request = await Read<Request>(pipe, 8192, deadline.Token);
                // Each connection carries one request. A closed client must also dismiss any live approval.
                var disconnected = pipe.ReadAsync(new byte[1].AsMemory(), deadline.Token).AsTask();
                var action = handle(request, deadline.Token);
                if (await Task.WhenAny(action, disconnected) == disconnected)
                    await deadline.CancelAsync();
                var reply = await action;
                deadline.Token.ThrowIfCancellationRequested();
                await Write(pipe, reply, deadline.Token);
                await deadline.CancelAsync();
                try { await disconnected; } catch (OperationCanceledException) { }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or System.Text.Json.JsonException or LinkException)
            {
                // A disconnected or malformed peer cannot terminate the listener.
            }
            finally { await deadline.CancelAsync(); }
        }
    }
    public static async Task<Reply> Dispatch(Session? session, Request request, CancellationToken ct,
        Func<CancellationToken, Task<Outcome>>? install = null)
    {
        try
        {
            if (session?.Active != true)
                throw new LinkException("No active grant.");
            if (session.Autonomy != null && !((request.Tool is "devices" or "apps") && request.Step == null
                || request.Tool == "act" && request.Step != null))
            {
                session.EndAutonomy("unsupported request");
                throw new DeniedException("Test scope exceeded. Access revoked.");
            }
            return request.Tool switch
            {
                "devices" when request.Step == null => new(new(Wire.Encode(new[] { new { device = session.Phone.Device.Model, app = session.App, until = session.Expires, grant = session.PublicScope } }))),
                "apps" when request.Step == null => new(new(Wire.Encode(new[] { session.App }))),
                "act" when request.Step != null && (session.Autonomy != null || request.Step is { When: null, Retries: 0, ContinueOnError: false }) => new(await session.Execute(request.Step, Origin.Agent, ct)),
                "install" when install != null && request.Step == null => new(await session.RequestInstall(install, ct)),
                _ => new(Error: "Unsupported tool or no approved APK.")
            };
        }
        catch (OperationCanceledException) { return new(Error: "Stopped or expired."); }
        catch (LinkException e) { return new(Error: e.Message); }
        catch (Exception) { return new(Error: "Device request failed."); }
    }
}
