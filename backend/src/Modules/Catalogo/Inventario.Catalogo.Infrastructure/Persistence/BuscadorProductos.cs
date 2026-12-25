using Inventario.Catalogo.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Infrastructure.Persistence;

/// <summary>
/// RF-CAT-04 con PostgreSQL: cada producto tiene guardado un texto con todo lo que se puede buscar
/// (tabla <c>busqueda_productos</c>, en mayúsculas y sin tildes) y cada palabra debe coincidir, por
/// contenido exacto o por parecido (pg_trgm, que tolera errores de tipeo). Un año coincide con las
/// compatibilidades cuyo rango lo incluye.
/// </summary>
/// <remarks>
/// El texto lo mantienen los disparadores de la base y se consulta con <c>app_buscar_productos</c>
/// (migración BusquedaConIndice): esa función usa el índice y solo mira la empresa de la sesión.
/// Si las coincidencias exactas ya llenan la lista, no busca parecidos.
/// </remarks>
internal sealed class BuscadorProductos(CatalogoDbContext db) : IBuscadorProductos
{
    public async Task<IReadOnlyList<CoincidenciaProducto>> BuscarAsync(
        IReadOnlyList<string> terminos, int limite, CancellationToken ct)
    {
        var lista = terminos.ToArray();

        // Los términos solo traen letras, números, punto, guion y barra: no hay comodines de LIKE.
        var resultado = await db.Database.SqlQuery<CoincidenciaFila>($"""
            SELECT producto_id, puntaje
              FROM app_buscar_productos({lista}, {limite}) WITH ORDINALITY AS r (producto_id, puntaje, orden)
             ORDER BY puntaje DESC, orden
            """).ToListAsync(ct);

        return resultado.Select(r => new CoincidenciaProducto(r.ProductoId, r.Puntaje)).ToList();
    }

    /// <summary>Fila que devuelve la consulta (columnas en snake_case por la convención del contexto).</summary>
    internal sealed class CoincidenciaFila
    {
        public Guid ProductoId { get; set; }
        public double Puntaje { get; set; }
    }
}
