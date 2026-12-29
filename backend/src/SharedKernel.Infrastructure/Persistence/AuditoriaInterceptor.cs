using System.Runtime.CompilerServices;
using System.Text.Json;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>
/// RF-AUD-01: al guardar cambios de entidades <see cref="IAuditable"/>, escribe en la tabla
/// auditoria quién hizo qué, cuándo, desde qué IP y con qué valores antes y después. Lo escribe en
/// la MISMA transacción del cambio: si el cambio se deshace, su rastro también; si no había
/// transacción, abre una para que cambio y rastro queden juntos.
/// </summary>
public sealed class AuditoriaInterceptor : SaveChangesInterceptor
{
    public static readonly AuditoriaInterceptor Instance = new();

    /// <summary>Datos que nunca se copian a la bitácora.</summary>
    private static readonly string[] Sensibles = ["Password", "Hash", "Token", "Secret"];

    private static readonly JsonSerializerOptions Opciones = new(Jsonb.Opciones);

    private static readonly ConditionalWeakTable<DbContext, Pendiente> Pendientes = new();

    private sealed class Pendiente(List<RegistroAuditoria> registros, IDbContextTransaction? propia)
    {
        public List<RegistroAuditoria> Registros { get; } = registros;
        public IDbContextTransaction? Propia { get; } = propia;
    }

    private AuditoriaInterceptor() { }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData?.Context is not { } contexto) return result;
        var registros = Capturar(contexto);
        if (registros.Count == 0) return result;

        var propia = contexto.Database.CurrentTransaction is null
            ? await contexto.Database.BeginTransactionAsync(cancellationToken)
            : null;
        Pendientes.AddOrUpdate(contexto, new Pendiente(registros, propia));
        return result;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData?.Context is not { } contexto) return result;
        var registros = Capturar(contexto);
        if (registros.Count == 0) return result;

        var propia = contexto.Database.CurrentTransaction is null ? contexto.Database.BeginTransaction() : null;
        Pendientes.AddOrUpdate(contexto, new Pendiente(registros, propia));
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData?.Context is not { } contexto || !Pendientes.TryGetValue(contexto, out var pendiente)) return result;
        Pendientes.Remove(contexto);
        try
        {
            foreach (var registro in pendiente.Registros)
                await contexto.Database.ExecuteSqlRawAsync(SqlInsertar, Parametros(registro), cancellationToken);
            if (pendiente.Propia is not null) await pendiente.Propia.CommitAsync(cancellationToken);
        }
        catch
        {
            if (pendiente.Propia is not null) await pendiente.Propia.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            if (pendiente.Propia is not null) await pendiente.Propia.DisposeAsync();
        }
        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData?.Context is not { } contexto || !Pendientes.TryGetValue(contexto, out var pendiente)) return result;
        Pendientes.Remove(contexto);
        try
        {
            foreach (var registro in pendiente.Registros) contexto.Database.ExecuteSqlRaw(SqlInsertar, Parametros(registro));
            pendiente.Propia?.Commit();
        }
        catch
        {
            pendiente.Propia?.Rollback();
            throw;
        }
        finally
        {
            pendiente.Propia?.Dispose();
        }
        return result;
    }

    public override async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default) =>
        await DescartarAsync(eventData?.Context);

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => DescartarAsync(eventData?.Context).GetAwaiter().GetResult();

    public override async Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default) =>
        await DescartarAsync(eventData?.Context);

    public override void SaveChangesCanceled(DbContextEventData eventData) => DescartarAsync(eventData?.Context).GetAwaiter().GetResult();

    /// <summary>El guardado falló: se deshace la transacción propia (si la abrió) y se olvida el rastro.</summary>
    private static async Task DescartarAsync(DbContext? contexto)
    {
        if (contexto is null || !Pendientes.TryGetValue(contexto, out var pendiente)) return;
        Pendientes.Remove(contexto);
        if (pendiente.Propia is null) return;
        await pendiente.Propia.RollbackAsync(CancellationToken.None);
        await pendiente.Propia.DisposeAsync();
    }

    private const string SqlInsertar = """
        INSERT INTO auditoria (id, tenant_id, usuario_id, impersonado_por, accion, entidad, entidad_id,
                               valores_anteriores, valores_nuevos, ip, fecha)
        VALUES (@id, @tenant_id, @usuario_id, @impersonado_por, @accion, @entidad, @entidad_id,
                @valores_anteriores, @valores_nuevos, @ip, @fecha)
        """;

    private static object[] Parametros(RegistroAuditoria r) =>
    [
        new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = r.Id },
        new NpgsqlParameter("tenant_id", NpgsqlDbType.Uuid) { Value = (object?)r.TenantId ?? DBNull.Value },
        new NpgsqlParameter("usuario_id", NpgsqlDbType.Uuid) { Value = (object?)r.UsuarioId ?? DBNull.Value },
        new NpgsqlParameter("impersonado_por", NpgsqlDbType.Uuid) { Value = (object?)r.ImpersonadoPor ?? DBNull.Value },
        new NpgsqlParameter("accion", NpgsqlDbType.Varchar) { Value = r.Accion },
        new NpgsqlParameter("entidad", NpgsqlDbType.Varchar) { Value = r.Entidad },
        new NpgsqlParameter("entidad_id", NpgsqlDbType.Uuid) { Value = (object?)r.EntidadId ?? DBNull.Value },
        new NpgsqlParameter("valores_anteriores", NpgsqlDbType.Jsonb) { Value = (object?)r.ValoresAnteriores ?? DBNull.Value },
        new NpgsqlParameter("valores_nuevos", NpgsqlDbType.Jsonb) { Value = (object?)r.ValoresNuevos ?? DBNull.Value },
        new NpgsqlParameter("ip", NpgsqlDbType.Varchar) { Value = (object?)r.Ip ?? DBNull.Value },
        new NpgsqlParameter("fecha", NpgsqlDbType.TimestampTz) { Value = r.Fecha },
    ];

    /// <summary>Arma los registros de los cambios auditables pendientes de guardar.</summary>
    private static List<RegistroAuditoria> Capturar(DbContext contexto)
    {
        contexto.ChangeTracker.DetectChanges();
        var quien = (contexto as ModuleDbContext)?.TenantContext as IContextoAuditoria;
        var tenantContexto = (contexto as ModuleDbContext)?.TenantContext.TenantId;
        var ahora = DateTimeOffset.UtcNow;
        var registros = new List<RegistroAuditoria>();

        foreach (var entrada in contexto.ChangeTracker.Entries())
        {
            if (entrada.Entity is not IAuditable auditable) continue;
            var cambio = entrada.State switch
            {
                EntityState.Added => CambioAuditado.Creado,
                EntityState.Modified => CambioAuditado.Modificado,
                EntityState.Deleted => CambioAuditado.Eliminado,
                _ => (CambioAuditado?)null,
            };
            if (cambio is null) continue;

            var propiedades = entrada.Properties.Where(p => !EsSensible(p.Metadata.Name)).ToList();
            var modificadas = propiedades.Where(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue)).ToList();
            if (cambio == CambioAuditado.Modificado && modificadas.Count == 0) continue;
            if (!auditable.DebeAuditar(cambio.Value, [.. modificadas.Select(p => p.Metadata.Name)])) continue;

            var (anteriores, nuevos) = cambio switch
            {
                CambioAuditado.Creado => (null, Json(propiedades, p => p.CurrentValue)),
                CambioAuditado.Eliminado => (Json(propiedades, p => p.OriginalValue), null),
                _ => (Json(modificadas, p => p.OriginalValue), Json(modificadas, p => p.CurrentValue)),
            };

            registros.Add(new RegistroAuditoria(
                TenantDe(entrada) ?? tenantContexto, quien?.UsuarioId, quien?.ImpersonadoPor, Accion(cambio.Value, modificadas),
                entrada.Metadata.GetTableName() ?? entrada.Metadata.ClrType.Name, IdDe(entrada), anteriores, nuevos, quien?.Ip, ahora));
        }
        return registros;
    }

    /// <summary>
    /// Un cambio de estado se nombra por el estado nuevo: estado_anulada, estado_cerrada... Marcar algo como
    /// eliminado (o quitarle la marca) se nombra por lo que hizo la persona: eliminar o reactivar.
    /// </summary>
    private static string Accion(CambioAuditado cambio, List<PropertyEntry> modificadas)
    {
        if (cambio == CambioAuditado.Creado) return "crear";
        if (cambio == CambioAuditado.Eliminado) return "eliminar";
        if (modificadas.FirstOrDefault(p => p.Metadata.Name == "EliminadaEn") is { } marca) return marca.CurrentValue is null ? "reactivar" : "eliminar";
        var estado = modificadas.FirstOrDefault(p => p.Metadata.Name == "Estado")?.CurrentValue;
        return estado is null ? "modificar" : $"estado_{JsonNamingPolicy.SnakeCaseLower.ConvertName(estado.ToString()!)}";
    }

    private static Guid? TenantDe(EntityEntry entrada) => entrada.Entity switch
    {
        ITenantEntity t => t.TenantId,
        ITenantOptionalEntity t => t.TenantId,
        _ => null,
    };

    /// <summary>La llave de la fila si es un solo Guid (Id, o TenantId en tablas de configuración).</summary>
    private static Guid? IdDe(EntityEntry entrada)
    {
        var llave = entrada.Metadata.FindPrimaryKey();
        return llave is { Properties.Count: 1 } && entrada.Property(llave.Properties[0].Name).CurrentValue is Guid id ? id : null;
    }

    private static bool EsSensible(string propiedad) => Sensibles.Any(s => propiedad.Contains(s, StringComparison.OrdinalIgnoreCase));

    private static string Json(IEnumerable<PropertyEntry> propiedades, Func<PropertyEntry, object?> valor)
    {
        var mapa = propiedades.ToDictionary(p => JsonNamingPolicy.CamelCase.ConvertName(p.Metadata.Name), valor);
        return JsonSerializer.Serialize(mapa, Opciones);
    }
}
