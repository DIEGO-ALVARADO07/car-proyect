using Inventario.SharedKernel.Domain;

namespace Inventario.Catalogo.Domain;

/// <summary>
/// RF-CAT-05: agrupa los productos (Frenos, Filtros...). Admite un nivel de subcategorías
/// (Frenos → Pastillas); una subcategoría no puede tener hijas.
/// </summary>
public sealed class Categoria : AggregateRoot, ITenantEntity
{
    public const int MaxNombre = 100;

    public Guid TenantId { get; private set; }
    public Guid? CategoriaPadreId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public bool Activa { get; private set; }

    private Categoria() { }

    public static Categoria Crear(Guid tenantId, string nombre, Categoria? padre)
    {
        if (tenantId == Guid.Empty) throw new DomainException("La categoría debe pertenecer a una empresa.");

        var categoria = new Categoria { TenantId = tenantId, Activa = true };
        categoria.Renombrar(nombre);
        categoria.AsignarPadre(padre, tieneSubcategorias: false);
        return categoria;
    }

    public void Renombrar(string nombre) => Nombre = Texto.Obligatorio(nombre, MaxNombre, "El nombre de la categoría");

    /// <param name="padre">null = categoría principal.</param>
    /// <param name="tieneSubcategorias">Si esta categoría ya tiene hijas, no puede volverse subcategoría.</param>
    public void AsignarPadre(Categoria? padre, bool tieneSubcategorias)
    {
        if (padre is not null)
        {
            if (padre.Id == Id) throw new DomainException("Una categoría no puede ser su propia categoría padre.");
            if (padre.TenantId != TenantId) throw new DomainException("La categoría padre no existe.");
            if (padre.CategoriaPadreId is not null)
                throw new DomainException("Solo se admite un nivel de subcategorías: elija una categoría principal como padre.");
            if (tieneSubcategorias)
                throw new DomainException("Esta categoría tiene subcategorías; no puede volverse subcategoría.");
        }

        CategoriaPadreId = padre?.Id;
    }

    public void Inactivar() => Activa = false;

    public void Activar() => Activa = true;
}
