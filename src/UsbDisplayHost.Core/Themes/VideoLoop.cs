namespace UsbDisplayHost.Core.Themes;

// 素材为定时采样的独立图像。只读取当前帧，不将整段片段载入内存。
public static class VideoLoop
{
    public const int MaximumSeconds = 60;
    public const int MaximumBytes = 256 * 1024 * 1024;
    private const int SampleRate = 5;
    public const int MaximumFrameBytes = 4 * 1024 * 1024;
    private const int Magic = 0x31564455; // UDV1
    private const int HeaderBytes = sizeof(int) + sizeof(long);

    private static int Count(long ticks)
    {
        if (ticks <= 0 || ticks > TimeSpan.TicksPerSecond * MaximumSeconds) { throw new InvalidDataException(); }
        return (int)Math.Ceiling(ticks * SampleRate / (double)TimeSpan.TicksPerSecond);
    }

    public static async Task WriteAsync(Stream output, TimeSpan duration,
        Func<TimeSpan, CancellationToken, Task<byte[]>> sample, IProgress<int> progress, CancellationToken token)
    {
        int count = Count(duration.Ticks);
        var offsets = new int[count + 1];
        output.Position = HeaderBytes + offsets.Length * sizeof(int);
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var bytes = await sample(TimeSpan.FromTicks(duration.Ticks * i / count), token).ConfigureAwait(false);
            if (bytes.Length is <= 0 or > MaximumFrameBytes || output.Position + bytes.Length > MaximumBytes)
            { throw new InvalidDataException(); }
            offsets[i] = (int)output.Position;
            await output.WriteAsync(bytes, token).ConfigureAwait(false);
            progress.Report(100 * (i + 1) / count);
        }
        offsets[count] = (int)output.Position;
        output.Position = 0;
        using var writer = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(duration.Ticks);
        foreach (int offset in offsets) { writer.Write(offset); }
    }

    public static MemoryStream ReadFrame(Stream input, TimeSpan elapsed)
    {
        using var reader = new BinaryReader(input, System.Text.Encoding.UTF8, leaveOpen: true);
        if (input.Length > MaximumBytes || reader.ReadInt32() != Magic) { throw new InvalidDataException(); }
        long duration = reader.ReadInt64();
        int count = Count(duration);
        int index = (int)(elapsed.Ticks % duration * count / duration);
        input.Position = HeaderBytes + index * sizeof(int);
        int start = reader.ReadInt32(), end = reader.ReadInt32();
        if (start < HeaderBytes + (count + 1) * sizeof(int) || end > input.Length || end <= start || end - start > MaximumFrameBytes)
        { throw new InvalidDataException(); }
        input.Position = start;
        var frame = new byte[end - start];
        input.ReadExactly(frame);
        return new MemoryStream(frame, writable: false);
    }
}
