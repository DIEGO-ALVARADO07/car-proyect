using Inventario.Finanzas.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventario.Finanzas.Infrastructure.Persistence;

// Todas son tablas de otros módulos, leídas aquí sin crearlas ni migrarlas.

internal sealed class VentaFinConfiguration : IEntityTypeConfiguration<VentaFin>
{
    public void Configure(EntityTypeBuilder<VentaFin> builder)
    {
        builder.ToTable("ventas", t => t.ExcludeFromMigrations());
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Total).HasPrecision(14, 2);
        builder.Property(v => v.CostoTotal).HasPrecision(14, 2);
    }
}

internal sealed class DevolucionFinConfiguration : IEntityTypeConfiguration<DevolucionFin>
{
    public void Configure(EntityTypeBuilder<DevolucionFin> builder)
    {
        builder.ToTable("devoluciones", t => t.ExcludeFromMigrations());
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Total).HasPrecision(14, 2);
        builder.Property(d => d.CostoDevuelto).HasPrecision(14, 2);
    }
}

internal sealed class VentaDetalleFinConfiguration : IEntityTypeConfiguration<VentaDetalleFin>
{
    public void Configure(EntityTypeBuilder<VentaDetalleFin> builder)
    {
        builder.ToTable("venta_detalles", t => t.ExcludeFromMigrations());
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Cantidad).HasPrecision(12, 3);
        builder.Property(d => d.CostoUnitario).HasPrecision(14, 2);
        builder.Property(d => d.Subtotal).HasPrecision(14, 2);
    }
}

internal sealed class GastoFinConfiguration : IEntityTypeConfiguration<GastoFin>
{
    public void Configure(EntityTypeBuilder<GastoFin> builder)
    {
        builder.ToTable("gastos", t => t.ExcludeFromMigrations());
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Valor).HasPrecision(14, 2);
    }
}

internal sealed class CategoriaGastoFinConfiguration : IEntityTypeConfiguration<CategoriaGastoFin>
{
    public void Configure(EntityTypeBuilder<CategoriaGastoFin> builder)
    {
        builder.ToTable("categorias_gasto", t => t.ExcludeFromMigrations());
        builder.HasKey(c => c.Id);
    }
}

internal sealed class MovimientoCajaFinConfiguration : IEntityTypeConfiguration<MovimientoCajaFin>
{
    public void Configure(EntityTypeBuilder<MovimientoCajaFin> builder)
    {
        builder.ToTable("movimientos_caja", t => t.ExcludeFromMigrations());
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Valor).HasPrecision(14, 2);
    }
}

internal sealed class SesionCajaFinConfiguration : IEntityTypeConfiguration<SesionCajaFin>
{
    public void Configure(EntityTypeBuilder<SesionCajaFin> builder)
    {
        builder.ToTable("sesiones_caja", t => t.ExcludeFromMigrations());
        builder.HasKey(s => s.Id);
    }
}

internal sealed class AbonoFinConfiguration : IEntityTypeConfiguration<AbonoFin>
{
    public void Configure(EntityTypeBuilder<AbonoFin> builder)
    {
        builder.ToTable("abonos", t => t.ExcludeFromMigrations());
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Valor).HasPrecision(14, 2);
    }
}

internal sealed class UsuarioFinConfiguration : IEntityTypeConfiguration<UsuarioFin>
{
    public void Configure(EntityTypeBuilder<UsuarioFin> builder)
    {
        builder.ToTable("usuarios", t => t.ExcludeFromMigrations());
        builder.HasKey(u => u.Id);
    }
}

internal sealed class EmpresaFinConfiguration : IEntityTypeConfiguration<EmpresaFin>
{
    public void Configure(EntityTypeBuilder<EmpresaFin> builder)
    {
        builder.ToTable("tenants", t => t.ExcludeFromMigrations());
        builder.HasKey(e => e.Id);
    }
}
