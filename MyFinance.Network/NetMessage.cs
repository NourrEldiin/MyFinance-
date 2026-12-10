using System.Buffers.Binary;
using System.Text;

namespace MyFinance.Network;

/// <summary>
/// One application-level message: a command name followed by arguments.
/// Serialized as UTF-8 text, fields separated by the ASCII Unit Separator (0x1F).
/// </summary>
public sealed class NetMessage
{
    public const char Separator = '\u001F';

    public string Command { get; }
    public IReadOnlyList<string> Args { get; }

    public NetMessage(string command, params string[] args)
    {
        Command = Clean(command).ToUpperInvariant();
        Args = args.Select(Clean).ToArray();
    }

    public string Arg(int index) => index < Args.Count ? Args[index] : string.Empty;

    public string Serialize() =>
        Args.Count == 0 ? Command : Command + Separator + string.Join(Separator, Args);

    public static NetMessage Parse(string text)
    {
        string[] parts = text.Split(Separator);
        return new NetMessage(parts[0], parts.Skip(1).ToArray());
    }

    /// <summary>Human readable form used in logs and the client history.</summary>
    public override string ToString()
    {
        if (Args.Count == 0) return Command;
        if (Command == "LOGIN" && Args.Count > 1)               // never write passwords to logs
            return Command + " | " + Args[0] + " | ********";
        return Command + " | " + string.Join(" | ", Args);
    }

    private static string Clean(string? value) =>
        (value ?? string.Empty).Replace(Separator, ' ').Trim();
}

/// <summary>
/// Message framing over a TCP byte stream: [4-byte big-endian length][UTF-8 payload].
/// TCP has no message boundaries, so every message is prefixed with its length.
/// </summary>
public static class MessageFraming
{
    public const int HeaderSize = 4;
    public const int MaxPayloadBytes = 64 * 1024;

    public static async Task WriteMessageAsync(Stream stream, NetMessage message, CancellationToken ct)
    {
        byte[] payload = Encoding.UTF8.GetBytes(message.Serialize());
        if (payload.Length > MaxPayloadBytes)
            throw new InvalidDataException("Message is too large.");

        byte[] frame = new byte[HeaderSize + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(0, HeaderSize), payload.Length);
        Buffer.BlockCopy(payload, 0, frame, HeaderSize, payload.Length);

        await stream.WriteAsync(frame.AsMemory(), ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Returns null when the remote side closed the connection cleanly.</summary>
    public static async Task<NetMessage?> ReadMessageAsync(Stream stream, CancellationToken ct)
    {
        byte[] header = new byte[HeaderSize];
        if (!await ReadExactAsync(stream, header, ct).ConfigureAwait(false))
            return null;

        int length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length < 0 || length > MaxPayloadBytes)
            throw new InvalidDataException("Invalid message length received.");

        byte[] payload = new byte[length];
        if (length > 0 && !await ReadExactAsync(stream, payload, ct).ConfigureAwait(false))
            throw new EndOfStreamException("Connection closed in the middle of a message.");

        return NetMessage.Parse(Encoding.UTF8.GetString(payload));
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct)
                .ConfigureAwait(false);
            if (read == 0)
            {
                if (offset == 0) return false;
                throw new EndOfStreamException("Connection closed in the middle of a message.");
            }
            offset += read;
        }
        return true;
    }
}
