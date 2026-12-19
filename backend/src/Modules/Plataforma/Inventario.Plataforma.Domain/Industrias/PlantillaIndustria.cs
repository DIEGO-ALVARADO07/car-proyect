using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Industrias;

/// <summary>
/// Tipo de negocio (repuestos, comercio general...). Define qué atributos extra tienen los
/// productos. Es lo que permite vender el sistema a otras industrias sin cambiar código.
/// </summary>
public sealed class PlantillaIndustria : AggregateRoot
{
    public string Codigo { get; private set; } = null!;
    public string Nombre { get; private set; } = null!;
    public string? Descripcion { get; private set; }

    /// <summary>true cuando los productos manejan compatibilidad vehicular (repuestos).</summary>
    public bool UsaCompatibilidad { get; private set; }

    /// <summary>RF-CAT-02: atributos extra que tienen los productos de las empresas con esta plantilla.</summary>
    public IReadOnlyList<DefinicionAtributo> EsquemaAtributos { get; private set; } = [];

    public bool Activa { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private PlantillaIndustria() { }

    public static PlantillaIndustria Crear(
        Guid id, string codigo, string nombre, string? descripcion, bool usaCompatibilidad,
        IReadOnlyList<DefinicionAtributo>? esquemaAtributos, DateTimeOffset creadoEn)
    {
        if (string.IsNullOrWhiteSpace(codigo)) throw new DomainException("El código de la plantilla es obligatorio.");
        if (string.IsNullOrWhiteSpace(nombre)) throw new DomainException("El nombre de la plantilla es obligatorio.");

        return new PlantillaIndustria
        {
            Id = id,
            Codigo = codigo.Trim().ToUpperInvariant(),
            Nombre = nombre.Trim(),
            Descripcion = descripcion?.Trim(),
            UsaCompatibilidad = usaCompatibilidad,
            EsquemaAtributos = DefinicionAtributo.ValidarEsquema(esquemaAtributos),
            Activa = true,
            CreadoEn = creadoEn,
        };
    }
}
