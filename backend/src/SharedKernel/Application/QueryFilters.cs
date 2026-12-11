namespace Inventario.SharedKernel.Application;

/// <summary>Nombres de los filtros globales de EF Core (para desactivarlos de forma explícita).</summary>
public static class QueryFilters
{
    /// <summary>
    /// Filtro por empresa. Solo se desactiva en operaciones que deben ver todas las empresas
    /// antes de conocer el usuario (ej. login) y siempre en código del servidor, nunca por un dato del cliente.
    /// </summary>
    public const string Tenant = "Tenant";
}
