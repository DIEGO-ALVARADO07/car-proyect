using System.Text.Json;
using Inventario.Plataforma.Application.Abstractions;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Auditoria;

/// <param name="TenantId">Solo el Super Admin elige la empresa; el Dueño siempre ve la suya.</param>
public sealed record AuditoriaQuery(
    DateTimeOffset? Desde,
    DateTimeOffset? Hasta,
    Guid? UsuarioId,
    string? Entidad,
    Guid? EntidadId,
    string? Accion,
    Guid? TenantId,
    int? Pagina,
    int? Tamano);

public sealed record RegistroAuditoriaDto(
    Guid Id,
    DateTimeOffset Fecha,
    Guid? TenantId,
    Guid? UsuarioId,
    string? UsuarioNombre,
    Guid? ImpersonadoPor,
    string Accion,
    string Entidad,
    Guid? EntidadId,
    JsonElement? ValoresAnteriores,
    JsonElement? ValoresNuevos,
    string? Ip);

/// <summary>
/// RF-AUD-02: la bitácora con filtros, lo más reciente primero. El filtro de empresa (y RLS) deja
/// al Dueño solo lo de su empresa; el Super Admin ve todo o filtra por empresa.
/// </summary>
public sealed class ConsultarAuditoriaHandler(IPlataformaDbContext db, ITenantContext tenant)
{
    public async Task<Pagina<RegistroAuditoriaDto>> HandleAsync(AuditoriaQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (numero, tamano) = Paginacion.Normalizar(query.Pagina, query.Tamano);
        var registros = db.Auditoria;
        if (tenant.IsSuperAdmin && query.TenantId is { } tenantId) registros = registros.Where(a => a.TenantId == tenantId);
        if (query.Desde is { } desde) registros = registros.Where(a => a.Fecha >= desde);
        if (query.Hasta is { } hasta) registros = registros.Where(a => a.Fecha <= hasta);
        if (query.UsuarioId is { } usuarioId) registros = registros.Where(a => a.UsuarioId == usuarioId);
        if (!string.IsNullOrWhiteSpace(query.Entidad)) registros = registros.Where(a => a.Entidad == query.Entidad.Trim());
        if (query.EntidadId is { } entidadId) registros = registros.Where(a => a.EntidadId == entidadId);
        if (!string.IsNullOrWhiteSpace(query.Accion)) registros = registros.Where(a => a.Accion == query.Accion.Trim());

        var total = await registros.CountAsync(ct);
        var filas = await registros
            .OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Id)
            .Skip((numero - 1) * tamano).Take(tamano)
            .Select(a => new
            {
                Registro = a,
                Usuario = db.Usuarios.IgnoreQueryFilters().Where(u => u.Id == a.UsuarioId).Select(u => u.Nombre).FirstOrDefault(),
            })
            .ToListAsync(ct);

        var items = filas.Select(f => new RegistroAuditoriaDto(
            f.Registro.Id, f.Registro.Fecha, f.Registro.TenantId, f.Registro.UsuarioId, f.Usuario, f.Registro.ImpersonadoPor,
            f.Registro.Accion, f.Registro.Entidad, f.Registro.EntidadId, Json(f.Registro.ValoresAnteriores),
            Json(f.Registro.ValoresNuevos), f.Registro.Ip)).ToList();
        return new Pagina<RegistroAuditoriaDto>(items, numero, tamano, total);
    }

    private static JsonElement? Json(string? valor)
    {
        if (valor is null) return null;
        using var documento = JsonDocument.Parse(valor);
        return documento.RootElement.Clone();
    }
}
