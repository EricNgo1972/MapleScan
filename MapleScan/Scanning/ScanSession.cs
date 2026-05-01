namespace MapleScan.Scanning;

/// <summary>
/// In-memory book-keeping for the scan that's currently being assembled. Holds
/// each captured page on disk under <see cref="WorkingFolder"/>; the WinForms
/// thumbnail strip and PDF merger both read from here. One instance per scan;
/// disposed when the user submits or starts over.
/// </summary>
public sealed class ScanSession : IDisposable
{
    private readonly List<string> _pagePaths = new();
    private bool _disposed;

    public ScanSession()
    {
        WorkingFolder = Path.Combine(Path.GetTempPath(), "MapleScan", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(WorkingFolder);
    }

    public string WorkingFolder { get; }
    public IReadOnlyList<string> PagePaths => _pagePaths;
    public int Count => _pagePaths.Count;

    public string AllocatePagePath()
    {
        var index = _pagePaths.Count + 1;
        // PNG matches the WIA driver's output format (1-bit B&W with deflate)
        // and keeps lossless compression for the OCR-bound pipeline.
        var path = Path.Combine(WorkingFolder, $"{index:D4}.png");
        return path;
    }

    public void AddPage(string path)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException($"Scan output not found at '{path}'.");
        _pagePaths.Add(path);
    }

    public void RemovePage(int index)
    {
        if (index < 0 || index >= _pagePaths.Count) return;
        var path = _pagePaths[index];
        _pagePaths.RemoveAt(index);
        TryDelete(path);
    }

    public void MovePage(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= _pagePaths.Count) return;
        if (toIndex < 0 || toIndex >= _pagePaths.Count) return;
        if (fromIndex == toIndex) return;
        var p = _pagePaths[fromIndex];
        _pagePaths.RemoveAt(fromIndex);
        _pagePaths.Insert(toIndex, p);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var p in _pagePaths) TryDelete(p);
        _pagePaths.Clear();
        try { if (Directory.Exists(WorkingFolder)) Directory.Delete(WorkingFolder, recursive: true); }
        catch { /* best effort; OS will sweep %TEMP% eventually */ }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* silence — same rationale as Dispose */ }
    }
}
