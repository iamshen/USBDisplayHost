using System.Text.Json;
using UsbDisplayHost.Core.Themes;

namespace UsbDisplayHost.Windows.Storage;

/// <summary>仅保存本机明确同意自动启动的工作概览绑定，不随主题导入导出。</summary>
public sealed class OverviewSourcePreferences(ApplicationDataPaths paths)
{
    private readonly string file = Path.Combine(paths.Root, "overview-sources.json");
    private HashSet<ComponentKey> remembered = [];
    private HashSet<ComponentKey> allowed = [];

    public bool Contains(ComponentKey key) => remembered.Contains(key);

    public IEnumerable<ComponentKey> Load(IEnumerable<ComponentKey> presets)
    {
        allowed = presets.Where(k => k.IsValid() && k.Source.StartsWith("builtin.", StringComparison.Ordinal)).ToHashSet();
        if (!File.Exists(file)) { return []; }
        if (new FileInfo(file).Length > 32768) { throw new InvalidDataException("工作概览授权文件过大。"); }
        var keys = JsonSerializer.Deserialize<ComponentKey[]>(File.ReadAllBytes(file)) ?? [];
        remembered = allowed.Intersect(keys).ToHashSet();
        return remembered;
    }

    public void Remember(IEnumerable<ComponentKey> keys) => Save(remembered.Union(keys).Intersect(allowed).ToHashSet());

    public void Forget(ComponentKey key)
    {
        if (Contains(key)) { Save(remembered.Where(k => k != key).ToHashSet()); }
    }

    private void Save(HashSet<ComponentKey> next)
    {
        if (remembered.SetEquals(next)) { return; }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(next));
        File.Move(temp, file, overwrite: true);
        remembered = next;
    }
}
