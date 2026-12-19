using Inventario.SharedKernel.Domain;

namespace Inventario.Compras.Domain;

/// <summary>
/// Borrador (se edita) → enviada (al proveedor) → parcial / recibida (según lo que llega en las
/// recepciones). Cancelada solo si no ha llegado nada.
/// </summary>
public enum EstadoOrdenCompra
{
    Borrador,
    Enviada,
    Parcial,
    Recibida,
    Cancelada,
}

/// <param name="CostoUnitario">Costo esperado (el último de ese proveedor), si se conoce.</param>
public sealed record LineaOrdenNueva(Guid ProductoId, string? ReferenciaProveedor, decimal Cantidad, decimal? CostoUnitario);

/// <summary>RF-COM-04: pedido a UN proveedor, con número consecutivo por sucursal (OC-000001).</summary>
public sealed class OrdenCompra : Entity, ITenantEntity
{
    public const int MaxLineas = 500;
    public const int MaxNotas = 300;

    private readonly List<OrdenCompraDetalle> _lineas = [];

    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid ProveedorId { get; private set; }
    public string Numero { get; private set; } = null!;
    public DateOnly Fecha { get; private set; }
    public DateOnly? FechaEsperada { get; private set; }
    public EstadoOrdenCompra Estado { get; private set; }

    /// <summary>Σ cantidad × costo esperado de las líneas que tienen costo.</summary>
    public decimal TotalEstimado { get; private set; }
    public string? Notas { get; private set; }
    public Guid CreadoPor { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? EnviadaEn { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    public IReadOnlyList<OrdenCompraDetalle> Lineas => _lineas.AsReadOnly();

    private OrdenCompra() { }

    public static OrdenCompra Crear(
        Guid tenantId, Guid sucursalId, Guid proveedorId, string numero, DateOnly fecha, DateOnly? fechaEsperada,
        IReadOnlyList<LineaOrdenNueva> lineas, string? notas, Guid usuarioId, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty || sucursalId == Guid.Empty || proveedorId == Guid.Empty || usuarioId == Guid.Empty)
            throw new DomainException("La orden necesita empresa, sucursal, proveedor y usuario.");

        var orden = new OrdenCompra
        {
            TenantId = tenantId,
            SucursalId = sucursalId,
            ProveedorId = proveedorId,
            Numero = Texto.Obligatorio(numero, 20, "El número de la orden"),
            Fecha = fecha,
            Estado = EstadoOrdenCompra.Borrador,
            CreadoPor = usuarioId,
            CreadoEn = ahora,
        };
        orden.Editar(fechaEsperada, lineas, notas, ahora);
        orden.ActualizadoEn = null;
        return orden;
    }

    /// <summary>Solo en borrador: reemplaza las líneas, la fecha esperada y las notas.</summary>
    public void Editar(DateOnly? fechaEsperada, IReadOnlyList<LineaOrdenNueva> lineas, string? notas, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (Estado != EstadoOrdenCompra.Borrador) throw new DomainException("Solo una orden en borrador se puede editar.");
        if (lineas.Count == 0) throw new DomainException("La orden necesita al menos un producto.");
        if (lineas.Count > MaxLineas) throw new DomainException($"Una orden admite máximo {MaxLineas} productos.");
        if (lineas.Select(l => l.ProductoId).Distinct().Count() != lineas.Count)
            throw new DomainException("Un producto aparece dos veces en la orden: sume las cantidades en una sola línea.");
        if (fechaEsperada is { } esperada && esperada < Fecha) throw new DomainException("La fecha esperada no puede ser anterior a la orden.");

        _lineas.Clear();
        foreach (var linea in lineas) _lineas.Add(new OrdenCompraDetalle(this, linea));
        FechaEsperada = fechaEsperada;
        Notas = Texto.Opcional(notas, MaxNotas, "Las notas");
        TotalEstimado = _lineas.Sum(l => l.CostoUnitario is { } c ? decimal.Round(l.CantidadPedida * c, 2, MidpointRounding.AwayFromZero) : 0);
        ActualizadoEn = ahora;
    }

    /// <summary>RF-COM-05: se compartió con el proveedor; ya no se edita.</summary>
    public void MarcarEnviada(DateTimeOffset ahora)
    {
        if (Estado != EstadoOrdenCompra.Borrador) throw new DomainException("Solo una orden en borrador se marca como enviada.");
        Estado = EstadoOrdenCompra.Enviada;
        EnviadaEn = ahora;
        ActualizadoEn = ahora;
    }

    public void Cancelar(DateTimeOffset ahora)
    {
        if (Estado is EstadoOrdenCompra.Cancelada or EstadoOrdenCompra.Recibida)
            throw new DomainException("La orden ya está recibida o cancelada.");
        if (_lineas.Any(l => l.CantidadRecibida > 0))
            throw new DomainException("La orden ya tiene mercancía recibida: no se puede cancelar.");
        Estado = EstadoOrdenCompra.Cancelada;
        ActualizadoEn = ahora;
    }

    public bool AdmiteRecepcion => Estado is EstadoOrdenCompra.Borrador or EstadoOrdenCompra.Enviada or EstadoOrdenCompra.Parcial;

    /// <summary>Suma lo que llegó en una recepción confirmada y recalcula el estado.</summary>
    public void RegistrarRecibido(Guid detalleId, decimal cantidad, DateTimeOffset ahora)
    {
        if (!AdmiteRecepcion) throw new DomainException("La orden está recibida o cancelada: no admite más mercancía.");
        var detalle = _lineas.Find(l => l.Id == detalleId) ?? throw new DomainException("La línea no pertenece a la orden.");
        detalle.Recibir(cantidad);
        Estado = _lineas.All(l => l.CantidadRecibida >= l.CantidadPedida) ? EstadoOrdenCompra.Recibida : EstadoOrdenCompra.Parcial;
        ActualizadoEn = ahora;
    }
}

public sealed class OrdenCompraDetalle : Entity, ITenantEntity
{
    public const int MaxReferencia = 60;

    public Guid TenantId { get; private set; }
    public Guid OrdenCompraId { get; private set; }
    public Guid ProductoId { get; private set; }
    public string? ReferenciaProveedor { get; private set; }
    public decimal CantidadPedida { get; private set; }
    public decimal CantidadRecibida { get; private set; }
    public decimal? CostoUnitario { get; private set; }

    /// <summary>Lo que falta por llegar (nunca negativo: puede llegar más de lo pedido).</summary>
    public decimal Pendiente => Math.Max(0, CantidadPedida - CantidadRecibida);

    private OrdenCompraDetalle() { }

    internal OrdenCompraDetalle(OrdenCompra orden, LineaOrdenNueva linea)
    {
        if (linea.ProductoId == Guid.Empty) throw new DomainException("Cada línea necesita un producto.");
        Cantidades.Validar(linea.Cantidad, "La cantidad pedida");
        if (linea.CostoUnitario is { } costo) Cantidades.ValidarPesos(costo, "El costo");
        TenantId = orden.TenantId;
        OrdenCompraId = orden.Id;
        ProductoId = linea.ProductoId;
        ReferenciaProveedor = Texto.Codigo(linea.ReferenciaProveedor, MaxReferencia, "La referencia del proveedor");
        CantidadPedida = linea.Cantidad;
        CostoUnitario = linea.CostoUnitario;
    }

    internal void Recibir(decimal cantidad)
    {
        Cantidades.Validar(cantidad, "La cantidad recibida");
        CantidadRecibida += cantidad;
    }
}

/// <summary>Validaciones de cantidades y pesos comunes a órdenes y recepciones.</summary>
public static class Cantidades
{
    public static void Validar(decimal cantidad, string campo)
    {
        if (cantidad <= 0) throw new DomainException($"{campo} debe ser mayor que cero.");
        if (decimal.Round(cantidad, 3) != cantidad) throw new DomainException($"{campo} admite máximo 3 decimales.");
    }

    public static void ValidarPesos(decimal valor, string campo)
    {
        if (valor < 0) throw new DomainException($"{campo} no puede ser negativo.");
        if (decimal.Round(valor, 2) != valor) throw new DomainException($"{campo} admite máximo 2 decimales.");
    }
}
