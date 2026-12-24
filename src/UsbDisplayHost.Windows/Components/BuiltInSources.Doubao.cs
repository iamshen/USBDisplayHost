using System.Text;

namespace UsbDisplayHost.Windows.Components;

public sealed partial class BuiltInSources
{
    private static string? DoubaoTitle(string id, CancellationToken token)
    {
        if (id.Length > 32) { return null; }
        string index = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"DoubaoWork\User Data\Default\IndexedDB\chrome_doubaowork-chat_0.indexeddb.leveldb");
        if (!Directory.Exists(index)) { return null; }
        // 只读近期日志及表中连续可辨的会话元数据，不打开数据库、不锁定客户端。
        byte[] marker = Encoding.ASCII.GetBytes($"_id\"{(char)id.Length}{id}\"");
        try
        {
            var files = new DirectoryInfo(index).EnumerateFiles()
                .Where(f => f.Extension is ".log" or ".ldb")
                .OrderByDescending(f => f.Extension == ".log").ThenByDescending(f => f.LastWriteTimeUtc);
            int remaining = 8 * 1024 * 1024;
            foreach (var file in files.Take(8))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    int count = (int)Math.Min(stream.Length, remaining);
                    if (count == 0) { continue; }
                    remaining -= count;
                    stream.Seek(-count, SeekOrigin.End);
                    byte[] bytes = new byte[count];
                    stream.ReadExactly(bytes);
                    if (FindDoubaoTitle(bytes, marker) is { } title) { return title; }
                }
                catch (IOException) { /* 客户端压缩或轮换文件时继续查找。 */ }
                if (remaining == 0) { break; }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        return null;
    }

    private static string? FindDoubaoTitle(ReadOnlySpan<byte> data, ReadOnlySpan<byte> marker)
    {
        // V8 字符串以字节数计长。只接受同一会话的 creator、name、image 连续字段。
        for (int end = data.Length; end > 0;)
        {
            int start = data[..end].LastIndexOf(marker);
            if (start < 0) { break; }
            var record = data[(start + marker.Length)..end];
            end = start;
            var header = record[..Math.Min(96, record.Length)];
            int name = header.IndexOf("\u0004name"u8);
            if (name < 0 || header[..name].IndexOf("creator"u8) < 0) { continue; }
            var field = record[(name + 5)..];
            // V8 可能在双字节字符串标记前补一个零字节。
            if (field is [0, 0x63, ..]) { field = field[1..]; }
            if (field.Length < 3 || field[0] is not (0x63 or 0x22)) { continue; }
            int length = field[1], offset = 2;
            if (length >= 128)
            {
                length = (length & 127) | (field[2] << 7);
                offset++;
            }
            if (length is 0 or > 512 || offset + length > field.Length ||
                !field[(offset + length)..].StartsWith("\"\u0005image"u8)) { continue; }
            if (field[0] == 0x63 && length % 2 != 0) { continue; }
            string title = (field[0] == 0x63 ? Encoding.Unicode : Encoding.Latin1).GetString(field.Slice(offset, length));
            if (!string.IsNullOrWhiteSpace(title) && !title.Contains('\uFFFD') && !title.Any(char.IsControl))
            { return title; }
        }
        return null;
    }
}
