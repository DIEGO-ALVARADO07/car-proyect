using Inventario.SharedKernel.Domain;

namespace Inventario.Existencias.Domain;

/// <summary>
/// RF-INV-03: stock actual de un producto en una sucursal. Es una copia rápida de la suma del
/// kardex; solo cambia junto con un <see cref="MovimientoInventario"/>, en la misma transacción.
/// </summary>
public sealed class Existencia : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProductoId { get; private set; }
    public Guid SucursalId { get; private set; }
    public decimal Cantidad { get; private set; }
    public DateTimeOffset ActualizadoEn { get; private set; }

    private Existencia() { }

    /// <summary>Aplica el movimiento: el saldo de la existencia queda igual al saldo del kardex.</summary>
    public void Aplicar(MovimientoInventario movimiento)
    {
        ArgumentNullException.ThrowIfNull(movimiento);
        if (movimiento.ProductoId != ProductoId || movimiento.SucursalId != SucursalId)
            throw new DomainException("El movimiento no corresponde a esta existencia.");

        Cantidad = movimiento.SaldoResultante;
        ActualizadoEn = movimiento.Fecha;
    }
}

/// <summary>Vista de SOLO LECTURA de un producto (tabla del módulo Catálogo).</summary>
public sealed class ProductoRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Referencia { get; private set; } = null!;
    public string? Nombre { get; private set; }
    public string UnidadMedida { get; private set; } = null!;
    public decimal? CostoPromedio { get; private set; }
    public string Estado { get; private set; } = null!;
    public Guid? CategoriaId { get; private set; }
    public string? Ubicacion { get; private set; }

    private ProductoRef() { }
}

/// <summary>Vista de SOLO LECTURA de una sucursal (tabla de Plataforma).</summary>
public sealed class SucursalRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public bool EsPrincipal { get; private set; }
    public bool Activa { get; private set; }

    private SucursalRef() { }
}

/// <summary>Categoría del Catálogo (solo lectura): para contar una categoría con sus subcategorías.</summary>
public sealed class CategoriaRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? CategoriaPadreId { get; private set; }

    private CategoriaRef() { }
}

/// <summary>Usuario de Plataforma (solo lectura): a quién se asigna un conteo.</summary>
public sealed class UsuarioRef : ITenantOptionalEntity
{
    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public string Estado { get; private set; } = null!;

    private UsuarioRef() { }
}
