using System.Globalization;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Infrastructure.Persistence;

/// <summary>
/// RN-17: un solo INSERT ... ON CONFLICT crea el consecutivo si no existía o suma uno y deja la
/// fila bloqueada hasta el final de la transacción. Dos ventas simultáneas de la misma sucursal
/// esperan su turno y nunca reciben el mismo número; si la venta falla, el número se devuelve.
/// </summary>
internal sealed class Consecutivos(PlataformaDbContext db, ITenantContext tenant) : IConsecutivos
{
    public async Task<string> SiguienteAsync(string tipoDocumento, Guid sucursalId, string prefijo, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tipoDocumento);
        ArgumentNullException.ThrowIfNull(prefijo);
        var tenantId = tenant.TenantId
            ?? throw new InvalidOperationException("El consecutivo se pide en nombre de una empresa.");
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("El consecutivo se pide dentro de una transacción (IUnidadDeTrabajo).");

        // ToListAsync y no SingleAsync: EF Core no debe envolver el INSERT en una subconsulta.
        var numeros = await db.Database.SqlQuery<long>($"""
            INSERT INTO consecutivos (id, tenant_id, sucursal_id, tipo_documento, prefijo, siguiente_numero)
            VALUES ({Guid.CreateVersion7()}, {tenantId}, {sucursalId}, {tipoDocumento}, {prefijo}, 2)
            ON CONFLICT (tenant_id, sucursal_id, tipo_documento) DO UPDATE
                SET siguiente_numero = consecutivos.siguiente_numero + 1
            RETURNING siguiente_numero - 1 AS "Value"
            """).ToListAsync(ct);

        return prefijo + numeros[0].ToString("D6", CultureInfo.InvariantCulture);
    }
}
