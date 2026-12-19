using Inventario.SharedKernel.Domain;

namespace Inventario.Catalogo.Domain;

/// <summary>RF-CAT-05: marca del producto o repuesto (Bosch, NGK, Gates...). Única por empresa.</summary>
public sealed class Marca : AggregateRoot, ITenantEntity
{
    public const int MaxNombre = 100;

    public Guid TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;

    private Marca() { }

    public static Marca Crear(Guid tenantId, string nombre)
    {
        if (tenantId == Guid.Empty) throw new DomainException("La marca debe pertenecer a una empresa.");

        var marca = new Marca { TenantId = tenantId };
        marca.Renombrar(nombre);
        return marca;
    }

    public void Renombrar(string nombre) => Nombre = Texto.Obligatorio(nombre, MaxNombre, "El nombre de la marca");
}
