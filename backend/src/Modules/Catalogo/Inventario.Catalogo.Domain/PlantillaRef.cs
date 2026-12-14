using Inventario.SharedKernel.Domain;

namespace Inventario.Catalogo.Domain;

/// <summary>
/// Vista de SOLO LECTURA de la empresa (tabla tenants de Plataforma): el Catálogo solo necesita
/// saber qué plantilla de industria usa.
/// </summary>
public sealed class EmpresaRef
{
    public Guid Id { get; private set; }
    public Guid PlantillaIndustriaId { get; private set; }

    private EmpresaRef() { }
}

/// <summary>
/// Vista de SOLO LECTURA del stock de un producto en una sucursal (tabla del módulo Inventario):
/// el Catálogo la usa para mostrar el stock junto al precio (RF-VEN-02).
/// </summary>
public sealed class ExistenciaRef : ITenantEntity
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProductoId { get; private set; }
    public Guid SucursalId { get; private set; }
    public decimal Cantidad { get; private set; }

    private ExistenciaRef() { }
}

/// <summary>
/// Vista de SOLO LECTURA de una plantilla de industria (tabla de Plataforma): qué atributos
/// extra llevan los productos (RF-CAT-02) y si manejan compatibilidad vehicular (RF-CAT-03).
/// </summary>
public sealed class PlantillaRef
{
    public Guid Id { get; private set; }
    public string Codigo { get; private set; } = null!;
    public string Nombre { get; private set; } = null!;
    public bool UsaCompatibilidad { get; private set; }
    public IReadOnlyList<DefinicionAtributo> EsquemaAtributos { get; private set; } = [];

    private PlantillaRef() { }
}
