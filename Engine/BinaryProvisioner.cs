using System.Reflection;
using System.Security.Cryptography;

namespace RyzenTempGlass.Engine;

public static class BinaryProvisioner
{
    public const string ResourcePrefix = "RyzenTempGlass.Engine.binaries.";

    public static readonly IReadOnlyList<string> FileNames =
    [
        "ryzenadj.exe",
        "libryzenadj.dll",
        "WinRing0x64.dll",
        "WinRing0x64.sys",
        "inpoutx64.dll",
    ];

    public static IReadOnlyList<string> ExtractAll(string directory, IEngineFileSystem files)
    {
        files.CreateDirectory(directory);
        var extracted = new List<string>();
        var assembly = typeof(BinaryProvisioner).Assembly;
        foreach (var name in FileNames)
        {
            var resourceName = ResourcePrefix + name;
            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new EngineException($"Встроенный ресурс не найден: {resourceName}");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            var expected = memory.ToArray();
            var target = Path.Combine(directory, name);
            if (!Matches(files, target, expected))
                files.WriteAllBytes(target, expected);
            extracted.Add(target);
        }
        return extracted;
    }

    static bool Matches(IEngineFileSystem files, string path, byte[] expected)
    {
        var existing = files.ReadAllBytes(path);
        if (existing == null || existing.Length != expected.Length) return false;
        return SHA256.HashData(existing).AsSpan().SequenceEqual(SHA256.HashData(expected));
    }
}
