using System.Security.Cryptography;

namespace Nuke.Playbook.Sql.TestContainers;

public static class SqlPasswordGenerator
{
    private const string Uppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string Lowercase = "abcdefghijklmnopqrstuvwxyz";
    private const string Digits = "0123456789";
    private const string SpecialCharacters = "!@#$";
    private const string AllCharacters = Uppercase + Lowercase + Digits + SpecialCharacters;
    private static readonly RandomNumberGenerator _rng = RandomNumberGenerator.Create();

    public static string GeneratePassword(string username, int length = 12)
    {
        if (length < 8 || length > 128)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "Password length must be between 8 and 128 characters.");
        }

        string password;
        do
        {
            password = GenerateRandomPassword(length);
        } while (password.Contains(username, StringComparison.OrdinalIgnoreCase));

        return password;
    }

    private static string GenerateRandomPassword(int length)
    {
        var passwordChars = new char[length];
        passwordChars[0] = GetRandomCharacter(Uppercase);
        passwordChars[1] = GetRandomCharacter(Lowercase);
        passwordChars[2] = GetRandomCharacter(Digits);
        passwordChars[3] = GetRandomCharacter(SpecialCharacters);

        for (int i = 4; i < length; i++)
        {
            passwordChars[i] = GetRandomCharacter(AllCharacters);
        }

        // Shuffle to avoid predictable positioning
        return new string(passwordChars.OrderBy(_ => RandomNumber()).ToArray());
    }

    private static char GetRandomCharacter(string validChars)
    {
        var byteArray = new byte[1];
        do
        {
            _rng.GetBytes(byteArray);
        } while (byteArray[0] >= (256 - (256 % validChars.Length))); // Ensures fair distribution

        return validChars[byteArray[0] % validChars.Length];
    }

    private static int RandomNumber()
    {
        var bytes = new byte[4];
        _rng.GetBytes(bytes);
        return BitConverter.ToInt32(bytes, 0);
    }
}
