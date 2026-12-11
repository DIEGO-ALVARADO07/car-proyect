using Inventario.Plataforma.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Sucursales;

public sealed record SucursalDto(Guid Id, Guid TenantId, string Nombre, string? Ciudad, bool EsPrincipal, bool Activa);

/// <summary>Sucursales de la empresa del usuario. El filtro por empresa lo aplica el DbContext.</summary>
public sealed class ListarSucursalesHandler(IPlataformaDbContext db)
{
    public Task<List<SucursalDto>> HandleAsync(CancellationToken ct) =>
        db.Sucursales
            .OrderByDescending(s => s.EsPrincipal).ThenBy(s => s.Nombre)
            .Select(s => new SucursalDto(s.Id, s.TenantId, s.Nombre, s.Ciudad, s.EsPrincipal, s.Activa))
            .ToListAsync(ct);
}
