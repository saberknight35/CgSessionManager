using System.Text.Json;

namespace SessionManager.Core;

/// <param name="MaximumPerRun">The most chats that one run may delete (D34).</param>
/// <param name="PauseSeconds">The time between two chats (D38). A file from before this setting gets the default.</param>
public sealed record BulkDeleteSettings(int MaximumPerRun, int PauseSeconds = 30)
{
    public const int Smallest = 1;
    public const int Largest = 500;
    public const int ShortestPause = 3;
    public const int LongestPause = 600;

    public static BulkDeleteSettings Default { get; } = new(5);

    private bool IsAllowed =>
        MaximumPerRun is >= Smallest and <= Largest && PauseSeconds is >= ShortestPause and <= LongestPause;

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
            throw new InvalidOperationException(
                $"The maximum must be from {Smallest} to {Largest}, and the pause from {ShortestPause} to {LongestPause} seconds.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(this));
    }
}
