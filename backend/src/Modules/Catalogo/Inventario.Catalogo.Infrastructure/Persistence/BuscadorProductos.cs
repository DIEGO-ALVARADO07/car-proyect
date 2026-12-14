using Inventario.Catalogo.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Catalogo.Infrastructure.Persistence;

/// <summary>
/// RF-CAT-04 con PostgreSQL: arma por producto un texto con todo lo que se puede buscar (en
/// mayúsculas y sin tildes con unaccent) y exige que cada palabra coincida, por contenido exacto
/// o por parecido (word_similarity de pg_trgm, que tolera errores de tipeo). Un año coincide con
/// las compatibilidades cuyo rango lo incluye.
/// </summary>
/// <remarks>
/// Calcula el texto al vuelo: con los catálogos de una tienda (miles de productos) responde en
/// milisegundos. Si un plan llega a cientos de miles, se pasa a una columna de búsqueda guardada
/// con índice GIN, sin cambiar esta interfaz.
/// </remarks>
internal sealed class BuscadorProductos(CatalogoDbContext db) : IBuscadorProductos
{
    /// <summary>Parecido mínimo (0 a 1) para aceptar una palabra con errores de tipeo.</summary>
    private const double ParecidoMinimo = 0.5;

    /// <summary>Palabras más cortas que esto solo coinciden por contenido exacto (evita ruido).</summary>
    private const int LargoMinimoParecido = 4;

    public async Task<IReadOnlyList<CoincidenciaProducto>> BuscarAsync(
        Guid tenantId, IReadOnlyList<string> terminos, int limite, CancellationToken ct)
    {
        var lista = terminos.ToArray();

        // Los términos solo traen letras, números, punto, guion y barra: no hay comodines de LIKE.
        var resultado = await db.Database.SqlQuery<CoincidenciaFila>($$"""
            WITH terminos AS (
                SELECT t,
                       CASE WHEN t ~ '^(19|20)[0-9]{2}$' THEN t::int END AS anio
                  FROM unnest({{lista}}::text[]) AS t
            ),
            documentos AS (
                SELECT p.id, p.referencia,
                       upper(unaccent(concat_ws(' ',
                           p.referencia, p.nombre, m.nombre, c.nombre, cp.nombre,
                           (SELECT string_agg(concat_ws(' ', cv.marca_vehiculo, cv.linea_modelo, cv.motor), ' ')
                              FROM compatibilidades_producto cv WHERE cv.producto_id = p.id),
                           (SELECT string_agg(pp.referencia_proveedor, ' ')
                              FROM producto_proveedores pp WHERE pp.producto_id = p.id),
                           (SELECT string_agg(a.value, ' ') FROM jsonb_each_text(p.atributos) a)
                       ))) AS texto
                  FROM productos p
                  LEFT JOIN marcas m ON m.id = p.marca_id
                  LEFT JOIN categorias c ON c.id = p.categoria_id
                  LEFT JOIN categorias cp ON cp.id = c.categoria_padre_id
                 WHERE p.tenant_id = {{tenantId}} AND p.estado <> 'inactivo'
            ),
            evaluados AS (
                SELECT d.id, d.referencia, x.t,
                       CASE
                           WHEN d.texto LIKE '%' || x.t || '%' THEN 1.0
                           WHEN x.anio IS NOT NULL AND EXISTS (
                                SELECT 1 FROM compatibilidades_producto cv
                                 WHERE cv.producto_id = d.id
                                   AND (cv.anio_desde IS NULL OR cv.anio_desde <= x.anio)
                                   AND (cv.anio_hasta IS NULL OR cv.anio_hasta >= x.anio)) THEN 1.0
                           WHEN length(x.t) >= {{LargoMinimoParecido}} THEN word_similarity(x.t, d.texto)
                           ELSE 0
                       END AS parecido
                  FROM documentos d CROSS JOIN terminos x
            )
            SELECT e.id AS producto_id,
                   (sum(e.parecido)
                     + CASE WHEN bool_or(e.referencia = e.t) THEN 10
                            WHEN bool_or(e.referencia LIKE e.t || '%') THEN 3
                            ELSE 0 END)::float8 AS puntaje
              FROM evaluados e
             GROUP BY e.id, e.referencia
            HAVING min(e.parecido) >= {{ParecidoMinimo}}
             ORDER BY puntaje DESC, e.referencia
             LIMIT {{limite}}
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
