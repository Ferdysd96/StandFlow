using System.Globalization;

namespace StandFlow.Application.Settings;

/// <summary>
/// Nombre del saludo del inicio: el que escribió el usuario en Configuración o, si está vacío, el de su usuario de
/// Windows (solo sus letras iniciales, con la primera en mayúscula: "ferdys.duran" → "Ferdys").
/// </summary>
public static class GreetingName
{
    /// <summary>Largo máximo del nombre configurado.</summary>
    public const int MaxLength = 40;

    public static string Resolve(string? configured, string windowsUserName)
    {
        var trimmed = configured?.Trim();
        return string.IsNullOrEmpty(trimmed) ? FromWindowsUser(windowsUserName) : trimmed;
    }

    private static string FromWindowsUser(string userName)
    {
        var letters = new string(userName.TakeWhile(char.IsLetter).ToArray());
        return letters.Length == 0
            ? userName
            : char.ToUpper(letters[0], CultureInfo.CurrentCulture) + letters[1..];
    }
}
