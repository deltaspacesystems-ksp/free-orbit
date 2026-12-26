namespace Kosmos;

/// <summary>
/// Numer budowania. Rośnie z każdym budowaniem i z każdym testem; licznik
/// leży w numer-budowania.txt, a stałą dopisuje Kosmos.Core.csproj.
/// </summary>
static partial class BuildNumber
{
    /// <summary>
    /// Podnosi licznik po teście. W wydanej grze nie ma licznika i nic się
    /// nie dzieje.
    /// </summary>
    /// <returns>Nowy numer albo numer tej wersji.</returns>
    public static int CountTest()
    {
        if (Counter.Length == 0 || !File.Exists(Counter)
            || !int.TryParse(File.ReadAllText(Counter), out int number))
            return Value;
        File.WriteAllText(Counter, $"{number + 1}\n");
        return number + 1;
    }
}
