using Inventario.Plataforma.Infrastructure.Persistence;
using Inventario.SharedKernel.Infrastructure.Persistence;

namespace Inventario.Plataforma.Infrastructure;

/// <summary>D-40: sesiones y enlaces de cuenta que vencieron hace más de 30 días.</summary>
internal sealed class BorradoDeAccesos(PlataformaDbContext db) : BorradoPorLotes(db)
{
    public override string Nombre => "plataforma.accesos_vencidos";

    protected override FormattableString Consulta(int maximo) => $"SELECT app_borrar_accesos_vencidos({maximo}) AS \"Value\"";
}

/// <summary>D-40: auditoría de hace más de 5 años.</summary>
internal sealed class BorradoDeAuditoria(PlataformaDbContext db) : BorradoPorLotes(db)
{
    public override string Nombre => "plataforma.auditoria_vieja";

    protected override FormattableString Consulta(int maximo) => $"SELECT app_borrar_auditoria_vieja({maximo}) AS \"Value\"";
}
