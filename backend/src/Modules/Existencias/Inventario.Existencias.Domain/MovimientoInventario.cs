using Inventario.SharedKernel.Domain;

namespace Inventario.Existencias.Domain;

/// <summary>Por qué entró o salió mercancía. Cada tipo tiene un sentido fijo, salvo los ajustes.</summary>
public enum TipoMovimiento
{
    /// <summary>Cantidad inicial al importar el inventario (RF-IMP-08). Entrada.</summary>
    CargaInicial,
    /// <summary>Venta registrada. Salida.</summary>
    Venta,
    /// <summary>Venta anulada: devuelve el stock. Entrada.</summary>
    AnulacionVenta,
    /// <summary>Devolución de un cliente. Entrada.</summary>
    Devolucion,
    /// <summary>Recepción de mercancía de un proveedor. Entrada.</summary>
    Compra,
    /// <summary>Diferencia aprobada de un conteo físico. Entrada o salida.</summary>
    AjusteConteo,
    /// <summary>Corrección manual con motivo (RF-INV-05). Entrada o salida.</summary>
    AjusteManual,
    /// <summary>Sale hacia otra sucursal. Salida.</summary>
    TrasladoSalida,
    /// <summary>Llega desde otra sucursal. Entrada.</summary>
    TrasladoEntrada,
}

/// <summary>
/// RF-INV-01: un movimiento del kardex. La cantidad lleva signo (+ entra, − sale) y se guarda el
/// saldo que dejó en la sucursal. Es inmutable: un error se corrige con otro movimiento (RN-04).
/// </summary>
public sealed class MovimientoInventario : Entity, ITenantEntity, IAuditable
{
    /// <summary>RF-AUD-01: del kardex se auditan los ajustes (el resto ya es el documento que los origina).</summary>
    bool IAuditable.DebeAuditar(CambioAuditado cambio, IReadOnlyCollection<string> propiedadesModificadas) =>
        Tipo is TipoMovimiento.AjusteManual or TipoMovimiento.AjusteConteo;


    public const int MaxMotivo = 200;
    public const int MaxDocumentoTipo = 30;
    public const int DecimalesCantidad = 3;

    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid ProductoId { get; private set; }
    public TipoMovimiento Tipo { get; private set; }
    public decimal Cantidad { get; private set; }
    public decimal? CostoUnitario { get; private set; }
    public decimal SaldoResultante { get; private set; }
    public string? DocumentoTipo { get; private set; }
    public Guid? DocumentoId { get; private set; }
    public string? Motivo { get; private set; }
    public Guid UsuarioId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }

    private MovimientoInventario() { }

    /// <param name="saldoAnterior">Stock de la sucursal antes del movimiento (leído con la fila bloqueada).</param>
    public static MovimientoInventario Registrar(
        Guid tenantId, Guid sucursalId, Guid productoId, TipoMovimiento tipo, decimal cantidad, decimal saldoAnterior,
        decimal? costoUnitario, string? documentoTipo, Guid? documentoId, string? motivo, Guid usuarioId, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty || sucursalId == Guid.Empty || productoId == Guid.Empty)
            throw new DomainException("El movimiento necesita empresa, sucursal y producto.");
        if (usuarioId == Guid.Empty) throw new DomainException("El movimiento necesita el usuario que lo hace.");
        ValidarCantidad(tipo, cantidad);
        if (costoUnitario is < 0) throw new DomainException("El costo no puede ser negativo.");

        var motivoLimpio = Texto.Opcional(motivo, MaxMotivo, "El motivo");
        if (tipo == TipoMovimiento.AjusteManual && motivoLimpio is null)
            throw new DomainException("El ajuste manual necesita un motivo.");

        return new MovimientoInventario
        {
            TenantId = tenantId,
            SucursalId = sucursalId,
            ProductoId = productoId,
            Tipo = tipo,
            Cantidad = cantidad,
            CostoUnitario = costoUnitario,
            SaldoResultante = saldoAnterior + cantidad,
            DocumentoTipo = Texto.Opcional(documentoTipo, MaxDocumentoTipo, "El tipo de documento"),
            DocumentoId = documentoId,
            Motivo = motivoLimpio,
            UsuarioId = usuarioId,
            Fecha = ahora,
        };
    }

    /// <summary>La cantidad no puede ser cero, admite 3 decimales y respeta el sentido del tipo.</summary>
    public static void ValidarCantidad(TipoMovimiento tipo, decimal cantidad)
    {
        if (cantidad == 0) throw new DomainException("La cantidad del movimiento no puede ser cero.");
        if (decimal.Round(cantidad, DecimalesCantidad) != cantidad)
            throw new DomainException($"La cantidad admite máximo {DecimalesCantidad} decimales.");

        var sentido = Sentido(tipo);
        if (sentido > 0 && cantidad < 0) throw new DomainException($"Un movimiento de tipo {tipo} solo puede sumar stock.");
        if (sentido < 0 && cantidad > 0) throw new DomainException($"Un movimiento de tipo {tipo} solo puede restar stock.");
    }

    /// <summary>+1 entrada, −1 salida, 0 cualquiera de los dos (ajustes).</summary>
    public static int Sentido(TipoMovimiento tipo) => tipo switch
    {
        TipoMovimiento.CargaInicial or TipoMovimiento.AnulacionVenta or TipoMovimiento.Devolucion
            or TipoMovimiento.Compra or TipoMovimiento.TrasladoEntrada => 1,
        TipoMovimiento.Venta or TipoMovimiento.TrasladoSalida => -1,
        TipoMovimiento.AjusteConteo or TipoMovimiento.AjusteManual => 0,
        _ => throw new DomainException("Tipo de movimiento no válido."),
    };
}
