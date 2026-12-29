using Inventario.Importacion.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;

namespace Inventario.Importacion.Infrastructure;

/// <summary>D-44: importaciones que la empresa eliminó hace más de 15 días, con sus filas. Los productos no se tocan.</summary>
internal sealed class BorradoDeImportaciones(ImportacionDbContext db) : BorradoPorLotes(db)
{
    public override string Nombre => "importacion.eliminadas";

    protected override FormattableString Consulta(int maximo) => $"SELECT app_borrar_importaciones_eliminadas({maximo}) AS \"Value\"";
}
