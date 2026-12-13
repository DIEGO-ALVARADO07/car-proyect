namespace Inventario.SharedKernel.Application;

/// <summary>Usuario que hace la petición (para auditoría: creado_por, historial). Se lee del token.</summary>
public interface IUsuarioActual
{
    /// <summary>null si no hay usuario (procesos del sistema o peticiones anónimas).</summary>
    Guid? UsuarioId { get; }
}
