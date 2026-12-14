namespace SessionManager.Smoke;

internal static class Test
{
    private static int _passed;
    private static int _failed;

    public static void Check<T>(string name, T expected, T actual)
    {
        if (EqualityComparer<T>.Default.Equals(expected, actual))
        {
            _passed++;
            return;
        }

        _failed++;
        Console.Error.WriteLine($"FAIL {name}: expected {Show(expected)}, got {Show(actual)}");
    }

    /// <summary>Prints the totals and returns the exit code.</summary>
    public static int Finish()
    {
        Console.WriteLine($"Smoke: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static string Show<T>(T value) => value is null ? "nothing" : $"'{value}'";
}
