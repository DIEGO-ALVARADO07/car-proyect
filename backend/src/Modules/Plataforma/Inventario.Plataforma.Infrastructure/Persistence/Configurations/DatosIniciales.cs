using Inventario.Plataforma.Domain.Industrias;
using Inventario.Plataforma.Domain.Planes;

namespace Inventario.Plataforma.Infrastructure.Persistence.Configurations;

/// <summary>
/// Catálogos globales que se crean con la migración. Los Id son fijos (los mismos de
/// docs/database/03_datos_iniciales.sql) para poder referenciarlos desde pruebas y otros módulos.
/// </summary>
internal static class DatosIniciales
{
    private static readonly DateTimeOffset Fecha = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);

    public static readonly Guid PlanBasicoId = new("00000000-0000-7000-8000-000000000001");
    public static readonly Guid PlanProId = new("00000000-0000-7000-8000-000000000002");
    public static readonly Guid PlantillaRepuestosId = new("00000000-0000-7000-8001-000000000001");
    public static readonly Guid PlantillaGenericoId = new("00000000-0000-7000-8001-000000000002");

    public static Plan[] Planes =>
    [
        Plan.Crear(PlanBasicoId, "BASICO", "Básico", 0, maxUsuarios: 3, maxSucursales: 1, maxProductos: 3_000, maxWhatsappMes: 60, Fecha),
        Plan.Crear(PlanProId, "PRO", "Pro", 0, maxUsuarios: 10, maxSucursales: 3, maxProductos: 20_000, maxWhatsappMes: 300, Fecha),
    ];

    public static PlantillaIndustria[] PlantillasIndustria =>
    [
        PlantillaIndustria.Crear(PlantillaRepuestosId, "REPUESTOS_AUTO", "Repuestos automotrices",
            "Almacenes de repuestos para carro y moto", usaCompatibilidad: true, Fecha),
        PlantillaIndustria.Crear(PlantillaGenericoId, "GENERICO", "Comercio general",
            "Plantilla base sin atributos especiales", usaCompatibilidad: false, Fecha),
    ];
}
