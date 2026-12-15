namespace Inventario.SharedKernel.Application;

/// <summary>
/// Quién hace el cambio y desde dónde, para la bitácora de auditoría (RF-AUD-01). Lo implementa
/// el contexto de empresa de la petición HTTP; sin petición (migraciones, procesos internos) los
/// datos quedan vacíos.
/// </summary>
public interface IContextoAuditoria
{
    Guid? UsuarioId { get; }

    /// <summary>Super Admin que actúa en modo soporte sobre la empresa (null si no aplica).</summary>
    Guid? ImpersonadoPor { get; }

    string? Ip { get; }
}
