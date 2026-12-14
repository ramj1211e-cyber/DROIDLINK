using System.Text;
using System.Buffers.Binary;

namespace DroidLink;

public record Request(string Tool, Step? Step = null);
public record Reply(Outcome? Result = null, string? Error = null);
public static partial class Broker
{
    const string Name = "DroidLink.Console.v2";
    static async Task<T> Read<T>(Stream stream, int max, CancellationToken ct, byte? first = null)
    {
        byte[] prefix = new byte[4];
        if (first.HasValue) prefix[0] = first.Value;
        await stream.ReadExactlyAsync(prefix.AsMemory(first.HasValue ? 1 : 0), ct);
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
        using var client = new Client();
        return await client.Ask(request, ct);
    }
    public static Task Listen(Func<Request, CancellationToken, Task<Reply>> handle, CancellationToken ct) =>
        new Server().Listen((_, request, token) => handle(request, token), ct);

    public static async Task<Reply> Dispatch(Session? session, Request request, CancellationToken ct,
        Func<CancellationToken, Task<Outcome>>? install = null, Connection? client = null)
    {
        try
        {
            // Check ownership before disclosing metadata, consuming budget or revoking on unsupported input.
            if (session?.Active != true || !session.Accepts(client))
                throw new LinkException("No active grant.");
            if (session.Autonomy != null && !((request.Tool is "devices" or "apps") && request.Step == null
                || request.Tool == "act" && request.Step != null))
            {
                session.EndAutonomy("unsupported request");
                throw new DeniedException("Test scope exceeded. Access revoked.");
            }
            return request.Tool switch
            {
                "devices" when request.Step == null => new(new(Wire.Encode(new[] { new { device = session.Phone.Device.Model, app = session.App, until = session.Expires, connection = client?.Label, grant = session.PublicScope } }))),
                "apps" when request.Step == null => new(new(Wire.Encode(new[] { session.App }))),
                "act" when request.Step != null && (session.Autonomy != null || request.Step is { When: null, Retries: 0, ContinueOnError: false }) => new(await session.Execute(request.Step, Origin.Agent, ct, client)),
                "install" when install != null && request.Step == null => new(await session.RequestInstall(install, ct)),
                _ => new(Error: "Unsupported tool or no approved APK.")
            };
        }
        catch (OperationCanceledException) { return new(Error: "Stopped or expired."); }
        catch (LinkException e) { return new(Error: e.Message); }
        catch (Exception) { return new(Error: "Device request failed."); }
    }
}
