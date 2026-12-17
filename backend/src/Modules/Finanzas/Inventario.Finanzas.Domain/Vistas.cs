using Inventario.SharedKernel.Domain;

namespace Inventario.Finanzas.Domain;

// Finanzas no tiene tablas propias: el panel se calcula en vivo leyendo (solo lectura) las ventas,
// los gastos, los abonos y el libro de caja de los demás módulos. Los estados y tipos llegan como
// el texto que guardan esos módulos ("registrada", "contado", "abono"...).

/// <summary>Valores de texto de otros módulos que usa el panel.</summary>
public static class Textos
{
    public const string VentaRegistrada = "registrada";
    public const string VentaAnulada = "anulada";
    public const string Contado = "contado";
    public const string Credito = "credito";
    public const string GastoRegistrado = "registrado";
    public const string AbonoRegistrado = "registrado";
    public const string MovimientoVenta = "venta";
    public const string MovimientoAbono = "abono";
    public const string MovimientoGasto = "gasto";
    public const string MovimientoAnulacion = "anulacion";
    public const string MovimientoDevolucion = "devolucion";
}

public sealed class VentaFin : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public string Tipo { get; private set; } = null!;
    public string Estado { get; private set; } = null!;
    public Guid VendedorId { get; private set; }
    public decimal Total { get; private set; }
    public decimal CostoTotal { get; private set; }

    private VentaFin() { }
}

/// <summary>RF-VEN-13: devolución de productos; resta de las ventas (y del costo si la mercancía volvió al stock).</summary>
public sealed class DevolucionFin : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid VentaId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public decimal Total { get; private set; }
    public decimal CostoDevuelto { get; private set; }

    private DevolucionFin() { }
}

public sealed class VentaDetalleFin : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid VentaId { get; private set; }
    public Guid ProductoId { get; private set; }
    public string Referencia { get; private set; } = null!;
    public string Descripcion { get; private set; } = null!;
    public decimal Cantidad { get; private set; }
    public decimal CostoUnitario { get; private set; }
    public decimal Subtotal { get; private set; }

    private VentaDetalleFin() { }
}

public sealed class GastoFin : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid CategoriaGastoId { get; private set; }
    public Guid? SesionCajaId { get; private set; }
    public string Descripcion { get; private set; } = null!;
    public decimal Valor { get; private set; }
    public string MetodoPago { get; private set; } = null!;
    public DateOnly Fecha { get; private set; }
    public string Estado { get; private set; } = null!;

    private GastoFin() { }
}

public sealed class CategoriaGastoFin : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private CategoriaGastoFin() { }
}

/// <summary>Libro de caja: valor con signo (+ entra, − sale).</summary>
public sealed class MovimientoCajaFin : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid SesionCajaId { get; private set; }
    public string Tipo { get; private set; } = null!;
    public string MetodoPago { get; private set; } = null!;
    public decimal Valor { get; private set; }
    public string? Descripcion { get; private set; }
    public DateTimeOffset Fecha { get; private set; }

    private MovimientoCajaFin() { }
}

public sealed class SesionCajaFin : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }

    private SesionCajaFin() { }
}

public sealed class AbonoFin : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public decimal Valor { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public string Estado { get; private set; } = null!;

    private AbonoFin() { }
}

public sealed class UsuarioFin : ITenantOptionalEntity
{
    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private UsuarioFin() { }
}

public sealed class EmpresaFin
{
    public Guid Id { get; private set; }
    public string ZonaHoraria { get; private set; } = null!;

    private EmpresaFin() { }
}
