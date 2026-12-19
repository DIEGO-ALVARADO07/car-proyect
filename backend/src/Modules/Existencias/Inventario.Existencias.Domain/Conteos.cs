using Inventario.SharedKernel.Domain;

namespace Inventario.Existencias.Domain;

public enum AlcanceConteo
{
    Total,
    Categoria,
    Ubicacion,
    Seleccion,
}

public enum EstadoConteo
{
    /// <summary>Asignado: se están registrando las cantidades.</summary>
    Abierto,
    /// <summary>El que cuenta terminó: el Dueño revisa las diferencias.</summary>
    EnRevision,
    Aprobado,
    Cancelado,
}

/// <summary>Qué productos entran al conteo (según el alcance).</summary>
public sealed record FiltroConteo(Guid? CategoriaId, string? Ubicacion, IReadOnlyList<Guid>? Productos);

/// <summary>
/// RF-INV-06 a 08: conteo físico de una sucursal. Al crearlo se toma la foto del stock de cada
/// producto; quien lo tiene asignado registra lo contado (sin ver el stock del sistema) y lo termina;
/// el Dueño aprueba y cada diferencia (contado − foto) entra al kardex como ajuste de conteo.
/// </summary>
public sealed class ConteoInventario : Entity, ITenantEntity, IAuditable
{
    public const int MaxNombre = 120;

    private readonly List<ConteoDetalle> _detalles = [];

    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public string Numero { get; private set; } = null!;
    public string Nombre { get; private set; } = null!;
    public AlcanceConteo Alcance { get; private set; }
    public FiltroConteo Filtro { get; private set; } = null!;
    public EstadoConteo Estado { get; private set; }
    public Guid CreadoPor { get; private set; }
    public Guid? AsignadoA { get; private set; }
    public Guid? AprobadoPor { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? AprobadoEn { get; private set; }

    public IReadOnlyList<ConteoDetalle> Detalles => _detalles.AsReadOnly();

    private ConteoInventario() { }

    public static ConteoInventario Crear(
        Guid tenantId, Guid sucursalId, string numero, string? nombre, AlcanceConteo alcance, FiltroConteo filtro, Guid creadoPor,
        Guid? asignadoA, IReadOnlyCollection<(Guid ProductoId, decimal CantidadSistema)> productos, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(productos);
        if (!Enum.IsDefined(alcance)) throw new DomainException("El alcance del conteo no es válido.");
        if (productos.Count == 0) throw new DomainException("Ningún producto cumple el alcance del conteo.");

        var conteo = new ConteoInventario
        {
            TenantId = tenantId,
            SucursalId = sucursalId,
            Numero = numero,
            Nombre = Texto.Obligatorio(nombre, MaxNombre, "El nombre del conteo"),
            Alcance = alcance,
            Filtro = filtro,
            Estado = EstadoConteo.Abierto,
            CreadoPor = creadoPor,
            AsignadoA = asignadoA ?? creadoPor,
            CreadoEn = ahora,
        };
        foreach (var (productoId, cantidad) in productos)
            conteo._detalles.Add(new ConteoDetalle(conteo, productoId, cantidad));
        return conteo;
    }

    public bool PuedeContar(Guid usuarioId) => AsignadoA == usuarioId;

    /// <summary>Lo contado de un producto (se puede corregir mientras esté abierto).</summary>
    public void Registrar(Guid productoId, decimal cantidad, Guid usuarioId, DateTimeOffset ahora)
    {
        if (Estado != EstadoConteo.Abierto) throw new DomainException("El conteo ya no está abierto.");
        if (cantidad < 0) throw new DomainException("La cantidad contada no puede ser negativa.");
        if (decimal.Round(cantidad, 3) != cantidad) throw new DomainException("La cantidad admite máximo 3 decimales.");
        var detalle = _detalles.FirstOrDefault(d => d.ProductoId == productoId)
            ?? throw new DomainException("El producto no hace parte de este conteo.");
        detalle.Contar(cantidad, usuarioId, ahora);
    }

    public void Terminar()
    {
        if (Estado != EstadoConteo.Abierto) throw new DomainException("El conteo no está abierto.");
        if (!_detalles.Exists(d => d.CantidadContada is not null)) throw new DomainException("Todavía no se ha contado ningún producto.");
        Estado = EstadoConteo.EnRevision;
    }

    /// <summary>El Dueño lo devuelve para contar de nuevo lo que haga falta.</summary>
    public void Reabrir()
    {
        if (Estado != EstadoConteo.EnRevision) throw new DomainException("Solo se reabre un conteo en revisión.");
        Estado = EstadoConteo.Abierto;
    }

    /// <summary>Las diferencias que entran al kardex: productos contados cuyo conteo no coincide con la foto.</summary>
    public IReadOnlyList<ConteoDetalle> Diferencias() =>
        [.. _detalles.Where(d => d.CantidadContada is not null && d.Diferencia != 0)];

    public void Aprobar(Guid usuarioId, IReadOnlyDictionary<Guid, Guid> movimientosPorProducto, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(movimientosPorProducto);
        if (Estado != EstadoConteo.EnRevision) throw new DomainException("Solo se aprueba un conteo en revisión.");
        foreach (var detalle in _detalles)
            if (movimientosPorProducto.TryGetValue(detalle.ProductoId, out var movimiento)) detalle.Ajustado(movimiento);
        Estado = EstadoConteo.Aprobado;
        AprobadoPor = usuarioId;
        AprobadoEn = ahora;
    }

    public void Cancelar()
    {
        if (Estado is EstadoConteo.Aprobado or EstadoConteo.Cancelado) throw new DomainException("El conteo ya está cerrado.");
        Estado = EstadoConteo.Cancelado;
    }
}

/// <summary>Un producto del conteo: la foto del stock al crearlo y lo contado.</summary>
public sealed class ConteoDetalle : Entity, ITenantEntity
{
    public Guid TenantId { get; private set; }
    public Guid ConteoId { get; private set; }
    public Guid ProductoId { get; private set; }
    public decimal CantidadSistema { get; private set; }
    public decimal? CantidadContada { get; private set; }
    public Guid? ContadoPor { get; private set; }
    public DateTimeOffset? ContadoEn { get; private set; }
    public Guid? MovimientoAjusteId { get; private set; }

    /// <summary>Contado − sistema (0 si no se ha contado).</summary>
    public decimal Diferencia => CantidadContada is { } contada ? contada - CantidadSistema : 0;

    private ConteoDetalle() { }

    internal ConteoDetalle(ConteoInventario conteo, Guid productoId, decimal cantidadSistema)
    {
        TenantId = conteo.TenantId;
        ConteoId = conteo.Id;
        ProductoId = productoId;
        CantidadSistema = cantidadSistema;
    }

    internal void Contar(decimal cantidad, Guid usuarioId, DateTimeOffset ahora)
    {
        CantidadContada = cantidad;
        ContadoPor = usuarioId;
        ContadoEn = ahora;
    }

    internal void Ajustado(Guid movimientoId) => MovimientoAjusteId = movimientoId;
}
