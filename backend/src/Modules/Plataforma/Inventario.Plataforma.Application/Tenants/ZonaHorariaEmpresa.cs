using Inventario.Plataforma.Application.Abstractions;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Tenants;

public sealed class ZonaHorariaEmpresa(IPlataformaDbContext db, ITenantContext tenant) : IZonaHorariaEmpresa
{
    public Task<string?> ZonaAsync(CancellationToken ct) => tenant.TenantId is { } id
        ? db.Tenants.Where(t => t.Id == id).Select(t => (string?)t.ZonaHoraria).FirstOrDefaultAsync(ct)
        : Task.FromResult<string?>(null);
}
