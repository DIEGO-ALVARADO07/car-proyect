namespace Inventario.SharedKernel.Application;

/// <param name="Peso">Ancho de la columna frente a las demás.</param>
/// <param name="Numero">true = alineada a la derecha.</param>
public sealed record ColumnaPdf(string Titulo, double Peso, bool Numero = false);

/// <summary>Un documento de una tabla con sus datos arriba y sus totales abajo (detalle de venta).</summary>
/// <param name="Negocio">Encabezado: nombre del negocio y, si tiene, su NIT.</param>
/// <param name="Avisos">Texto destacado antes de la tabla (por ejemplo, que la venta está anulada).</param>
/// <param name="Notas">Texto pequeño al final.</param>
public sealed record DocumentoPdf(
    IReadOnlyList<string> Negocio, string Titulo, IReadOnlyList<(string Dato, string Valor)> Datos, IReadOnlyList<string> Avisos,
    IReadOnlyList<ColumnaPdf> Columnas, IReadOnlyList<IReadOnlyList<string>> Filas,
    IReadOnlyList<(string Dato, string Valor)> Totales, IReadOnlyList<string> Notas);

/// <summary>Genera un PDF en tamaño carta (lo implementa SharedKernel.Infrastructure).</summary>
public interface IGeneradorPdf
{
    byte[] Documento(DocumentoPdf documento);
}
