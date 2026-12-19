namespace Inventario.SharedKernel.Application;

/// <summary>
/// Empresa (tenant) de la petición actual. Se llena desde el token JWT; nunca desde datos
/// que envía el cliente. Si es null, ni EF Core ni PostgreSQL (RLS) devuelven datos de empresas.
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }

    /// <summary>true si el usuario autenticado es el Super Admin de la plataforma.</summary>
    bool IsSuperAdmin { get; }

    /// <summary>
    /// true si en esta petición no se filtra por empresa: Super Admin, o una operación de sistema
    /// elevada con <see cref="ElevarAccesoSistema"/>. Aplica al filtro de EF Core y a RLS.
    /// </summary>
    bool OmitirFiltroEmpresa { get; }

    /// <summary>
    /// Desactiva el filtro por empresa mientras el objeto devuelto no se libere. Solo para código
    /// del servidor que debe buscar antes de conocer la empresa (login, renovar sesión, arranque).
    /// Usar siempre con <c>using</c> y en el alcance más pequeño posible.
    /// </summary>
    IDisposable ElevarAccesoSistema();
}
