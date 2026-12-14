using UsbDisplayHost.Core.Operations;
using UsbDisplayHost.Core.Themes;
using System.Text.Json;
using Windows.Graphics.Imaging;
using Windows.Media.Editing;
using Windows.Storage;
using Windows.Storage.Streams;

namespace UsbDisplayHost.WinUI.Services;

internal sealed class VideoImporter(MediaClip clip, IVideoAssetStore store)
{
    public TimeSpan Duration => clip.OriginalDuration;

    public static async Task<VideoImporter> OpenAsync(string path, IVideoAssetStore store, CancellationToken token)
    {
        if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
        {
            path = await ResolveProjectAsync(path, token);
        }
        var file = await StorageFile.GetFileFromPathAsync(path).AsTask(token);
        var clip = await MediaClip.CreateFromFileAsync(file).AsTask(token);
        if (clip.OriginalDuration <= TimeSpan.Zero) { throw new InvalidDataException(); }
        return new VideoImporter(clip, store);
    }

    // 只读取同一目录内的本地视频，不执行项目脚本或解析外部链接。
    private static async Task<string> ResolveProjectAsync(string path, CancellationToken token)
    {
        if (!Path.GetFileName(path).Equals("project.json", StringComparison.OrdinalIgnoreCase)
            || new Uri(path).IsUnc) { throw new NotSupportedException(); }
        await using var source = File.OpenRead(path);
        if (source.Length > 1024 * 1024) { throw new NotSupportedException(); }
        using var document = await JsonDocument.ParseAsync(source, cancellationToken: token);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String
            || !string.Equals(type.GetString(), "video", StringComparison.OrdinalIgnoreCase)
            || !root.TryGetProperty("file", out var file) || file.ValueKind != JsonValueKind.String
            || file.GetString() is not { } name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || Path.GetExtension(name).ToLowerInvariant() is not (".mp4" or ".mov" or ".m4v" or ".wmv"))
        { throw new NotSupportedException(); }
        var video = Path.Combine(Path.GetDirectoryName(path)!, name);
        if ((File.GetAttributes(video) & (System.IO.FileAttributes.ReparsePoint | System.IO.FileAttributes.Directory)) != 0)
        { throw new NotSupportedException(); }
        return video;
    }

    public async Task<OperationResult<ImportedAsset>> ImportAsync(TimeSpan start, TimeSpan length,
        IProgress<int> progress, CancellationToken token)
    {
        if (start < TimeSpan.Zero || length <= TimeSpan.Zero || start + length > Duration)
        { throw new InvalidDataException(); }
        var composition = new MediaComposition();
        composition.Clips.Add(clip);
        var video = clip.GetVideoEncodingProperties();
        double scale = Math.Min(1, 1600d / Math.Max(video.Width, video.Height));
        int width = Math.Max(2, (int)(video.Width * scale) & ~1);
        int height = Math.Max(2, (int)(video.Height * scale) & ~1);
        if (video.Width == 0 || video.Height == 0) { throw new InvalidDataException(); }

        async Task<byte[]> SampleAsync(TimeSpan position, CancellationToken cancellation)
        {
            using var thumbnail = await composition.GetThumbnailAsync(start + position, width, height,
                VideoFramePrecision.NearestFrame).AsTask(cancellation);
            var decoder = await BitmapDecoder.CreateAsync(thumbnail).AsTask(cancellation);
            using var pixels = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore).AsTask(cancellation);
            using var encoded = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, encoded).AsTask(cancellation);
            encoder.SetSoftwareBitmap(pixels);
            await encoder.FlushAsync().AsTask(cancellation);
            if (encoded.Size > VideoLoop.MaximumFrameBytes) { throw new InvalidDataException(); }
            encoded.Seek(0);
            using var stream = encoded.AsStreamForRead();
            var bytes = new byte[checked((int)encoded.Size)];
            await stream.ReadExactlyAsync(bytes, cancellation);
            return bytes;
        }

        // 取帧期间不占用配置存储锁，退出或取消时自动清除临时文件。
        await using var output = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        await VideoLoop.WriteAsync(output, length, SampleAsync, progress, token);
        return await store.ImportLoopAsync(output, new ImageInfo(width, height, ImageFileFormat.VideoLoop), token);
    }
}
