using Inventario.SharedKernel.Domain;

namespace Inventario.Caja.Domain;

/// <summary>RF-CAJ-06: categoría de gasto de la empresa (arriendo, servicios, nómina...).</summary>
public sealed class CategoriaGasto : Entity, ITenantEntity
{
    public const int MaxNombre = 80;

    /// <summary>La usan las obligaciones que nacen de una recepción de mercancía (RF-COM-07).</summary>
    public const string ComprasProveedores = "Compras a proveedores";

    /// <summary>Las que tiene toda empresa la primera vez que consulta sus categorías.</summary>
    public static readonly IReadOnlyList<string> PorDefecto =
    [
        "Arriendo", "Servicios públicos", "Nómina", "Transporte", ComprasProveedores, "Impuestos", "Mantenimiento", "Otros",
    ];

    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public bool Activa { get; private set; }

    private CategoriaGasto() { }

    public static CategoriaGasto Crear(Guid tenantId, string? nombre)
    {
        if (tenantId == Guid.Empty) throw new DomainException("La categoría debe pertenecer a una empresa.");
        return new CategoriaGasto { TenantId = tenantId, Nombre = Texto.Obligatorio(nombre, MaxNombre, "El nombre de la categoría"), Activa = true };
    }

    public void Actualizar(string? nombre, bool activa)
    {
        Nombre = Texto.Obligatorio(nombre, MaxNombre, "El nombre de la categoría");
        Activa = activa;
    }
}

public enum EstadoGasto
{
    Registrado,
    Anulado,
}

/// <summary>
/// RF-CAJ-05: dinero que sale del negocio (arriendo, servicios, pago a un proveedor...). Si se
/// paga desde la caja queda ligado a la sesión y sale del arqueo; si no (transferencia desde el
/// banco, por ejemplo), solo cuenta en el flujo de caja.
/// </summary>
public sealed class Gasto : Entity, ITenantEntity
{
    public const int MaxDescripcion = 200;

    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid CategoriaGastoId { get; private set; }
    public Guid? SesionCajaId { get; private set; }
    public string Descripcion { get; private set; } = null!;
    public decimal Valor { get; private set; }
    public MetodoPago MetodoPago { get; private set; }
    public DateOnly Fecha { get; private set; }
    public Guid RegistradoPor { get; private set; }
    public EstadoGasto Estado { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private Gasto() { }

    public static Gasto Registrar(
        Guid tenantId, Guid sucursalId, Guid categoriaId, Guid? sesionCajaId, string? descripcion, decimal valor,
        MetodoPago metodo, DateOnly fecha, Guid usuarioId, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty || sucursalId == Guid.Empty || categoriaId == Guid.Empty || usuarioId == Guid.Empty)
            throw new DomainException("El gasto necesita empresa, sucursal, categoría y usuario.");
        if (!Enum.IsDefined(metodo)) throw new DomainException("El método de pago no es válido.");
        Dinero.Validar(valor, "El valor del gasto", permitirCero: false);

        return new Gasto
        {
            TenantId = tenantId,
            SucursalId = sucursalId,
            CategoriaGastoId = categoriaId,
            SesionCajaId = sesionCajaId,
            Descripcion = Texto.Obligatorio(descripcion, MaxDescripcion, "La descripción del gasto"),
            Valor = valor,
            MetodoPago = metodo,
            Fecha = fecha,
            RegistradoPor = usuarioId,
            Estado = EstadoGasto.Registrado,
            CreadoEn = ahora,
        };
    }
}

/// <summary>Empresa (tabla tenants): su zona horaria decide la fecha del gasto.</summary>
public sealed class EmpresaRef
{
    public Guid Id { get; private set; }
    public string ZonaHoraria { get; private set; } = null!;

    private EmpresaRef() { }
}
