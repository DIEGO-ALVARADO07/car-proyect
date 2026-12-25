namespace Inventario.SharedKernel.Application;

/// <summary>Una hoja de Excel: encabezados y filas (decimal, int, fechas o texto).</summary>
/// <param name="Cabecera">Pares "dato: valor" que van arriba de la tabla (número de orden, proveedor...).</param>
public sealed record HojaExcel(
    string Nombre, IReadOnlyList<string> Encabezados, IReadOnlyList<object?[]> Filas, IReadOnlyList<(string Dato, string Valor)>? Cabecera = null);

/// <summary>RF-REP-01: genera un libro de Excel (lo implementa SharedKernel.Infrastructure con ClosedXML).</summary>
public interface IGeneradorExcel
{
    byte[] Libro(IReadOnlyList<HojaExcel> hojas);
}

/// <summary>
/// RF-REP-01: los listados se exportan con los mismos filtros, sin paginar, hasta
/// <see cref="MaxFilas"/> filas (para filtrar más, se acota el periodo).
/// </summary>
public static class Exportacion
{
    public const int MaxFilas = 50_000;

    public const string TipoExcel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>"ventas-2026-12-17.xlsx".</summary>
    public static string NombreArchivo(string prefijo, DateTimeOffset ahora) => $"{prefijo}-{ahora:yyyy-MM-dd}.xlsx";

    /// <summary>Un valor de un enum como se lee en el Excel: PorFacturar → "por facturar".</summary>
    public static string Texto(Enum valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        return System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(valor.ToString()).Replace('_', ' ');
    }

    /// <summary>Página 1 con todas las filas (hasta el máximo) si se exporta; si no, la página pedida.</summary>
    public static (int Numero, int Tamano) Pagina(int? numero, int? tamano, bool exportar) =>
        exportar ? (1, MaxFilas) : Paginacion.Normalizar(numero, tamano);
}

/// <summary>Zona horaria de la empresa actual (para mostrar fechas en su hora local; lo implementa Plataforma).</summary>
public interface IZonaHorariaEmpresa
{
    Task<string?> ZonaAsync(CancellationToken ct);
}

/// <summary>Una tabla leída de Excel: los encabezados de la primera fila y el texto de cada celda.</summary>
/// <param name="Filas">Número de fila en el archivo y sus celdas (en el orden de los encabezados).</param>
public sealed record TablaExcel(IReadOnlyList<string> Encabezados, IReadOnlyList<(int Numero, IReadOnlyList<string> Celdas)> Filas)
{
    /// <summary>Posición de la columna por su encabezado, sin distinguir mayúsculas, tildes ni espacios; -1 si no está.</summary>
    public int Columna(string encabezado)
    {
        var buscado = SharedKernel.Domain.Texto.Clave(encabezado);
        for (var i = 0; i < Encabezados.Count; i++)
            if (SharedKernel.Domain.Texto.Clave(Encabezados[i]) == buscado) return i;
        return -1;
    }
}

/// <summary>Lee la primera hoja con datos de un .xlsx (lo implementa SharedKernel.Infrastructure).</summary>
public interface ILectorExcel
{
    Result<TablaExcel> Leer(Stream archivo, int maxFilas);
}
