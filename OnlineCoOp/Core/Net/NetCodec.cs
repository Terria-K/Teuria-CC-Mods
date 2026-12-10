using System.IO.Compression;
using Newtonsoft.Json;

namespace Teuria.OnlineCoOp;

public sealed record QueuedActions(bool Immediate, List<CardAction> Actions, string? Source = null, int SourceDeck = 0);

public static class NetCodec
{
    private static readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
    {
        TypeNameHandling = TypeNameHandling.Auto,
        TypeNameAssemblyFormatHandling = TypeNameAssemblyFormatHandling.Simple
    });

    public static byte[] Encode<T>(T value) => Encode(value, Serializer);

    public static T? Decode<T>(ReadOnlySpan<byte> payload) => Decode<T>(payload, Serializer);

    public static byte[] Encode<T>(T value, JsonSerializer serializer)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        using (var text = new StreamWriter(gzip))
        {
            serializer.Serialize(text, value, typeof(T));
        }

        return output.ToArray();
    }

    public static T? Decode<T>(ReadOnlySpan<byte> payload, JsonSerializer serializer)
    {
        using var input = new MemoryStream(payload.ToArray());
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var text = new StreamReader(gzip);
        using var json = new JsonTextReader(text);
        return serializer.Deserialize<T>(json);
    }
}
