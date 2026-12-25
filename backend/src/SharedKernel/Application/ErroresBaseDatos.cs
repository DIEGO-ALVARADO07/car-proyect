using System.Data.Common;

namespace Inventario.SharedKernel.Application;

/// <summary>
/// Reconoce los errores de PostgreSQL que son parte normal del negocio (dos personas guardando a la vez).
/// Cualquier otro error de la base de datos es una falla real y no se debe disfrazar de "ya existe".
/// </summary>
public static class ErroresBaseDatos
{
    private const string Duplicado = "23505";
    private const string Serializacion = "40001";
    private const string BloqueoMutuo = "40P01";

    /// <summary>Un índice único rechazó el registro: ya existe otro con los mismos datos.</summary>
    public static bool EsDuplicado(this Exception excepcion) => Codigo(excepcion) == Duplicado;

    /// <summary>Dos operaciones se esperaban entre sí y la base de datos canceló una: se puede repetir.</summary>
    public static bool EsChoqueEntreOperaciones(this Exception excepcion) => Codigo(excepcion) is Serializacion or BloqueoMutuo;

    /// <summary>La base de datos no estaba disponible un momento (reinicio, red): lo mismo puede funcionar más tarde.</summary>
    public static bool EsPasajero(this Exception? excepcion)
    {
        for (; excepcion is not null; excepcion = excepcion.InnerException)
            if (excepcion is DbException { IsTransient: true } or TimeoutException) return true;
        return false;
    }

    private static string? Codigo(Exception? excepcion)
    {
        for (; excepcion is not null; excepcion = excepcion.InnerException)
            if (excepcion is DbException { SqlState: { } codigo }) return codigo;
        return null;
    }
}
