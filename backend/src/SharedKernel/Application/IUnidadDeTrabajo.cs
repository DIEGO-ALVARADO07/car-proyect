namespace Inventario.SharedKernel.Application;

/// <summary>
/// Ejecuta un trabajo que toca tablas de varios módulos (producto + kardex + fila de importación,
/// venta + kardex + caja...) en UNA sola transacción de PostgreSQL: o se guarda todo o nada.
/// </summary>
public interface IUnidadDeTrabajo
{
    /// <summary>
    /// Confirma si el resultado es exitoso; si es un fallo o lanza una excepción, deshace todo y
    /// limpia lo que los módulos tenían en memoria. Si ya hay una transacción en curso, el trabajo
    /// se une a ella.
    /// </summary>
    Task<Result<T>> EjecutarAsync<T>(Func<CancellationToken, Task<Result<T>>> trabajo, CancellationToken ct);

    /// <summary>Olvida las entidades que los módulos tienen cargadas (para procesos largos por lotes).</summary>
    void LimpiarSeguimiento();
}
