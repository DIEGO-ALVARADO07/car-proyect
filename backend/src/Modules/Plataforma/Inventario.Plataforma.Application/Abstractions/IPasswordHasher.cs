namespace Inventario.Plataforma.Application.Abstractions;

public enum PasswordVerification
{
    Failed,
    Success,
    /// <summary>Correcta, pero el hash usa parámetros viejos y conviene recalcularlo.</summary>
    SuccessRehashNeeded,
}

/// <summary>Cifrado de contraseñas (hash adaptativo; nunca se guarda la contraseña).</summary>
public interface IPasswordHasher
{
    string Hash(string password);
    PasswordVerification Verify(string passwordHash, string password);
}
