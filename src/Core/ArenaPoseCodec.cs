using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;

namespace LoomCoop.Core;

public static class ArenaPoseCodec
{
    public const int MaxDecodedBytes = 262144, MaxPackedBytes = 131072;
    public static byte[] Encode(ArenaPoseFrame frame)
    {
        if (frame == null) throw new ArgumentNullException(nameof(frame));
        byte[] bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(frame));
        if (bytes.Length > MaxDecodedBytes) throw new InvalidDataException("Geometry frame too large");
        using var target = new MemoryStream();
        using (var packed = new DeflateStream(target, CompressionLevel.Fastest, true)) packed.Write(bytes, 0, bytes.Length);
        byte[] result = target.ToArray();
        if (result.Length > MaxPackedBytes) throw new InvalidDataException("Packed geometry frame too large");
        return result;
    }
    public static ArenaPoseFrame Decode(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0 || bytes.Length > MaxPackedBytes) throw new InvalidDataException("Invalid packed geometry size");
        using var source = new MemoryStream(bytes);
        using var packed = new DeflateStream(source, CompressionMode.Decompress);
        using var target = new MemoryStream();
        var buffer = new byte[4096];
        int count;
        while ((count = packed.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (target.Length + count > MaxDecodedBytes) throw new InvalidDataException("Expanded geometry frame too large");
            target.Write(buffer, 0, count);
        }
        return JsonConvert.DeserializeObject<ArenaPoseFrame>(Encoding.UTF8.GetString(target.ToArray()))
            ?? throw new InvalidDataException("Empty geometry frame");
    }
}
