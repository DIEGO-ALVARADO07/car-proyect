using Inventario.SharedKernel.Application;

namespace Inventario.Plataforma.Application.Auth;

/// <summary>RNF-SEG-03: mínimo 8 caracteres, con al menos una letra y un número.</summary>
public static class PasswordPolicy
{
    public const int LongitudMinima = 8;

    public static AppError? Validar(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < LongitudMinima
            || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
        {
            return AppError.Validation("auth.password_debil",
                $"La contraseña debe tener al menos {LongitudMinima} caracteres, con letras y números.");
        }
        return null;
    }
}
