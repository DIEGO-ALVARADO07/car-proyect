using System.Globalization;
using System.Text;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Application;

/// <summary>Producto encontrado y qué tan bien coincide con lo escrito (mayor = mejor).</summary>
public sealed record CoincidenciaProducto(Guid ProductoId, double Puntaje);

/// <summary>
/// Motor de búsqueda de productos (lo implementa Infrastructure con pg_trgm y unaccent). Solo busca
/// en la empresa de la sesión.
/// </summary>
public interface IBuscadorProductos
{
    /// <param name="terminos">Palabras ya normalizadas (mayúsculas, sin tildes): todas deben coincidir.
    /// Si una es la referencia exacta del producto, ese producto sale primero.</param>
    Task<IReadOnlyList<CoincidenciaProducto>> BuscarAsync(
        IReadOnlyList<string> terminos, int limite, CancellationToken ct);
}

public sealed record BuscarProductosQuery(string? Texto, int? Limite, bool VerCostos);

/// <summary>
/// RF-CAT-04: búsqueda rápida para vender y autocompletar. Cada palabra debe aparecer en la
/// referencia, el nombre, la marca, la categoría, un vehículo compatible, la referencia de un
/// proveedor o un atributo; se toleran errores de tipeo y tildes. Un año (ej. 2015) también
/// coincide con los vehículos cuyo rango lo incluye: "pastillas spark 2015".
/// No muestra productos inactivos.
/// </summary>
public sealed class BuscarProductosHandler(ICatalogoDbContext db, IBuscadorProductos buscador, ITenantContext tenant)
{
    public const int LimitePorDefecto = 10;
    public const int LimiteMaximo = 50;
    public const int MaxTerminos = 8;

    public async Task<Result<List<ProductoDto>>> HandleAsync(BuscarProductosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (tenant.TenantId is null) return Result.Failure<List<ProductoDto>>(CatalogoErrores.SinEmpresa);

        var terminos = Terminos(query.Texto);
        if (terminos.Count == 0) return Result.Failure<List<ProductoDto>>(CatalogoErrores.BusquedaCorta);

        var limite = Math.Clamp(query.Limite ?? LimitePorDefecto, 1, LimiteMaximo);
        var coincidencias = await buscador.BuscarAsync(terminos, limite, ct);
        if (coincidencias.Count == 0) return Result.Success(new List<ProductoDto>());

        var ids = coincidencias.Select(c => c.ProductoId).ToList();
        var productos = await db.Productos.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(ProductoConsultas.ADto(db, query.VerCostos))
            .ToListAsync(ct);

        // Se respeta el orden de relevancia del buscador.
        var orden = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        return Result.Success(productos.OrderBy(p => orden[p.Id]).ToList());
    }

    /// <summary>
    /// Separa el texto en palabras en mayúsculas y sin tildes; solo deja letras, números, punto,
    /// guion y barra (así nunca llegan comodines de LIKE). Ignora palabras de una sola letra.
    /// </summary>
    internal static List<string> Terminos(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return [];

        var sinTildes = new StringBuilder(texto.Length);
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sinTildes.Append(char.IsLetterOrDigit(c) || c is '.' or '-' or '/' ? char.ToUpperInvariant(c) : ' ');
        }

        return sinTildes.ToString()
            .Normalize(NormalizationForm.FormC)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim('.', '-', '/'))
            .Where(t => t.Length >= 2)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxTerminos)
            .ToList();
    }
}
