using System.Text;
using OpenOrClosed.Core.Holidays;

namespace OpenOrClosed.Tests.Holidays;

/// <summary>A holiday cache folder in a fresh temporary directory, deleted on dispose.</summary>
internal sealed class TempCacheDirectory : IDisposable
{
    public TempCacheDirectory()
    {
        Root = Path.Combine(Path.GetTempPath(), "ooc-holidays-" + Guid.NewGuid().ToString("N"));
        Cache = new HolidayCacheDirectory(Root);
    }

    public string Root { get; }

    public HolidayCacheDirectory Cache { get; }

    /// <summary>Writes a file under the cache root, creating its folders.</summary>
    public void Write(string relativePath, string content)
    {
        var path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, Encoding.UTF8);
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
