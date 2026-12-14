using System.Text.Json;

namespace SessionManager.Core;

/// <param name="MaximumPerRun">The most chats that one run may delete (D34).</param>
public sealed record BulkDeleteSettings(int MaximumPerRun)
{
    public const int Smallest = 1;
    public const int Largest = 500;

    public static BulkDeleteSettings Default { get; } = new(5);

    private bool IsAllowed => MaximumPerRun is >= Smallest and <= Largest;

    /// <summary>Returns the careful default if there is no file, or if it cannot be read or has an impossible value.</summary>
    public static BulkDeleteSettings Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<BulkDeleteSettings>(File.ReadAllBytes(path)) is { IsAllowed: true } settings
                ? settings
                : Default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Default;
        }
    }

    /// <exception cref="IOException">The file cannot be written, for example because the disk is full.</exception>
    /// <exception cref="UnauthorizedAccessException">Windows does not allow writing here.</exception>
    public void Save(string path)
    {
        if (!IsAllowed)
        {
            throw new InvalidOperationException($"The maximum must be from {Smallest} to {Largest}.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(this));
    }
}
