using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RyzenTempGlass.Engine;

public interface IEngineFileSystem
{
    bool FileExists(string path);
    bool DirectoryExists(string path);
    string? ReadAllText(string path);
    byte[]? ReadAllBytes(string path);
    void WriteAllText(string path, string text);
    void WriteAllBytes(string path, byte[] bytes);
    void AppendAllText(string path, string text);
    IReadOnlyList<string> ReadAllLines(string path);
    void DeleteFile(string path);
    void CreateDirectory(string path);
    void MoveFile(string source, string destination, bool overwrite);
    IDisposable OpenExclusiveLock(string path);
}

public sealed class PhysicalFileSystem : IEngineFileSystem
{
    public static readonly PhysicalFileSystem Instance = new();

    public bool FileExists(string path) => File.Exists(path);
    public bool DirectoryExists(string path) => Directory.Exists(path);
    public string? ReadAllText(string path) => File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
    public byte[]? ReadAllBytes(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;
    public void WriteAllText(string path, string text)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }
    public void WriteAllBytes(string path, byte[] bytes)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(path, bytes);
    }
    public void AppendAllText(string path, string text)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.AppendAllText(path, text, new UTF8Encoding(false));
    }
    public IReadOnlyList<string> ReadAllLines(string path) =>
        File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8) : [];
    public void DeleteFile(string path) { if (File.Exists(path)) File.Delete(path); }
    public void CreateDirectory(string path) => Directory.CreateDirectory(path);
    public void MoveFile(string source, string destination, bool overwrite)
    {
        var dir = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.Move(source, destination, overwrite);
    }
    public IDisposable OpenExclusiveLock(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
}

public sealed class MemoryFileSystem : IEngineFileSystem
{
    readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _directories = new(StringComparer.OrdinalIgnoreCase);
    readonly object _gate = new();

    static string Key(string path) => path.Replace('/', '\\');

    public bool FileExists(string path) { lock (_gate) return _files.ContainsKey(Key(path)); }
    public bool DirectoryExists(string path) { lock (_gate) return _directories.Contains(Key(path)); }
    public string? ReadAllText(string path)
    {
        lock (_gate)
            return _files.TryGetValue(Key(path), out var bytes) ? Encoding.UTF8.GetString(bytes) : null;
    }
    public byte[]? ReadAllBytes(string path)
    {
        lock (_gate)
            return _files.TryGetValue(Key(path), out var bytes) ? bytes.ToArray() : null;
    }
    public void WriteAllText(string path, string text) => WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text));
    public void WriteAllBytes(string path, byte[] bytes)
    {
        lock (_gate)
        {
            _files[Key(path)] = bytes.ToArray();
            EnsureParent(path);
        }
    }
    public void AppendAllText(string path, string text)
    {
        lock (_gate)
        {
            var key = Key(path);
            var extra = new UTF8Encoding(false).GetBytes(text);
            if (_files.TryGetValue(key, out var existing))
            {
                var combined = new byte[existing.Length + extra.Length];
                Buffer.BlockCopy(existing, 0, combined, 0, existing.Length);
                Buffer.BlockCopy(extra, 0, combined, existing.Length, extra.Length);
                _files[key] = combined;
            }
            else _files[key] = extra;
            EnsureParent(path);
        }
    }
    public IReadOnlyList<string> ReadAllLines(string path)
    {
        var text = ReadAllText(path);
        return text == null ? [] : text.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
    public void DeleteFile(string path) { lock (_gate) _files.Remove(Key(path)); }
    public void CreateDirectory(string path) { lock (_gate) _directories.Add(Key(path)); }
    public void MoveFile(string source, string destination, bool overwrite)
    {
        lock (_gate)
        {
            var srcKey = Key(source);
            if (!_files.TryGetValue(srcKey, out var bytes)) throw new FileNotFoundException(source);
            var dstKey = Key(destination);
            if (!overwrite && _files.ContainsKey(dstKey)) throw new IOException("Destination exists: " + destination);
            _files[dstKey] = bytes;
            _files.Remove(srcKey);
            EnsureParent(destination);
        }
    }
    public IDisposable OpenExclusiveLock(string path)
    {
        lock (_gate)
        {
            EnsureParent(path);
            _files.TryAdd(Key(path), []);
        }
        return new MemoryLock();
    }
    void EnsureParent(string path)
    {
        var dir = Path.GetDirectoryName(Key(path));
        if (!string.IsNullOrEmpty(dir)) _directories.Add(dir);
    }
    sealed class MemoryLock : IDisposable { public void Dispose() { } }
}
