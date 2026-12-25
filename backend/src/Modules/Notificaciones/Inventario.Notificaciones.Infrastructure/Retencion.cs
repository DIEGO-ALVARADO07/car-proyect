using Inventario.Notificaciones.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;

namespace Inventario.Notificaciones.Infrastructure;

/// <summary>
/// D-40: avisos de hace más de 6 meses, con sus envíos. Se conservan los que tienen envíos en cola y los de
/// créditos abiertos, que evitan repetir el aviso.
/// </summary>
internal sealed class BorradoDeAvisos(NotificacionesDbContext db) : BorradoPorLotes(db)
{
    public override string Nombre => "notificaciones.avisos_viejos";

    protected override FormattableString Consulta(int maximo) => $"SELECT app_borrar_avisos_viejos({maximo}) AS \"Value\"";
}
