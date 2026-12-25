namespace Kosmos.Interface;

/// <summary>Liczby zamienione na krótkie napisy z jednostkami.</summary>
static class Readout
{
    /// <summary>Odległość podana w metrach.</summary>
    public static string Distance(double meters) => Math.Abs(meters) switch
    {
        < 0.5  => "0 m",
        < 1e4  => $"{meters:F0} m",
        < 1e6  => $"{meters / 1e3:F1} km",
        < 1e9  => $"{Grouped(meters / 1e3)} km",
        < 1e10 => $"{meters / 1e9:F2} mln km",
        _      => $"{meters / 1e9:F1} mln km",
    };

    /// <summary>Prędkość podana w m/s.</summary>
    public static string Speed(double speed) => $"{Grouped(speed)} m/s";

    /// <summary>Prędkość ze znakiem, podana w m/s.</summary>
    public static string Change(double speed) =>
        Math.Abs(speed) < 0.5 ? "0 m/s" : $"{speed:+0;-0} m/s";

    /// <summary>Czas podany w sekundach, "3 d 4:05:06".</summary>
    public static string Duration(double seconds)
    {
        const long day = 86400;
        long whole = (long)Math.Clamp(seconds, 0, 1e12);
        string days = whole >= day ? $"{whole / day} d " : "";
        return days
            + $"{whole / 3600 % 24}:{whole / 60 % 60:00}:{whole % 60:00}";
    }

    // Tysiące oddzielone spacją.
    static string Grouped(double value)
    {
        long whole = (long)Math.Round(value);
        return Math.Abs(whole) < 10_000
            ? $"{whole}"
            : $"{whole / 1000} {Math.Abs(whole % 1000):000}";
    }
}
