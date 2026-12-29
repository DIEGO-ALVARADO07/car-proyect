using Inventario.Importacion.Application;
using Inventario.Importacion.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Importacion.Infrastructure.Persistence;

/// <summary>Tablas del módulo Importación. Sus migraciones van después de Plataforma y Catálogo.</summary>
public sealed class ImportacionDbContext(DbContextOptions<ImportacionDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, tenantContext), IImportacionDbContext
{
    public const string Modulo = "importacion";

    public DbSet<ImportacionInventario> Importaciones => Set<ImportacionInventario>();
    public DbSet<FilaImportacion> Filas => Set<FilaImportacion>();

    public Task BloquearImportacionAsync(Guid importacionId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM importaciones_inventario WHERE id = {importacionId} FOR UPDATE", ct);

    public Task BloquearFilaAsync(Guid filaId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT 1 FROM importacion_filas WHERE id = {filaId} FOR UPDATE", ct);

    public IQueryable<SucursalImportacion> Sucursales => Set<SucursalImportacion>().AsNoTracking();
    public IQueryable<EmpresaImportacion> Empresas => Set<EmpresaImportacion>().AsNoTracking();
    public IQueryable<UsuarioImportacion> Usuarios => Set<UsuarioImportacion>().AsNoTracking();

    public Task<List<ProductoDeImportacion>> ProductosCreadosAsync(Guid importacionId, CancellationToken ct) =>
        Database.SqlQuery<ProductoDeImportacion>(
            $"SELECT producto_id, referencia, nombre, motivo, editado FROM app_productos_de_importacion({importacionId})").ToListAsync(ct);

    public async Task<int> RetirarProductosAsync(Guid importacionId, CancellationToken ct) =>
        (await Database.SqlQuery<int>($"SELECT app_retirar_productos_de_importacion({importacionId}) AS \"Value\"").ToListAsync(ct))[0];

    public async Task<ProductosEliminados> EliminarProductosAsync(Guid importacionId, bool incluirUsados, Guid usuarioId, CancellationToken ct) =>
        (await Database.SqlQuery<ProductosEliminados>(
            $"SELECT borrados, inactivados, conservados FROM app_eliminar_productos_de_importacion({importacionId}, {incluirUsados}, {usuarioId})")
            .ToListAsync(ct))[0];

    public async Task<ProductosRestaurados> RestaurarProductosAsync(Guid importacionId, Guid usuarioId, CancellationToken ct) =>
        (await Database.SqlQuery<ProductosRestaurados>(
            $"SELECT restaurados, sin_restaurar FROM app_restaurar_productos_de_importacion({importacionId}, {usuarioId})")
            .ToListAsync(ct))[0];
}

internal sealed class ImportacionConfiguration : IEntityTypeConfiguration<ImportacionInventario>
{
    public void Configure(EntityTypeBuilder<ImportacionInventario> builder)
    {
        builder.ToTable("importaciones_inventario", t =>
            t.HasCheckConstraint("ck_importaciones_inventario_estado",
                "estado IN ('vista_previa','procesando','procesada','cancelada')"));
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.NombreArchivo).HasMaxLength(ImportacionInventario.MaxNombreArchivo).IsRequired();
        builder.Property(i => i.Estado).ComoTexto();
        builder.Property(i => i.ConfirmadaIp).HasMaxLength(ImportacionInventario.MaxIp);
        builder.Property(i => i.ColumnasReconocidas).IsRequired();
        builder.Property(i => i.ProveedoresNoEncontrados).IsRequired();

        builder.HasMany(i => i.Filas).WithOne().HasForeignKey(f => f.ImportacionId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(i => i.Filas).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasOne<SucursalImportacion>().WithMany().HasForeignKey(i => i.SucursalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_importaciones_inventario_sucursales_sucursal_id");
        builder.HasQueryFilter(QueryFilters.Eliminadas, i => i.EliminadaEn == null);
        builder.HasIndex(i => new { i.TenantId, i.CreadoEn });
        // Las que el Super Admin puede reactivar y la limpieza diaria borra a los 15 días.
        builder.HasIndex(i => i.EliminadaEn).HasFilter("eliminada_en IS NOT NULL");
        // La cola del servicio en segundo plano: solo las que faltan por guardar, de todas las empresas.
        builder.HasIndex(i => i.CreadoEn).HasFilter("estado = 'procesando'").HasDatabaseName("ix_importaciones_inventario_en_cola");
        builder.Ignore(i => i.DomainEvents);
    }
}

internal sealed class FilaImportacionConfiguration : IEntityTypeConfiguration<FilaImportacion>
{
    public void Configure(EntityTypeBuilder<FilaImportacion> builder)
    {
        builder.ToTable("importacion_filas", t =>
        {
            t.HasCheckConstraint("ck_importacion_filas_resultado", "resultado IN ('ok','pendiente','duplicada','error')");
            t.HasCheckConstraint("ck_importacion_filas_accion", "accion_duplicado IN ('omitir','actualizar','crear_nuevo')");
        });
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Celdas).ComoJsonb().HasColumnName("datos_originales").IsRequired();
        builder.Property(f => f.Datos).ComoJsonb().IsRequired();
        builder.Property(f => f.Observaciones).ComoJsonb().HasColumnName("errores").IsRequired();
        builder.Property(f => f.Resultado).ComoTexto();
        builder.Property(f => f.AccionDuplicado).HasMaxLength(20)
            .HasConversion(
                a => a == null ? null : System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(a.Value.ToString()),
                s => s == null ? null : Enum.Parse<AccionDuplicado>(s.Replace("_", "", StringComparison.Ordinal), true));
        builder.Property(f => f.EstadoProducto).HasMaxLength(20);
        builder.Property(f => f.ErrorProceso).HasMaxLength(FilaImportacion.MaxObservacion);
        builder.HasIndex(f => new { f.ImportacionId, f.NumeroFila }).IsUnique();
        builder.HasIndex(f => new { f.ImportacionId, f.Resultado });
        // Borrar un producto obliga a la base a buscarlo aquí: sin índice recorre la tabla completa por cada uno.
        builder.HasIndex(f => f.ProductoId).HasFilter("producto_id IS NOT NULL");
        builder.HasIndex(f => f.ProductoExistenteId).HasFilter("producto_existente_id IS NOT NULL");
    }
}

/// <summary>Tabla tenants de Plataforma, leída aquí sin crearla ni migrarla.</summary>
internal sealed class EmpresaImportacionConfiguration : IEntityTypeConfiguration<EmpresaImportacion>
{
    public void Configure(EntityTypeBuilder<EmpresaImportacion> builder)
    {
        builder.ToTable("tenants", t => t.ExcludeFromMigrations());
        builder.HasKey(e => e.Id);
    }
}

/// <summary>Tabla usuarios de Plataforma, leída aquí sin crearla ni migrarla.</summary>
internal sealed class UsuarioImportacionConfiguration : IEntityTypeConfiguration<UsuarioImportacion>
{
    public void Configure(EntityTypeBuilder<UsuarioImportacion> builder)
    {
        builder.ToTable("usuarios", t => t.ExcludeFromMigrations());
        builder.HasKey(u => u.Id);
    }
}

/// <summary>Tabla sucursales de Plataforma, leída aquí sin crearla ni migrarla.</summary>
internal sealed class SucursalImportacionConfiguration : IEntityTypeConfiguration<SucursalImportacion>
{
    public void Configure(EntityTypeBuilder<SucursalImportacion> builder)
    {
        builder.ToTable("sucursales", t => t.ExcludeFromMigrations());
        builder.HasKey(s => s.Id);
    }
}
