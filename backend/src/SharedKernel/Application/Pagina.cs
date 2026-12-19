namespace Inventario.SharedKernel.Application;

/// <summary>Una página de resultados de un listado.</summary>
public sealed record Pagina<T>(IReadOnlyList<T> Items, int Numero, int Tamano, int Total)
{
    public int TotalPaginas => Tamano == 0 ? 0 : (int)Math.Ceiling(Total / (double)Tamano);
}

public static class Paginacion
{
    public const int TamanoPorDefecto = 20;
    public const int TamanoMaximo = 100;

    /// <summary>Ajusta número y tamaño pedidos a valores válidos (página desde 1, tamaño 1–100).</summary>
    public static (int Numero, int Tamano) Normalizar(int? numero, int? tamano) =>
        (Math.Max(1, numero ?? 1), Math.Clamp(tamano ?? TamanoPorDefecto, 1, TamanoMaximo));
}
