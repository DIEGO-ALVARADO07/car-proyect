using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Sucursales;

/// <summary>Punto de venta o bodega de una empresa. El cliente 1 tiene una sola, pero el modelo admite varias.</summary>
public sealed class Sucursal : AggregateRoot, ITenantEntity, IAuditable
{
    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public string? Direccion { get; private set; }
    public string? Ciudad { get; private set; }
    public string? Telefono { get; private set; }
    public bool EsPrincipal { get; private set; }
    public bool Activa { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private Sucursal() { }

    public static Sucursal Crear(
        Guid tenantId, string nombre, bool esPrincipal, DateTimeOffset ahora,
        string? direccion = null, string? ciudad = null, string? telefono = null)
    {
        if (tenantId == Guid.Empty) throw new DomainException("La sucursal debe pertenecer a una empresa.");

        var sucursal = new Sucursal { TenantId = tenantId, EsPrincipal = esPrincipal, Activa = true, CreadoEn = ahora };
        sucursal.Actualizar(nombre, direccion, ciudad, telefono);
        return sucursal;
    }

    public const int MaxNombre = 100;

    /// <summary>RF-PLT-06: nombre, dirección, ciudad y teléfono.</summary>
    public void Actualizar(string? nombre, string? direccion, string? ciudad, string? telefono)
    {
        if (string.IsNullOrWhiteSpace(nombre)) throw new DomainException("El nombre de la sucursal es obligatorio.");
        Nombre = Texto.Obligatorio(nombre, MaxNombre, "El nombre de la sucursal");
        Direccion = Texto.Opcional(direccion, 200, "La dirección");
        Ciudad = Texto.Opcional(ciudad, 80, "La ciudad");
        Telefono = Texto.Opcional(telefono, 20, "El teléfono");
    }

    /// <summary>La sucursal principal se crea con la empresa y no se puede desactivar.</summary>
    public void Desactivar()
    {
        if (EsPrincipal) throw new DomainException("La sucursal principal no se puede desactivar.");
        Activa = false;
    }

    public void Activar() => Activa = true;
}
