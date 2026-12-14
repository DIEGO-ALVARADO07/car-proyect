using System.Globalization;
using Inventario.Importacion.Domain;
using Inventario.SharedKernel.Domain;

namespace Inventario.Importacion.Application;

/// <summary>Una columna de la plantilla (RF-IMP-01).</summary>
/// <param name="Clave">Nombre interno; los atributos de la plantilla de industria usan "atributo:clave".</param>
/// <param name="Titulo">Encabezado que se escribe en la plantilla.</param>
/// <param name="Ayuda">Explicación para la hoja de instrucciones.</param>
/// <param name="Sinonimos">Otros encabezados que se reconocen (el Excel propio del cliente).</param>
/// <param name="Opciones">Valores permitidos (lista desplegable en la plantilla).</param>
public sealed record Columna(
    string Clave, string Titulo, string Ayuda, IReadOnlyList<string> Sinonimos, IReadOnlyList<string>? Opciones = null);

/// <summary>Las columnas que entiende la importación y cómo se reconocen en el Excel.</summary>
public static class Columnas
{
    public const string Referencia = "referencia";
    public const string Nombre = "nombre";
    public const string Descripcion = "descripcion";
    public const string Categoria = "categoria";
    public const string Subcategoria = "subcategoria";
    public const string Marca = "marca";
    public const string Unidad = "unidad";
    public const string Costo = "costo";
    public const string PrecioVenta = "precio_venta";
    public const string Cantidad = "cantidad";
    public const string StockMinimo = "stock_minimo";
    public const string StockMaximo = "stock_maximo";
    public const string Ubicacion = "ubicacion";
    public const string Proveedor = "proveedor";
    public const string ReferenciaProveedor = "referencia_proveedor";
    public const string PrefijoAtributo = "atributo:";

    public static readonly IReadOnlyList<Columna> Base =
    [
        new(Referencia, "Referencia", "Código único del producto en tu negocio. Si falta, se genera uno provisional.",
            ["Código", "Codigo", "Ref", "Referencia interna", "SKU", "Código producto"]),
        new(Nombre, "Nombre", "Descripción corta con la que se busca y se vende.",
            ["Producto", "Descripción producto", "Nombre producto", "Artículo", "Articulo"]),
        new(Descripcion, "Descripción", "Detalle adicional (opcional).", ["Descripcion", "Detalle", "Observaciones"]),
        new(Categoria, "Categoría", "Si no existe, se crea.", ["Categoria", "Grupo", "Línea", "Linea"]),
        new(Subcategoria, "Subcategoría", "Dentro de la categoría; si no existe, se crea.", ["Subcategoria", "Subgrupo"]),
        new(Marca, "Marca", "Si no existe, se crea.", ["Fabricante"]),
        new(Unidad, "Unidad", "UND, KG, MT, LT... (por defecto UND).", ["Unidad de medida", "UM", "U/M"]),
        new(Costo, "Costo", "Lo que te cuesta cada unidad.", ["Costo unitario", "Valor compra", "Precio compra", "Precio de compra", "Costo promedio"]),
        new(PrecioVenta, "Precio venta", "Precio al público.", ["Precio", "Precio de venta", "PVP", "Valor venta", "Precio público", "Precio publico"]),
        new(Cantidad, "Cantidad", "Stock que tienes hoy. Entra al kardex como carga inicial.", ["Stock", "Existencia", "Existencias", "Cant", "Inventario", "Saldo"]),
        new(StockMinimo, "Stock mínimo", "Al llegar a este nivel aparece en faltantes.", ["Stock minimo", "Mínimo", "Minimo"]),
        new(StockMaximo, "Stock máximo", "Opcional.", ["Stock maximo", "Máximo", "Maximo"]),
        new(Ubicacion, "Ubicación", "Estante o bodega (opcional).", ["Ubicacion", "Estante", "Bodega"]),
        new(Proveedor, "Proveedor", "Nombre o código/alias del proveedor; debe existir en Proveedores.",
            ["Proveedor principal", "Código proveedor", "Codigo proveedor", "Alias proveedor"]),
        new(ReferenciaProveedor, "Referencia proveedor", "Código con el que el proveedor identifica el producto.",
            ["Ref proveedor", "Código del proveedor", "Referencia del proveedor"]),
    ];

    /// <summary>Columnas base más una por cada atributo de la plantilla de industria de la empresa.</summary>
    public static List<Columna> ParaEsquema(IReadOnlyList<DefinicionAtributo> esquema)
    {
        ArgumentNullException.ThrowIfNull(esquema);
        var columnas = new List<Columna>(Base);
        foreach (var d in esquema)
        {
            var ayuda = d.Tipo switch
            {
                TipoAtributo.Lista => "Varios valores separados por coma.",
                TipoAtributo.Numero => "Número.",
                TipoAtributo.SiNo => "Sí o No.",
                TipoAtributo.Opcion => "Una de las opciones de la lista.",
                _ => "Texto.",
            };
            columnas.Add(new Columna(PrefijoAtributo + d.Clave, d.Etiqueta, ayuda, [d.Clave],
                d.Tipo == TipoAtributo.Opcion ? d.Opciones : d.Tipo == TipoAtributo.SiNo ? ["Sí", "No"] : null));
        }
        return columnas;
    }

    /// <summary>
    /// Relaciona cada encabezado del Excel con una columna conocida (sin importar tildes, mayúsculas
    /// ni espacios). Devuelve índice de columna en el archivo → clave; los desconocidos se ignoran.
    /// </summary>
    public static Dictionary<int, string> Reconocer(IReadOnlyList<string> encabezados, IReadOnlyList<Columna> columnas)
    {
        ArgumentNullException.ThrowIfNull(encabezados);
        ArgumentNullException.ThrowIfNull(columnas);

        var porNombre = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in columnas)
        {
            foreach (var nombre in c.Sinonimos.Prepend(c.Titulo)) porNombre.TryAdd(ClaveEncabezado(nombre), c.Clave);
        }

        var resultado = new Dictionary<int, string>();
        var usadas = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < encabezados.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(encabezados[i])) continue;
            // El asterisco de "Referencia*" o los dos puntos no cuentan.
            if (porNombre.TryGetValue(ClaveEncabezado(encabezados[i]), out var clave) && usadas.Add(clave))
                resultado[i] = clave;
        }
        return resultado;
    }

    private static string ClaveEncabezado(string texto) =>
        Texto.Clave(texto.Replace('*', ' ').Replace(':', ' ').Replace('_', ' ').Replace('.', ' '));

    /// <summary>
    /// Interpreta un número escrito como en Colombia: "$ 120.000", "1.234,50", "75000", "12,5".
    /// Si la celda ya era numérica, usa ese valor exacto.
    /// </summary>
    public static decimal? Numero(Celda? celda)
    {
        if (celda is null) return null;
        if (celda.Numero is { } exacto) return exacto;

        var texto = new string(celda.Texto.Where(c => !char.IsWhiteSpace(c) && c != '$').ToArray());
        if (texto.Length == 0) return null;

        var negativo = texto.StartsWith('-');
        if (negativo) texto = texto[1..];

        var punto = texto.LastIndexOf('.');
        var coma = texto.LastIndexOf(',');
        string normal;
        if (punto >= 0 && coma >= 0)
        {
            // El que aparece último es el separador decimal.
            normal = coma > punto ? texto.Replace(".", "", StringComparison.Ordinal).Replace(',', '.')
                                  : texto.Replace(",", "", StringComparison.Ordinal);
        }
        else if (coma >= 0)
        {
            normal = EsMiles(texto, ',') ? texto.Replace(",", "", StringComparison.Ordinal) : texto.Replace(',', '.');
        }
        else if (punto >= 0)
        {
            normal = EsMiles(texto, '.') ? texto.Replace(".", "", StringComparison.Ordinal) : texto;
        }
        else
        {
            normal = texto;
        }

        return decimal.TryParse(normal, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor)
            ? negativo ? -valor : valor
            : null;
    }

    /// <summary>"120.000" o "1.200.000": el separador aparece varias veces o lo siguen exactamente 3 dígitos.</summary>
    private static bool EsMiles(string texto, char separador)
    {
        var partes = texto.Split(separador);
        return partes.Length > 2 || (partes.Length == 2 && partes[1].Length == 3 && partes[0].Length is > 0 and <= 3);
    }
}
