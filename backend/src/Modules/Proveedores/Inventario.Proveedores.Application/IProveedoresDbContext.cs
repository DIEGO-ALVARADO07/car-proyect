using Inventario.Proveedores.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Proveedores.Application;

/// <summary>Acceso a datos del módulo para los casos de uso (lo implementa Infrastructure).</summary>
public interface IProveedoresDbContext
{
    DbSet<Proveedor> Proveedores { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
